using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Sales;

/// <summary>How much of a payment went to which installment, split into principal / interest / fee (feeds "profit realized").</summary>
public class PaymentAllocation : TenantEntity<long>
{
    public long PaymentId { get; set; }
    public int InstallmentId { get; set; }
    public Installment Installment { get; set; } = null!;
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal FeeAmount { get; set; }
    public decimal RebateAmount { get; set; }
}
