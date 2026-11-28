using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Platform;

/// <summary>A merchant account. Global table: not filtered by tenant.</summary>
public class Tenant : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public TenantStatus Status { get; set; } = TenantStatus.Trial;
}
