using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Sales;

/// <summary>A receipt. Payments are voided, never deleted.</summary>
public class Payment : TenantEntity<long>
{
    public string ReceiptNo { get; set; } = string.Empty;
    public int SaleId { get; set; }
    public Sale Sale { get; set; } = null!;
    public int? CustomerId { get; set; }
    public DateOnly PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public PaymentType PaymentType { get; set; }

    /// <summary>Early-settlement rebate granted with this payment (not cash received).</summary>
    public decimal RebateAmount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public bool IsLegacy { get; set; }
    public int? ImportBatchId { get; set; }
    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public string? Note { get; set; }

    public List<PaymentAllocation> Allocations { get; set; } = [];
}
