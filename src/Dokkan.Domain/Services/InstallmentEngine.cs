using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Services;

/// <summary>Everything the merchant chooses on the sale/calculator screen. Rates are percents (20 = 20%).</summary>
public sealed record InstallmentTerms
{
    public required decimal Price { get; init; }
    public DownPaymentType DownPaymentType { get; init; } = DownPaymentType.Fixed;
    public decimal DownPaymentValue { get; init; }
    public required int Months { get; init; }
    public InterestMethod InterestMethod { get; init; } = InterestMethod.None;
    public decimal AnnualRate { get; init; }

    /// <summary>Total interest in EGP when InterestMethod is FixedAmount.</summary>
    public decimal FixedInterestAmount { get; init; }
    public AdminFeeType AdminFeeType { get; init; } = AdminFeeType.None;
    public decimal AdminFeeValue { get; init; }
    public AdminFeeTiming AdminFeeTiming { get; init; } = AdminFeeTiming.Upfront;
    public RebateMethod RebateMethod { get; init; } = RebateMethod.Proportional;

    /// <summary>Due date of installment 1; the rest follow monthly.</summary>
    public required DateOnly FirstDueDate { get; init; }
}

/// <summary>One row of the schedule. Amount = PrincipalPart + InterestPart + FeePart.</summary>
public sealed record ScheduleRow(int SeqNo, DateOnly DueDate, decimal Amount, decimal PrincipalPart, decimal InterestPart, decimal FeePart);

public sealed record InstallmentQuote(
    decimal Price,
    decimal DownPaymentAmount,
    decimal FinancedAmount,
    decimal InterestAmount,
    decimal AdminFeeAmount,
    decimal UpfrontFeeAmount,

    /// <summary>Paid at signing: down payment + upfront admin fee.</summary>
    decimal DueAtSigning,

    /// <summary>The regular monthly amount (whole EGP). The last row may differ.</summary>
    decimal InstallmentAmount,
    decimal LastInstallmentAmount,

    /// <summary>Everything the customer pays: price + interest + admin fee.</summary>
    decimal TotalPayable,
    IReadOnlyList<ScheduleRow> Schedule);

/// <summary>
/// Pure installment calculator (decimal only, no I/O). Used by the calculator, the sale screen and tests.
/// Rule: every installment is a whole EGP amount, rounded down; the difference goes into the last installment.
/// </summary>
public static class InstallmentEngine
{
    public const int MaxMonths = 120;

    public static InstallmentQuote Calculate(InstallmentTerms terms)
    {
        Validate(terms);

        var n = terms.Months;
        var down = terms.DownPaymentType == DownPaymentType.Percent
            ? Round2(terms.Price * terms.DownPaymentValue / 100m)
            : terms.DownPaymentValue;
        var financed = terms.Price - down;

        var fee = terms.AdminFeeType switch
        {
            AdminFeeType.Fixed => terms.AdminFeeValue,
            AdminFeeType.Percent => Round2(financed * terms.AdminFeeValue / 100m),
            _ => 0m,
        };
        var spreadFee = terms.AdminFeeTiming == AdminFeeTiming.Spread ? fee : 0m;
        var upfrontFee = fee - spreadFee;

        var rows = terms.InterestMethod == InterestMethod.Reducing && terms.AnnualRate > 0
            ? ReducingSchedule(financed, terms.AnnualRate, n, spreadFee, terms.FirstDueDate)
            : EqualSchedule(financed, FlatInterest(terms, financed), n, spreadFee, terms.FirstDueDate);

        var interest = rows.Sum(r => r.InterestPart);
        return new InstallmentQuote(
            Price: terms.Price,
            DownPaymentAmount: down,
            FinancedAmount: financed,
            InterestAmount: interest,
            AdminFeeAmount: fee,
            UpfrontFeeAmount: upfrontFee,
            DueAtSigning: down + upfrontFee,
            InstallmentAmount: rows[0].Amount,
            LastInstallmentAmount: rows[^1].Amount,
            TotalPayable: terms.Price + interest + fee,
            Schedule: rows);
    }

