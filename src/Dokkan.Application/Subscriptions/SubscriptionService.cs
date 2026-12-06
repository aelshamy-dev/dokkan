using System.Globalization;
using System.Net;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Subscriptions;

public interface ISubscriptionService
{
    Task<PricingDto> GetPricingAsync(CancellationToken ct = default);
    Task<UsageDto> GetUsageAsync(CancellationToken ct = default);
    Task<SubscriptionQuoteDto> QuoteAsync(QuoteSubscriptionRequest request, CancellationToken ct = default);
    /// <summary>Freezes the shown price as a pending subscription. A transfer screenshot is required unless the price is custom (Enterprise).</summary>
    Task<SubscriptionDto> ConfirmAsync(QuoteSubscriptionRequest request, Stream? proof, string? proofName, CancellationToken ct = default);

    /// <summary>Attaches or replaces the transfer screenshot of a subscription still waiting for activation.</summary>
    Task<SubscriptionDto> SetPaymentProofAsync(int subscriptionId, Stream proof, string proofName, CancellationToken ct = default);
    Task<(Stream Content, string FileName)> GetPaymentProofAsync(int subscriptionId, CancellationToken ct = default);
    Task<IReadOnlyList<SubscriptionDto>> GetHistoryAsync(CancellationToken ct = default);
    Task<int> CountActiveCustomersAsync(CancellationToken ct = default);
}

/// <summary>Platform admin side. Uses IgnoreQueryFilters explicitly: the only place tenant filters are bypassed.</summary>
public interface ISubscriptionAdminService
{
    Task<IReadOnlyList<AdminTenantDto>> GetTenantsAsync(string? search, AdminTenantFilter? filter = null, CancellationToken ct = default);
    Task<AdminOverviewDto> GetOverviewAsync(CancellationToken ct = default);
    Task<SubscriptionDto> ActivateAsync(int subscriptionId, ActivateSubscriptionRequest request, CancellationToken ct = default);
    Task<(Stream Content, string FileName)> AdminGetPaymentProofAsync(int subscriptionId, CancellationToken ct = default);
}

