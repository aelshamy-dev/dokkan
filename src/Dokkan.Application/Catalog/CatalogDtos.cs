using Dokkan.Application.Common.Models;

namespace Dokkan.Application.Catalog;

public sealed record CategoryDto(int Id, string Name);

public sealed record SaveCategoryRequest(string Name);

/// <summary>CostPrice is null for Staff: they never receive it.</summary>
public sealed record ProductDto(
    int Id,
    string Sku,
    string Name,
    int? CategoryId,
    string? CategoryName,
    decimal SellingPrice,
    decimal? CostPrice,
    string? ImageUrl,
    int ReorderLevel,
    int QuantityOnHand,
    bool IsActive);

/// <summary>
/// Create/update. CostPrice is ignored for Staff on update (the stored value is kept).
/// OpeningQuantity is used on create only and records an OpeningBalance stock movement.
/// </summary>
public sealed record SaveProductRequest(
    string Sku,
    string Name,
    int? CategoryId,
    decimal SellingPrice,
    decimal? CostPrice,
    int ReorderLevel,
    bool IsActive,
    int? OpeningQuantity);

public sealed record ProductQuery : PageQuery
{
    public int? CategoryId { get; init; }
    public bool? IsActive { get; init; }
    public bool LowStockOnly { get; init; }
}
