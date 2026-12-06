using Dokkan.Domain.Common;
using Dokkan.Domain.Entities.Catalog;

namespace Dokkan.Domain.Entities.Sales;

public class SaleLine : TenantEntity
{
    public int SaleId { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>Product name at the time of sale (or free text on legacy contracts).</summary>
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>Cost snapshot, always recorded even when the Profit add-on is off.</summary>
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
}
