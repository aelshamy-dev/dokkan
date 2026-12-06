using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;

namespace Dokkan.Domain.UnitTests;

/// <summary>The "must pass" table from SCOPE.md: price 20,000, 20% down, 16,000 financed, 12 months.</summary>
public class InstallmentEngineTests
{
    private static readonly DateOnly FirstDue = new(2027, 1, 1);

    private static InstallmentTerms Base(InterestMethod method = InterestMethod.None, decimal rate = 0) => new()
    {
        Price = 20_000m,
        DownPaymentType = DownPaymentType.Percent,
        DownPaymentValue = 20m,
        Months = 12,
        InterestMethod = method,
        AnnualRate = rate,
        FirstDueDate = FirstDue,
    };

    [Fact]
    public void Down_payment_percent_and_financed_amount()
    {
        var q = InstallmentEngine.Calculate(Base());
        Assert.Equal(4_000m, q.DownPaymentAmount);
        Assert.Equal(16_000m, q.FinancedAmount);
    }

    [Fact]
    public void No_interest_gives_1333_x11_then_1337()
    {
        var q = InstallmentEngine.Calculate(Base());

        Assert.Equal(0m, q.InterestAmount);
        Assert.Equal(12, q.Schedule.Count);
        Assert.All(q.Schedule.Take(11), r => Assert.Equal(1_333m, r.Amount));
        Assert.Equal(1_337m, q.Schedule[^1].Amount);
        Assert.Equal(16_000m, q.Schedule.Sum(r => r.Amount));
        Assert.Equal(20_000m, q.TotalPayable);
    }

    [Fact]
    public void Flat_20_percent_gives_1600_and_3200_interest()
    {
        var q = InstallmentEngine.Calculate(Base(InterestMethod.Flat, 20m));

        Assert.Equal(3_200m, q.InterestAmount);
        Assert.All(q.Schedule, r => Assert.Equal(1_600m, r.Amount));
        Assert.Equal(19_200m, q.Schedule.Sum(r => r.Amount));
        Assert.Equal(16_000m, q.Schedule.Sum(r => r.PrincipalPart));
        Assert.Equal(3_200m, q.Schedule.Sum(r => r.InterestPart));
    }

    [Fact]
    public void Reducing_20_percent_gives_about_1482_and_1785_interest()
    {
        var q = InstallmentEngine.Calculate(Base(InterestMethod.Reducing, 20m));

        Assert.Equal(1_482m, q.InstallmentAmount);
        Assert.InRange(q.InterestAmount, 1_784m, 1_787m);
        Assert.Equal(16_000m, q.Schedule.Sum(r => r.PrincipalPart));
        Assert.All(q.Schedule.Take(11), r => Assert.Equal(1_482m, r.Amount));

        // Interest falls as the balance falls.
        Assert.True(q.Schedule[0].InterestPart > q.Schedule[^1].InterestPart);
        Assert.Equal(266.67m, q.Schedule[0].InterestPart);
    }

    [Fact]
    public void Fixed_amount_interest_of_2400_is_spread_equally_with_rounding_in_last_row()
    {
        var q = InstallmentEngine.Calculate(Base(InterestMethod.FixedAmount) with { FixedInterestAmount = 2_400m });

        Assert.Equal(2_400m, q.InterestAmount);
        Assert.All(q.Schedule.Take(11), r => Assert.Equal(1_533m, r.Amount));
        Assert.Equal(1_537m, q.Schedule[^1].Amount);
        Assert.Equal(18_400m, q.Schedule.Sum(r => r.Amount));
        Assert.All(q.Schedule, r => Assert.Equal(200m, r.InterestPart));
        Assert.Equal(16_000m, q.Schedule.Sum(r => r.PrincipalPart));
        Assert.Equal(22_400m, q.TotalPayable);
    }

    [Fact]
    public void Fixed_amount_ignores_the_annual_rate()
    {
        var q = InstallmentEngine.Calculate(Base(InterestMethod.FixedAmount, rate: 50m) with { FixedInterestAmount = 1_200m });
        Assert.Equal(1_200m, q.InterestAmount);
    }

