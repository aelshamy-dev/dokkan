using Dokkan.Application.Calculator;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Common.Validation;
using Dokkan.Application.Features;
using Dokkan.Application.Inventory;
using Dokkan.Application.Subscriptions;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Sales;

public interface ISaleService
{
    Task<PagedResult<SaleListItemDto>> GetSalesAsync(SaleQuery query, CancellationToken ct = default);
    Task<SaleDto> GetSaleAsync(int id, CancellationToken ct = default);
    Task<CreateSaleResult> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default);
    Task<SaleDto> CancelSaleAsync(int id, CancelSaleRequest request, CancellationToken ct = default);
    Task<SaleDto> CreateLegacyContractAsync(CreateLegacyContractRequest request, CancellationToken ct = default);
}

public sealed class SaleService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IClock clock,
    IFeatureService features,
    IStockService stock,
    ISubscriptionGuard guard,
    DocumentNumbers numbers,
    IValidator<CreateSaleRequest> createValidator,
    IValidator<CancelSaleRequest> cancelValidator,
    IValidator<CreateLegacyContractRequest> legacyValidator) : ISaleService
{
    public async Task<PagedResult<SaleListItemDto>> GetSalesAsync(SaleQuery query, CancellationToken ct = default)
    {
        var sales = db.Sales.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            sales = sales.Where(x => x.SaleNo.Contains(s)
                || (x.LegacyContractNo != null && x.LegacyContractNo.Contains(s))
                || (x.Customer != null && (x.Customer.FullName.Contains(s) || x.Customer.Phone.Contains(s))));
        }

        if (query.SaleType is { } type) sales = sales.Where(x => x.SaleType == type);
        if (query.Status is { } status) sales = sales.Where(x => x.Status == status);
        if (query.CustomerId is { } customerId) sales = sales.Where(x => x.CustomerId == customerId);
        if (query.From is { } from) sales = sales.Where(x => x.SaleDate >= from);
        if (query.To is { } to) sales = sales.Where(x => x.SaleDate <= to);

        return await sales
            .OrderByDescending(x => x.SaleDate).ThenByDescending(x => x.Id)
            .Select(x => new SaleListItemDto(
                x.Id, x.SaleNo, x.SaleType, x.Status, x.SaleDate, x.CustomerId,
                x.Customer != null ? x.Customer.FullName : null,
                x.TotalPrice,
                x.Terms != null ? x.Terms.TotalPayable : x.TotalPrice,
                x.Status == SaleStatus.Active ? x.Installments.Sum(i => i.Amount - i.PaidAmount - i.RebateAmount) : 0m,
                x.IsLegacy))
            .ToPagedAsync(query, ct);
    }

    public async Task<SaleDto> GetSaleAsync(int id, CancellationToken ct = default)
    {
        var sale = await db.Sales.AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Lines)
            .Include(s => s.Installments)
            .Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException(nameof(Sale), id);
        return ToDto(sale, currentUser.IsInRole(Roles.Owner), clock.Today);
    }

    public async Task<CreateSaleResult> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default)
    {
        await createValidator.EnsureValidAsync(request, ct);
        await guard.EnsureCanSellAsync(ct);

        var saleDate = request.SaleDate ?? clock.Today;
        if (request.CustomerId is { } customerId && !await db.Customers.AnyAsync(c => c.Id == customerId, ct))
        {
            throw new NotFoundException("Customer", customerId);
        }

        var productIds = request.Lines.Select(l => l.ProductId).Distinct().ToList();
        var inventoryOn = await features.IsEnabledAsync(FeatureCodes.Inventory, ct);
        var stockMode = await db.TenantSettings.Select(s => s.InsufficientStockMode).FirstOrDefaultAsync(ct);

        var (sale, warnings, receiptId) = await db.InTransactionAsync(async token =>
        {
            var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, token);
            var missing = productIds.Where(id => !products.ContainsKey(id)).ToList();
            if (missing.Count > 0) throw new NotFoundException("Product", string.Join(",", missing));

            var warnings = new List<string>();
            var sale = new Sale
            {
                SaleType = request.SaleType,
                CustomerId = request.CustomerId,
                SaleDate = saleDate,
                InstallmentPlanId = request.InstallmentPlanId,
                Notes = request.Notes?.Trim(),
            };

            foreach (var line in request.Lines)
            {
                var product = products[line.ProductId];
                if (!product.IsActive) throw new BusinessRuleException("ProductInactive", $"المنتج {product.Name} موقوف.");
                var unitPrice = line.UnitPrice ?? product.SellingPrice;
                sale.Lines.Add(new SaleLine
                {
                    ProductId = product.Id,
                    Description = product.Name,
                    Quantity = line.Quantity,
                    UnitPrice = unitPrice,
                    UnitCost = product.CostPrice,
                    LineTotal = unitPrice * line.Quantity,
                });
            }

            if (inventoryOn)
            {
                CheckStock(request.Lines, products, stockMode, warnings);
            }

            sale.SubTotal = sale.Lines.Sum(l => l.LineTotal);
            sale.DiscountAmount = request.DiscountAmount;
            sale.TotalPrice = sale.SubTotal - sale.DiscountAmount;
            if (sale.TotalPrice <= 0) throw new BusinessRuleException("InvalidTotal", "الإجمالي بعد الخصم لازم يكون أكبر من صفر.");

            decimal paidNow;
            if (request.SaleType == SaleType.Installment)
            {
                var quote = Quote(sale.TotalPrice, request.Terms!, saleDate);
                sale.Terms = ToTerms(request.Terms!, quote);
                sale.Installments.AddRange(quote.Schedule.Select(r => new Installment
                {
                    SeqNo = r.SeqNo,
                    DueDate = r.DueDate,
                    Amount = r.Amount,
                    PrincipalPart = r.PrincipalPart,
                    InterestPart = r.InterestPart,
                    FeePart = r.FeePart,
                }));
                sale.Status = SaleStatus.Active;
                paidNow = quote.DueAtSigning;
            }
            else
            {
                sale.Status = SaleStatus.Completed;
                paidNow = sale.TotalPrice;
            }

            sale.SaleNo = await numbers.NextSaleNoAsync(token);
            db.Sales.Add(sale);
            await db.SaveChangesAsync(token);

            Payment? payment = null;
            if (paidNow > 0)
            {
                payment = new Payment
                {
                    ReceiptNo = await numbers.NextReceiptNoAsync(token),
                    SaleId = sale.Id,
                    CustomerId = sale.CustomerId,
                    PaymentDate = saleDate,
                    Amount = paidNow,
                    PaymentType = request.SaleType == SaleType.Cash ? PaymentType.CashSale : PaymentType.DownPayment,
                    Method = request.PaymentMethod,
                };
                db.Payments.Add(payment);
            }

            if (inventoryOn)
            {
                foreach (var line in sale.Lines)
                {
                    stock.Record(products[line.ProductId!.Value], StockMovementType.Sale, -line.Quantity, line.UnitCost, sale.Id);
                }
            }

            await db.SaveChangesAsync(token);
            return (sale, warnings, payment?.Id);
        }, ct);

        return new CreateSaleResult(await GetSaleAsync(sale.Id, ct), warnings, receiptId);
    }

    public async Task<SaleDto> CancelSaleAsync(int id, CancelSaleRequest request, CancellationToken ct = default)
    {
        await cancelValidator.EnsureValidAsync(request, ct);

        await db.InTransactionAsync(async token =>
        {
            var sale = await db.Sales.Include(s => s.Payments).FirstOrDefaultAsync(s => s.Id == id, token)
                ?? throw new NotFoundException(nameof(Sale), id);
            if (sale.Status == SaleStatus.Cancelled) throw new BusinessRuleException("AlreadyCancelled", "الفاتورة دي ملغية بالفعل.");

            sale.Status = SaleStatus.Cancelled;
            sale.CancelledAt = clock.UtcNow;
            sale.CancelReason = request.Reason.Trim();

            foreach (var payment in sale.Payments.Where(p => !p.IsVoided))
            {
                payment.IsVoided = true;
                payment.VoidedAt = clock.UtcNow;
                payment.VoidReason = "إلغاء الفاتورة: " + sale.CancelReason;
            }

            // Put back exactly what this sale took out (nothing if Inventory was off at sale time).
            var taken = await db.StockMovements
                .Where(m => m.SaleId == id)
                .GroupBy(m => new { m.ProductId, m.UnitCost })
                .Select(g => new { g.Key.ProductId, g.Key.UnitCost, Quantity = g.Sum(m => m.Quantity) })
                .ToListAsync(token);
            if (taken.Count > 0)
            {
                var ids = taken.Select(t => t.ProductId).ToList();
                var products = await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, token);
                foreach (var t in taken.Where(t => t.Quantity < 0))
                {
                    stock.Record(products[t.ProductId], StockMovementType.SaleCancel, -t.Quantity, t.UnitCost, id, note: sale.CancelReason);
                }
            }

            await db.SaveChangesAsync(token);
            return true;
        }, ct);

        return await GetSaleAsync(id, ct);
    }

    public async Task<SaleDto> CreateLegacyContractAsync(CreateLegacyContractRequest request, CancellationToken ct = default)
    {
        await legacyValidator.EnsureValidAsync(request, ct);
        if (!await db.Customers.AnyAsync(c => c.Id == request.CustomerId, ct)) throw new NotFoundException("Customer", request.CustomerId);

        var contractNo = request.LegacyContractNo.Trim();
        if (await db.Sales.AnyAsync(s => s.LegacyContractNo == contractNo && s.Status != SaleStatus.Cancelled, ct))
        {
            throw new BusinessRuleException("ContractNoTaken", $"رقم العقد {contractNo} متسجل قبل كده.");
        }

        var unitCost = request.ProductId is { } pid
            ? await db.Products.Where(p => p.Id == pid).Select(p => (decimal?)p.CostPrice).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Product", pid)
            : 0m;

        var saleId = await db.InTransactionAsync(async token =>
        {
            var sale = BuildLegacySale(request, unitCost);
            sale.SaleNo = await numbers.NextSaleNoAsync(token);
            db.Sales.Add(sale);
            await db.SaveChangesAsync(token);

            await AddLegacyPaymentsAsync(sale, request.DownPayment, request.Payments, null, token);
            await db.SaveChangesAsync(token);
            return sale.Id;
        }, ct);

        return await GetSaleAsync(saleId, ct);
    }

    /// <summary>Builds a legacy contract with its schedule exactly as given. Also used by Excel import.</summary>
    public static Sale BuildLegacySale(CreateLegacyContractRequest request, decimal unitCost, int? importBatchId = null)
    {
        var scheduleTotal = request.Schedule.Sum(s => s.Amount);
        var financed = Math.Max(0, request.TotalPrice - request.DownPayment);

        // The original paper contract's interest is whatever the schedule adds on top of the financed amount.
        var interest = Math.Max(0, scheduleTotal - financed);
        var rows = request.Schedule.OrderBy(s => s.DueDate).ToList();
        decimal interestSoFar = 0;

        var sale = new Sale
        {
            SaleType = SaleType.Installment,
            Status = SaleStatus.Active,
            CustomerId = request.CustomerId,
            SaleDate = request.SaleDate,
            SubTotal = request.TotalPrice,
            TotalPrice = request.TotalPrice,
            IsLegacy = true,
            LegacyContractNo = request.LegacyContractNo.Trim(),
            ImportBatchId = importBatchId,
            Notes = request.Notes?.Trim(),
            Terms = new SaleTerms
            {
                DownPaymentType = DownPaymentType.Fixed,
                DownPaymentValue = request.DownPayment,
                DownPaymentAmount = request.DownPayment,
                Months = rows.Count,
                InterestMethod = interest > 0 ? InterestMethod.Flat : InterestMethod.None,
                InterestAmount = interest,
                AdminFeeType = AdminFeeType.None,
                AdminFeeTiming = AdminFeeTiming.Upfront,
                RebateMethod = RebateMethod.None,
                FinancedAmount = financed,
                InstallmentAmount = rows[0].Amount,
                TotalPayable = request.DownPayment + scheduleTotal,
                FirstDueDate = rows[0].DueDate,
            },
        };

        sale.Lines.Add(new SaleLine
        {
            ProductId = request.ProductId,
            Description = request.ItemDescription.Trim(),
            Quantity = 1,
            UnitPrice = request.TotalPrice,
            UnitCost = unitCost,
            LineTotal = request.TotalPrice,
        });

        for (var i = 0; i < rows.Count; i++)
        {
            var last = i == rows.Count - 1;
            var interestPart = last
                ? interest - interestSoFar
                : scheduleTotal == 0 ? 0 : Math.Round(rows[i].Amount * interest / scheduleTotal, 2, MidpointRounding.AwayFromZero);
            interestSoFar += interestPart;
            sale.Installments.Add(new Installment
            {
                SeqNo = i + 1,
                DueDate = rows[i].DueDate,
                Amount = rows[i].Amount,
                InterestPart = interestPart,
                PrincipalPart = rows[i].Amount - interestPart,
            });
        }

        return sale;
    }

    /// <summary>Records the down payment and already-paid installments with their original dates.</summary>
    public async Task AddLegacyPaymentsAsync(Sale sale, decimal downPayment, IReadOnlyList<LegacyPaymentRow> payments, int? importBatchId, CancellationToken ct)
    {
        if (downPayment > 0)
        {
            db.Payments.Add(new Payment
            {
                ReceiptNo = await numbers.NextReceiptNoAsync(ct),
                SaleId = sale.Id,
                CustomerId = sale.CustomerId,
                PaymentDate = sale.SaleDate,
                Amount = downPayment,
                PaymentType = PaymentType.DownPayment,
                IsLegacy = true,
                ImportBatchId = importBatchId,
            });
        }

        foreach (var row in payments.OrderBy(p => p.PaymentDate))
        {
            var paidAt = row.PaymentDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var payment = new Payment
            {
                ReceiptNo = await numbers.NextReceiptNoAsync(ct),
                SaleId = sale.Id,
                CustomerId = sale.CustomerId,
                PaymentDate = row.PaymentDate,
                Amount = row.Amount,
                PaymentType = PaymentType.Installment,
                IsLegacy = true,
                ImportBatchId = importBatchId,
            };
            payment.Allocations.AddRange(PaymentAllocator.Apply(sale.Installments, row.Amount, paidAt).Select(ToAllocation));
            db.Payments.Add(payment);
        }

        if (sale.Installments.All(i => i.Remaining <= 0))
        {
            sale.Status = SaleStatus.Completed;
        }
    }

    public static PaymentAllocation ToAllocation(AllocationPart p) => new()
    {
        Installment = p.Installment,
        PrincipalAmount = p.Principal,
        InterestAmount = p.Interest,
        FeeAmount = p.Fee,
        RebateAmount = p.Rebate,
    };

    private static void CheckStock(IReadOnlyList<SaleLineRequest> lines, Dictionary<int, Product> products, InsufficientStockMode mode, List<string> warnings)
    {
        foreach (var group in lines.GroupBy(l => l.ProductId))
        {
            var product = products[group.Key];
            var wanted = group.Sum(l => l.Quantity);
            if (wanted <= product.QuantityOnHand) continue;

            var message = $"المخزون غير كافي: {product.Name} (المتاح {product.QuantityOnHand}، المطلوب {wanted}).";
            if (mode == InsufficientStockMode.Block)
            {
                throw new BusinessRuleException("InsufficientStock", message);
            }

            warnings.Add(message);
        }
    }

    private static InstallmentQuote Quote(decimal price, TermsDto terms, DateOnly saleDate)
    {
        if (terms.DownPaymentType == DownPaymentType.Fixed && terms.DownPaymentValue >= price)
        {
            throw new BusinessRuleException("InvalidDownPayment", "المقدم لازم يكون أقل من السعر.");
        }

        return InstallmentEngine.Calculate(CalculatorService.ToEngineTerms(price, terms, saleDate));
    }

    private static SaleTerms ToTerms(TermsDto t, InstallmentQuote q) => new()
    {
        DownPaymentType = t.DownPaymentType,
        DownPaymentValue = t.DownPaymentValue,
        DownPaymentAmount = q.DownPaymentAmount,
        Months = t.Months,
        InterestMethod = t.InterestMethod,
        AnnualRate = t.InterestMethod is InterestMethod.Flat or InterestMethod.Reducing ? t.AnnualRate : 0,
        FixedInterestAmount = t.InterestMethod == InterestMethod.FixedAmount ? t.FixedInterestAmount : 0,
        InterestAmount = q.InterestAmount,
        AdminFeeType = t.AdminFeeType,
        AdminFeeValue = t.AdminFeeValue,
        AdminFeeTiming = t.AdminFeeTiming,
        AdminFeeAmount = q.AdminFeeAmount,
        RebateMethod = t.RebateMethod,
        FinancedAmount = q.FinancedAmount,
        InstallmentAmount = q.InstallmentAmount,
        TotalPayable = q.TotalPayable,
        FirstDueDate = q.Schedule[0].DueDate,
    };

    public static SaleDto ToDto(Sale s, bool canSeeCost, DateOnly today)
    {
        var paid = s.Payments.Where(p => !p.IsVoided).Sum(p => p.Amount);
        var outstanding = s.Status is SaleStatus.Active ? s.Installments.Sum(i => i.Remaining) : 0m;
        var t = s.Terms;
        return new SaleDto(
            s.Id, s.SaleNo, s.SaleType, s.Status, s.SaleDate,
            s.Customer is { } c ? new SaleCustomerDto(c.Id, c.FullName, c.Phone, c.NationalId, c.Address) : null,
            s.SubTotal, s.DiscountAmount, s.TotalPrice,
            t is null ? null : new SaleTermsDto(
                t.DownPaymentType, t.DownPaymentValue, t.DownPaymentAmount, t.Months, t.InterestMethod, t.AnnualRate, t.InterestAmount,
                t.AdminFeeType, t.AdminFeeValue, t.AdminFeeTiming, t.AdminFeeAmount, t.RebateMethod, t.FinancedAmount,
                t.InstallmentAmount, t.TotalPayable, t.FirstDueDate, t.FixedInterestAmount),
            s.IsLegacy, s.LegacyContractNo, s.Notes, s.CancelledAt, s.CancelReason,
            paid, outstanding,
            [.. s.Lines.OrderBy(l => l.Id).Select(l => new SaleLineDto(l.Id, l.ProductId, l.Description, l.Quantity, l.UnitPrice, canSeeCost ? l.UnitCost : null, l.LineTotal))],
            [.. s.Installments.OrderBy(i => i.SeqNo).Select(i => new InstallmentDto(
                i.Id, i.SeqNo, i.DueDate, i.Amount, i.PrincipalPart, i.InterestPart, i.FeePart, i.PaidAmount, i.RebateAmount,
                i.Remaining, i.Status, i.PaidAt, s.Status == SaleStatus.Active && i.Remaining > 0 && i.DueDate < today))],
            [.. s.Payments.OrderBy(p => p.PaymentDate).ThenBy(p => p.Id).Select(p => new PaymentSummaryDto(
                p.Id, p.ReceiptNo, p.PaymentDate, p.Amount, p.RebateAmount, p.PaymentType, p.Method, p.IsVoided, p.VoidReason, p.IsLegacy))]);
    }
}
