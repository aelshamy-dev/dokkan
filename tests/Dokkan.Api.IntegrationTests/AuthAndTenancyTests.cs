using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dokkan.Application.Auth;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Features;
using Dokkan.Domain;
using Dokkan.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokkan.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthAndTenancyTests(ApiFactory factory)
{
    private const string Password = "Passw0rd123";

    private async Task<AuthResponse> RegisterAsync(string business)
    {
        var client = factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@test.local";
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterTenantRequest(business, "Owner " + business, email, "01000000000", Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private HttpClient ClientFor(AuthResponse auth)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    [Fact]
    public async Task Register_creates_owner_with_tenant_claim()
    {
        var auth = await RegisterAsync("محل النور");

        Assert.NotNull(auth.User.TenantId);
        Assert.Equal("محل النور", auth.User.TenantName);
        Assert.Contains(Roles.Owner, auth.User.Roles);

        var me = await ClientFor(auth).GetFromJsonAsync<UserInfo>("/api/auth/me");
        Assert.Equal(auth.User.Id, me!.Id);
    }

    [Fact]
    public async Task Trial_tenant_has_all_features_enabled()
    {
        var auth = await RegisterAsync("Trial shop");

        var features = await ClientFor(auth).GetFromJsonAsync<List<TenantFeatureDto>>("/api/features/me");
        Assert.NotNull(features);
        Assert.NotEmpty(features);
        Assert.All(features, f => Assert.True(f.IsEnabled));
    }

    [Fact]
    public async Task Tenants_cannot_see_each_others_rows()
    {
        var a = await RegisterAsync("Shop A");
        var b = await RegisterAsync("Shop B");

        // Read TenantFeatures as tenant A directly through the DbContext.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = new AppDbContext(
            scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext>>(),
            new FixedTenant(a.User.TenantId));

        var rows = await db.TenantFeatures.ToListAsync();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(a.User.TenantId, r.TenantId));
        Assert.DoesNotContain(rows, r => r.TenantId == b.User.TenantId);
    }

    [Fact]
    public async Task Anonymous_request_is_rejected()
    {
        var response = await factory.CreateClient().GetAsync("/api/features/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        var client = factory.CreateClient();
        var request = new RegisterTenantRequest("Dup", "Owner", $"{Guid.NewGuid():N}@test.local", null, Password);
        (await client.PostAsJsonAsync("/api/auth/register", request)).EnsureSuccessStatusCode();

        var second = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Invalid_register_returns_400()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterTenantRequest("", "", "not-an-email", null, "123"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_and_refresh_rotate_tokens_and_detect_reuse()
    {
        var registered = await RegisterAsync("Refresh shop");
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(registered.User.Email, Password));
        login.EnsureSuccessStatusCode();
        var first = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;

        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(first.RefreshToken));
        refreshed.EnsureSuccessStatusCode();
        var second = (await refreshed.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        // Re-using the old token fails and revokes the new one too.
        var reuse = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(first.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        var afterReuse = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(second.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var registered = await RegisterAsync("Wrong pw shop");
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(registered.User.Email, "wrong-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sequence_numbers_are_per_tenant_and_increment()
    {
        var a = await RegisterAsync("Seq A");
        var b = await RegisterAsync("Seq B");

        async Task<long> NextAsync(int? tenantId)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = new AppDbContext(
                scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext>>(),
                new FixedTenant(tenantId));
            return await new SequenceGenerator(db, new FixedTenant(tenantId)).NextAsync(SequenceNames.Sale);
        }

        Assert.Equal(1, await NextAsync(a.User.TenantId));
        Assert.Equal(2, await NextAsync(a.User.TenantId));
        Assert.Equal(1, await NextAsync(b.User.TenantId));
    }

    [Fact]
    public async Task Health_endpoint_is_public()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class FixedTenant(int? tenantId) : ITenantContext
    {
        public int? TenantId { get; } = tenantId;
        public bool IsPlatformAdmin => false;
    }
}
