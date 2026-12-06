using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Common.Validation;
using Dokkan.Application.Sales;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Payments;

/// <summary>Full or partial payment: applied to the oldest open installments first.</summary>
public sealed record RecordPaymentRequest(int SaleId, decimal Amount, DateOnly? PaymentDate, PaymentMethod Method, string? Note);

/// <summary>One counter visit: several contracts of the same customer collected together, all or nothing.</summary>
public sealed record RecordBatchPaymentRequest(IReadOnlyList<BatchPaymentLine> Lines, DateOnly? PaymentDate, PaymentMethod Method, string? Note);

public sealed record BatchPaymentLine(int SaleId, decimal Amount);

public sealed record SettleRequest(int SaleId, DateOnly? SettlementDate, PaymentMethod Method, string? Note);

public sealed record VoidPaymentRequest(string Reason);

public sealed record SettlementQuoteDto(
    int SaleId, DateOnly SettlementDate, decimal Outstanding, decimal Rebate, decimal AmountDue,
    int RemainingInstallments, RebateMethod RebateMethod);

public sealed record ReceiptAllocationDto(int SeqNo, DateOnly DueDate, decimal Paid, decimal Rebate);

/// <summary>Everything a printed receipt needs.</summary>
public sealed record ReceiptDto(
    long Id,
    string ReceiptNo,
    DateOnly PaymentDate,
    decimal Amount,
    decimal RebateAmount,
    PaymentType PaymentType,
    PaymentMethod Method,
    bool IsVoided,
    string? VoidReason,
    string? Note,
    string TenantName,
    int SaleId,
    string SaleNo,
    string? CustomerName,
    string? CustomerPhone,
    decimal OutstandingAfter,
    IReadOnlyList<ReceiptAllocationDto> Allocations);

public sealed record PaymentListItemDto(
    long Id, string ReceiptNo, DateOnly PaymentDate, decimal Amount, decimal RebateAmount, PaymentType PaymentType,
    PaymentMethod Method, bool IsVoided, int SaleId, string SaleNo, string? CustomerName);

public sealed record PaymentQuery : PageQuery
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public int? SaleId { get; init; }
    public bool IncludeVoided { get; init; }
}

