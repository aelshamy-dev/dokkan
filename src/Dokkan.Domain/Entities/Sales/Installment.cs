using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Sales;

public class Installment : TenantEntity
{
    public int SaleId { get; set; }
    public Sale Sale { get; set; } = null!;
    public int SeqNo { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal PrincipalPart { get; set; }
    public decimal InterestPart { get; set; }
    public decimal FeePart { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RebateAmount { get; set; }
    public InstallmentStatus Status { get; set; } = InstallmentStatus.Pending;
    public DateTime? PaidAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    /// <summary>What is still owed on this row.</summary>
    public decimal Remaining => Amount - PaidAmount - RebateAmount;
}
