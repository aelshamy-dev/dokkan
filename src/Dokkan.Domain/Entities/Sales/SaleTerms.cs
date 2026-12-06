using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Sales;

/// <summary>
/// Installment terms frozen on the contract at signing (owned type, stored in the Sales table).
/// Never recalculated afterwards, even if the plan template or prices change.
/// </summary>
public class SaleTerms
{
    public DownPaymentType DownPaymentType { get; set; }
    public decimal DownPaymentValue { get; set; }
    public decimal DownPaymentAmount { get; set; }
    public int Months { get; set; }
    public InterestMethod InterestMethod { get; set; }
    public decimal AnnualRate { get; set; }

    /// <summary>Total interest in EGP when InterestMethod is FixedAmount.</summary>
    public decimal FixedInterestAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public AdminFeeType AdminFeeType { get; set; }
    public decimal AdminFeeValue { get; set; }
    public AdminFeeTiming AdminFeeTiming { get; set; }
    public decimal AdminFeeAmount { get; set; }
    public RebateMethod RebateMethod { get; set; }
    public decimal FinancedAmount { get; set; }
    public decimal InstallmentAmount { get; set; }
    public decimal TotalPayable { get; set; }
    public DateOnly FirstDueDate { get; set; }
}
