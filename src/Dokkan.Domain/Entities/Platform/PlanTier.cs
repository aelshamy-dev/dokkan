using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>Subscription tier, chosen automatically by the number of active customers.</summary>
public class PlanTier : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;

    /// <summary>Upper limit of active customers. Null means unlimited (Enterprise).</summary>
    public int? MaxActiveCustomers { get; set; }

    /// <summary>True for Enterprise: price agreed per merchant.</summary>
    public bool IsCustomPriced { get; set; }

    public int SortOrder { get; set; }
}
