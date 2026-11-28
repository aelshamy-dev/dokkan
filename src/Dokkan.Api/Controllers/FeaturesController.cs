using Dokkan.Api.Services;
using Dokkan.Application.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dokkan.Api.Controllers;

/// <summary>Controllers stay thin: authorize, call the application service, return its DTO.</summary>
[ApiController]
[Route("api/features")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class FeaturesController(IFeatureService features) : ControllerBase
{
    /// <summary>Features of the signed-in merchant. The Angular app uses this to show or hide menus.</summary>
    [HttpGet("me")]
    public Task<IReadOnlyList<TenantFeatureDto>> GetMine(CancellationToken ct) => features.GetMyFeaturesAsync(ct);
}
