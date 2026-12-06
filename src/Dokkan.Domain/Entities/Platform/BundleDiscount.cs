using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>Discount on the subscription total by number of add-ons (1 = 10%, 2 = 20%).</summary>
public class BundleDiscount : BaseEntity, IEffectiveDated
{
    public int AddOnCount { get; set; }
    public decimal DiscountPercent { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}
