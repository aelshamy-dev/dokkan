using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Common.Interfaces;

/// <summary>
/// The database as seen by application services. Tenant-owned sets are already
/// filtered to the current tenant by global query filters.
/// Module tables (Products, Customers, Sales, ...) are added here as each module is built.
/// </summary>
public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<PlatformSetting> PlatformSettings { get; }
    DbSet<Feature> Features { get; }
    DbSet<PlanTier> PlanTiers { get; }
    DbSet<PlanPrice> PlanPrices { get; }
    DbSet<AddOnPrice> AddOnPrices { get; }
    DbSet<BundleDiscount> BundleDiscounts { get; }

    DbSet<TenantSettings> TenantSettings { get; }
    DbSet<TenantSequence> TenantSequences { get; }
    DbSet<TenantFeature> TenantFeatures { get; }
    DbSet<TenantSubscription> TenantSubscriptions { get; }
    DbSet<TenantSubscriptionLine> TenantSubscriptionLines { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
