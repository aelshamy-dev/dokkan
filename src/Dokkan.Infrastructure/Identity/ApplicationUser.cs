using Dokkan.Domain.Entities.Platform;
using Microsoft.AspNetCore.Identity;

namespace Dokkan.Infrastructure.Identity;

/// <summary>
/// Login account. TenantId is null only for platform admins.
/// Email is unique across the whole platform, so login needs no tenant code.
/// </summary>
public class ApplicationUser : IdentityUser
{
    public int? TenantId { get; set; }
    public Tenant? Tenant { get; set; }
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}
