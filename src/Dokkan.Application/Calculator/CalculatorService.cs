using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;
using FluentValidation;

namespace Dokkan.Application.Calculator;

/// <summary>Estimate only: runs the engine and saves nothing.</summary>
public interface ICalculatorService
{
    Task<QuoteDto> QuoteAsync(QuoteRequest request, CancellationToken ct = default);
}

public sealed class CalculatorService(IClock clock, IValidator<QuoteRequest> validator) : ICalculatorService
{
    public async Task<QuoteDto> QuoteAsync(QuoteRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        return QuoteDto.From(InstallmentEngine.Calculate(ToEngineTerms(request.Price, request.Terms, clock.Today)));
    }

    /// <summary>First due date defaults to one month after <paramref name="saleDate"/>.</summary>
    public static InstallmentTerms ToEngineTerms(decimal price, TermsDto t, DateOnly saleDate) => new()
    {
        Price = price,
        DownPaymentType = t.DownPaymentType,
        DownPaymentValue = t.DownPaymentValue,
        Months = t.Months,
        InterestMethod = t.InterestMethod,
        AnnualRate = t.InterestMethod is InterestMethod.Flat or InterestMethod.Reducing ? t.AnnualRate : 0,
        FixedInterestAmount = t.InterestMethod == InterestMethod.FixedAmount ? t.FixedInterestAmount : 0,
        AdminFeeType = t.AdminFeeType,
        AdminFeeValue = t.AdminFeeValue,
        AdminFeeTiming = t.AdminFeeTiming,
        RebateMethod = t.RebateMethod,
        FirstDueDate = t.FirstDueDate ?? saleDate.AddMonths(1),
    };
}