    [Fact]
    public void Fixed_amount_rebates_like_flat_interest()
    {
        var q = InstallmentEngine.Calculate(Base(InterestMethod.FixedAmount) with { FixedInterestAmount = 2_400m });
        var remaining = q.Schedule.TakeLast(6).Select(r => r.InterestPart).ToArray();

        Assert.Equal(1_200m, RebateCalculator.Calculate(RebateMethod.Proportional, InterestMethod.FixedAmount, 2_400m, 12, remaining));
    }

    [Fact]
    public void Negative_fixed_interest_throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InstallmentEngine.Calculate(Base(InterestMethod.FixedAmount) with { FixedInterestAmount = -1m }));

    [Fact]
    public void Every_row_adds_up_and_all_but_last_are_whole_pounds()
    {
        foreach (var method in new[] { InterestMethod.None, InterestMethod.Flat, InterestMethod.Reducing, InterestMethod.FixedAmount })
        {
            var q = InstallmentEngine.Calculate(Base(method, 20m) with { FixedInterestAmount = 1_000m, AdminFeeType = AdminFeeType.Percent, AdminFeeValue = 2m, AdminFeeTiming = AdminFeeTiming.Spread });
            Assert.All(q.Schedule, r => Assert.Equal(r.Amount, r.PrincipalPart + r.InterestPart + r.FeePart));
            Assert.All(q.Schedule.SkipLast(1), r => Assert.Equal(decimal.Floor(r.Amount), r.Amount));
            Assert.Equal(q.FinancedAmount + q.InterestAmount + q.AdminFeeAmount, q.Schedule.Sum(r => r.Amount));
        }
    }

    [Fact]
    public void Admin_fee_2_percent_upfront_is_320_due_at_signing()
    {
        var q = InstallmentEngine.Calculate(Base() with { AdminFeeType = AdminFeeType.Percent, AdminFeeValue = 2m, AdminFeeTiming = AdminFeeTiming.Upfront });

        Assert.Equal(320m, q.AdminFeeAmount);
        Assert.Equal(320m, q.UpfrontFeeAmount);
        Assert.Equal(4_320m, q.DueAtSigning);
        Assert.All(q.Schedule, r => Assert.Equal(0m, r.FeePart));
        Assert.Equal(20_320m, q.TotalPayable);
    }

    [Fact]
    public void Admin_fee_2_percent_spread_is_about_26_67_per_month()
    {
        var q = InstallmentEngine.Calculate(Base() with { AdminFeeType = AdminFeeType.Percent, AdminFeeValue = 2m, AdminFeeTiming = AdminFeeTiming.Spread });

        Assert.Equal(320m, q.AdminFeeAmount);
        Assert.Equal(0m, q.UpfrontFeeAmount);
        Assert.Equal(4_000m, q.DueAtSigning);
        Assert.All(q.Schedule.SkipLast(1), r => Assert.Equal(26.67m, r.FeePart));
        Assert.Equal(320m, q.Schedule.Sum(r => r.FeePart));
        Assert.Equal(1_360m, q.InstallmentAmount); // 16,320 / 12
    }

    [Fact]
    public void Fixed_down_payment_and_fixed_fee()
    {
        var q = InstallmentEngine.Calculate(Base() with { DownPaymentType = DownPaymentType.Fixed, DownPaymentValue = 5_000m, AdminFeeType = AdminFeeType.Fixed, AdminFeeValue = 150m });

        Assert.Equal(15_000m, q.FinancedAmount);
        Assert.Equal(150m, q.AdminFeeAmount);
        Assert.Equal(1_250m, q.InstallmentAmount);
    }

    [Fact]
    public void Due_dates_are_monthly_from_first_due_date()
    {
        var q = InstallmentEngine.Calculate(Base());
        Assert.Equal(FirstDue, q.Schedule[0].DueDate);
        Assert.Equal(FirstDue.AddMonths(11), q.Schedule[^1].DueDate);
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(1000, 0)]
    [InlineData(1000, 121)]
    public void Invalid_terms_throw(decimal price, int months) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InstallmentEngine.Calculate(Base() with { Price = price, Months = months }));

    [Fact]
    public void Down_payment_of_100_percent_throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallmentEngine.Calculate(Base() with { DownPaymentValue = 100m }));
}
