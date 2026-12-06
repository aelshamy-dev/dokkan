namespace Dokkan.Application.Auth;

/// <summary>
/// Sign-up, login and token refresh. Implemented in Infrastructure because it uses ASP.NET Core Identity.
/// </summary>
public interface IAuthService
{
    /// <summary>Creates a tenant, its Owner user, default settings, features and a trial subscription.</summary>
    Task<AuthResponse> RegisterTenantAsync(RegisterTenantRequest request, CancellationToken cancellationToken = default);

    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);

    Task<UserInfo> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}
