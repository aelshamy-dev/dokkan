using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Entities.Imports;
using Dokkan.Domain.Entities.Inventory;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Entities.Support;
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

    DbSet<Category> Categories { get; }
    DbSet<Product> Products { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Guarantor> Guarantors { get; }
    DbSet<InstallmentPlan> InstallmentPlans { get; }
    DbSet<Sale> Sales { get; }
    DbSet<SaleLine> SaleLines { get; }
    DbSet<Installment> Installments { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentAllocation> PaymentAllocations { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<ImportRowError> ImportRowErrors { get; }
    DbSet<Feedback> Feedback { get; }
    DbSet<FeedbackReply> FeedbackReplies { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction under the retrying execution strategy.
    /// On a transient failure the change tracker is cleared and the whole block runs again.
    /// </summary>
    /// <summary>Forgets every tracked entity (after a failed unit of work).</summary>
    void ClearChangeTracker();

    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);
}
