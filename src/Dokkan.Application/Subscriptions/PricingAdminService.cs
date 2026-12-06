using System.Globalization;
using System.Linq.Expressions;
using System.Net.Mail;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain;
using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Platform;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Subscriptions;

public sealed record DatedValueDto(int Id, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

/// <summary>A dated value: what applies today, what is scheduled next, and every row (newest first).</summary>
public sealed record PriceTimelineDto(decimal? Current, DatedValueDto? Scheduled, IReadOnlyList<DatedValueDto> History);

public sealed record AdminTierDto(
    int Id, string Code, string NameAr, string NameEn, int? MaxActiveCustomers, bool IsCustomPriced, int SortOrder, PriceTimelineDto Price);

public sealed record AdminFeatureDto(int Id, string Code, string NameAr, string NameEn);

public sealed record AdminAddOnPriceDto(int FeatureId, int TierId, PriceTimelineDto Price);

public sealed record AdminBundleDiscountDto(int AddOnCount, PriceTimelineDto Percent);

public sealed record PlatformSettingDto(string Key, string Value, string? Description);

public sealed record AdminPricingDto(
    DateOnly Today,
    IReadOnlyList<AdminTierDto> Tiers,
    IReadOnlyList<AdminFeatureDto> AddOns,
    IReadOnlyList<AdminAddOnPriceDto> AddOnPrices,
    IReadOnlyList<AdminBundleDiscountDto> BundleDiscounts,
    IReadOnlyList<PlatformSettingDto> Settings);

/// <summary>New value from a date (default today, never in the past).</summary>
public sealed record SetDatedValueRequest(decimal Value, DateOnly? EffectiveFrom);

public sealed record UpdateTierRequest(string NameAr, string NameEn, int? MaxActiveCustomers);

public sealed record UpdatePlatformSettingRequest(string Value);

/// <summary>
/// Platform admin: prices, discounts, tier limits and platform settings. Prices are never overwritten in place:
/// a change is a new dated row and the row in force is closed the day before, so quotes and history stay explainable.
/// </summary>
public interface IPricingAdminService
{
    Task<AdminPricingDto> GetAsync(CancellationToken ct = default);
    Task<AdminPricingDto> UpdateTierAsync(int tierId, UpdateTierRequest request, CancellationToken ct = default);
    Task<AdminPricingDto> SetTierPriceAsync(int tierId, SetDatedValueRequest request, CancellationToken ct = default);
    Task<AdminPricingDto> SetAddOnPriceAsync(int featureId, int tierId, SetDatedValueRequest request, CancellationToken ct = default);
    Task<AdminPricingDto> SetBundleDiscountAsync(int addOnCount, SetDatedValueRequest request, CancellationToken ct = default);
    Task<AdminPricingDto> UpdateSettingAsync(string key, UpdatePlatformSettingRequest request, CancellationToken ct = default);
}

public sealed class PricingAdminService(IAppDbContext db, IClock clock) : IPricingAdminService
{
    /// <summary>Editable settings and their allowed range (null range = text).</summary>
    private static readonly Dictionary<string, (int Min, int Max)?> EditableSettings = new()
    {
        [PlatformSettingKeys.TrialDays] = (0, 365),
        [PlatformSettingKeys.AnnualMonthsCharged] = (1, 12),
        [PlatformSettingKeys.ImportMaxRows] = (1, 100_000),
        [PlatformSettingKeys.UsageWarningPercent] = (1, 100),
        [PlatformSettingKeys.AdminEmail] = null,
    };

    public async Task<AdminPricingDto> GetAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        var tiers = await db.PlanTiers.AsNoTracking().OrderBy(t => t.SortOrder).ToListAsync(ct);
        var addOns = await db.Features.AsNoTracking().Where(f => f.IsAddOn).OrderBy(f => f.Id).ToListAsync(ct);
        var planPrices = await db.PlanPrices.AsNoTracking().ToListAsync(ct);
        var addOnPrices = await db.AddOnPrices.AsNoTracking().ToListAsync(ct);
        var discounts = await db.BundleDiscounts.AsNoTracking().ToListAsync(ct);
        var settings = await db.PlatformSettings.AsNoTracking().ToListAsync(ct);

        return new AdminPricingDto(
            today,
            [.. tiers.Select(t => new AdminTierDto(t.Id, t.Code, t.NameAr, t.NameEn, t.MaxActiveCustomers, t.IsCustomPriced, t.SortOrder,
                Timeline(planPrices.Where(p => p.PlanTierId == t.Id), p => p.MonthlyPrice, today)))],
            [.. addOns.Select(f => new AdminFeatureDto(f.Id, f.Code, f.NameAr, f.NameEn))],
            [.. from f in addOns
                from t in tiers
                select new AdminAddOnPriceDto(f.Id, t.Id,
                    Timeline(addOnPrices.Where(p => p.FeatureId == f.Id && p.PlanTierId == t.Id), p => p.MonthlyPrice, today))],
            [.. discounts.Select(d => d.AddOnCount).Distinct().Order()
                .Select(n => new AdminBundleDiscountDto(n, Timeline(discounts.Where(d => d.AddOnCount == n), d => d.DiscountPercent, today)))],
            [.. EditableSettings.Keys.Select(k => settings.FirstOrDefault(s => s.Key == k) is { } s
                ? new PlatformSettingDto(s.Key, s.Value, s.Description)
                : new PlatformSettingDto(k, string.Empty, null))]);
    }

    public async Task<AdminPricingDto> UpdateTierAsync(int tierId, UpdateTierRequest request, CancellationToken ct = default)
    {
        var tiers = await db.PlanTiers.OrderBy(t => t.SortOrder).ToListAsync(ct);
        var tier = tiers.FirstOrDefault(t => t.Id == tierId) ?? throw new NotFoundException(nameof(PlanTier), tierId);

        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.NameAr) || request.NameAr.Length > 100) errors["nameAr"] = ["Required, up to 100 characters."];
        if (string.IsNullOrWhiteSpace(request.NameEn) || request.NameEn.Length > 100) errors["nameEn"] = ["Required, up to 100 characters."];
        if (tier.IsCustomPriced ? request.MaxActiveCustomers is not null : request.MaxActiveCustomers is not > 0)
        {
            errors["maxActiveCustomers"] = [tier.IsCustomPriced ? "The custom-priced tier has no limit." : "Must be a positive number."];
        }

        if (errors.Count > 0) throw new InvalidRequestException(errors);

        // Tiers are picked by the first limit that covers the count, so limits must rise with the order.
        var limits = tiers.Select(t => t.Id == tierId ? request.MaxActiveCustomers : t.MaxActiveCustomers).Where(l => l is not null).ToList();
        if (limits.Zip(limits.Skip(1)).Any(p => p.First >= p.Second))
        {
            throw new BusinessRuleException("TierLimitsOrder", "حدود الباقات لازم تكون تصاعدية: كل باقة أكبر من اللي قبلها.");
        }

        tier.NameAr = request.NameAr.Trim();
        tier.NameEn = request.NameEn.Trim();
        tier.MaxActiveCustomers = request.MaxActiveCustomers;
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }

    public async Task<AdminPricingDto> SetTierPriceAsync(int tierId, SetDatedValueRequest request, CancellationToken ct = default)
    {
        var tier = await db.PlanTiers.FirstOrDefaultAsync(t => t.Id == tierId, ct) ?? throw new NotFoundException(nameof(PlanTier), tierId);
        if (tier.IsCustomPriced)
        {
            throw new BusinessRuleException("CustomPricedTier", "باقة الشركات سعرها بيتحدد مع كل تاجر وقت التفعيل.");
        }

        var from = ValidateDated(request, max: 1_000_000);
        await SetDatedAsync(db.PlanPrices, p => p.PlanTierId == tierId, from,
            p => p.MonthlyPrice = request.Value,
            () => new PlanPrice { PlanTierId = tierId, MonthlyPrice = request.Value }, ct);
        return await GetAsync(ct);
    }

    public async Task<AdminPricingDto> SetAddOnPriceAsync(int featureId, int tierId, SetDatedValueRequest request, CancellationToken ct = default)
    {
        if (!await db.Features.AnyAsync(f => f.Id == featureId && f.IsAddOn, ct)) throw new NotFoundException(nameof(Feature), featureId);
        if (!await db.PlanTiers.AnyAsync(t => t.Id == tierId, ct)) throw new NotFoundException(nameof(PlanTier), tierId);

        var from = ValidateDated(request, max: 1_000_000);
        await SetDatedAsync(db.AddOnPrices, p => p.FeatureId == featureId && p.PlanTierId == tierId, from,
            p => p.MonthlyPrice = request.Value,
            () => new AddOnPrice { FeatureId = featureId, PlanTierId = tierId, MonthlyPrice = request.Value }, ct);
        return await GetAsync(ct);
    }

    public async Task<AdminPricingDto> SetBundleDiscountAsync(int addOnCount, SetDatedValueRequest request, CancellationToken ct = default)
    {
        if (addOnCount is < 1 or > 20)
        {
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["addOnCount"] = ["Between 1 and 20."] });
        }

        var from = ValidateDated(request, max: 100);
        await SetDatedAsync(db.BundleDiscounts, d => d.AddOnCount == addOnCount, from,
            d => d.DiscountPercent = request.Value,
            () => new BundleDiscount { AddOnCount = addOnCount, DiscountPercent = request.Value }, ct);
        return await GetAsync(ct);
    }

    public async Task<AdminPricingDto> UpdateSettingAsync(string key, UpdatePlatformSettingRequest request, CancellationToken ct = default)
    {
        if (!EditableSettings.TryGetValue(key, out var range)) throw new NotFoundException(nameof(PlatformSetting), key);

        var value = (request.Value ?? string.Empty).Trim();
        var valid = range is { } r
            ? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= r.Min && n <= r.Max
            : value.Length == 0 || (value.Length <= 256 && MailAddress.TryCreate(value, out _));
        if (!valid)
        {
            var message = range is { } rr ? $"A whole number from {rr.Min} to {rr.Max}." : "A valid email address.";
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["value"] = [message] });
        }

        var setting = await db.PlatformSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            db.PlatformSettings.Add(new PlatformSetting { Key = key, Value = value });
        }
        else
        {
            setting.Value = value;
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }

    private DateOnly ValidateDated(SetDatedValueRequest request, decimal max)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Value < 0 || request.Value > max) errors["value"] = [$"From 0 to {max}."];
        if (decimal.Round(request.Value, 2) != request.Value) errors["value"] = ["At most 2 decimal places."];

        var from = request.EffectiveFrom ?? clock.Today;
        if (from < clock.Today) errors["effectiveFrom"] = ["Prices can't change in the past."];
        if (errors.Count > 0) throw new InvalidRequestException(errors);
        return from;
    }

    /// <summary>
    /// The new value applies from <paramref name="from"/> on: rows scheduled after it are dropped, a row starting the same day
    /// is updated, and the row in force before it ends the day before.
    /// </summary>
    private async Task SetDatedAsync<T>(DbSet<T> set, Expression<Func<T, bool>> sameKey, DateOnly from, Action<T> setValue, Func<T> create, CancellationToken ct)
        where T : class, IEffectiveDated
    {
        var rows = await set.Where(sameKey).ToListAsync(ct);
        set.RemoveRange(rows.Where(r => r.EffectiveFrom > from));

        foreach (var open in rows.Where(r => r.EffectiveFrom < from && (r.EffectiveTo is null || r.EffectiveTo >= from)))
        {
            open.EffectiveTo = from.AddDays(-1);
        }

        var sameDay = rows.FirstOrDefault(r => r.EffectiveFrom == from);
        if (sameDay is not null)
        {
            setValue(sameDay);
            sameDay.EffectiveTo = null;
        }
        else
        {
            var row = create();
            row.EffectiveFrom = from;
            set.Add(row);
        }

        await db.SaveChangesAsync(ct);
    }

    private static PriceTimelineDto Timeline<T>(IEnumerable<T> rows, Func<T, decimal> value, DateOnly today)
        where T : BaseEntity, IEffectiveDated
    {
        var list = rows.OrderByDescending(r => r.EffectiveFrom).ToList();
        var current = list.FirstOrDefault(r => r.EffectiveFrom <= today && (r.EffectiveTo is null || r.EffectiveTo >= today));
        var scheduled = list.Where(r => r.EffectiveFrom > today).MinBy(r => r.EffectiveFrom);
        return new PriceTimelineDto(
            current is null ? null : value(current),
            scheduled is null ? null : ToDto(scheduled, value),
            [.. list.Select(r => ToDto(r, value))]);
    }

    private static DatedValueDto ToDto<T>(T r, Func<T, decimal> value) where T : BaseEntity, IEffectiveDated =>
        new(r.Id, value(r), r.EffectiveFrom, r.EffectiveTo);
}
