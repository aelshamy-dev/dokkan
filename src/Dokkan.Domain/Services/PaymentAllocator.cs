using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Services;

/// <summary>How one payment touched one installment.</summary>
public sealed record AllocationPart(Installment Installment, decimal Paid, decimal Principal, decimal Interest, decimal Fee, decimal Rebate);

public sealed record SettlementQuote(
    DateOnly SettlementDate,

    /// <summary>Everything still owed before the rebate.</summary>
    decimal Outstanding,
    decimal Rebate,

    /// <summary>Outstanding - Rebate: what the customer pays now to close the contract.</summary>
    decimal AmountDue,
    int RemainingInstallments,
    IReadOnlyDictionary<int, decimal> RebateBySeqNo);

/// <summary>
/// Applies payments to a contract's schedule (oldest installment first) and computes early settlement.
/// Mutates the Installment entities passed in; the caller saves them.
/// </summary>
public static class PaymentAllocator
{
    /// <summary>Applies <paramref name="amount"/> to the open installments, oldest first. Partial payments are allowed.</summary>
    /// <exception cref="InvalidOperationException">Amount is not positive or exceeds what is owed.</exception>
    public static IReadOnlyList<AllocationPart> Apply(IEnumerable<Installment> installments, decimal amount, DateTime paidAtUtc)
    {
        if (amount <= 0) throw new InvalidOperationException("Payment amount must be positive.");

        var open = installments.Where(i => i.Remaining > 0).OrderBy(i => i.SeqNo).ToList();
        var owed = open.Sum(i => i.Remaining);
        if (amount > owed) throw new InvalidOperationException($"Payment {amount} exceeds the amount owed {owed}.");

        var parts = new List<AllocationPart>();
        var left = amount;
        foreach (var inst in open)
        {
            if (left <= 0) break;

            var pay = Math.Min(left, inst.Remaining);
            left -= pay;
            parts.Add(Split(inst, pay, 0m));
            inst.PaidAmount += pay;
            UpdateStatus(inst, paidAtUtc, InstallmentStatus.Paid);
        }

        return parts;
    }

    /// <summary>
    /// Early-settlement figures. Installments due on or before the settlement date must be paid in full;
    /// future installments not yet touched are "remaining" and their unearned interest is rebated.
    /// </summary>
    public static SettlementQuote QuoteSettlement(Sale sale, DateOnly settlementDate)
    {
        var terms = sale.Terms ?? throw new InvalidOperationException("Only installment contracts can be settled early.");
        var rows = sale.Installments.OrderBy(i => i.SeqNo).ToList();
        var remaining = rows.Where(i => i.DueDate > settlementDate && i.PaidAmount == 0 && i.RebateAmount == 0).ToList();

        var rebate = RebateCalculator.Calculate(
            terms.RebateMethod,
            terms.InterestMethod,
            rows.Sum(i => i.InterestPart),
            rows.Count,
            [.. remaining.Select(i => i.InterestPart)]);

        var outstanding = rows.Sum(i => i.Remaining);
        return new SettlementQuote(settlementDate, outstanding, rebate, outstanding - rebate, remaining.Count, SpreadRebate(remaining, rebate));
    }

    /// <summary>Closes every open installment: applies the rebate rows, then the cash.</summary>
    public static IReadOnlyList<AllocationPart> Settle(Sale sale, SettlementQuote quote, DateTime paidAtUtc)
    {
        var parts = new List<AllocationPart>();
        foreach (var inst in sale.Installments.Where(i => i.Remaining > 0).OrderBy(i => i.SeqNo))
        {
            var rebate = quote.RebateBySeqNo.GetValueOrDefault(inst.SeqNo);
            var pay = inst.Remaining - rebate;
            parts.Add(Split(inst, pay, rebate));
            inst.PaidAmount += pay;
            inst.RebateAmount += rebate;
            UpdateStatus(inst, paidAtUtc, InstallmentStatus.Settled);
        }

        return parts;
    }

    /// <summary>Undoes one allocation (voided payment).</summary>
    public static void Reverse(Installment inst, decimal paid, decimal rebate)
    {
        inst.PaidAmount -= paid;
        inst.RebateAmount -= rebate;
        inst.Status = inst.PaidAmount + inst.RebateAmount <= 0 ? InstallmentStatus.Pending : InstallmentStatus.Partial;
        inst.PaidAt = null;
    }

    /// <summary>Rebate split over the remaining rows in proportion to their interest; the last row takes the rounding.</summary>
    private static Dictionary<int, decimal> SpreadRebate(List<Installment> remaining, decimal rebate)
    {
        var result = new Dictionary<int, decimal>();
        var interest = remaining.Sum(i => i.InterestPart);
        if (rebate <= 0 || interest <= 0) return result;

        decimal given = 0;
        for (var idx = 0; idx < remaining.Count; idx++)
        {
            var inst = remaining[idx];
            var share = idx == remaining.Count - 1
                ? rebate - given
                : Math.Min(inst.InterestPart, Math.Round(rebate * inst.InterestPart / interest, 2, MidpointRounding.ToZero));
            given += share;
            result[inst.SeqNo] = share;
        }

        return result;
    }

    /// <summary>Splits cash paid on a row into principal / interest / fee in proportion to the row's parts.</summary>
    private static AllocationPart Split(Installment inst, decimal pay, decimal rebate)
    {
        if (inst.Amount == 0) return new AllocationPart(inst, pay, pay, 0, 0, rebate);

        // Rebate reduces interest only; the remaining interest share of the cash is what is left of it.
        var interestBase = Math.Max(0, inst.InterestPart - rebate);
        var cashBase = inst.Amount - rebate;
        var interest = cashBase == 0 ? 0 : Math.Round(pay * interestBase / cashBase, 2, MidpointRounding.AwayFromZero);
        var fee = cashBase == 0 ? 0 : Math.Round(pay * inst.FeePart / cashBase, 2, MidpointRounding.AwayFromZero);
        return new AllocationPart(inst, pay, pay - interest - fee, interest, fee, rebate);
    }

    private static void UpdateStatus(Installment inst, DateTime paidAtUtc, InstallmentStatus closedStatus)
    {
        if (inst.Remaining <= 0)
        {
            inst.Status = inst.RebateAmount > 0 ? InstallmentStatus.Settled : closedStatus;
            inst.PaidAt = paidAtUtc;
        }
        else
        {
            inst.Status = InstallmentStatus.Partial;
        }
    }
}
