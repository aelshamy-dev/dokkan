using Dokkan.Application.Features;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Dokkan.Application;

public static class DependencyInjection
{
    /// <summary>Registers application services and validators. Add each new module's service here.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<IFeatureService, FeatureService>();

        return services;
    }
}
