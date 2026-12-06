namespace Dokkan.Domain.Enums;

public enum StockMovementType : byte
{
    OpeningBalance = 1,
    StockIn = 2,
    Sale = 3,
    SaleCancel = 4,
}
