using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>Monthly price of an add-on feature for a given tier.</summary>
public class AddOnPrice : BaseEntity, IEffectiveDated
{
    public int FeatureId { get; set; }
    public Feature Feature { get; set; } = null!;
    public int PlanTierId { get; set; }
    public PlanTier PlanTier { get; set; } = null!;
    public decimal MonthlyPrice { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}
