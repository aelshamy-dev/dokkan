using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Tenancy;

/// <summary>Frozen price snapshot of one line (tier or add-on) on a subscription.</summary>
public class TenantSubscriptionLine : TenantEntity
{
    public int TenantSubscriptionId { get; set; }
    public SubscriptionLineType LineType { get; set; }
    public int? FeatureId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal MonthlyPrice { get; set; }
    public int Months { get; set; }
    public decimal Amount { get; set; }
}
