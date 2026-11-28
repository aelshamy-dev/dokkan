using Dokkan.Application.Features;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Platform;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.UnitTests;

public class TenantIsolationTests
{
    private readonly TestTenantContext _tenant = new();
    private readonly AppDbContext _db;
    private readonly int _tenantA;
    private readonly int _tenantB;

    public TenantIsolationTests()
    {
        _db = TestDb.Create(_tenant);
        var a = new Tenant { Name = "A" };
        var b = new Tenant { Name = "B" };
        _db.Tenants.AddRange(a, b);
        _db.SaveChanges();
        _tenantA = a.Id;
        _tenantB = b.Id;

        // Tenant A has Inventory on; tenant B has Profit & Reports on.
        _db.TenantFeatures.AddRange(
            new TenantFeature { TenantId = _tenantA, FeatureId = SeedData.FeatureIds.Inventory, IsEnabled = true },
            new TenantFeature { TenantId = _tenantB, FeatureId = SeedData.FeatureIds.ProfitReports, IsEnabled = true });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Each_tenant_sees_only_its_own_rows()
    {
        _tenant.TenantId = _tenantA;
        Assert.All(await _db.TenantFeatures.ToListAsync(), tf => Assert.Equal(_tenantA, tf.TenantId));

        _tenant.TenantId = _tenantB;
        Assert.All(await _db.TenantFeatures.ToListAsync(), tf => Assert.Equal(_tenantB, tf.TenantId));
    }

    [Fact]
    public async Task No_tenant_sees_nothing_unless_filters_are_ignored()
    {
        _tenant.TenantId = null;
        Assert.Empty(await _db.TenantFeatures.ToListAsync());
        Assert.Equal(2, await _db.TenantFeatures.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync());
    }

    [Fact]
    public async Task FeatureService_reports_flags_of_current_tenant_only()
    {
        var service = new FeatureService(_db);

        _tenant.TenantId = _tenantA;
        Assert.True(await service.IsEnabledAsync(FeatureCodes.Inventory));
        Assert.False(await service.IsEnabledAsync(FeatureCodes.ProfitReports));

        var mine = await service.GetMyFeaturesAsync();
        Assert.Equal(2, mine.Count);
        Assert.True(mine.Single(f => f.Code == FeatureCodes.Inventory).IsEnabled);
        Assert.False(mine.Single(f => f.Code == FeatureCodes.ProfitReports).IsEnabled);
    }

    [Fact]
    public async Task New_rows_are_stamped_with_current_tenant()
    {
        _tenant.TenantId = _tenantA;
        _db.TenantSequences.Add(new TenantSequence { Name = SequenceNames.Sale });
        await _db.SaveChangesAsync();

        var row = await _db.TenantSequences.SingleAsync();
        Assert.Equal(_tenantA, row.TenantId);
    }

    [Fact]
    public async Task Cannot_insert_a_row_for_another_tenant()
    {
        _tenant.TenantId = _tenantA;
        _db.TenantSequences.Add(new TenantSequence { TenantId = _tenantB, Name = SequenceNames.Sale });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Cannot_change_TenantId_of_existing_row()
    {
        _tenant.TenantId = _tenantA;
        var row = await _db.TenantFeatures.SingleAsync();
        row.TenantId = _tenantB;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Audit_columns_are_filled()
    {
        _tenant.TenantId = _tenantA;
        var row = await _db.TenantFeatures.SingleAsync();
        Assert.Equal("test-user", row.CreatedBy);
        Assert.NotEqual(default, row.CreatedAt);
    }
}
