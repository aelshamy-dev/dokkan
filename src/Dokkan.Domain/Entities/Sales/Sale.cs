using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Sales;

/// <summary>A sale (cash) or an installment contract. Sales are cancelled, never deleted.</summary>
public class Sale : TenantEntity
{
    public string SaleNo { get; set; } = string.Empty;
    public SaleType SaleType { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Active;
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>The template used to prefill the form (reference only; terms are frozen below).</summary>
    public int? InstallmentPlanId { get; set; }
    public DateOnly SaleDate { get; set; }
    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }

    /// <summary>SubTotal - Discount: the cash price of the goods.</summary>
    public decimal TotalPrice { get; set; }

    /// <summary>Null for cash sales.</summary>
    public SaleTerms? Terms { get; set; }

    /// <summary>Entered from an existing paper contract: schedule stored as-is, no stock impact.</summary>
    public bool IsLegacy { get; set; }
    public string? LegacyContractNo { get; set; }
    public int? ImportBatchId { get; set; }
    public string? Notes { get; set; }

    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<SaleLine> Lines { get; set; } = [];
    public List<Installment> Installments { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
}
