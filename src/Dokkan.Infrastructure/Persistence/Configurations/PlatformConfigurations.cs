using Dokkan.Domain;
using Dokkan.Domain.Entities.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static Dokkan.Infrastructure.Persistence.SeedData;

namespace Dokkan.Infrastructure.Persistence.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(256);
    }
}

public sealed class PlatformSettingConfiguration : IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<PlatformSetting> b)
    {
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).HasMaxLength(1000);
        b.Property(x => x.Description).HasMaxLength(500);

        b.HasData(
            new PlatformSetting { Key = PlatformSettingKeys.TrialDays, Value = "14", Description = "Length of the free trial in days" },
            new PlatformSetting { Key = PlatformSettingKeys.AnnualMonthsCharged, Value = "10", Description = "Months charged for an annual subscription" },
            new PlatformSetting { Key = PlatformSettingKeys.ImportMaxRows, Value = "10000", Description = "Maximum rows per Excel import" },
            new PlatformSetting { Key = PlatformSettingKeys.UsageWarningPercent, Value = "90", Description = "Show the limit warning at this % of the tier limit" },
            new PlatformSetting { Key = PlatformSettingKeys.AdminEmail, Value = "", Description = "Platform admin email for complaints and suggestions" });
    }
}

public sealed class FeatureConfiguration : IEntityTypeConfiguration<Feature>
{
    public void Configure(EntityTypeBuilder<Feature> b)
    {
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.NameAr).HasMaxLength(100);
        b.Property(x => x.NameEn).HasMaxLength(100);

        b.HasData(
            new Feature { Id = FeatureIds.Inventory, Code = FeatureCodes.Inventory, NameAr = "المخزون", NameEn = "Inventory", IsAddOn = true },
            new Feature { Id = FeatureIds.ProfitReports, Code = FeatureCodes.ProfitReports, NameAr = "الأرباح والتقارير", NameEn = "Profit & Reports", IsAddOn = true });
    }
}

public sealed class PlanTierConfiguration : IEntityTypeConfiguration<PlanTier>
{
    public void Configure(EntityTypeBuilder<PlanTier> b)
    {
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.NameAr).HasMaxLength(100);
        b.Property(x => x.NameEn).HasMaxLength(100);

        b.HasData(
            new PlanTier { Id = PlanTierIds.Starter, Code = "Starter", NameAr = "البداية", NameEn = "Starter", MaxActiveCustomers = 100, SortOrder = 1 },
            new PlanTier { Id = PlanTierIds.Growth, Code = "Growth", NameAr = "النمو", NameEn = "Growth", MaxActiveCustomers = 500, SortOrder = 2 },
            new PlanTier { Id = PlanTierIds.Pro, Code = "Pro", NameAr = "المحترف", NameEn = "Pro", MaxActiveCustomers = 2000, SortOrder = 3 },
            new PlanTier { Id = PlanTierIds.Enterprise, Code = "Enterprise", NameAr = "الشركات", NameEn = "Enterprise", MaxActiveCustomers = null, IsCustomPriced = true, SortOrder = 4 });
    }
}

public sealed class PlanPriceConfiguration : IEntityTypeConfiguration<PlanPrice>
{
    public void Configure(EntityTypeBuilder<PlanPrice> b)
    {
        b.HasIndex(x => new { x.PlanTierId, x.EffectiveFrom }).IsUnique();
        b.HasOne(x => x.PlanTier).WithMany().OnDelete(DeleteBehavior.Restrict);

        b.HasData(
            new PlanPrice { Id = 1, PlanTierId = PlanTierIds.Starter, MonthlyPrice = 199m, EffectiveFrom = PricesEffectiveFrom },
            new PlanPrice { Id = 2, PlanTierId = PlanTierIds.Growth, MonthlyPrice = 449m, EffectiveFrom = PricesEffectiveFrom },
            new PlanPrice { Id = 3, PlanTierId = PlanTierIds.Pro, MonthlyPrice = 899m, EffectiveFrom = PricesEffectiveFrom });
    }
}

public sealed class AddOnPriceConfiguration : IEntityTypeConfiguration<AddOnPrice>
{
    public void Configure(EntityTypeBuilder<AddOnPrice> b)
    {
        b.HasIndex(x => new { x.FeatureId, x.PlanTierId, x.EffectiveFrom }).IsUnique();
        b.HasOne(x => x.Feature).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.PlanTier).WithMany().OnDelete(DeleteBehavior.Restrict);

        var id = 1;
        var prices = new[] { (PlanTierIds.Starter, 99m), (PlanTierIds.Growth, 149m), (PlanTierIds.Pro, 249m) };
        var seed = new List<AddOnPrice>();
        foreach (var featureId in new[] { FeatureIds.Inventory, FeatureIds.ProfitReports })
        {
            foreach (var (tierId, price) in prices)
            {
                seed.Add(new AddOnPrice { Id = id++, FeatureId = featureId, PlanTierId = tierId, MonthlyPrice = price, EffectiveFrom = PricesEffectiveFrom });
            }
        }

        b.HasData(seed);
    }
}

public sealed class BundleDiscountConfiguration : IEntityTypeConfiguration<BundleDiscount>
{
    public void Configure(EntityTypeBuilder<BundleDiscount> b)
    {
        b.Property(x => x.DiscountPercent).HasPrecision(9, 4);
        b.HasIndex(x => new { x.AddOnCount, x.EffectiveFrom }).IsUnique();

        b.HasData(
            new BundleDiscount { Id = 1, AddOnCount = 1, DiscountPercent = 10m, EffectiveFrom = PricesEffectiveFrom },
            new BundleDiscount { Id = 2, AddOnCount = 2, DiscountPercent = 20m, EffectiveFrom = PricesEffectiveFrom });
    }
}