public sealed partial class SubscriptionService(IAppDbContext db, ICurrentUser currentUser, IClock clock, IFileStorage files, IEmailSender email)
    : ISubscriptionService, ISubscriptionGuard, ISubscriptionAdminService
{
    private const string ProofFolder = "payment-proofs";
    private static readonly string[] ProofExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    // ---- Guard ----

    public async Task EnsureCanAddCustomerAsync(CancellationToken ct = default)
    {
        var usage = await GetUsageAsync(ct);
        if (!usage.CanAddCustomers)
        {
            throw new BusinessRuleException("CustomerLimitReached",
                $"وصلت للحد الأقصى لباقتك ({usage.ActiveCustomers} / {usage.MaxActiveCustomers} عميل نشط). أكّد الترقية لإضافة عملاء جدد. التحصيل والعرض شغالين عادي.");
        }
    }

    public async Task EnsureCanSellAsync(CancellationToken ct = default)
    {
        var current = await CurrentAsync(db.TenantSubscriptions, ct);
        if (!IsLive(current))
        {
            throw new BusinessRuleException("SubscriptionExpired",
                "انتهت الفترة التجريبية أو الاشتراك. البيع الجديد موقوف لحد تفعيل الاشتراك؛ التحصيل والعرض شغالين عادي.");
        }
    }

    // ---- Merchant ----

    public async Task<PricingDto> GetPricingAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        var tiers = await db.PlanTiers.AsNoTracking().OrderBy(t => t.SortOrder).ToListAsync(ct);
        var features = await db.Features.AsNoTracking().Where(f => f.IsAddOn).OrderBy(f => f.Id).ToListAsync(ct);
        var planPrices = await PlanPricesAsync(today, ct);
        var addOnPrices = await AddOnPricesAsync(today, ct);

        return new PricingDto(
            [.. tiers.Select(t => new TierPricingDto(
                t.Code, t.NameAr, t.NameEn, t.MaxActiveCustomers, t.IsCustomPriced,
                planPrices.TryGetValue(t.Id, out var p) ? p : null,
                [.. features.Where(f => addOnPrices.ContainsKey((f.Id, t.Id)))
                    .Select(f => new AddOnPriceDto(f.Code, f.NameAr, f.NameEn, addOnPrices[(f.Id, t.Id)]))]))],
            [.. (await BundleDiscountsAsync(today, ct)).OrderBy(kv => kv.Key).Select(kv => new BundleDiscountDto(kv.Key, kv.Value))],
            await IntSettingAsync(PlatformSettingKeys.TrialDays, 14, ct),
            await IntSettingAsync(PlatformSettingKeys.AnnualMonthsCharged, 10, ct));
    }

    public async Task<UsageDto> GetUsageAsync(CancellationToken ct = default)
    {
        var current = await CurrentAsync(db.TenantSubscriptions, ct)
            ?? throw new NotFoundException(nameof(TenantSubscription), "current");
        var count = await CountActiveCustomersAsync(ct);
        var warning = await IntSettingAsync(PlatformSettingKeys.UsageWarningPercent, 90, ct);
        var tier = current.PlanTier;
        var isTrial = current.Status == SubscriptionStatus.Trial;
        var live = IsLive(current);

        var percent = tier.MaxActiveCustomers is > 0 and var max ? Math.Round(100m * count / max, 1) : 0m;
        var level = tier.MaxActiveCustomers is null ? UsageLevel.Ok
            : count >= tier.MaxActiveCustomers ? UsageLevel.Full
            : percent >= warning ? UsageLevel.Warning
            : UsageLevel.Ok;

        // The trial has all features and no customer limit; the tier is set by the count when it ends.
        var canAdd = isTrial ? live : level != UsageLevel.Full;
        var suggested = await TierForAsync(count, ct);

        return new UsageDto(
            count, tier.MaxActiveCustomers, percent, warning, isTrial ? UsageLevel.Ok : level,
            tier.Code, tier.NameAr, tier.NameEn, EffectiveStatus(current), isTrial, current.TrialEndsAt, current.PeriodEnd,
            CanSell: live,
            CanAddCustomers: canAdd,
            HasPendingConfirmation: await db.TenantSubscriptions.AnyAsync(s => s.Status == SubscriptionStatus.PendingActivation, ct),
            SuggestedTierCode: suggested.Id != tier.Id && (isTrial || suggested.SortOrder > tier.SortOrder) ? suggested.Code : null);
    }

    public async Task<SubscriptionQuoteDto> QuoteAsync(QuoteSubscriptionRequest request, CancellationToken ct = default)
    {
        var count = await CountActiveCustomersAsync(ct);
        var tier = await TierForAsync(count, ct);
        return await BuildQuoteAsync(count, tier, request, null, ct);
    }

    public async Task<SubscriptionDto> ConfirmAsync(QuoteSubscriptionRequest request, Stream? proof, string? proofName, CancellationToken ct = default)
    {
        var quote = await QuoteAsync(request, ct);
        if (proof is null || string.IsNullOrWhiteSpace(proofName))
        {
            if (!quote.IsCustomPriced)
            {
                throw new InvalidRequestException(new Dictionary<string, string[]> { ["proof"] = ["ارفع صورة (سكرينشوت) من التحويل مع تأكيد الاشتراك."] });
            }
        }
        else
        {
            EnsureProofExtension(proofName);
        }

        var tierId = await db.PlanTiers.Where(t => t.Code == quote.TierCode).Select(t => t.Id).FirstAsync(ct);
        var featureIds = await db.Features.ToDictionaryAsync(f => f.Code, f => f.Id, ct);

        // A newer confirmation replaces an older one still waiting for activation.
        var pending = await db.TenantSubscriptions.Where(s => s.Status == SubscriptionStatus.PendingActivation).ToListAsync(ct);
        db.TenantSubscriptions.RemoveRange(pending);
        var replacedProofs = pending.Select(s => s.PaymentProofPath).OfType<string>().ToList();

        var subscription = new TenantSubscription
        {
            PlanTierId = tierId,
            BillingCycle = request.BillingCycle,
            Status = SubscriptionStatus.PendingActivation,
            ActiveCustomersAtQuote = quote.ActiveCustomers,
            BaseAmount = quote.BaseAmount,
            AddOnsAmount = quote.AddOnsAmount,
            DiscountPercent = quote.DiscountPercent,
            DiscountAmount = quote.DiscountAmount,
            TotalAmount = quote.TotalAmount,
            ConfirmedAt = clock.UtcNow,
            ConfirmedByUserId = currentUser.UserId,
            Lines = [.. quote.Lines.Select(l => new TenantSubscriptionLine
            {
                LineType = l.LineType,
                FeatureId = l.FeatureCode is null ? null : featureIds[l.FeatureCode],
                Description = l.Description,
                MonthlyPrice = l.MonthlyPrice,
                Months = l.Months,
                Amount = l.Amount,
            })],
        };
        if (proof is not null && proofName is not null)
        {
            subscription.PaymentProofPath = await files.SaveAsync(proof, proofName, ProofFolder, ct);
            subscription.PaymentProofUploadedAt = clock.UtcNow;
        }

        db.TenantSubscriptions.Add(subscription);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (subscription.PaymentProofPath is { } saved) await files.DeleteAsync(saved, CancellationToken.None);
            throw;
        }

        foreach (var path in replacedProofs)
        {
            await files.DeleteAsync(path, ct);
        }

        await NotifyAdminOfConfirmationAsync(subscription, quote, ct);
        return (await GetHistoryAsync(ct)).First(s => s.Id == subscription.Id);
    }

    public async Task<SubscriptionDto> SetPaymentProofAsync(int subscriptionId, Stream proof, string proofName, CancellationToken ct = default)
    {
        EnsureProofExtension(proofName);
        var sub = await db.TenantSubscriptions.FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
            ?? throw new NotFoundException(nameof(TenantSubscription), subscriptionId);
        if (sub.Status != SubscriptionStatus.PendingActivation)
        {
            throw new BusinessRuleException("NotPending", "صورة التحويل بتترفع للاشتراك اللي لسه مستني التفعيل بس.");
        }

        var old = sub.PaymentProofPath;
        sub.PaymentProofPath = await files.SaveAsync(proof, proofName, ProofFolder, ct);
        sub.PaymentProofUploadedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        if (old is not null) await files.DeleteAsync(old, ct);

        return (await GetHistoryAsync(ct)).First(s => s.Id == sub.Id);
    }

    public Task<(Stream Content, string FileName)> GetPaymentProofAsync(int subscriptionId, CancellationToken ct = default) =>
        OpenProofAsync(db.TenantSubscriptions, subscriptionId, ct);

    public Task<(Stream Content, string FileName)> AdminGetPaymentProofAsync(int subscriptionId, CancellationToken ct = default) =>
        OpenProofAsync(db.TenantSubscriptions.IgnoreQueryFilters([QueryFilters.Tenant]), subscriptionId, ct);

    private async Task<(Stream Content, string FileName)> OpenProofAsync(IQueryable<TenantSubscription> subscriptions, int id, CancellationToken ct)
    {
        var path = await subscriptions.Where(s => s.Id == id).Select(s => s.PaymentProofPath).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("PaymentProof", id);
        return (await files.OpenReadAsync(path, ct), Path.GetFileName(path));
    }

    private static void EnsureProofExtension(string fileName)
    {
        if (!ProofExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
        {
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["proof"] = ["صورة التحويل لازم تكون JPG أو PNG أو WEBP."] });
        }
    }

    /// <summary>Tells the platform admin a payment is waiting to be checked and activated.</summary>
    private async Task NotifyAdminOfConfirmationAsync(TenantSubscription sub, SubscriptionQuoteDto quote, CancellationToken ct)
    {
        var to = await db.PlatformSettings.Where(s => s.Key == PlatformSettingKeys.AdminEmail).Select(s => s.Value).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(to))
        {
            return;
        }

        var tenant = await db.Tenants.Where(t => t.Id == sub.TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct);
        var total = quote.IsCustomPriced ? "سعر خاص" : sub.TotalAmount.ToString("N2", CultureInfo.InvariantCulture) + " ج.م";
        var proof = sub.PaymentProofPath is null ? "من غير صورة تحويل" : "ومعاه صورة التحويل";
        await email.SendAsync(
            to,
            $"دفتر قسط: تأكيد اشتراك من {tenant}",
            $"<p dir=\"rtl\"><b>{WebUtility.HtmlEncode(tenant)}</b> أكّد اشتراك {WebUtility.HtmlEncode(quote.TierNameAr)} ({total}) {proof}. مستني المراجعة والتفعيل.</p>",
            ct);
    }

    public async Task<IReadOnlyList<SubscriptionDto>> GetHistoryAsync(CancellationToken ct = default)
    {
        var rows = await db.TenantSubscriptions.AsNoTracking()
            .Include(s => s.PlanTier).Include(s => s.Lines)
            .OrderByDescending(s => s.Id).ToListAsync(ct);
        var codes = await FeatureCodesAsync(ct);
        return [.. rows.Select(s => ToDto(s, codes))];
    }

    /// <summary>Active customer = has at least one active installment contract with money still owed.</summary>
    public Task<int> CountActiveCustomersAsync(CancellationToken ct = default) =>
        db.Sales
            .Where(s => s.Status == SaleStatus.Active && s.CustomerId != null
                && s.Installments.Any(i => i.Amount - i.PaidAmount - i.RebateAmount > 0))
            .Select(s => s.CustomerId)
            .Distinct()
            .CountAsync(ct);

    // ---- Platform admin ----

    public async Task<SubscriptionDto> ActivateAsync(int subscriptionId, ActivateSubscriptionRequest request, CancellationToken ct = default)
    {
        var all = db.TenantSubscriptions.IgnoreQueryFilters([QueryFilters.Tenant]);
        var sub = await all.Include(s => s.Lines).Include(s => s.PlanTier).FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
            ?? throw new NotFoundException(nameof(TenantSubscription), subscriptionId);
        if (sub.Status != SubscriptionStatus.PendingActivation)
        {
            throw new BusinessRuleException("NotPending", "الاشتراك ده مش في انتظار التفعيل.");
        }

        if (sub.PlanTier.IsCustomPriced)
        {
            var monthly = request.CustomMonthlyPrice
                ?? throw new InvalidRequestException(new Dictionary<string, string[]> { ["customMonthlyPrice"] = ["Enterprise needs the agreed monthly price."] });
            var months = await ChargedMonthsAsync(sub.BillingCycle, ct);
            var tierLine = sub.Lines.FirstOrDefault(l => l.LineType == SubscriptionLineType.Tier);
            if (tierLine is not null)
            {
                tierLine.MonthlyPrice = monthly;
                tierLine.Amount = monthly * months;
            }

            sub.BaseAmount = monthly * months;
            sub.DiscountAmount = Math.Round((sub.BaseAmount + sub.AddOnsAmount) * sub.DiscountPercent / 100m, 2);
            sub.TotalAmount = sub.BaseAmount + sub.AddOnsAmount - sub.DiscountAmount;
        }

        var start = request.PeriodStart ?? clock.Today;
        var previous = await all.Where(s => s.TenantId == sub.TenantId && s.Id != sub.Id
            && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial)).ToListAsync(ct);
        foreach (var p in previous)
        {
            p.Status = SubscriptionStatus.Expired;
        }

        sub.Status = SubscriptionStatus.Active;
        sub.PeriodStart = start;
        sub.PeriodEnd = start.AddMonths(sub.BillingCycle == BillingCycle.Annual ? 12 : 1).AddDays(-1);
        sub.ActivatedAt = clock.UtcNow;
        sub.ActivatedByUserId = currentUser.UserId;
        sub.Notes = request.Notes?.Trim();

        // Add-ons now follow what was paid for. Data stays; the flags only change visibility.
        var paidFeatures = sub.Lines.Where(l => l.FeatureId != null).Select(l => l.FeatureId!.Value).ToHashSet();
        var flags = await db.TenantFeatures.IgnoreQueryFilters([QueryFilters.Tenant]).Where(f => f.TenantId == sub.TenantId).ToListAsync(ct);
        var addOnIds = await db.Features.Where(f => f.IsAddOn).Select(f => f.Id).ToListAsync(ct);
        foreach (var featureId in addOnIds)
        {
            var flag = flags.FirstOrDefault(f => f.FeatureId == featureId);
            if (flag is null)
            {
                flag = new TenantFeature { TenantId = sub.TenantId, FeatureId = featureId };
                db.TenantFeatures.Add(flag);
            }

            var on = paidFeatures.Contains(featureId);
            if (flag.IsEnabled != on)
            {
                flag.IsEnabled = on;
                if (on) flag.EnabledAt = clock.UtcNow; else flag.DisabledAt = clock.UtcNow;
            }
        }

        var tenant = await db.Tenants.FirstAsync(t => t.Id == sub.TenantId, ct);
        tenant.Status = TenantStatus.Active;

        await db.SaveChangesAsync(ct);
        return ToDto(sub, await FeatureCodesAsync(ct));
    }

    // ---- Helpers ----

    private bool IsLive(TenantSubscription? s) => s switch
    {
        { Status: SubscriptionStatus.Trial, TrialEndsAt: { } end } => end > clock.UtcNow,
        { Status: SubscriptionStatus.Active, PeriodEnd: { } end } => end >= clock.Today,
        _ => false,
    };

    private SubscriptionStatus EffectiveStatus(TenantSubscription s) =>
        s.Status is SubscriptionStatus.Trial or SubscriptionStatus.Active && !IsLive(s) ? SubscriptionStatus.Expired : s.Status;

    /// <summary>The subscription in force: the newest one that is not merely awaiting activation.</summary>
    private static Task<TenantSubscription?> CurrentAsync(IQueryable<TenantSubscription> subscriptions, CancellationToken ct) =>
        subscriptions.Include(s => s.PlanTier)
            .Where(s => s.Status != SubscriptionStatus.PendingActivation)
            .OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>Smallest tier whose limit covers the count (Enterprise when none does).</summary>
    private async Task<PlanTier> TierForAsync(int activeCustomers, CancellationToken ct)
    {
        var tiers = await db.PlanTiers.AsNoTracking().OrderBy(t => t.SortOrder).ToListAsync(ct);
        return tiers.FirstOrDefault(t => t.MaxActiveCustomers is null || activeCustomers <= t.MaxActiveCustomers) ?? tiers[^1];
    }

    private async Task<SubscriptionQuoteDto> BuildQuoteAsync(int count, PlanTier tier, QuoteSubscriptionRequest request, decimal? customMonthly, CancellationToken ct)
    {
        var today = clock.Today;
        var months = await ChargedMonthsAsync(request.BillingCycle, ct);
        var covered = request.BillingCycle == BillingCycle.Annual ? 12 : 1;
        var planPrices = await PlanPricesAsync(today, ct);
        var addOnPrices = await AddOnPricesAsync(today, ct);
        var features = await db.Features.AsNoTracking().Where(f => f.IsAddOn).ToListAsync(ct);

        var unknown = request.AddOnCodes.Except(features.Select(f => f.Code)).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["addOnCodes"] = [$"Unknown add-on: {string.Join(", ", unknown)}"] });
        }

        var lines = new List<SubscriptionQuoteLineDto>();
        var tierMonthly = customMonthly ?? (tier.IsCustomPriced ? 0m : planPrices.GetValueOrDefault(tier.Id));
        lines.Add(new SubscriptionQuoteLineDto(SubscriptionLineType.Tier, null, $"{tier.NameAr} / {tier.NameEn}", tierMonthly, months, tierMonthly * months));

        foreach (var feature in features.Where(f => request.AddOnCodes.Contains(f.Code)).OrderBy(f => f.Id))
        {
            var monthly = addOnPrices.GetValueOrDefault((feature.Id, tier.Id));
            lines.Add(new SubscriptionQuoteLineDto(SubscriptionLineType.AddOn, feature.Code, $"{feature.NameAr} / {feature.NameEn}", monthly, months, monthly * months));
        }

        var baseAmount = lines[0].Amount;
        var addOnsAmount = lines.Skip(1).Sum(l => l.Amount);
        var addOnCount = lines.Count - 1;
        var discounts = await BundleDiscountsAsync(today, ct);
        var discountPercent = addOnCount == 0 ? 0m
            : discounts.Where(d => d.Key <= addOnCount).OrderByDescending(d => d.Key).Select(d => d.Value).FirstOrDefault();
        var discountAmount = Math.Round((baseAmount + addOnsAmount) * discountPercent / 100m, 2, MidpointRounding.AwayFromZero);

        return new SubscriptionQuoteDto(
            count, tier.Code, tier.NameAr, tier.NameEn, tier.MaxActiveCustomers, tier.IsCustomPriced,
            request.BillingCycle, covered, baseAmount, addOnsAmount, discountPercent, discountAmount,
            baseAmount + addOnsAmount - discountAmount, lines);
    }

    private async Task<int> ChargedMonthsAsync(BillingCycle cycle, CancellationToken ct) =>
        cycle == BillingCycle.Annual ? await IntSettingAsync(PlatformSettingKeys.AnnualMonthsCharged, 10, ct) : 1;

    private async Task<Dictionary<int, decimal>> PlanPricesAsync(DateOnly today, CancellationToken ct) =>
        (await db.PlanPrices.AsNoTracking()
            .Where(p => p.EffectiveFrom <= today && (p.EffectiveTo == null || p.EffectiveTo >= today))
            .ToListAsync(ct))
        .GroupBy(p => p.PlanTierId)
        .ToDictionary(g => g.Key, g => g.MaxBy(p => p.EffectiveFrom)!.MonthlyPrice);

    private async Task<Dictionary<(int FeatureId, int TierId), decimal>> AddOnPricesAsync(DateOnly today, CancellationToken ct) =>
        (await db.AddOnPrices.AsNoTracking()
            .Where(p => p.EffectiveFrom <= today && (p.EffectiveTo == null || p.EffectiveTo >= today))
            .ToListAsync(ct))
        .GroupBy(p => (p.FeatureId, p.PlanTierId))
        .ToDictionary(g => g.Key, g => g.MaxBy(p => p.EffectiveFrom)!.MonthlyPrice);

    private async Task<Dictionary<int, decimal>> BundleDiscountsAsync(DateOnly today, CancellationToken ct) =>
        (await db.BundleDiscounts.AsNoTracking()
            .Where(d => d.EffectiveFrom <= today && (d.EffectiveTo == null || d.EffectiveTo >= today))
            .ToListAsync(ct))
        .GroupBy(d => d.AddOnCount)
        .ToDictionary(g => g.Key, g => g.MaxBy(d => d.EffectiveFrom)!.DiscountPercent);

    private async Task<int> IntSettingAsync(string key, int fallback, CancellationToken ct)
    {
        var value = await db.PlatformSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
    }

    private Task<Dictionary<int, string>> FeatureCodesAsync(CancellationToken ct) =>
        db.Features.ToDictionaryAsync(f => f.Id, f => f.Code, ct);

    private static SubscriptionDto ToDto(TenantSubscription s, Dictionary<int, string> featureCodes) => new(
        s.Id, s.Status, s.PlanTier.Code, s.PlanTier.NameAr, s.PlanTier.NameEn, s.BillingCycle, s.TrialEndsAt,
        s.PeriodStart, s.PeriodEnd, s.TotalAmount, s.ConfirmedAt, s.ActivatedAt,
        [.. s.Lines.OrderBy(l => l.LineType).ThenBy(l => l.Id).Select(l => new SubscriptionQuoteLineDto(
            l.LineType, l.FeatureId is { } f ? featureCodes.GetValueOrDefault(f) : null, l.Description, l.MonthlyPrice, l.Months, l.Amount))],
        s.PaymentProofPath is not null, s.PaymentProofUploadedAt);
}
