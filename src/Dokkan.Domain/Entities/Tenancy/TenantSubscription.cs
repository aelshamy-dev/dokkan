using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Tenancy;

/// <summary>
/// A subscription period (trial or paid). Prices are frozen in the amounts and lines
/// at the moment the merchant confirms, so later price changes never alter it.
/// </summary>
public class TenantSubscription : TenantEntity
{
    public int PlanTierId { get; set; }
    public PlanTier PlanTier { get; set; } = null!;
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Trial;

    public DateTime? TrialEndsAt { get; set; }
    public DateOnly? PeriodStart { get; set; }
    public DateOnly? PeriodEnd { get; set; }

    public int ActiveCustomersAtQuote { get; set; }
    public decimal BaseAmount { get; set; }
    public decimal AddOnsAmount { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }

    public DateTime? ConfirmedAt { get; set; }
    public string? ConfirmedByUserId { get; set; }
    public DateTime? ActivatedAt { get; set; }
    public string? ActivatedByUserId { get; set; }
    public string? Notes { get; set; }

    /// <summary>Screenshot of the merchant's bank/wallet transfer, checked by the platform admin before activation.</summary>
    public string? PaymentProofPath { get; set; }
    public DateTime? PaymentProofUploadedAt { get; set; }

    public List<TenantSubscriptionLine> Lines { get; set; } = [];
}
