using System.Globalization;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain;
using Dokkan.Infrastructure.Identity;

namespace Dokkan.Api.Services;

/// <summary>Reads the signed-in user and tenant from the JWT claims of the current request.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser, ITenantContext
{
    private System.Security.Claims.ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public string? UserId => Principal?.FindFirst(DokkanClaimTypes.UserId)?.Value;

    public int? TenantId =>
        int.TryParse(Principal?.FindFirst(DokkanClaimTypes.TenantId)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    public IReadOnlyList<string> Roles =>
        Principal?.FindAll(DokkanClaimTypes.Role).Select(c => c.Value).ToList() ?? [];

    public bool IsPlatformAdmin => IsInRole(Domain.Roles.PlatformAdmin);

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;
}
