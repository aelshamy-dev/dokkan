namespace Dokkan.Infrastructure.Identity;

/// <summary>Claim names inside the JWT. Inbound claim mapping is off, so these arrive unchanged.</summary>
public static class DokkanClaimTypes
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string TenantId = "tenant_id";
    public const string Role = "role";
}
