using Dokkan.Domain;
using Dokkan.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;

namespace Dokkan.Api.Services;

/// <summary>Authorization policy names. Every endpoint requires a signed-in user unless marked [AllowAnonymous].</summary>
public static class Policies
{
    /// <summary>Any user of a merchant (Owner or Staff). Requires the tenant_id claim.</summary>
    public const string TenantMember = nameof(TenantMember);

    /// <summary>Merchant owner only (sees cost prices, manages users and subscription).</summary>
    public const string OwnerOnly = nameof(OwnerOnly);

    /// <summary>Platform admin (activates subscriptions, answers complaints).</summary>
    public const string PlatformAdmin = nameof(PlatformAdmin);

    public static void Configure(AuthorizationOptions options)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

        options.AddPolicy(TenantMember, p => p.RequireAuthenticatedUser().RequireClaim(DokkanClaimTypes.TenantId));
        options.AddPolicy(OwnerOnly, p => p.RequireAuthenticatedUser().RequireClaim(DokkanClaimTypes.TenantId).RequireRole(Roles.Owner));
        options.AddPolicy(PlatformAdmin, p => p.RequireAuthenticatedUser().RequireRole(Roles.PlatformAdmin));
    }
}
