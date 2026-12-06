using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Tenancy;

/// <summary>One row per tenant with the merchant's own preferences. Key = TenantId.</summary>
public class TenantSettings : IAuditable, ITenantOwned
{
    public int TenantId { get; set; }
    public InsufficientStockMode InsufficientStockMode { get; set; } = InsufficientStockMode.Warn;
    public RebateMethod DefaultRebateMethod { get; set; } = RebateMethod.Proportional;
    public string? ContractPrefix { get; set; }
    public string? ReceiptPrefix { get; set; }
    public string DefaultLanguage { get; set; } = "ar";

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
