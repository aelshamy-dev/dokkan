namespace Dokkan.Application.Common.Interfaces;

/// <summary>Names of the EF global query filters, for IgnoreQueryFilters([...]).</summary>
public static class QueryFilters
{
    /// <summary>TenantId == current tenant. Bypass only in platform-admin code.</summary>
    public const string Tenant = "Tenant";

    /// <summary>!IsDeleted on master data.</summary>
    public const string SoftDelete = "SoftDelete";
}
