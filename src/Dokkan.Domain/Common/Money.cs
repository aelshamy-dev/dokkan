namespace Dokkan.Domain.Common;

/// <summary>Money helpers. Money is always decimal, never double.</summary>
public static class Money
{
    /// <summary>
    /// Splits <paramref name="total"/> into <paramref name="count"/> whole-EGP installments.
    /// Every installment is rounded down to a whole pound and the difference goes to the last one.
    /// Example: 16,000 / 12 = 1,333 x 11 then 1,337.
    /// </summary>
    public static IReadOnlyList<decimal> SplitIntoWholeInstallments(decimal total, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfNegative(total);

        var regular = decimal.Floor(total / count);
        var result = new decimal[count];
        for (var i = 0; i < count - 1; i++)
        {
            result[i] = regular;
        }

        result[count - 1] = total - regular * (count - 1);
        return result;
    }
}