public sealed class RecordPaymentRequestValidator : AbstractValidator<RecordPaymentRequest>
{
    public RecordPaymentRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class RecordBatchPaymentRequestValidator : AbstractValidator<RecordBatchPaymentRequest>
{
    public RecordBatchPaymentRequestValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 50).WithMessage("50 contracts at most per collection.")
            .Must(l => l.Select(x => x.SaleId).Distinct().Count() == l.Count).WithMessage("Each contract may appear once.");
        RuleForEach(x => x.Lines).ChildRules(l => l.RuleFor(x => x.Amount).GreaterThan(0));
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class VoidPaymentRequestValidator : AbstractValidator<VoidPaymentRequest>
{
    public VoidPaymentRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

/// <summary>
/// Collections. Never blocked by subscription state or tier limits (SCOPE: collections and viewing always work).
/// </summary>
public interface IPaymentService
{
    Task<PagedResult<PaymentListItemDto>> GetPaymentsAsync(PaymentQuery query, CancellationToken ct = default);
    Task<ReceiptDto> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ReceiptDto>> RecordBatchPaymentAsync(RecordBatchPaymentRequest request, CancellationToken ct = default);
    Task<SettlementQuoteDto> QuoteSettlementAsync(int saleId, DateOnly? settlementDate, CancellationToken ct = default);
    Task<ReceiptDto> SettleAsync(SettleRequest request, CancellationToken ct = default);
    Task<ReceiptDto> VoidPaymentAsync(long paymentId, VoidPaymentRequest request, CancellationToken ct = default);
    Task<ReceiptDto> GetReceiptAsync(long paymentId, CancellationToken ct = default);
}

public sealed class PaymentService(
    IAppDbContext db,
    IClock clock,
    DocumentNumbers numbers,
    IValidator<RecordPaymentRequest> recordValidator,
    IValidator<RecordBatchPaymentRequest> batchValidator,
    IValidator<VoidPaymentRequest> voidValidator) : IPaymentService
{
    public async Task<PagedResult<PaymentListItemDto>> GetPaymentsAsync(PaymentQuery query, CancellationToken ct = default)
    {
        var payments = db.Payments.AsNoTracking();
        if (!query.IncludeVoided) payments = payments.Where(p => !p.IsVoided);
        if (query.From is { } from) payments = payments.Where(p => p.PaymentDate >= from);
        if (query.To is { } to) payments = payments.Where(p => p.PaymentDate <= to);
        if (query.SaleId is { } saleId) payments = payments.Where(p => p.SaleId == saleId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            payments = payments.Where(p => p.ReceiptNo.Contains(s) || p.Sale.SaleNo.Contains(s)
                || (p.Sale.Customer != null && p.Sale.Customer.FullName.Contains(s)));
        }

        return await payments
            .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id)
            .Select(p => new PaymentListItemDto(p.Id, p.ReceiptNo, p.PaymentDate, p.Amount, p.RebateAmount, p.PaymentType, p.Method,
                p.IsVoided, p.SaleId, p.Sale.SaleNo, p.Sale.Customer != null ? p.Sale.Customer.FullName : null))
            .ToPagedAsync(query, ct);
    }

    public async Task<ReceiptDto> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken ct = default)
    {
        await recordValidator.EnsureValidAsync(request, ct);

        var paymentId = await db.InTransactionAsync(async token =>
        {
            var sale = await LoadOpenContractAsync(request.SaleId, token);
            var payment = await AddInstallmentPaymentAsync(sale, request.Amount, request.PaymentDate, request.Method, request.Note, token);
            await EnsureOldestFirstAsync(sale.CustomerId, [payment], token);
            await db.SaveChangesAsync(token);
            return payment.Id;
        }, ct);

        return await GetReceiptAsync(paymentId, ct);
    }

    public async Task<IReadOnlyList<ReceiptDto>> RecordBatchPaymentAsync(RecordBatchPaymentRequest request, CancellationToken ct = default)
    {
        await batchValidator.EnsureValidAsync(request, ct);

        var paymentIds = await db.InTransactionAsync(async token =>
        {
            var payments = new List<Payment>();
            int? customerId = null;
            foreach (var line in request.Lines)
            {
                var sale = await LoadOpenContractAsync(line.SaleId, token);
                if (payments.Count > 0 && sale.CustomerId != customerId)
                {
                    throw new BusinessRuleException("MixedCustomers", "التحصيل المجمع لازم يكون لعقود نفس العميل.");
                }

                customerId = sale.CustomerId;
                payments.Add(await AddInstallmentPaymentAsync(sale, line.Amount, request.PaymentDate, request.Method, request.Note, token));
            }

            await EnsureOldestFirstAsync(customerId, payments, token);
            await db.SaveChangesAsync(token);
            return payments.Select(p => p.Id).ToList();
        }, ct);

        var receipts = new List<ReceiptDto>(paymentIds.Count);
        foreach (var id in paymentIds)
        {
            receipts.Add(await GetReceiptAsync(id, ct));
        }

        return receipts;
    }

