namespace Dokkan.Infrastructure.Identity;

/// <summary>Bound from the "Jwt" config section. SigningKey must come from user-secrets or env vars.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "dokkan";
    public string Audience { get; set; } = "dokkan-web";

    /// <summary>At least 32 characters. Never commit a real key.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;
}
