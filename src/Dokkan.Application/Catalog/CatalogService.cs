using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Common.Validation;
using Dokkan.Application.Inventory;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Catalog;

public interface ICatalogService
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default);
    Task<CategoryDto> CreateCategoryAsync(SaveCategoryRequest request, CancellationToken ct = default);
    Task<CategoryDto> UpdateCategoryAsync(int id, SaveCategoryRequest request, CancellationToken ct = default);
    Task DeleteCategoryAsync(int id, CancellationToken ct = default);

    Task<PagedResult<ProductDto>> GetProductsAsync(ProductQuery query, CancellationToken ct = default);
    Task<ProductDto> GetProductAsync(int id, CancellationToken ct = default);
    Task<ProductDto> CreateProductAsync(SaveProductRequest request, CancellationToken ct = default);
    Task<ProductDto> UpdateProductAsync(int id, SaveProductRequest request, CancellationToken ct = default);
    Task DeleteProductAsync(int id, CancellationToken ct = default);
    Task<ProductDto> SetProductImageAsync(int id, Stream content, string fileName, CancellationToken ct = default);
}

public sealed class CatalogService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IFileStorage files,
    IStockService stock,
    IValidator<SaveCategoryRequest> categoryValidator,
    IValidator<SaveProductRequest> productValidator) : ICatalogService
{
    public const string ImageFolder = "products";
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    private bool CanSeeCost => currentUser.IsInRole(Roles.Owner);

    // ---- Categories ----

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default) =>
        await db.Categories.OrderBy(c => c.Name).Select(c => new CategoryDto(c.Id, c.Name)).ToListAsync(ct);

    public async Task<CategoryDto> CreateCategoryAsync(SaveCategoryRequest request, CancellationToken ct = default)
    {
        await categoryValidator.EnsureValidAsync(request, ct);
        var category = new Category { Name = request.Name.Trim() };
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return new CategoryDto(category.Id, category.Name);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(int id, SaveCategoryRequest request, CancellationToken ct = default)
    {
        await categoryValidator.EnsureValidAsync(request, ct);
        var category = await db.Categories.FindAsync([id], ct) ?? throw new NotFoundException(nameof(Category), id);
        category.Name = request.Name.Trim();
        await db.SaveChangesAsync(ct);
        return new CategoryDto(category.Id, category.Name);
    }

    public async Task DeleteCategoryAsync(int id, CancellationToken ct = default)
    {
        var category = await db.Categories.FindAsync([id], ct) ?? throw new NotFoundException(nameof(Category), id);
        category.IsDeleted = true;
        await db.Products.Where(p => p.CategoryId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, (int?)null), ct);
        await db.SaveChangesAsync(ct);
    }

    // ---- Products ----

    public async Task<PagedResult<ProductDto>> GetProductsAsync(ProductQuery query, CancellationToken ct = default)
    {
        var products = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            products = products.Where(p => p.Name.Contains(s) || p.Sku.Contains(s));
        }

        if (query.CategoryId is { } categoryId) products = products.Where(p => p.CategoryId == categoryId);
        if (query.IsActive is { } active) products = products.Where(p => p.IsActive == active);
        if (query.LowStockOnly) products = products.Where(p => p.QuantityOnHand <= p.ReorderLevel);

        return await Project(products.OrderBy(p => p.Name)).ToPagedAsync(query, ct);
    }

    public async Task<ProductDto> GetProductAsync(int id, CancellationToken ct = default) =>
        await Project(db.Products.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Product", id);

    public async Task<ProductDto> CreateProductAsync(SaveProductRequest request, CancellationToken ct = default)
    {
        await productValidator.EnsureValidAsync(request, ct);
        await EnsureSkuIsFreeAsync(request.Sku, null, ct);
        await EnsureCategoryExistsAsync(request.CategoryId, ct);

        var product = new Product();
        Apply(product, request);
        product.CostPrice = CanSeeCost ? request.CostPrice ?? 0 : 0;
        db.Products.Add(product);

        if (request.OpeningQuantity is > 0)
        {
            stock.Record(product, StockMovementType.OpeningBalance, request.OpeningQuantity.Value, product.CostPrice, note: "Opening balance");
        }

        await db.SaveChangesAsync(ct);
        return await GetProductAsync(product.Id, ct);
    }

    public async Task<ProductDto> UpdateProductAsync(int id, SaveProductRequest request, CancellationToken ct = default)
    {
        await productValidator.EnsureValidAsync(request, ct);
        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        await EnsureSkuIsFreeAsync(request.Sku, id, ct);
        await EnsureCategoryExistsAsync(request.CategoryId, ct);

        Apply(product, request);
        if (CanSeeCost && request.CostPrice is { } cost)
        {
            product.CostPrice = cost;
        }

        await db.SaveChangesAsync(ct);
        return await GetProductAsync(id, ct);
    }

    public async Task DeleteProductAsync(int id, CancellationToken ct = default)
    {
        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        product.IsDeleted = true;
        product.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProductDto> SetProductImageAsync(int id, Stream content, string fileName, CancellationToken ct = default)
    {
        if (!ImageExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
        {
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["file"] = ["الصورة لازم تكون JPG أو PNG أو WEBP."] });
        }

        var product = await db.Products.FindAsync([id], ct) ?? throw new NotFoundException("Product", id);
        var old = product.ImagePath;
        product.ImagePath = await files.SaveAsync(content, fileName, ImageFolder, ct);
        await db.SaveChangesAsync(ct);
        if (old is not null)
        {
            await files.DeleteAsync(old, ct);
        }

        return await GetProductAsync(id, ct);
    }

    private static void Apply(Product product, SaveProductRequest request)
    {
        product.Sku = request.Sku.Trim();
        product.Name = request.Name.Trim();
        product.CategoryId = request.CategoryId;
        product.SellingPrice = request.SellingPrice;
        product.ReorderLevel = request.ReorderLevel;
        product.IsActive = request.IsActive;
    }

    private IQueryable<ProductDto> Project(IQueryable<Product> products)
    {
        var canSeeCost = CanSeeCost;
        return products.Select(p => new ProductDto(
            p.Id,
            p.Sku,
            p.Name,
            p.CategoryId,
            p.Category != null ? p.Category.Name : null,
            p.SellingPrice,
            canSeeCost ? p.CostPrice : null,
            p.ImagePath != null ? "/api/files/" + p.ImagePath : null,
            p.ReorderLevel,
            p.QuantityOnHand,
            p.IsActive));
    }

    private async Task EnsureSkuIsFreeAsync(string sku, int? exceptId, CancellationToken ct)
    {
        var trimmed = sku.Trim();
        if (await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).AnyAsync(p => p.Sku == trimmed && p.Id != exceptId, ct))
        {
            throw new BusinessRuleException("SkuTaken", $"الكود {trimmed} مستخدم لمنتج تاني.");
        }
    }

    private async Task EnsureCategoryExistsAsync(int? categoryId, CancellationToken ct)
    {
        if (categoryId is { } id && !await db.Categories.AnyAsync(c => c.Id == id, ct))
        {
            throw new NotFoundException(nameof(Category), id);
        }
    }
}
