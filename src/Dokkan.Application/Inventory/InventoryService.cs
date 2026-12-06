using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Tenancy;
using Dokkan.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Inventory;

public sealed record StockInRequest(int ProductId, int Quantity, decimal? UnitCost, string? Note);

public sealed record StockMovementDto(long Id, DateTime OccurredAt, StockMovementType Type, int Quantity, decimal? UnitCost, int? SaleId, string? SaleNo, string? Note);

/// <summary>Sold vs remaining per product.</summary>
public sealed record StockReportRowDto(
    int ProductId, string Sku, string Name, string? CategoryName,
    int Opening, int StockIn, int Sold, int Returned, int OnHand, int ReorderLevel, bool IsLow);

public sealed record InventorySettingsDto(InsufficientStockMode InsufficientStockMode);

public sealed record StockMovementQuery : PageQuery
{
    public int? ProductId { get; init; }
}

public sealed class StockInRequestValidator : AbstractValidator<StockInRequest>
{
    public StockInRequestValidator()
    {
        RuleFor(x => x.Quantity).NotEqual(0).WithMessage("الكمية لازم تكون أكبر أو أقل من صفر.");
        RuleFor(x => x.UnitCost).GreaterThanOrEqualTo(0).When(x => x.UnitCost.HasValue);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public interface IInventoryService
{
    /// <summary>Adds stock (positive) or corrects it (negative, e.g. damaged). Uses the product cost when no unit cost is given.</summary>
    Task<StockMovementDto> StockInAsync(StockInRequest request, CancellationToken ct = default);
    Task<PagedResult<StockMovementDto>> GetMovementsAsync(StockMovementQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<StockReportRowDto>> GetStockReportAsync(bool lowOnly, CancellationToken ct = default);
    Task<InventorySettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<InventorySettingsDto> UpdateSettingsAsync(InventorySettingsDto request, CancellationToken ct = default);
}

public sealed class InventoryService(IAppDbContext db, ICurrentUser currentUser, IStockService stock, IValidator<StockInRequest> validator) : IInventoryService
{
    private bool CanSeeCost => currentUser.IsInRole(Roles.Owner);

    public async Task<StockMovementDto> StockInAsync(StockInRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var product = await db.Products.FindAsync([request.ProductId], ct) ?? throw new NotFoundException("Product", request.ProductId);
        var unitCost = CanSeeCost && request.UnitCost is { } cost ? cost : product.CostPrice;

        stock.Record(product, StockMovementType.StockIn, request.Quantity, unitCost, note: request.Note?.Trim());
        await db.SaveChangesAsync(ct);

        var movement = await db.StockMovements.AsNoTracking().Where(m => m.ProductId == product.Id).OrderByDescending(m => m.Id).FirstAsync(ct);
        return new StockMovementDto(movement.Id, movement.OccurredAt, movement.Type, movement.Quantity, CanSeeCost ? movement.UnitCost : null, null, null, movement.Note);
    }

    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(StockMovementQuery query, CancellationToken ct = default)
    {
        var movements = db.StockMovements.AsNoTracking();
        if (query.ProductId is { } productId) movements = movements.Where(m => m.ProductId == productId);
        var canSeeCost = CanSeeCost;

        return await movements
            .OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id)
            .Select(m => new StockMovementDto(
                m.Id, m.OccurredAt, m.Type, m.Quantity, canSeeCost ? m.UnitCost : null, m.SaleId,
                db.Sales.Where(s => s.Id == m.SaleId).Select(s => s.SaleNo).FirstOrDefault(), m.Note))
            .ToPagedAsync(query, ct);
    }

    public async Task<IReadOnlyList<StockReportRowDto>> GetStockReportAsync(bool lowOnly, CancellationToken ct = default)
    {
        var totals = await db.StockMovements.AsNoTracking()
            .GroupBy(m => new { m.ProductId, m.Type })
            .Select(g => new { g.Key.ProductId, g.Key.Type, Quantity = g.Sum(m => m.Quantity) })
            .ToListAsync(ct);
        var byProduct = totals.ToLookup(t => t.ProductId);

        var products = db.Products.AsNoTracking();
        if (lowOnly) products = products.Where(p => p.QuantityOnHand <= p.ReorderLevel);
        var list = await products.OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Sku, p.Name, CategoryName = p.Category != null ? p.Category.Name : null, p.QuantityOnHand, p.ReorderLevel })
            .ToListAsync(ct);

        int Sum(int productId, StockMovementType type) => byProduct[productId].Where(t => t.Type == type).Sum(t => t.Quantity);

        return [.. list.Select(p => new StockReportRowDto(
            p.Id, p.Sku, p.Name, p.CategoryName,
            Sum(p.Id, StockMovementType.OpeningBalance),
            Sum(p.Id, StockMovementType.StockIn),
            -Sum(p.Id, StockMovementType.Sale),
            Sum(p.Id, StockMovementType.SaleCancel),
            p.QuantityOnHand, p.ReorderLevel, p.QuantityOnHand <= p.ReorderLevel))];
    }

    public async Task<InventorySettingsDto> GetSettingsAsync(CancellationToken ct = default) =>
        new((await Settings(ct)).InsufficientStockMode);

    public async Task<InventorySettingsDto> UpdateSettingsAsync(InventorySettingsDto request, CancellationToken ct = default)
    {
        var settings = await Settings(ct);
        settings.InsufficientStockMode = request.InsufficientStockMode;
        await db.SaveChangesAsync(ct);
        return new InventorySettingsDto(settings.InsufficientStockMode);
    }

    private async Task<TenantSettings> Settings(CancellationToken ct) =>
        await db.TenantSettings.FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(TenantSettings), "current");
}
