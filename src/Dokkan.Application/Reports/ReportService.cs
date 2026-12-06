using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Reports;

public sealed record ProfitQuery(DateOnly From, DateOnly To, int? ProductId, bool IncludeLegacy = false);

public sealed record ProfitSummaryDto(
    decimal Revenue,
    decimal Cost,
    decimal GoodsProfit,
    decimal InterestIncome,
    decimal FeeIncome,

    /// <summary>Profit booked at sale: goods profit + interest + admin fees of sales in the period.</summary>
    decimal BookedProfit,

    /// <summary>Cash collected in the period (all sales, any date).</summary>
    decimal Collected,

    /// <summary>Profit realized in proportion to the amounts collected in the period.</summary>
    decimal RealizedProfit);

public sealed record ProfitByProductDto(int? ProductId, string Name, int Quantity, decimal Revenue, decimal Cost, decimal GoodsProfit, decimal InterestAndFees, decimal BookedProfit, decimal RealizedProfit);

public sealed record ProfitBySaleDto(int SaleId, string SaleNo, DateOnly SaleDate, SaleType SaleType, string? CustomerName, decimal Revenue, decimal Cost, decimal InterestAndFees, decimal BookedProfit);

public sealed record ProfitReportDto(DateOnly From, DateOnly To, ProfitSummaryDto Summary, IReadOnlyList<ProfitByProductDto> ByProduct, IReadOnlyList<ProfitBySaleDto> BySale);

public enum TransactionKind
{
    Sale = 1,
    Payment = 2,
    Stock = 3,
}

public sealed record TransactionLogItemDto(
    TransactionKind Kind, DateTime OccurredAt, DateOnly Date, string Reference, string Description,
    decimal? Amount, int? Quantity, int? SaleId, int? CustomerId, string? CustomerName, int? ProductId, string? ProductName, bool IsCancelled);

public sealed record TransactionLogQuery : PageQuery
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public int? ProductId { get; init; }
    public int? CustomerId { get; init; }
    public TransactionKind? Kind { get; init; }
}

/// <summary>Profit &amp; Reports add-on. Owner only (uses cost prices).</summary>
public interface IReportService
{
    Task<ProfitReportDto> GetProfitAsync(ProfitQuery query, CancellationToken ct = default);
    Task<PagedResult<TransactionLogItemDto>> GetTransactionLogAsync(TransactionLogQuery query, CancellationToken ct = default);
}

public sealed class ReportService(IAppDbContext db) : IReportService
{
    private const int MaxLogRows = 5000;

