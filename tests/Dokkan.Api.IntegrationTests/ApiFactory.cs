using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.MsSql;

namespace Dokkan.Api.IntegrationTests;

/// <summary>
/// Starts SQL Server in Docker (Testcontainers) and the real API against it.
/// Requires Docker (Docker Desktop on Windows). Shared by all tests in the collection.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _sql.GetConnectionString().Replace("Database=master", "Database=DokkanTests", StringComparison.Ordinal));
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Hangfire:Enabled", "false");
    }

    public Task InitializeAsync() => _sql.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _sql.DisposeAsync();
        await base.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
