using Dokkan.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Features;

/// <summary>
/// Example of the Application-service pattern used in every module:
/// an interface + a class that talks to <see cref="IAppDbContext"/> and returns DTOs.
/// </summary>
public sealed class FeatureService(IAppDbContext db) : IFeatureService
{
    public async Task<IReadOnlyList<TenantFeatureDto>> GetMyFeaturesAsync(CancellationToken cancellationToken = default)
    {
        // TenantFeatures is filtered to the current tenant by the global query filter.
        var enabled = await db.TenantFeatures
            .Where(tf => tf.IsEnabled)
            .Select(tf => tf.FeatureId)
            .ToListAsync(cancellationToken);

        return await db.Features
            .OrderBy(f => f.Id)
            .Select(f => new TenantFeatureDto(f.Code, f.NameAr, f.NameEn, f.IsAddOn, enabled.Contains(f.Id)))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsEnabledAsync(string featureCode, CancellationToken cancellationToken = default) =>
        db.TenantFeatures.AnyAsync(tf => tf.IsEnabled && tf.Feature.Code == featureCode, cancellationToken);
}
