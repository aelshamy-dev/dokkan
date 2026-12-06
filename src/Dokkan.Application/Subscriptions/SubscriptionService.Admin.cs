using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Subscriptions;

/// <summary>Platform admin monitoring. Bypasses the tenant filter explicitly, like the rest of the admin side.</summary>
public sealed partial class SubscriptionService
{
    /// <summary>Trials and paid periods ending within this many days are flagged for follow-up.</summary>
    public const int SoonDays = 7;

    private const int RevenueMonths = 6;

    public async Task<IReadOnlyList<AdminTenantDto>> GetTenantsAsync(string? search, AdminTenantFilter? filter = null, CancellationToken ct = default)
    {
        var tenants = db.Tenants.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            tenants = tenants.Where(t => t.Name.Contains(s) || (t.Email != null && t.Email.Contains(s)) || (t.Phone != null && t.Phone.Contains(s)));
        }

        var rows = await TenantRowsAsync(tenants, ct);
        if (filter is { } f) rows = [.. rows.Where(r => Matches(r, f))];
        return [.. rows.Take(500)];
    }

    public async Task<AdminOverviewDto> GetOverviewAsync(CancellationToken ct = default)
    {
        var rows = await TenantRowsAsync(db.Tenants.AsNoTracking(), ct);
        int Count(AdminTenantFilter f) => rows.Count(r => Matches(r, f));

        var mrr = rows.Where(r => r.State == AdminTenantState.Active && r.Current is not null)
            .Sum(r => r.Current!.BillingCycle == BillingCycle.Annual ? r.Current.TotalAmount / 12m : r.Current.TotalAmount);

        var today = clock.Today;
        var firstMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-(RevenueMonths - 1));
        var activations = await db.TenantSubscriptions.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Where(s => s.ActivatedAt != null && s.ActivatedAt >= firstMonth)
            .Select(s => new { s.ActivatedAt, s.TotalAmount })
            .ToListAsync(ct);
        var revenue = Enumerable.Range(0, RevenueMonths)
            .Select(i => firstMonth.AddMonths(i))
            .Select(m =>
            {
                var inMonth = activations.Where(a => a.ActivatedAt!.Value.Year == m.Year && a.ActivatedAt.Value.Month == m.Month).ToList();
                return new RevenueMonthDto(m.Year, m.Month, inMonth.Count, inMonth.Sum(a => a.TotalAmount));
            })
            .ToList();

        return new AdminOverviewDto(
            today, SoonDays, rows.Count,
            Count(AdminTenantFilter.Trial), Count(AdminTenantFilter.TrialEnded), Count(AdminTenantFilter.Active),
            Count(AdminTenantFilter.Expired), Count(AdminTenantFilter.Suspended), Count(AdminTenantFilter.PendingActivation),
            Count(AdminTenantFilter.EndingSoon), Count(AdminTenantFilter.OverLimit),
            Math.Round(mrr, 2),
            rows.Where(r => r.Pending is not null).Sum(r => r.Pending!.TotalAmount),
            revenue[^1].Amount,
            revenue);
    }

    private static bool Matches(AdminTenantDto r, AdminTenantFilter f) => f switch
    {
        AdminTenantFilter.PendingActivation => r.Pending is not null,
        AdminTenantFilter.EndingSoon => r.EndingSoon,
        AdminTenantFilter.OverLimit => r.OverLimit,
        _ => (int)r.State == (int)f,
    };

    /// <summary>One row per merchant, newest first, with the subscription in force and its effective state.</summary>
    private async Task<List<AdminTenantDto>> TenantRowsAsync(IQueryable<Tenant> tenants, CancellationToken ct)
    {
        var list = await tenants.OrderByDescending(t => t.Id).ToListAsync(ct);

        var subs = await db.TenantSubscriptions.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Include(s => s.PlanTier).Include(s => s.Lines)
            .Where(s => tenants.Any(t => t.Id == s.TenantId))
            .ToListAsync(ct);

        var activeCounts = await db.Sales.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => tenants.Any(t => t.Id == s.TenantId) && s.Status == SaleStatus.Active && s.CustomerId != null
                && s.Installments.Any(i => i.Amount - i.PaidAmount - i.RebateAmount > 0))
            .Select(s => new { s.TenantId, s.CustomerId })
            .Distinct()
            .GroupBy(x => x.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var codes = await FeatureCodesAsync(ct);
        var soon = clock.Today.AddDays(SoonDays);
        return [.. list.Select(t =>
        {
            var mine = subs.Where(s => s.TenantId == t.Id).ToList();
            var current = mine.Where(s => s.Status != SubscriptionStatus.PendingActivation).MaxBy(s => s.Id);
            var pending = mine.Where(s => s.Status == SubscriptionStatus.PendingActivation).MaxBy(s => s.Id);
            var state = StateOf(t, current);
            var endsOn = current switch
            {
                { Status: SubscriptionStatus.Trial, TrialEndsAt: { } end } => DateOnly.FromDateTime(end),
                { PeriodEnd: { } end } => end,
                _ => (DateOnly?)null,
            };
            var count = activeCounts.GetValueOrDefault(t.Id);
            var max = current?.PlanTier.MaxActiveCustomers;

            return new AdminTenantDto(t.Id, t.Name, t.Email, t.Phone, t.Status, t.CreatedAt, count,
                current is null ? null : ToDto(current, codes),
                pending is null ? null : ToDto(pending, codes),
                state, endsOn, max,
                OverLimit: state == AdminTenantState.Active && max is { } m && count > m,
                EndingSoon: state is AdminTenantState.Trial or AdminTenantState.Active && endsOn <= soon);
        })];
    }

    private AdminTenantState StateOf(Tenant tenant, TenantSubscription? current) =>
        tenant.Status == TenantStatus.Suspended ? AdminTenantState.Suspended
        : current is null ? AdminTenantState.NoSubscription
        : current.Status == SubscriptionStatus.Trial ? (IsLive(current) ? AdminTenantState.Trial : AdminTenantState.TrialEnded)
        : IsLive(current) ? AdminTenantState.Active
        : AdminTenantState.Expired;
}
