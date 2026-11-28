namespace Dokkan.Application.Auth;

public sealed record RegisterTenantRequest(
    string BusinessName,
    string OwnerFullName,
    string Email,
    string? Phone,
    string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record UserInfo(
    string Id,
    string FullName,
    string Email,
    int? TenantId,
    string? TenantName,
    IReadOnlyList<string> Roles);

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    UserInfo User);
