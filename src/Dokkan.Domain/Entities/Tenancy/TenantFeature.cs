using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Platform;

namespace Dokkan.Domain.Entities.Tenancy;

/// <summary>Whether a feature is on for a tenant. Key = (TenantId, FeatureId).</summary>
public class TenantFeature : IAuditable, ITenantOwned
{
    public int TenantId { get; set; }
    public int FeatureId { get; set; }
    public Feature Feature { get; set; } = null!;
    public bool IsEnabled { get; set; }
    public DateTime? EnabledAt { get; set; }
    public DateTime? DisabledAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
