using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>A switchable feature, e.g. the Inventory or Profit &amp; Reports add-ons.</summary>
public class Feature : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsAddOn { get; set; }
}
