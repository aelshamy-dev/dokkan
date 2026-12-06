using System.Globalization;
using Dokkan.Application.Auth;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Domain.Enums;
using Dokkan.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokkan.Infrastructure.Identity;

public sealed class AuthService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    JwtTokenService tokens,
    IOptions<JwtOptions> jwtOptions,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<RegisterTenantRequest> registerValidator,
    IValidator<LoginRequest> loginValidator) : IAuthService
{
    public async Task<AuthResponse> RegisterTenantAsync(RegisterTenantRequest request, CancellationToken cancellationToken = default)
    {
        await registerValidator.EnsureValidAsync(request, cancellationToken);

        if (await userManager.FindByEmailAsync(request.Email) is not null)
        {
            throw new BusinessRuleException("EmailTaken", "البريد الإلكتروني مستخدم بالفعل. Email is already registered.");
        }

        var trialDays = await GetIntSettingAsync(PlatformSettingKeys.TrialDays, 14, cancellationToken);
        var starterTierId = await db.PlanTiers.OrderBy(t => t.SortOrder).Select(t => t.Id).FirstAsync(cancellationToken);
        var featureIds = await db.Features.Select(f => f.Id).ToListAsync(cancellationToken);

        // Retrying execution strategy + explicit transaction: everything below commits or nothing does.
        var strategy = db.Database.CreateExecutionStrategy();
        var user = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.ChangeTracker.Clear();

            var tenant = new Tenant { Name = request.BusinessName.Trim(), Phone = request.Phone, Email = request.Email, Status = TenantStatus.Trial };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync(cancellationToken);

            var owner = new ApplicationUser
            {
                UserName = request.Email,
                Email = request.Email,
                FullName = request.OwnerFullName.Trim(),
                PhoneNumber = request.Phone,
                TenantId = tenant.Id,
                CreatedAt = clock.UtcNow,
            };
            ThrowIfFailed(await userManager.CreateAsync(owner, request.Password));
            ThrowIfFailed(await userManager.AddToRoleAsync(owner, Roles.Owner));

            db.TenantSettings.Add(new TenantSettings { TenantId = tenant.Id });
            db.TenantSequences.AddRange(
                new TenantSequence { TenantId = tenant.Id, Name = SequenceNames.Sale },
                new TenantSequence { TenantId = tenant.Id, Name = SequenceNames.Receipt });

            // Trial: every feature is on.
            db.TenantFeatures.AddRange(featureIds.Select(id => new TenantFeature
            {
                TenantId = tenant.Id,
                FeatureId = id,
                IsEnabled = true,
                EnabledAt = clock.UtcNow,
            }));

            db.TenantSubscriptions.Add(new TenantSubscription
            {
                TenantId = tenant.Id,
                PlanTierId = starterTierId,
                Status = SubscriptionStatus.Trial,
                TrialEndsAt = clock.UtcNow.AddDays(trialDays),
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return owner;
        });

        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        await loginValidator.EnsureValidAsync(request, cancellationToken);

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || !user.IsActive)
        {
            throw new AuthenticationFailedException();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            throw new AuthenticationFailedException("Account is locked. Try again later.");
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            throw new AuthenticationFailedException();
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var hash = JwtTokenService.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken)
            ?? throw new AuthenticationFailedException("Invalid refresh token.");

        if (stored.RevokedAt is not null)
        {
            // A rotated token was reused: assume it was stolen and revoke every active token of the user.
            await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.UtcNow), cancellationToken);
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        if (!stored.IsActive(clock.UtcNow) || !stored.User.IsActive)
        {
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        var response = await IssueTokensAsync(stored.User, cancellationToken, stored);
        return response;
    }

    public async Task<UserInfo> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId ?? string.Empty)
            ?? throw new AuthenticationFailedException();
        return await ToUserInfoAsync(user, await userManager.GetRolesAsync(user), cancellationToken);
    }

    private async Task<AuthResponse> IssueTokensAsync(ApplicationUser user, CancellationToken cancellationToken, RefreshToken? replacing = null)
    {
        var roles = await userManager.GetRolesAsync(user);
        var (accessToken, expiresAt) = tokens.CreateAccessToken(user, roles);
        var (rawRefresh, refreshHash) = JwtTokenService.CreateRefreshToken();

        if (replacing is not null)
        {
            replacing.RevokedAt = clock.UtcNow;
            replacing.ReplacedByHash = refreshHash;
        }

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = clock.UtcNow,
            ExpiresAt = clock.UtcNow.AddDays(jwtOptions.Value.RefreshTokenDays),
        });
        await db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(accessToken, expiresAt, rawRefresh, await ToUserInfoAsync(user, roles, cancellationToken));
    }

    private async Task<UserInfo> ToUserInfoAsync(ApplicationUser user, IList<string> roles, CancellationToken cancellationToken)
    {
        var tenantName = user.TenantId is null
            ? null
            : await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken);
        return new UserInfo(user.Id, user.FullName, user.Email ?? string.Empty, user.TenantId, tenantName, [.. roles]);
    }

    private async Task<int> GetIntSettingAsync(string key, int fallback, CancellationToken cancellationToken)
    {
        var value = await db.PlatformSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidRequestException(new Dictionary<string, string[]>
            {
                ["Identity"] = [.. result.Errors.Select(e => e.Description)],
            });
        }
    }
}
