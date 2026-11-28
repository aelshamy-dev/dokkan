namespace Dokkan.Application.Common.Interfaces;

/// <summary>
/// The tenant every query is scoped to. Null means "no tenant" (anonymous or platform admin):
/// tenant-owned queries then return nothing unless the code explicitly calls IgnoreQueryFilters.
/// </summary>
public interface ITenantContext
{
    int? TenantId { get; }
    bool IsPlatformAdmin { get; }
}