    public async Task<ProfitReportDto> GetProfitAsync(ProfitQuery query, CancellationToken ct = default)
    {
        // ---- Booked: sales dated in the period ----
        var sales = await SaleFigures(db.Sales.Where(s => s.SaleDate >= query.From && s.SaleDate <= query.To), query, ct);

        // ---- Realized: payments dated in the period x the margin of their sale ----
        var payments = await db.Payments.AsNoTracking()
            .Where(p => !p.IsVoided && p.PaymentDate >= query.From && p.PaymentDate <= query.To && p.Sale.Status != SaleStatus.Cancelled)
            .Where(p => query.IncludeLegacy || !p.Sale.IsLegacy)
            .GroupBy(p => p.SaleId)
            .Select(g => new { SaleId = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToListAsync(ct);
        var paidSaleIds = payments.Select(p => p.SaleId).ToList();
        var paidSales = (await SaleFigures(db.Sales.Where(s => paidSaleIds.Contains(s.Id)), query with { IncludeLegacy = true }, ct))
            .ToDictionary(s => s.SaleId);

        decimal collected = 0, realized = 0;
        var realizedByProduct = new Dictionary<int, decimal>(); // key: ProductId, 0 = free-text line
        foreach (var p in payments)
        {
            if (!paidSales.TryGetValue(p.SaleId, out var sale)) continue;
            collected += p.Amount;
            if (sale.TotalPayable <= 0) continue;
            foreach (var line in sale.Lines)
            {
                var share = Math.Round(p.Amount * line.Profit / sale.TotalPayable, 2);
                realized += share;
                realizedByProduct[line.ProductId ?? 0] = realizedByProduct.GetValueOrDefault(line.ProductId ?? 0) + share;
            }
        }

        var lines = sales.SelectMany(s => s.Lines).ToList();
        var revenue = lines.Sum(l => l.Revenue);
        var cost = lines.Sum(l => l.Cost);
        var interest = lines.Sum(l => l.Interest);
        var fees = lines.Sum(l => l.Fee);

        var productNames = lines.GroupBy(l => l.ProductId ?? 0).ToDictionary(g => g.Key, g => g.First().Name);
        foreach (var id in realizedByProduct.Keys.Where(k => !productNames.ContainsKey(k)))
        {
            productNames[id] = paidSales.Values.SelectMany(s => s.Lines).First(l => (l.ProductId ?? 0) == id).Name;
        }

        var byProduct = productNames.Select(kv =>
        {
            var mine = lines.Where(l => (l.ProductId ?? 0) == kv.Key).ToList();
            return new ProfitByProductDto(kv.Key == 0 ? null : kv.Key, kv.Value, mine.Sum(l => l.Quantity), mine.Sum(l => l.Revenue), mine.Sum(l => l.Cost),
                mine.Sum(l => l.Revenue - l.Cost), mine.Sum(l => l.Interest + l.Fee), mine.Sum(l => l.Profit), realizedByProduct.GetValueOrDefault(kv.Key));
        }).OrderByDescending(p => p.BookedProfit).ToList();

        var bySale = sales.Select(s => new ProfitBySaleDto(s.SaleId, s.SaleNo, s.SaleDate, s.SaleType, s.CustomerName,
            s.Lines.Sum(l => l.Revenue), s.Lines.Sum(l => l.Cost), s.Lines.Sum(l => l.Interest + l.Fee), s.Lines.Sum(l => l.Profit)))
            .OrderByDescending(s => s.SaleDate).ThenByDescending(s => s.SaleId).Take(1000).ToList();

        return new ProfitReportDto(query.From, query.To,
            new ProfitSummaryDto(revenue, cost, revenue - cost, interest, fees, revenue - cost + interest + fees, collected, realized),
            byProduct, bySale);
    }

    public async Task<PagedResult<TransactionLogItemDto>> GetTransactionLogAsync(TransactionLogQuery query, CancellationToken ct = default)
    {
        var from = query.From ?? DateOnly.MinValue;
        var to = query.To ?? DateOnly.MaxValue;
        var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtc = to == DateOnly.MaxValue ? DateTime.MaxValue : to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var items = new List<TransactionLogItemDto>();

        if (query.Kind is null or TransactionKind.Sale)
        {
            var sales = db.Sales.AsNoTracking().Where(s => s.SaleDate >= from && s.SaleDate <= to);
            if (query.CustomerId is { } c) sales = sales.Where(s => s.CustomerId == c);
            if (query.ProductId is { } p) sales = sales.Where(s => s.Lines.Any(l => l.ProductId == p));
            items.AddRange(await sales.OrderByDescending(s => s.SaleDate).Take(MaxLogRows).Select(s => new TransactionLogItemDto(
                TransactionKind.Sale, s.CreatedAt, s.SaleDate, s.SaleNo,
                s.SaleType == SaleType.Cash ? "بيع كاش" : s.IsLegacy ? "عقد قديم" : "بيع تقسيط",
                s.TotalPrice, s.Lines.Sum(l => l.Quantity), s.Id, s.CustomerId,
                s.Customer != null ? s.Customer.FullName : null,
                s.Lines.Select(l => l.ProductId).FirstOrDefault(), s.Lines.Select(l => l.Description).FirstOrDefault(),
                s.Status == SaleStatus.Cancelled)).ToListAsync(ct));
        }

        if (query.Kind is null or TransactionKind.Payment)
        {
            var payments = db.Payments.AsNoTracking().Where(p => p.PaymentDate >= from && p.PaymentDate <= to);
            if (query.CustomerId is { } c) payments = payments.Where(p => p.Sale.CustomerId == c);
            if (query.ProductId is { } pid) payments = payments.Where(p => p.Sale.Lines.Any(l => l.ProductId == pid));
            items.AddRange(await payments.OrderByDescending(p => p.PaymentDate).Take(MaxLogRows).Select(p => new TransactionLogItemDto(
                TransactionKind.Payment, p.CreatedAt, p.PaymentDate, p.ReceiptNo,
                p.PaymentType == PaymentType.DownPayment ? "مقدم" : p.PaymentType == PaymentType.CashSale ? "تحصيل بيع كاش"
                    : p.PaymentType == PaymentType.EarlySettlement ? "سداد مبكر" : "تحصيل قسط",
                p.Amount, null, p.SaleId, p.Sale.CustomerId,
                p.Sale.Customer != null ? p.Sale.Customer.FullName : null, null, null, p.IsVoided)).ToListAsync(ct));
        }

        if (query.Kind is null or TransactionKind.Stock)
        {
            var movements = db.StockMovements.AsNoTracking().Where(m => m.OccurredAt >= fromUtc && m.OccurredAt < toUtc);
            if (query.ProductId is { } pid) movements = movements.Where(m => m.ProductId == pid);
            if (query.CustomerId is { } c) movements = movements.Where(m => db.Sales.Any(s => s.Id == m.SaleId && s.CustomerId == c));
            items.AddRange(await movements.OrderByDescending(m => m.OccurredAt).Take(MaxLogRows).Select(m => new TransactionLogItemDto(
                TransactionKind.Stock, m.OccurredAt, DateOnly.FromDateTime(m.OccurredAt), m.Product.Sku,
                m.Type == StockMovementType.OpeningBalance ? "رصيد أول المدة" : m.Type == StockMovementType.StockIn ? "إضافة مخزون"
                    : m.Type == StockMovementType.Sale ? "صرف مبيعات" : "مرتجع إلغاء فاتورة",
                null, m.Quantity, m.SaleId, null, null, m.ProductId, m.Product.Name, false)).ToListAsync(ct));
        }

        var ordered = items.OrderByDescending(i => i.Date).ThenByDescending(i => i.OccurredAt).ToList();
        var page = ordered.Skip((query.SafePage - 1) * query.SafePageSize).Take(query.SafePageSize).ToList();
        return new PagedResult<TransactionLogItemDto>(page, ordered.Count, query.SafePage, query.SafePageSize);
    }

    private sealed record LineFigure(int? ProductId, string Name, int Quantity, decimal Revenue, decimal Cost, decimal Interest, decimal Fee)
    {
        public decimal Profit => Revenue - Cost + Interest + Fee;
    }

    private sealed record SaleFigure(int SaleId, string SaleNo, DateOnly SaleDate, SaleType SaleType, string? CustomerName, decimal TotalPayable, List<LineFigure> Lines);

    /// <summary>
    /// Per-line figures. The sale discount is spread over lines by value; interest and fees are attributed
    /// to lines in proportion to their revenue. With a product filter only that product's lines remain.
    /// </summary>
    private static async Task<List<SaleFigure>> SaleFigures(IQueryable<Domain.Entities.Sales.Sale> sales, ProfitQuery query, CancellationToken ct)
    {
        var rows = await sales.AsNoTracking()
            .Where(s => s.Status != SaleStatus.Cancelled && (query.IncludeLegacy || !s.IsLegacy))
            .Where(s => query.ProductId == null || s.Lines.Any(l => l.ProductId == query.ProductId))
            .Select(s => new
            {
                s.Id, s.SaleNo, s.SaleDate, s.SaleType, s.SubTotal, s.TotalPrice,
                CustomerName = s.Customer != null ? s.Customer.FullName : null,
                Interest = s.Terms != null ? s.Terms.InterestAmount : 0m,
                Fee = s.Terms != null ? s.Terms.AdminFeeAmount : 0m,
                TotalPayable = s.Terms != null ? s.Terms.TotalPayable : s.TotalPrice,
                Lines = s.Lines.Select(l => new { l.ProductId, l.Description, l.Quantity, l.LineTotal, l.UnitCost }).ToList(),
            })
            .ToListAsync(ct);

        return [.. rows.Select(s =>
        {
            var priceFactor = s.SubTotal == 0 ? 0 : s.TotalPrice / s.SubTotal;
            var lines = s.Lines.Select(l =>
            {
                var revenue = Math.Round(l.LineTotal * priceFactor, 2);
                var weight = s.SubTotal == 0 ? 0 : l.LineTotal / s.SubTotal;
                return new LineFigure(l.ProductId, l.Description, l.Quantity, revenue, l.UnitCost * l.Quantity,
                    Math.Round(s.Interest * weight, 2), Math.Round(s.Fee * weight, 2));
            }).Where(l => query.ProductId == null || l.ProductId == query.ProductId).ToList();
            return new SaleFigure(s.Id, s.SaleNo, s.SaleDate, s.SaleType, s.CustomerName, s.TotalPayable, lines);
        })];
    }
}
