using Dokkan.Api.Filters;
using Dokkan.Api.Services;
using Dokkan.Application.Catalog;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Inventory;
using Dokkan.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Dokkan.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class CategoriesController(ICatalogService catalog) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CategoryDto>> List(CancellationToken ct) => catalog.GetCategoriesAsync(ct);

    [HttpPost]
    public Task<CategoryDto> Create(SaveCategoryRequest request, CancellationToken ct) => catalog.CreateCategoryAsync(request, ct);

    [HttpPut("{id:int}")]
    public Task<CategoryDto> Update(int id, SaveCategoryRequest request, CancellationToken ct) => catalog.UpdateCategoryAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await catalog.DeleteCategoryAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Products. Staff can manage products but never send or receive cost prices.</summary>
[ApiController]
[Route("api/products")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class ProductsController(ICatalogService catalog) : ControllerBase
{
    private const long MaxImageBytes = 5 * 1024 * 1024;

    [HttpGet]
    public Task<PagedResult<ProductDto>> List([FromQuery] ProductQuery query, CancellationToken ct) => catalog.GetProductsAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<ProductDto> Get(int id, CancellationToken ct) => catalog.GetProductAsync(id, ct);

    [HttpPost]
    public Task<ProductDto> Create(SaveProductRequest request, CancellationToken ct) => catalog.CreateProductAsync(request, ct);

    [HttpPut("{id:int}")]
    public Task<ProductDto> Update(int id, SaveProductRequest request, CancellationToken ct) => catalog.UpdateProductAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await catalog.DeleteProductAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/image")]
    [RequestSizeLimit(MaxImageBytes)]
    public async Task<ProductDto> UploadImage(int id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await catalog.SetProductImageAsync(id, stream, file.FileName, ct);
    }
}

/// <summary>
/// Serves product images for &lt;img&gt; tags (which cannot send a bearer token). Only the products folder is
/// public; file names are random GUIDs. Other files (feedback images, imports) go through authorized endpoints.
/// </summary>
[ApiController]
[Route("api/files")]
[AllowAnonymous]
public sealed class FilesController(IFileStorage files) : ControllerBase
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    [HttpGet("{**path}")]
    [ResponseCache(Duration = 86400)]
    public async Task<IActionResult> Get(string path, CancellationToken ct)
    {
        if (!path.StartsWith(CatalogService.ImageFolder + "/", StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal))
        {
            return NotFound();
        }

        try
        {
            var stream = await files.OpenReadAsync(path, ct);
            return File(stream, ContentTypes.TryGetContentType(path, out var type) ? type : "application/octet-stream");
        }
        catch (FileNotFoundException)
        {
            return NotFound();
        }
        catch (DirectoryNotFoundException)
        {
            return NotFound();
        }
    }
}

/// <summary>Inventory add-on screens. Hidden when the add-on is off; stock data is still recorded by sales.</summary>
[ApiController]
[Route("api/inventory")]
[Authorize(Policy = Policies.TenantMember)]
[RequireFeature(FeatureCodes.Inventory)]
public sealed class InventoryController(IInventoryService inventory) : ControllerBase
{
    [HttpPost("stock-in")]
    public Task<StockMovementDto> StockIn(StockInRequest request, CancellationToken ct) => inventory.StockInAsync(request, ct);

    [HttpGet("movements")]
    public Task<PagedResult<StockMovementDto>> Movements([FromQuery] StockMovementQuery query, CancellationToken ct) => inventory.GetMovementsAsync(query, ct);

    [HttpGet("report")]
    public Task<IReadOnlyList<StockReportRowDto>> Report([FromQuery] bool lowOnly, CancellationToken ct) => inventory.GetStockReportAsync(lowOnly, ct);

    [HttpGet("settings")]
    public Task<InventorySettingsDto> GetSettings(CancellationToken ct) => inventory.GetSettingsAsync(ct);

    [HttpPut("settings")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<InventorySettingsDto> UpdateSettings(InventorySettingsDto request, CancellationToken ct) => inventory.UpdateSettingsAsync(request, ct);
}
