namespace Dokkan.Domain.Common;

/// <summary>
/// Marks a row as belonging to one tenant (merchant).
/// Every entity implementing this gets a global query filter on TenantId,
/// and TenantId is stamped automatically on insert.
/// </summary>
public interface ITenantOwned
{
    int TenantId { get; set; }
}
