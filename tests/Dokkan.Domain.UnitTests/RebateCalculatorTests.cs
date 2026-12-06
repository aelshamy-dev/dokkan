using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;

namespace Dokkan.Domain.UnitTests;

/// <summary>One test per early-settlement rebate method (SCOPE.md).</summary>
public class RebateCalculatorTests
{
    // Flat 20%: 16,000 financed, 3,200 interest over 12 months. Settle with 8 installments still in the future.
    private static readonly InstallmentQuote Flat = InstallmentEngine.Calculate(new InstallmentTerms
    {
        Price = 20_000m,
        DownPaymentType = DownPaymentType.Percent,
        DownPaymentValue = 20m,
        Months = 12,
        InterestMethod = InterestMethod.Flat,
        AnnualRate = 20m,
        FirstDueDate = new DateOnly(2027, 1, 1),
    });

    private static decimal[] RemainingInterest(InstallmentQuote q, int k) => [.. q.Schedule.TakeLast(k).Select(r => r.InterestPart)];

    [Fact]
    public void Proportional_rebates_k_over_n_of_interest()
    {
        var rebate = RebateCalculator.Calculate(RebateMethod.Proportional, InterestMethod.Flat, 3_200m, 12, RemainingInterest(Flat, 8));

        // 3,200 x 8 / 12 = 2,133.33, capped at the interest still in those rows (2,133.32: the last row absorbs rounding).
        Assert.Equal(2_133.32m, rebate);
    }

    [Fact]
    public void Rule_of_78_rebates_less_than_proportional()
    {
        var rebate = RebateCalculator.Calculate(RebateMethod.RuleOf78, InterestMethod.Flat, 3_200m, 12, RemainingInterest(Flat, 8));

        // 3,200 x (8 x 9) / (12 x 13) = 1,476.92
        Assert.Equal(1_476.92m, rebate);
    }

    [Fact]
    public void None_rebates_nothing() =>
        Assert.Equal(0m, RebateCalculator.Calculate(RebateMethod.None, InterestMethod.Flat, 3_200m, 12, RemainingInterest(Flat, 8)));

    [Fact]
    public void Reducing_balance_rebates_all_unearned_interest()
    {
        var reducing = InstallmentEngine.Calculate(new InstallmentTerms
        {
            Price = 20_000m,
            DownPaymentType = DownPaymentType.Percent,
            DownPaymentValue = 20m,
            Months = 12,
            InterestMethod = InterestMethod.Reducing,
            AnnualRate = 20m,
            FirstDueDate = new DateOnly(2027, 1, 1),
        });
        var remaining = RemainingInterest(reducing, 8);

        var rebate = RebateCalculator.Calculate(RebateMethod.Proportional, InterestMethod.Reducing, reducing.InterestAmount, 12, remaining);

        Assert.Equal(remaining.Sum(), rebate);
    }

    [Fact]
    public void No_interest_means_no_rebate() =>
        Assert.Equal(0m, RebateCalculator.Calculate(RebateMethod.Proportional, InterestMethod.None, 0m, 12, [0m, 0m]));

    [Fact]
    public void Nothing_remaining_means_no_rebate() =>
        Assert.Equal(0m, RebateCalculator.Calculate(RebateMethod.RuleOf78, InterestMethod.Flat, 3_200m, 12, []));
}
