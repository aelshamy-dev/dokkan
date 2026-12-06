using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokkan.Infrastructure.Persistence.Configurations;

public sealed class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> b)
    {
        b.HasKey(x => x.TenantId);
        b.HasOne<Tenant>().WithOne().HasForeignKey<TenantSettings>(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.ContractPrefix).HasMaxLength(10);
        b.Property(x => x.ReceiptPrefix).HasMaxLength(10);
        b.Property(x => x.DefaultLanguage).HasMaxLength(5);
    }
}

public sealed class TenantSequenceConfiguration : IEntityTypeConfiguration<TenantSequence>
{
    public void Configure(EntityTypeBuilder<TenantSequence> b)
    {
        b.HasKey(x => new { x.TenantId, x.Name });
        b.Property(x => x.Name).HasMaxLength(50);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TenantFeatureConfiguration : IEntityTypeConfiguration<TenantFeature>
{
    public void Configure(EntityTypeBuilder<TenantFeature> b)
    {
        b.HasKey(x => new { x.TenantId, x.FeatureId });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Feature).WithMany().HasForeignKey(x => x.FeatureId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> b)
    {
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.PlanTier).WithMany().HasForeignKey(x => x.PlanTierId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.DiscountPercent).HasPrecision(9, 4);
        b.Property(x => x.ConfirmedByUserId).HasMaxLength(450);
        b.Property(x => x.ActivatedByUserId).HasMaxLength(450);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.PaymentProofPath).HasMaxLength(300);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.TenantSubscriptionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TenantSubscriptionLineConfiguration : IEntityTypeConfiguration<TenantSubscriptionLine>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionLine> b)
    {
        b.HasIndex(x => x.TenantId);
        b.Property(x => x.Description).HasMaxLength(200);
        b.HasOne<Feature>().WithMany().HasForeignKey(x => x.FeatureId).OnDelete(DeleteBehavior.Restrict);
    }
}
