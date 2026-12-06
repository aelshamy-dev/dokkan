namespace Dokkan.Application.Common.Interfaces;

/// <summary>
/// Scoped holder that lets a background job (no HTTP request, no JWT) act as one tenant.
/// The job sets it first thing; ICurrentUser/ITenantContext read it before the claims.
/// </summary>
public sealed class TenantOverride
{
    public int? TenantId { get; private set; }
    public string? UserId { get; private set; }
    public bool IsSet => TenantId is not null;

    public void Set(int tenantId, string? userId)
    {
        if (IsSet && TenantId != tenantId)
        {
            throw new InvalidOperationException("The tenant of this scope is already set.");
        }

        TenantId = tenantId;
        UserId = userId;
    }
}
