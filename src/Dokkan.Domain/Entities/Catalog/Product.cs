using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Catalog;

/// <summary>A product the merchant sells. CostPrice is visible to the Owner only (enforced in DTOs).</summary>
public class Product : TenantEntity, ISoftDelete
{
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Cash selling price.</summary>
    public decimal SellingPrice { get; set; }
    public decimal CostPrice { get; set; }
    public string? ImagePath { get; set; }

    /// <summary>Low-stock alert threshold (Inventory add-on).</summary>
    public int ReorderLevel { get; set; }

    /// <summary>Cached sum of StockMovements. Updated in the same transaction as each movement.</summary>
    public int QuantityOnHand { get; set; }

    public int? ImportBatchId { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
