using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;

namespace Dokkan.Application.Calculator;

/// <summary>Installment terms as typed on the calculator / sale screen. Rates are percents.</summary>
public sealed record TermsDto(
    DownPaymentType DownPaymentType,
    decimal DownPaymentValue,
    int Months,
    InterestMethod InterestMethod,
    decimal AnnualRate,
    AdminFeeType AdminFeeType,
    decimal AdminFeeValue,
    AdminFeeTiming AdminFeeTiming,
    RebateMethod RebateMethod,
    DateOnly? FirstDueDate,

    /// <summary>Total interest in EGP when InterestMethod is FixedAmount.</summary>
    decimal FixedInterestAmount = 0);

public sealed record QuoteRequest(decimal Price, TermsDto Terms);

public sealed record ScheduleRowDto(int SeqNo, DateOnly DueDate, decimal Amount, decimal PrincipalPart, decimal InterestPart, decimal FeePart);

public sealed record QuoteDto(
    decimal Price,
    decimal DownPaymentAmount,
    decimal FinancedAmount,
    decimal InterestAmount,
    decimal AdminFeeAmount,
    decimal UpfrontFeeAmount,
    decimal DueAtSigning,
    decimal InstallmentAmount,
    decimal LastInstallmentAmount,
    decimal TotalPayable,
    IReadOnlyList<ScheduleRowDto> Schedule)
{
    public static QuoteDto From(InstallmentQuote q) => new(
        q.Price, q.DownPaymentAmount, q.FinancedAmount, q.InterestAmount, q.AdminFeeAmount, q.UpfrontFeeAmount,
        q.DueAtSigning, q.InstallmentAmount, q.LastInstallmentAmount, q.TotalPayable,
        [.. q.Schedule.Select(r => new ScheduleRowDto(r.SeqNo, r.DueDate, r.Amount, r.PrincipalPart, r.InterestPart, r.FeePart))]);
}
