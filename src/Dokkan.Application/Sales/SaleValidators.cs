using Dokkan.Application.Calculator;
using Dokkan.Domain.Enums;
using FluentValidation;

namespace Dokkan.Application.Sales;

public sealed class CreateSaleRequestValidator : AbstractValidator<CreateSaleRequest>
{
    public CreateSaleRequestValidator()
    {
        RuleFor(x => x.SaleType).IsInEnum();
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("لازم تختار منتج واحد على الأقل.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.Quantity).GreaterThan(0);
            line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0).When(l => l.UnitPrice.HasValue);
        });
        RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Notes).MaximumLength(1000);

        When(x => x.SaleType == SaleType.Installment, () =>
        {
            RuleFor(x => x.CustomerId).NotNull().WithMessage("البيع بالتقسيط محتاج عميل.");
            RuleFor(x => x.Terms).NotNull().WithMessage("اختار شروط التقسيط.").SetValidator(new TermsDtoValidator()!);
        });
    }
}

public sealed class CancelSaleRequestValidator : AbstractValidator<CancelSaleRequest>
{
    public CancelSaleRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public sealed class CreateLegacyContractRequestValidator : AbstractValidator<CreateLegacyContractRequest>
{
    public CreateLegacyContractRequestValidator()
    {
        RuleFor(x => x.LegacyContractNo).NotEmpty().MaximumLength(50);
        RuleFor(x => x.ItemDescription).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TotalPrice).GreaterThan(0);
        RuleFor(x => x.DownPayment).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Schedule).NotEmpty().WithMessage("لازم تدخل جدول الأقساط.");
        RuleForEach(x => x.Schedule).ChildRules(r => r.RuleFor(x => x.Amount).GreaterThan(0));
        RuleForEach(x => x.Payments).ChildRules(r => r.RuleFor(x => x.Amount).GreaterThan(0));
        RuleFor(x => x).Must(x => x.Payments.Sum(p => p.Amount) <= x.Schedule.Sum(s => s.Amount))
            .WithName("Payments").WithMessage("المدفوع أكبر من إجمالي الأقساط.");
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}
