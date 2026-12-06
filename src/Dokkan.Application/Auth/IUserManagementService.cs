using FluentValidation;

namespace Dokkan.Application.Auth;

public sealed record TenantUserDto(string Id, string FullName, string Email, string? Phone, string Role, bool IsActive, DateTime CreatedAt);

public sealed record CreateStaffRequest(string FullName, string Email, string? Phone, string Password);

public sealed record SetUserActiveRequest(bool IsActive);

public sealed record ResetPasswordRequest(string NewPassword);

public sealed class CreateStaffRequestValidator : AbstractValidator<CreateStaffRequest>
{
    public CreateStaffRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator() => RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8);
}

/// <summary>The Owner manages Staff accounts of their own shop. Implemented in Infrastructure (Identity).</summary>
public interface IUserManagementService
{
    Task<IReadOnlyList<TenantUserDto>> GetUsersAsync(CancellationToken ct = default);
    Task<TenantUserDto> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct = default);
    Task<TenantUserDto> SetActiveAsync(string userId, SetUserActiveRequest request, CancellationToken ct = default);
    Task ResetPasswordAsync(string userId, ResetPasswordRequest request, CancellationToken ct = default);
}
