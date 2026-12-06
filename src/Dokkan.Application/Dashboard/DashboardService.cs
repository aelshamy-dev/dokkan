using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Subscriptions;
using Dokkan.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Dashboard;

public sealed record DueItemDto(
    int InstallmentId, int SaleId, string SaleNo, int SeqNo, DateOnly DueDate, decimal Remaining,
    int? CustomerId, string? CustomerName, string? CustomerPhone, int DaysLate);

public sealed record DashboardDto(
    DateOnly Today,
    int DueTodayCount,
    decimal DueTodayAmount,
    int OverdueCount,
    decimal OverdueAmount,
    int OverdueCustomers,
    decimal ExpectedThisMonth,
    decimal CollectedThisMonth,
    decimal CollectedToday,
    int SalesThisMonth,
    UsageDto Usage,
    IReadOnlyList<DueItemDto> DueToday,
    IReadOnlyList<DueItemDto> Overdue);

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct = default);

    /// <summary>Collection list: open installments due up to <paramref name="until"/> (default today), oldest first.</summary>
    Task<IReadOnlyList<DueItemDto>> GetDueAsync(DateOnly? until, bool overdueOnly, CancellationToken ct = default);
}

public sealed class DashboardService(IAppDbContext db, IClock clock, ISubscriptionService subscriptions) : IDashboardService
{
    private const int ListSize = 50;

    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var open = OpenInstallments();

        var dueToday = await open.Where(i => i.DueDate == today)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Amount = g.Sum(i => i.Amount - i.PaidAmount - i.RebateAmount) })
            .FirstOrDefaultAsync(ct);
        var overdue = await open.Where(i => i.DueDate < today)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Amount = g.Sum(i => i.Amount - i.PaidAmount - i.RebateAmount), Customers = g.Select(i => i.Sale.CustomerId).Distinct().Count() })
            .FirstOrDefaultAsync(ct);

        // Expected this month = what is still owed on rows due this month + what was already collected on them.
        var expectedOpen = await open.Where(i => i.DueDate >= monthStart && i.DueDate <= monthEnd)
            .SumAsync(i => (decimal?)(i.Amount - i.PaidAmount - i.RebateAmount), ct) ?? 0m;
        var expectedPaid = await db.Installments
            .Where(i => i.DueDate >= monthStart && i.DueDate <= monthEnd && i.Sale.Status != SaleStatus.Cancelled)
            .SumAsync(i => (decimal?)i.PaidAmount, ct) ?? 0m;

        var payments = db.Payments.Where(p => !p.IsVoided);
        var collectedMonth = await payments.Where(p => p.PaymentDate >= monthStart && p.PaymentDate <= monthEnd).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var collectedToday = await payments.Where(p => p.PaymentDate == today).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var salesMonth = await db.Sales.CountAsync(s => s.SaleDate >= monthStart && s.SaleDate <= monthEnd && s.Status != SaleStatus.Cancelled && !s.IsLegacy, ct);

        return new DashboardDto(
            today,
            dueToday?.Count ?? 0, dueToday?.Amount ?? 0,
            overdue?.Count ?? 0, overdue?.Amount ?? 0, overdue?.Customers ?? 0,
            expectedOpen + expectedPaid, collectedMonth, collectedToday, salesMonth,
            await subscriptions.GetUsageAsync(ct),
            await ListAsync(open.Where(i => i.DueDate == today), today, ct),
            await ListAsync(open.Where(i => i.DueDate < today), today, ct));
    }

    public async Task<IReadOnlyList<DueItemDto>> GetDueAsync(DateOnly? until, bool overdueOnly, CancellationToken ct = default)
    {
        var today = clock.Today;
        var limit = until ?? today;
        var rows = OpenInstallments().Where(i => overdueOnly ? i.DueDate < today : i.DueDate <= limit);
        return await ListAsync(rows, today, ct, 500);
    }

    private IQueryable<Domain.Entities.Sales.Installment> OpenInstallments() =>
        db.Installments.AsNoTracking()
            .Where(i => i.Sale.Status == SaleStatus.Active && i.Amount - i.PaidAmount - i.RebateAmount > 0);

    private static async Task<IReadOnlyList<DueItemDto>> ListAsync(IQueryable<Domain.Entities.Sales.Installment> rows, DateOnly today, CancellationToken ct, int take = ListSize)
    {
        var items = await rows
            .OrderBy(i => i.DueDate).ThenBy(i => i.SaleId)
            .Take(take)
            .Select(i => new
            {
                i.Id, i.SaleId, i.Sale.SaleNo, i.SeqNo, i.DueDate,
                Remaining = i.Amount - i.PaidAmount - i.RebateAmount,
                i.Sale.CustomerId,
                CustomerName = i.Sale.Customer != null ? i.Sale.Customer.FullName : null,
                CustomerPhone = i.Sale.Customer != null ? i.Sale.Customer.Phone : null,
            })
            .ToListAsync(ct);

        return [.. items.Select(i => new DueItemDto(i.Id, i.SaleId, i.SaleNo, i.SeqNo, i.DueDate, i.Remaining,
            i.CustomerId, i.CustomerName, i.CustomerPhone, Math.Max(0, today.DayNumber - i.DueDate.DayNumber)))];
    }
}
