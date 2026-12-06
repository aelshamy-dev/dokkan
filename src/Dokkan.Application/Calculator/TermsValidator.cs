using Dokkan.Domain.Enums;
using Dokkan.Domain.Services;
using FluentValidation;

namespace Dokkan.Application.Calculator;

public sealed class TermsDtoValidator : AbstractValidator<TermsDto>
{
    public TermsDtoValidator()
    {
        RuleFor(x => x.Months).InclusiveBetween(1, InstallmentEngine.MaxMonths)
            .WithMessage($"عدد الشهور من 1 لـ {InstallmentEngine.MaxMonths}.");
        RuleFor(x => x.DownPaymentValue).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DownPaymentValue).LessThan(100).When(x => x.DownPaymentType == DownPaymentType.Percent)
            .WithMessage("المقدم لازم يكون أقل من 100%.");
        RuleFor(x => x.AnnualRate).InclusiveBetween(0, 200);
        RuleFor(x => x.FixedInterestAmount).GreaterThanOrEqualTo(0).WithMessage("قيمة الفايدة لازم تكون صفر أو أكتر.");
        RuleFor(x => x.AdminFeeValue).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AdminFeeValue).LessThan(100).When(x => x.AdminFeeType == AdminFeeType.Percent);
        RuleFor(x => x.DownPaymentType).IsInEnum();
        RuleFor(x => x.InterestMethod).IsInEnum();
        RuleFor(x => x.AdminFeeType).IsInEnum();
        RuleFor(x => x.AdminFeeTiming).IsInEnum();
        RuleFor(x => x.RebateMethod).IsInEnum();
    }
}

public sealed class QuoteRequestValidator : AbstractValidator<QuoteRequest>
{
    public QuoteRequestValidator()
    {
        RuleFor(x => x.Price).GreaterThan(0);
        RuleFor(x => x.Terms).NotNull().SetValidator(new TermsDtoValidator());
        RuleFor(x => x.Terms.DownPaymentValue).LessThan(x => x.Price)
            .When(x => x.Terms is { DownPaymentType: DownPaymentType.Fixed })
            .WithMessage("المقدم لازم يكون أقل من السعر.");
    }
}
