using Dokkan.Domain;
using Dokkan.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Dokkan.Infrastructure.Persistence;

/// <summary>
/// Runs at startup: applies migrations (when Database:MigrateOnStartup is true) and creates the
/// platform admin from Seed:PlatformAdmin:Email / Password if they are set and the user is missing.
/// </summary>
public static partial class DbInitializer
{
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbInitializer));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (config.GetValue<bool>("Database:MigrateOnStartup"))
        {
            LogMigrating(logger);
            await db.Database.MigrateAsync(cancellationToken);
        }

        var email = config["Seed:PlatformAdmin:Email"];
        var password = config["Seed:PlatformAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var admin = new ApplicationUser { UserName = email, Email = email, FullName = "Platform Admin", EmailConfirmed = true, CreatedAt = DateTime.UtcNow };
        var result = await users.CreateAsync(admin, password);
        if (result.Succeeded)
        {
            await users.AddToRoleAsync(admin, Roles.PlatformAdmin);
            LogAdminCreated(logger, email);
        }
        else
        {
            LogAdminFailed(logger, string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying database migrations")]
    private static partial void LogMigrating(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Platform admin {Email} created")]
    private static partial void LogAdminCreated(ILogger logger, string email);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not create platform admin: {Errors}")]
    private static partial void LogAdminFailed(ILogger logger, string errors);
}
