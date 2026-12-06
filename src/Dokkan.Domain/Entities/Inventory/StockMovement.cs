using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Inventory;

/// <summary>Source of truth for stock. Quantity is signed (+ in, - out). Never updated or deleted.</summary>
public class StockMovement : TenantEntity<long>
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public StockMovementType Type { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public int? SaleId { get; set; }
    public int? ImportBatchId { get; set; }
    public string? Note { get; set; }
    public DateTime OccurredAt { get; set; }
}
