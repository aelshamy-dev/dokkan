using Dokkan.Application.Auth;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain;
using Dokkan.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Infrastructure.Identity;

public sealed class UserManagementService(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<CreateStaffRequest> createValidator,
    IValidator<ResetPasswordRequest> resetValidator) : IUserManagementService
{
    private int TenantId => currentUser.TenantId ?? throw new ForbiddenAccessException();

    public async Task<IReadOnlyList<TenantUserDto>> GetUsersAsync(CancellationToken ct = default)
    {
        var tenantId = TenantId;
        var rows = await db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId)
            .OrderBy(u => u.CreatedAt)
            .Select(u => new
            {
                User = u,
                Role = db.UserRoles.Where(ur => ur.UserId == u.Id).Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name).FirstOrDefault(),
            })
            .ToListAsync(ct);
        return [.. rows.Select(r => ToDto(r.User, r.Role ?? Roles.Staff))];
    }

    public async Task<TenantUserDto> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct = default)
    {
        await createValidator.EnsureValidAsync(request, ct);
        if (await users.FindByEmailAsync(request.Email) is not null)
        {
            throw new BusinessRuleException("EmailTaken", "البريد الإلكتروني مستخدم بالفعل.");
        }

        var user = new ApplicationUser
        {
            UserName = request.Email,
            Email = request.Email,
            FullName = request.FullName.Trim(),
            PhoneNumber = request.Phone,
            TenantId = TenantId,
            CreatedAt = clock.UtcNow,
        };
        ThrowIfFailed(await users.CreateAsync(user, request.Password));
        ThrowIfFailed(await users.AddToRoleAsync(user, Roles.Staff));
        return ToDto(user, Roles.Staff);
    }

    public async Task<TenantUserDto> SetActiveAsync(string userId, SetUserActiveRequest request, CancellationToken ct = default)
    {
        var user = await FindStaffAsync(userId);
        user.IsActive = request.IsActive;
        ThrowIfFailed(await users.UpdateAsync(user));
        if (!request.IsActive)
        {
            // Signs the user out everywhere: their refresh tokens stop working.
            await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.UtcNow), ct);
        }

        return ToDto(user, Roles.Staff);
    }

    public async Task ResetPasswordAsync(string userId, ResetPasswordRequest request, CancellationToken ct = default)
    {
        await resetValidator.EnsureValidAsync(request, ct);
        var user = await FindStaffAsync(userId);
        // Validate first so a weak password never leaves the account without one.
        foreach (var validator in users.PasswordValidators)
        {
            ThrowIfFailed(await validator.ValidateAsync(users, user, request.NewPassword));
        }

        ThrowIfFailed(await users.RemovePasswordAsync(user));
        ThrowIfFailed(await users.AddPasswordAsync(user, request.NewPassword));
    }

    /// <summary>Only Staff of the Owner's own tenant can be changed here (never the Owner, never another shop).</summary>
    private async Task<ApplicationUser> FindStaffAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.TenantId != TenantId)
        {
            throw new NotFoundException("User", userId);
        }

        if (!await users.IsInRoleAsync(user, Roles.Staff))
        {
            throw new ForbiddenAccessException("Only staff accounts can be changed here.");
        }

        return user;
    }

    private static TenantUserDto ToDto(ApplicationUser u, string role) =>
        new(u.Id, u.FullName, u.Email ?? string.Empty, u.PhoneNumber, role, u.IsActive, u.CreatedAt);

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
