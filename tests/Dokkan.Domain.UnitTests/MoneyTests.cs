using Dokkan.Domain.Common;

namespace Dokkan.Domain.UnitTests;

public class MoneyTests
{
    [Fact]
    public void Split_16000_over_12_gives_1333_x11_then_1337()
    {
        var parts = Money.SplitIntoWholeInstallments(16_000m, 12);

        Assert.Equal(12, parts.Count);
        Assert.All(parts.Take(11), p => Assert.Equal(1_333m, p));
        Assert.Equal(1_337m, parts[^1]);
        Assert.Equal(16_000m, parts.Sum());
    }

    [Theory]
    [InlineData(19_200, 12)]
    [InlineData(1_000, 3)]
    [InlineData(999.50, 4)]
    [InlineData(5, 1)]
    public void Split_always_sums_to_total_and_only_last_has_fraction(decimal total, int count)
    {
        var parts = Money.SplitIntoWholeInstallments(total, count);

        Assert.Equal(total, parts.Sum());
        Assert.All(parts.Take(count - 1), p => Assert.Equal(decimal.Floor(p), p));
    }

    [Fact]
    public void Split_rejects_zero_count() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.SplitIntoWholeInstallments(100m, 0));
}
