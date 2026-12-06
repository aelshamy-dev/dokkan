using FluentValidation;

namespace Dokkan.Application.Customers;

public sealed class SaveCustomerRequestValidator : AbstractValidator<SaveCustomerRequest>
{
    public SaveCustomerRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NationalId).Matches("^[0-9]{14}$").WithMessage("الرقم القومي لازم يكون 14 رقم.")
            .When(x => !string.IsNullOrWhiteSpace(x.NationalId));
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(20).Matches("^[0-9+ ]+$").WithMessage("رقم الموبايل غير صحيح.");
        RuleFor(x => x.Phone2).MaximumLength(20);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
        When(x => x.Guarantor is not null, () =>
        {
            RuleFor(x => x.Guarantor!.FullName).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Guarantor!.NationalId).Matches("^[0-9]{14}$").WithMessage("الرقم القومي لازم يكون 14 رقم.")
                .When(x => !string.IsNullOrWhiteSpace(x.Guarantor!.NationalId));
            RuleFor(x => x.Guarantor!.Phone).MaximumLength(20);
            RuleFor(x => x.Guarantor!.Address).MaximumLength(500);
            RuleFor(x => x.Guarantor!.Relation).MaximumLength(50);
        });
    }
}