    private static decimal FlatInterest(InstallmentTerms terms, decimal financed) => terms.InterestMethod switch
    {
        InterestMethod.Flat => Round2(financed * terms.AnnualRate / 100m * terms.Months / 12m),
        InterestMethod.FixedAmount => terms.FixedInterestAmount,
        _ => 0m,
    };

    /// <summary>No interest or flat: total is fixed, split into whole-EGP rows.</summary>
    private static List<ScheduleRow> EqualSchedule(decimal financed, decimal interest, int n, decimal fee, DateOnly firstDue)
    {
        var total = financed + interest + fee;
        var regular = decimal.Floor(total / n);
        var interestEach = Round2(interest / n);
        var feeEach = Round2(fee / n);

        var rows = new List<ScheduleRow>(n);
        decimal interestSoFar = 0, feeSoFar = 0;
        for (var i = 1; i <= n; i++)
        {
            var last = i == n;
            var amount = last ? total - regular * (n - 1) : regular;
            var interestPart = last ? interest - interestSoFar : interestEach;
            var feePart = last ? fee - feeSoFar : feeEach;
            interestSoFar += interestPart;
            feeSoFar += feePart;
            rows.Add(new ScheduleRow(i, firstDue.AddMonths(i - 1), amount, amount - interestPart - feePart, interestPart, feePart));
        }

        return rows;
    }

    /// <summary>Reducing balance (annuity). Each row's interest is charged on the balance still owed.</summary>
    private static List<ScheduleRow> ReducingSchedule(decimal financed, decimal annualRate, int n, decimal fee, DateOnly firstDue)
    {
        var r = annualRate / 100m / 12m;
        var annuity = financed * r / (1m - 1m / Pow(1m + r, n));
        var regular = decimal.Floor(annuity + fee / n);
        var feeEach = Round2(fee / n);

        var rows = new List<ScheduleRow>(n);
        var balance = financed;
        decimal feeSoFar = 0;
        for (var i = 1; i <= n; i++)
        {
            var last = i == n;
            var interestPart = Round2(balance * r);
            var feePart = last ? fee - feeSoFar : feeEach;
            var principalPart = last ? balance : regular - interestPart - feePart;
            feeSoFar += feePart;
            balance -= principalPart;
            rows.Add(new ScheduleRow(i, firstDue.AddMonths(i - 1), principalPart + interestPart + feePart, principalPart, interestPart, feePart));
        }

        return rows;
    }

    private static decimal Pow(decimal value, int power)
    {
        var result = 1m;
        for (var i = 0; i < power; i++)
        {
            result *= value;
        }

        return result;
    }

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static void Validate(InstallmentTerms t)
    {
        if (t.Price <= 0) throw new ArgumentOutOfRangeException(nameof(t.Price), "Price must be positive.");
        if (t.Months is < 1 or > MaxMonths) throw new ArgumentOutOfRangeException(nameof(t.Months), $"Months must be 1 to {MaxMonths}.");
        if (t.DownPaymentValue < 0) throw new ArgumentOutOfRangeException(nameof(t.DownPaymentValue));
        if (t.DownPaymentType == DownPaymentType.Percent && t.DownPaymentValue >= 100) throw new ArgumentOutOfRangeException(nameof(t.DownPaymentValue), "Down payment must be under 100%.");
        if (t.DownPaymentType == DownPaymentType.Fixed && t.DownPaymentValue >= t.Price) throw new ArgumentOutOfRangeException(nameof(t.DownPaymentValue), "Down payment must be less than the price.");
        if (t.AnnualRate < 0) throw new ArgumentOutOfRangeException(nameof(t.AnnualRate));
        if (t.FixedInterestAmount < 0) throw new ArgumentOutOfRangeException(nameof(t.FixedInterestAmount));
        if (t.AdminFeeValue < 0) throw new ArgumentOutOfRangeException(nameof(t.AdminFeeValue));
    }
}
