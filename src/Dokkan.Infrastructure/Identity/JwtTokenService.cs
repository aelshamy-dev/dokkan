using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Dokkan.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Dokkan.Infrastructure.Identity;

public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock)
{
    private readonly JwtOptions _options = options.Value;

    public (string Token, DateTime ExpiresAt) CreateAccessToken(ApplicationUser user, IEnumerable<string> roles)
    {
        var expires = clock.UtcNow.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(DokkanClaimTypes.UserId, user.Id),
            new(DokkanClaimTypes.Email, user.Email ?? string.Empty),
            new(DokkanClaimTypes.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        if (user.TenantId is { } tenantId)
        {
            claims.Add(new Claim(DokkanClaimTypes.TenantId, tenantId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        claims.AddRange(roles.Select(r => new Claim(DokkanClaimTypes.Role, r)));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = clock.UtcNow,
            NotBefore = clock.UtcNow,
            Expires = expires,
            SigningCredentials = new SigningCredentials(GetSigningKey(_options), SecurityAlgorithms.HmacSha256),
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    /// <summary>Returns the raw token (sent to the client once) and its hash (stored in the database).</summary>
    public static (string Raw, string Hash) CreateRefreshToken()
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        return (raw, Hash(raw));
    }

    public static string Hash(string raw) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    public static SymmetricSecurityKey GetSigningKey(JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.SigningKey) || options.SigningKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is missing or shorter than 32 characters. Set it with user-secrets or the Jwt__SigningKey environment variable.");
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey));
    }
}
