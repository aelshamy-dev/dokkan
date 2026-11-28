using Dokkan.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.UnitTests;

/// <summary>Pricing lives in the database; these tests pin the seed values from SCOPE.md.</summary>
public class SeedDataTests
{
    private readonly AppDbContext _db = TestDb.Create(new TestTenantContext());

    [Theory]
    [InlineData("Starter", 100, 199)]
    [InlineData("Growth", 500, 449)]
    [InlineData("Pro", 2000, 899)]
    public async Task Tier_limits_and_prices(string code, int maxCustomers, decimal price)
    {
        var tier = await _db.PlanTiers.SingleAsync(t => t.Code == code);
        Assert.Equal(maxCustomers, tier.MaxActiveCustomers);
        Assert.Equal(price, (await _db.PlanPrices.SingleAsync(p => p.PlanTierId == tier.Id)).MonthlyPrice);
    }

    [Fact]
    public async Task Enterprise_is_custom_priced_and_unlimited()
    {
        var tier = await _db.PlanTiers.SingleAsync(t => t.Code == "Enterprise");
        Assert.True(tier.IsCustomPriced);
        Assert.Null(tier.MaxActiveCustomers);
    }

    [Theory]
    [InlineData(1, 99)]
    [InlineData(2, 149)]
    [InlineData(3, 249)]
    public async Task Add_on_prices_per_tier(int tierId, decimal price)
    {
        var prices = await _db.AddOnPrices.Where(p => p.PlanTierId == tierId).ToListAsync();
        Assert.Equal(2, prices.Count);
        Assert.All(prices, p => Assert.Equal(price, p.MonthlyPrice));
    }

    [Fact]
    public async Task Bundle_discounts_are_10_and_20_percent()
    {
        var discounts = await _db.BundleDiscounts.OrderBy(d => d.AddOnCount).Select(d => d.DiscountPercent).ToListAsync();
        Assert.Equal([10m, 20m], discounts);
    }
}
