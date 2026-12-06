using Dokkan.Domain.Enums;

namespace Dokkan.Application.Subscriptions;

public sealed record AddOnPriceDto(string FeatureCode, string NameAr, string NameEn, decimal MonthlyPrice);

public sealed record TierPricingDto(
    string Code, string NameAr, string NameEn, int? MaxActiveCustomers, bool IsCustomPriced, decimal? MonthlyPrice,
    IReadOnlyList<AddOnPriceDto> AddOns);

public sealed record BundleDiscountDto(int AddOnCount, decimal DiscountPercent);

/// <summary>Public pricing page: everything comes from the pricing tables.</summary>
public sealed record PricingDto(
    IReadOnlyList<TierPricingDto> Tiers,
    IReadOnlyList<BundleDiscountDto> BundleDiscounts,
    int TrialDays,
    int AnnualMonthsCharged);

public sealed record QuoteSubscriptionRequest(BillingCycle BillingCycle, IReadOnlyList<string> AddOnCodes);

public sealed record SubscriptionQuoteLineDto(SubscriptionLineType LineType, string? FeatureCode, string Description, decimal MonthlyPrice, int Months, decimal Amount);

public sealed record SubscriptionQuoteDto(
    int ActiveCustomers,
    string TierCode,
    string TierNameAr,
    string TierNameEn,
    int? MaxActiveCustomers,
    bool IsCustomPriced,
    BillingCycle BillingCycle,
    int MonthsCovered,
    decimal BaseAmount,
    decimal AddOnsAmount,
    decimal DiscountPercent,
    decimal DiscountAmount,
    decimal TotalAmount,
    IReadOnlyList<SubscriptionQuoteLineDto> Lines);

public sealed record SubscriptionDto(
    int Id,
    SubscriptionStatus Status,
    string TierCode,
    string TierNameAr,
    string TierNameEn,
    BillingCycle BillingCycle,
    DateTime? TrialEndsAt,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal TotalAmount,
    DateTime? ConfirmedAt,
    DateTime? ActivatedAt,
    IReadOnlyList<SubscriptionQuoteLineDto> Lines,

    /// <summary>A transfer screenshot is attached (GET .../payment-proof).</summary>
    bool HasPaymentProof,
    DateTime? PaymentProofUploadedAt);

public enum UsageLevel
{
    Ok = 1,
    Warning = 2,
    Full = 3,
}

/// <summary>Dashboard usage meter ("73 / 100") and what is currently allowed.</summary>
public sealed record UsageDto(
    int ActiveCustomers,
    int? MaxActiveCustomers,
    decimal Percent,
    int WarningPercent,
    UsageLevel Level,
    string TierCode,
    string TierNameAr,
    string TierNameEn,
    SubscriptionStatus Status,
    bool IsTrial,
    DateTime? TrialEndsAt,
    DateOnly? PeriodEnd,
    bool CanSell,
    bool CanAddCustomers,
    bool HasPendingConfirmation,

    /// <summary>Set when active customers exceed the current tier: the tier a confirmation would move to.</summary>
    string? SuggestedTierCode);

// ---- Platform admin ----

/// <summary>Where a merchant stands today, worked out from the subscription in force (not the stored tenant status).</summary>
public enum AdminTenantState
{
    Trial = 1,
    TrialEnded = 2,
    Active = 3,
    Expired = 4,
    Suspended = 5,
    NoSubscription = 6,
}

/// <summary>Filters of the admin merchants list: a state, or one of the follow-up lists.</summary>
public enum AdminTenantFilter
{
    Trial = 1,
    TrialEnded = 2,
    Active = 3,
    Expired = 4,
    Suspended = 5,
    PendingActivation = 10,
    EndingSoon = 11,
    OverLimit = 12,
}

public sealed record AdminTenantDto(
    int TenantId,
    string Name,
    string? Email,
    string? Phone,
    TenantStatus TenantStatus,
    DateTime CreatedAt,
    int ActiveCustomers,
    SubscriptionDto? Current,
    SubscriptionDto? Pending,
    AdminTenantState State,

    /// <summary>Last day of the trial or of the paid period in force.</summary>
    DateOnly? EndsOn,
    int? MaxActiveCustomers,

    /// <summary>Paid merchant with more active customers than the tier allows (should confirm an upgrade).</summary>
    bool OverLimit,
    bool EndingSoon);

public sealed record RevenueMonthDto(int Year, int Month, int Activations, decimal Amount);

/// <summary>Platform admin dashboard: where merchants stand, what needs follow-up, and the money.</summary>
public sealed record AdminOverviewDto(
    DateOnly Today,
    int SoonDays,
    int Tenants,
    int Trial,
    int TrialEnded,
    int Active,
    int Expired,
    int Suspended,
    int PendingActivation,
    int EndingSoon,
    int OverLimit,

    /// <summary>Paid subscriptions in force, as a monthly amount (annual totals divided by 12).</summary>
    decimal MonthlyRecurringRevenue,

    /// <summary>Total of confirmed subscriptions waiting for activation (payment expected).</summary>
    decimal PendingAmount,

    /// <summary>Subscriptions activated this calendar month (money received).</summary>
    decimal ActivatedThisMonth,
    IReadOnlyList<RevenueMonthDto> Revenue);

/// <summary>Manual activation after the merchant paid. CustomMonthlyPrice is the agreed Enterprise price.</summary>
public sealed record ActivateSubscriptionRequest(DateOnly? PeriodStart, decimal? CustomMonthlyPrice, string? Notes);
