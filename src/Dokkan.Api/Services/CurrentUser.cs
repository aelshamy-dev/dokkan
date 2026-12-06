using System.Globalization;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain;
using Dokkan.Infrastructure.Identity;

namespace Dokkan.Api.Services;

/// <summary>
/// Reads the signed-in user and tenant from the JWT claims of the current request.
/// Background jobs have no request: they set <see cref="TenantOverride"/> and that wins.
/// </summary>
public sealed class CurrentUser(IHttpContextAccessor accessor, TenantOverride tenantOverride) : ICurrentUser, ITenantContext
{
    private System.Security.Claims.ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => tenantOverride.IsSet || (Principal?.Identity?.IsAuthenticated ?? false);

    public string? UserId => tenantOverride.IsSet ? tenantOverride.UserId : Principal?.FindFirst(DokkanClaimTypes.UserId)?.Value;

    public int? TenantId =>
        tenantOverride.IsSet ? tenantOverride.TenantId
        : int.TryParse(Principal?.FindFirst(DokkanClaimTypes.TenantId)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id
        : null;

    public IReadOnlyList<string> Roles =>
        tenantOverride.IsSet ? [Domain.Roles.Owner] : Principal?.FindAll(DokkanClaimTypes.Role).Select(c => c.Value).ToList() ?? [];

    public bool IsPlatformAdmin => IsInRole(Domain.Roles.PlatformAdmin);

    /// <summary>Jobs run with Owner rights (imports carry cost prices).</summary>
    public bool IsInRole(string role) => tenantOverride.IsSet ? role == Domain.Roles.Owner : Principal?.IsInRole(role) ?? false;
}
