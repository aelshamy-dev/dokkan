using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Sales;

/// <summary>Optional saved terms that prefill the sale form. Every field stays editable on the sale.</summary>
public class InstallmentPlan : TenantEntity, ISoftDelete
{
    public string Name { get; set; } = string.Empty;
    public DownPaymentType DownPaymentType { get; set; } = DownPaymentType.Percent;
    public decimal DownPaymentValue { get; set; }
    public int Months { get; set; }
    public InterestMethod InterestMethod { get; set; } = InterestMethod.None;
    public decimal AnnualRate { get; set; }

    /// <summary>Total interest in EGP when InterestMethod is FixedAmount.</summary>
    public decimal FixedInterestAmount { get; set; }
    public AdminFeeType AdminFeeType { get; set; } = AdminFeeType.None;
    public decimal AdminFeeValue { get; set; }
    public AdminFeeTiming AdminFeeTiming { get; set; } = AdminFeeTiming.Upfront;
    public RebateMethod RebateMethod { get; set; } = RebateMethod.Proportional;
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
}
