namespace Dokkan.Application.Common.Interfaces;

/// <summary>The signed-in user, read from the JWT claims.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    string? UserId { get; }
    int? TenantId { get; }
    IReadOnlyList<string> Roles { get; }
    bool IsInRole(string role);
}
