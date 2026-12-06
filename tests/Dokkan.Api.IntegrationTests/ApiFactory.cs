using Dokkan.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace Dokkan.Api.IntegrationTests;

/// <summary>
/// Runs the real API against SQL Server. Shared by all tests in the collection.
/// By default SQL Server runs in Docker (Testcontainers). Without Docker, point the tests at any SQL Server:
///   $env:DOKKAN_TEST_CONNECTION = "Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True"
/// A fresh database (DokkanTests_xxx) is created for the run and dropped afterwards.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string? ExternalServer = Environment.GetEnvironmentVariable("DOKKAN_TEST_CONNECTION");

    private readonly MsSqlContainer? _sql = ExternalServer is null
        ? new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build()
        : null;

    private readonly string _databaseName = $"DokkanTests_{Guid.NewGuid():N}"[..24];

    private string ConnectionString
    {
        get
        {
            var builder = new SqlConnectionStringBuilder(_sql?.GetConnectionString() ?? ExternalServer) { InitialCatalog = _databaseName };
            return builder.ConnectionString;
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Hangfire:Enabled", "false");
        builder.UseSetting("FileStorage:LocalRoot", Path.Combine(Path.GetTempPath(), _databaseName));
    }

    public async Task InitializeAsync()
    {
        if (_sql is not null)
        {
            await _sql.StartAsync();
        }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        if (_sql is not null)
        {
            await _sql.DisposeAsync();
        }
        else
        {
            await using var scope = Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
