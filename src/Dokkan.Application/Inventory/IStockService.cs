using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Enums;

namespace Dokkan.Application.Inventory;

/// <summary>
/// Adds stock movements and keeps Product.QuantityOnHand in step, in the caller's unit of work
/// (nothing is saved here; the caller's SaveChanges commits both, and Product.RowVersion guards races).
/// </summary>
public interface IStockService
{
    void Record(Product product, StockMovementType type, int quantity, decimal unitCost, int? saleId = null, int? importBatchId = null, string? note = null);
}

public sealed class StockService(Common.Interfaces.IAppDbContext db, Common.Interfaces.IClock clock) : IStockService
{
    public void Record(Product product, StockMovementType type, int quantity, decimal unitCost, int? saleId = null, int? importBatchId = null, string? note = null)
    {
        if (quantity == 0)
        {
            return;
        }

        product.QuantityOnHand += quantity;
        db.StockMovements.Add(new Domain.Entities.Inventory.StockMovement
        {
            Product = product,
            Type = type,
            Quantity = quantity,
            UnitCost = unitCost,
            SaleId = saleId,
            ImportBatchId = importBatchId,
            Note = note,
            OccurredAt = clock.UtcNow,
        });
    }
}
