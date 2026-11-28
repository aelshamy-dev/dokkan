using Dokkan.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dokkan.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>Merchant sign-up: creates the tenant, the Owner user and a trial subscription.</summary>
    [AllowAnonymous]
    [HttpPost("register")]
    public Task<AuthResponse> Register(RegisterTenantRequest request, CancellationToken ct) => auth.RegisterTenantAsync(request, ct);

    [AllowAnonymous]
    [HttpPost("login")]
    public Task<AuthResponse> Login(LoginRequest request, CancellationToken ct) => auth.LoginAsync(request, ct);

    [AllowAnonymous]
    [HttpPost("refresh")]
    public Task<AuthResponse> Refresh(RefreshTokenRequest request, CancellationToken ct) => auth.RefreshAsync(request, ct);

    [HttpGet("me")]
    public Task<UserInfo> Me(CancellationToken ct) => auth.GetCurrentUserAsync(ct);
}
