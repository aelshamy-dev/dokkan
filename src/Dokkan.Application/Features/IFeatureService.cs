namespace Dokkan.Application.Features;

/// <summary>Feature flags for the current tenant. Flags control visibility only; data is always recorded.</summary>
public interface IFeatureService
{
    Task<IReadOnlyList<TenantFeatureDto>> GetMyFeaturesAsync(CancellationToken cancellationToken = default);

    Task<bool> IsEnabledAsync(string featureCode, CancellationToken cancellationToken = default);
}