    /// <summary>
    /// A customer pays oldest-first across all their contracts: after these payments, no installment of the customer
    /// that falls due before the newest one paid may still be open. Same-day installments may go in any order.
    /// Runs before saving: the tracked installments already hold the new amounts.
    /// </summary>
    private async Task EnsureOldestFirstAsync(int? customerId, IReadOnlyCollection<Payment> payments, CancellationToken ct)
    {
        if (customerId is null) return;

        var newestPaid = payments.SelectMany(p => p.Allocations).Max(a => a.Installment.DueDate);
        var candidates = await db.Installments
            .Where(i => i.Sale.CustomerId == customerId && i.Sale.Status == SaleStatus.Active && i.Sale.SaleType == SaleType.Installment
                && i.DueDate < newestPaid && i.Amount - i.PaidAmount - i.RebateAmount > 0)
            .Include(i => i.Sale)
            .OrderBy(i => i.DueDate)
            .ToListAsync(ct);

        // Tracking query: instances already loaded come back with their in-memory (just paid) amounts.
        var older = candidates.FirstOrDefault(i => i.Remaining > 0);
        if (older is not null)
        {
            throw new BusinessRuleException("OlderInstallmentFirst",
                $"لازم يتحصل الأقدم الأول: قسط {older.SeqNo} من العقد {older.Sale.SaleNo} مستحق {older.DueDate:dd/MM/yyyy} وفاضل عليه {older.Remaining:N2}.");
        }
    }

    /// <summary>Adds an installment payment on an open contract (oldest installments first); the caller saves.</summary>
    private async Task<Payment> AddInstallmentPaymentAsync(Sale sale, decimal amount, DateOnly? date, PaymentMethod method, string? note, CancellationToken ct)
    {
        var owed = sale.Installments.Sum(i => i.Remaining);
        if (amount > owed)
        {
            throw new BusinessRuleException("Overpayment", $"المبلغ أكبر من المتبقي على العقد {sale.SaleNo} ({owed:N2}).");
        }

        var payment = new Payment
        {
            ReceiptNo = await numbers.NextReceiptNoAsync(ct),
            SaleId = sale.Id,
            CustomerId = sale.CustomerId,
            PaymentDate = date ?? clock.Today,
            Amount = amount,
            PaymentType = PaymentType.Installment,
            Method = method,
            Note = note?.Trim(),
        };
        payment.Allocations.AddRange(PaymentAllocator.Apply(sale.Installments, amount, clock.UtcNow).Select(SaleService.ToAllocation));
        db.Payments.Add(payment);

        if (sale.Installments.All(i => i.Remaining <= 0))
        {
            sale.Status = SaleStatus.Completed;
        }

        return payment;
    }

    public async Task<SettlementQuoteDto> QuoteSettlementAsync(int saleId, DateOnly? settlementDate, CancellationToken ct = default)
    {
        var sale = await LoadOpenContractAsync(saleId, ct, tracking: false);
        var quote = PaymentAllocator.QuoteSettlement(sale, settlementDate ?? clock.Today);
        return ToDto(sale, quote);
    }

    public async Task<ReceiptDto> SettleAsync(SettleRequest request, CancellationToken ct = default)
    {
        var paymentId = await db.InTransactionAsync(async token =>
        {
            var sale = await LoadOpenContractAsync(request.SaleId, token);
            var date = request.SettlementDate ?? clock.Today;
            var quote = PaymentAllocator.QuoteSettlement(sale, date);

            var payment = new Payment
            {
                ReceiptNo = await numbers.NextReceiptNoAsync(token),
                SaleId = sale.Id,
                CustomerId = sale.CustomerId,
                PaymentDate = date,
                Amount = quote.AmountDue,
                RebateAmount = quote.Rebate,
                PaymentType = PaymentType.EarlySettlement,
                Method = request.Method,
                Note = request.Note?.Trim(),
            };
            payment.Allocations.AddRange(PaymentAllocator.Settle(sale, quote, clock.UtcNow).Select(SaleService.ToAllocation));
            db.Payments.Add(payment);
            sale.Status = SaleStatus.Settled;

            await db.SaveChangesAsync(token);
            return payment.Id;
        }, ct);

        return await GetReceiptAsync(paymentId, ct);
    }

