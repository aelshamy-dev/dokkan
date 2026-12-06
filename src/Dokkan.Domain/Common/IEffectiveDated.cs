namespace Dokkan.Domain.Common;

/// <summary>
/// A value valid in a date range (prices, discounts). Changing it adds a new row from a date and closes the old one,
/// so what applied on any past day stays known. Confirmed subscriptions freeze their own copy anyway.
/// </summary>
public interface IEffectiveDated
{
    DateOnly EffectiveFrom { get; set; }
    DateOnly? EffectiveTo { get; set; }
}
