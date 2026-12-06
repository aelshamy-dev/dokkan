using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>Monthly price of a tier, valid in a date range so prices can change without code.</summary>
public class PlanPrice : BaseEntity, IEffectiveDated
{
    public int PlanTierId { get; set; }
    public PlanTier PlanTier { get; set; } = null!;
    public decimal MonthlyPrice { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}
