using Dokkan.Application.Common.Interfaces;
using Dokkan.Infrastructure.Persistence;
using Dokkan.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.UnitTests;

/// <summary>Mutable tenant context so a test can switch tenants on the same database.</summary>
public sealed class TestTenantContext : ITenantContext, ICurrentUser
{
    public int? TenantId { get; set; }
    public bool IsPlatformAdmin { get; set; }
    public bool IsAuthenticated => UserId is not null;
    public string? UserId { get; set; } = "test-user";
    public IReadOnlyList<string> Roles { get; set; } = [];
    public bool IsInRole(string role) => Roles.Contains(role);
}

public sealed class FixedClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
    public DateOnly Today => DateOnly.FromDateTime(UtcNow);
}

public static class TestDb
{
    /// <summary>In-memory AppDbContext with the real query filters and interceptors.</summary>
    public static AppDbContext Create(TestTenantContext tenant, string? name = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString())
            .AddInterceptors(new TenantStampInterceptor(tenant), new AuditableEntityInterceptor(tenant, new FixedClock()))
            .Options;
        var db = new AppDbContext(options, tenant);
        db.Database.EnsureCreated(); // applies HasData seed (features, tiers, prices)
        return db;
    }
}