    public async Task<ReceiptDto> VoidPaymentAsync(long paymentId, VoidPaymentRequest request, CancellationToken ct = default)
    {
        await voidValidator.EnsureValidAsync(request, ct);

        await db.InTransactionAsync(async token =>
        {
            var payment = await db.Payments
                .Include(p => p.Allocations).ThenInclude(a => a.Installment)
                .Include(p => p.Sale)
                .FirstOrDefaultAsync(p => p.Id == paymentId, token)
                ?? throw new NotFoundException(nameof(Payment), paymentId);

            if (payment.IsVoided) throw new BusinessRuleException("AlreadyVoided", "الإيصال ده ملغي بالفعل.");
            if (payment.PaymentType is PaymentType.CashSale or PaymentType.DownPayment)
            {
                throw new BusinessRuleException("VoidViaCancel", "إيصال البيع أو المقدم بيتلغي بإلغاء الفاتورة نفسها.");
            }

            foreach (var allocation in payment.Allocations)
            {
                PaymentAllocator.Reverse(allocation.Installment, allocation.PrincipalAmount + allocation.InterestAmount + allocation.FeeAmount, allocation.RebateAmount);
            }

            payment.IsVoided = true;
            payment.VoidedAt = clock.UtcNow;
            payment.VoidReason = request.Reason.Trim();
            if (payment.Sale.Status is SaleStatus.Completed or SaleStatus.Settled)
            {
                payment.Sale.Status = SaleStatus.Active;
            }

            await db.SaveChangesAsync(token);
            return true;
        }, ct);

        return await GetReceiptAsync(paymentId, ct);
    }

    public async Task<ReceiptDto> GetReceiptAsync(long paymentId, CancellationToken ct = default)
    {
        var p = await db.Payments.AsNoTracking()
            .Include(x => x.Sale).ThenInclude(s => s.Customer)
            .Include(x => x.Allocations).ThenInclude(a => a.Installment)
            .FirstOrDefaultAsync(x => x.Id == paymentId, ct)
            ?? throw new NotFoundException(nameof(Payment), paymentId);

        var tenantName = await db.Tenants.Where(t => t.Id == p.TenantId).Select(t => t.Name).FirstAsync(ct);
        var outstanding = p.Sale.Status == SaleStatus.Active
            ? await db.Installments.Where(i => i.SaleId == p.SaleId).SumAsync(i => i.Amount - i.PaidAmount - i.RebateAmount, ct)
            : 0m;

        return new ReceiptDto(
            p.Id, p.ReceiptNo, p.PaymentDate, p.Amount, p.RebateAmount, p.PaymentType, p.Method, p.IsVoided, p.VoidReason, p.Note,
            tenantName, p.SaleId, p.Sale.SaleNo, p.Sale.Customer?.FullName, p.Sale.Customer?.Phone, outstanding,
            [.. p.Allocations.OrderBy(a => a.Installment.SeqNo).Select(a => new ReceiptAllocationDto(
                a.Installment.SeqNo, a.Installment.DueDate, a.PrincipalAmount + a.InterestAmount + a.FeeAmount, a.RebateAmount))]);
    }

    private async Task<Sale> LoadOpenContractAsync(int saleId, CancellationToken ct, bool tracking = true)
    {
        var query = db.Sales.Include(s => s.Installments).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        var sale = await query.FirstOrDefaultAsync(s => s.Id == saleId, ct) ?? throw new NotFoundException(nameof(Sale), saleId);

        if (sale.SaleType != SaleType.Installment) throw new BusinessRuleException("NotInstallment", "الفاتورة دي كاش ومفيهاش أقساط.");
        if (sale.Status != SaleStatus.Active) throw new BusinessRuleException("ContractClosed", "العقد ده مقفول (مدفوع أو ملغي).");
        return sale;
    }

    private static SettlementQuoteDto ToDto(Sale sale, SettlementQuote q) =>
        new(sale.Id, q.SettlementDate, q.Outstanding, q.Rebate, q.AmountDue, q.RemainingInstallments, sale.Terms!.RebateMethod);
}
