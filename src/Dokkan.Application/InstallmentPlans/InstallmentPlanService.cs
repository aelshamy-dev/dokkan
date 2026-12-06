using Dokkan.Application.Calculator;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain.Entities.Sales;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.InstallmentPlans;

/// <summary>A saved template. Terms.FirstDueDate is not stored (it depends on the sale date).</summary>
public sealed record InstallmentPlanDto(int Id, string Name, bool IsActive, TermsDto Terms);

public sealed record SaveInstallmentPlanRequest(string Name, bool IsActive, TermsDto Terms);

public sealed class SaveInstallmentPlanRequestValidator : AbstractValidator<SaveInstallmentPlanRequest>
{
    public SaveInstallmentPlanRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Terms).NotNull().SetValidator(new TermsDtoValidator());
    }
}

public interface IInstallmentPlanService
{
    Task<IReadOnlyList<InstallmentPlanDto>> GetPlansAsync(bool activeOnly, CancellationToken ct = default);
    Task<InstallmentPlanDto> CreatePlanAsync(SaveInstallmentPlanRequest request, CancellationToken ct = default);
    Task<InstallmentPlanDto> UpdatePlanAsync(int id, SaveInstallmentPlanRequest request, CancellationToken ct = default);
    Task DeletePlanAsync(int id, CancellationToken ct = default);
}

public sealed class InstallmentPlanService(IAppDbContext db, IValidator<SaveInstallmentPlanRequest> validator) : IInstallmentPlanService
{
    public async Task<IReadOnlyList<InstallmentPlanDto>> GetPlansAsync(bool activeOnly, CancellationToken ct = default)
    {
        var plans = await db.InstallmentPlans.AsNoTracking()
            .Where(p => !activeOnly || p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
        return [.. plans.Select(ToDto)];
    }

    public async Task<InstallmentPlanDto> CreatePlanAsync(SaveInstallmentPlanRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var plan = new InstallmentPlan();
        Apply(plan, request);
        db.InstallmentPlans.Add(plan);
        await db.SaveChangesAsync(ct);
        return ToDto(plan);
    }

    public async Task<InstallmentPlanDto> UpdatePlanAsync(int id, SaveInstallmentPlanRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var plan = await db.InstallmentPlans.FindAsync([id], ct) ?? throw new NotFoundException(nameof(InstallmentPlan), id);
        Apply(plan, request);
        await db.SaveChangesAsync(ct);
        return ToDto(plan);
    }

    public async Task DeletePlanAsync(int id, CancellationToken ct = default)
    {
        var plan = await db.InstallmentPlans.FindAsync([id], ct) ?? throw new NotFoundException(nameof(InstallmentPlan), id);
        plan.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(InstallmentPlan p, SaveInstallmentPlanRequest r)
    {
        p.Name = r.Name.Trim();
        p.IsActive = r.IsActive;
        p.DownPaymentType = r.Terms.DownPaymentType;
        p.DownPaymentValue = r.Terms.DownPaymentValue;
        p.Months = r.Terms.Months;
        p.InterestMethod = r.Terms.InterestMethod;
        p.AnnualRate = r.Terms.AnnualRate;
        p.FixedInterestAmount = r.Terms.FixedInterestAmount;
        p.AdminFeeType = r.Terms.AdminFeeType;
        p.AdminFeeValue = r.Terms.AdminFeeValue;
        p.AdminFeeTiming = r.Terms.AdminFeeTiming;
        p.RebateMethod = r.Terms.RebateMethod;
    }

    private static InstallmentPlanDto ToDto(InstallmentPlan p) => new(p.Id, p.Name, p.IsActive, new TermsDto(
        p.DownPaymentType, p.DownPaymentValue, p.Months, p.InterestMethod, p.AnnualRate,
        p.AdminFeeType, p.AdminFeeValue, p.AdminFeeTiming, p.RebateMethod, null, p.FixedInterestAmount));
}
