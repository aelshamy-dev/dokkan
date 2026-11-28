using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Tenancy;

/// <summary>Gap-free running numbers per tenant (sale no, receipt no). Key = (TenantId, Name).</summary>
public class TenantSequence : ITenantOwned
{
    public int TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public long NextValue { get; set; } = 1;
}
