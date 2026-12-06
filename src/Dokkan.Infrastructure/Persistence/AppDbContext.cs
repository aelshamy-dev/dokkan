using System.Linq.Expressions;
using System.Reflection;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Entities.Imports;
using Dokkan.Domain.Entities.Inventory;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Entities.Support;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
    : IdentityDbContext<ApplicationUser>(options), IAppDbContext
{
    /// <summary>Name of the tenant query filter. Bypass it only in platform-admin code: IgnoreQueryFilters([TenantFilter]).</summary>
    public const string TenantFilter = QueryFilters.Tenant;

    /// <summary>Name of the soft-delete query filter.</summary>
    public const string SoftDeleteFilter = QueryFilters.SoftDelete;

    /// <summary>Read by the query filters on every query (EF parameterizes it per DbContext instance).</summary>
    private int? CurrentTenantId => tenantContext.TenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<Feature> Features => Set<Feature>();
    public DbSet<PlanTier> PlanTiers => Set<PlanTier>();
    public DbSet<PlanPrice> PlanPrices => Set<PlanPrice>();
    public DbSet<AddOnPrice> AddOnPrices => Set<AddOnPrice>();
    public DbSet<BundleDiscount> BundleDiscounts => Set<BundleDiscount>();

    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<TenantSequence> TenantSequences => Set<TenantSequence>();
    public DbSet<TenantFeature> TenantFeatures => Set<TenantFeature>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<TenantSubscriptionLine> TenantSubscriptionLines => Set<TenantSubscriptionLine>();

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Guarantor> Guarantors => Set<Guarantor>();
    public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRowError> ImportRowErrors => Set<ImportRowError>();
    public DbSet<Feedback> Feedback => Set<Feedback>();
    public DbSet<FeedbackReply> FeedbackReplies => Set<FeedbackReply>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public void ClearChangeTracker() => ChangeTracker.Clear();

    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        // The in-memory provider (unit tests) has no transactions: just run the work.
        if (!Database.IsRelational())
        {
            return work(cancellationToken);
        }

        var strategy = Database.CreateExecutionStrategy();
        var attempt = 0;
        return strategy.ExecuteAsync(async ct =>
        {
            if (attempt++ > 0)
            {
                ChangeTracker.Clear();
            }

            await using var transaction = await Database.BeginTransactionAsync(ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        }, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        ApplyGlobalFilters(builder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money: decimal(18,2) everywhere unless a configuration says otherwise (rates use 9,4).
        // Strings: give every string column an explicit HasMaxLength in its configuration.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    /// <summary>Adds the tenant filter to every ITenantOwned entity, the soft-delete filter to every ISoftDelete entity, and audit column sizes.</summary>
    private void ApplyGlobalFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes().Where(t => t.BaseType is null))
        {
            var clr = entityType.ClrType;
            var parameter = Expression.Parameter(clr, "e");

            if (typeof(ITenantOwned).IsAssignableFrom(clr))
            {
                // e => e.TenantId == this.CurrentTenantId
                var body = Expression.Equal(
                    Expression.Convert(Expression.Property(parameter, nameof(ITenantOwned.TenantId)), typeof(int?)),
                    Expression.Property(Expression.Constant(this), nameof(CurrentTenantId)));
                builder.Entity(clr).HasQueryFilter(TenantFilter, Expression.Lambda(body, parameter));
            }

            if (typeof(IAuditable).IsAssignableFrom(clr))
            {
                // Audit "by" columns hold an AspNetUsers.Id.
                builder.Entity(clr).Property(nameof(IAuditable.CreatedBy)).HasMaxLength(450);
                builder.Entity(clr).Property(nameof(IAuditable.UpdatedBy)).HasMaxLength(450);
            }

            if (typeof(ISoftDelete).IsAssignableFrom(clr))
            {
                // e => !e.IsDeleted
                var body = Expression.Not(Expression.Property(parameter, nameof(ISoftDelete.IsDeleted)));
                builder.Entity(clr).HasQueryFilter(SoftDeleteFilter, Expression.Lambda(body, parameter));
            }
        }
    }
}
