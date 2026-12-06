using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Services;

/// <summary>
/// Early-settlement rebate of unearned interest. "Remaining" installments are the future ones the customer
/// has not started paying; everything already due must be paid in full. Admin fees are earned and never rebated.
/// </summary>
public static class RebateCalculator
{
    /// <param name="method">Rebate method frozen on the contract.</param>
    /// <param name="interestMethod">Interest method of the contract.</param>
    /// <param name="totalInterest">Total interest of the whole contract.</param>
    /// <param name="totalInstallments">Number of installments in the contract (n).</param>
    /// <param name="remainingInterestParts">Interest part of each remaining installment (k = count).</param>
    public static decimal Calculate(
        RebateMethod method,
        InterestMethod interestMethod,
        decimal totalInterest,
        int totalInstallments,
        IReadOnlyCollection<decimal> remainingInterestParts)
    {
        var k = remainingInterestParts.Count;
        if (method == RebateMethod.None || k == 0 || totalInterest <= 0 || totalInstallments <= 0)
        {
            return 0m;
        }

        var unearned = remainingInterestParts.Sum();

        // Reducing balance: the interest of future rows has simply not accrued yet, so all of it is rebated.
        if (interestMethod == InterestMethod.Reducing)
        {
            return unearned;
        }

        decimal n = totalInstallments;
        var rebate = method switch
        {
            RebateMethod.Proportional => totalInterest * k / n,
            RebateMethod.RuleOf78 => totalInterest * k * (k + 1) / (n * (n + 1)),
            _ => 0m,
        };

        return Math.Min(Math.Round(rebate, 2, MidpointRounding.ToZero), unearned);
    }
}
