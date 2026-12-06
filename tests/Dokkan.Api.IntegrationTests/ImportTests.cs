using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Dokkan.Application.Catalog;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Customers;
using Dokkan.Application.Imports;
using Dokkan.Application.Sales;
using Dokkan.Domain.Enums;

namespace Dokkan.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public class ImportTests(ApiFactory factory)
{
    private static byte[] Workbook(string[] headers, params string[][] rows)
    {
        using var wb = new XLWorkbook();
        var sheet = wb.AddWorksheet("data");
        for (var c = 0; c < headers.Length; c++) sheet.Cell(1, c + 1).Value = headers[c];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                sheet.Cell(r + 2, c + 1).Value = rows[r][c];
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static async Task<ImportBatchDto> UploadAsync(Merchant m, ImportType type, byte[] file)
    {
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(part, "file", "data.xlsx");
        var response = await m.Client.PostAsync($"/api/imports/{type}", content);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ImportBatchDto>(Merchant.Json))!;
    }

    [Fact]
    public async Task Products_import_previews_errors_then_commits_and_rolls_back()
    {
        var m = await factory.RegisterMerchantAsync("Import shop");
        string[] headers = ["الكود", "اسم المنتج", "التصنيف", "سعر البيع", "سعر التكلفة", "حد إعادة الطلب", "الكمية الحالية"];

        // Row 3 has a bad price; row 4 repeats a SKU (Arabic-Indic digits in row 2 must parse).
        var bad = await UploadAsync(m, ImportType.Products, Workbook(headers,
            ["A1", "شاشة", "شاشات", "١٨٠٠٠", "15000", "1", "4"],
            ["A2", "ثلاجة", "", "abc", "", "", ""],
            ["A1", "مكرر", "", "100", "", "", ""]));
        Assert.Equal(ImportStatus.Validated, bad.Status);
        Assert.Equal(2, bad.ErrorRows);
        Assert.False(bad.CanCommit);
        Assert.Contains(bad.Errors, e => e.RowNumber == 3 && e.Severity == ImportSeverity.Error);

        var good = await UploadAsync(m, ImportType.Products, Workbook(headers,
            ["A1", "شاشة", "شاشات", "١٨٠٠٠", "15000", "1", "4"],
            ["A2", "ثلاجة", "", "9000", "9500", "", ""]));
        Assert.True(good.CanCommit);
        Assert.Equal(1, good.WarningRows); // cost above price is only a warning

        var committed = await m.PostAsync<ImportBatchDto>($"/api/imports/{good.Id}/commit", new { });
        Assert.Equal(ImportStatus.Committed, committed.Status);
        Assert.True(committed.CanRollback);

        var products = await m.GetAsync<PagedResult<ProductDto>>("/api/products");
        Assert.Equal(2, products.TotalCount);
        var tv = products.Items.Single(p => p.Sku == "A1");
        Assert.Equal(18_000, tv.SellingPrice);
        Assert.Equal(4, tv.QuantityOnHand);
        Assert.Equal("شاشات", tv.CategoryName);

        var rolledBack = await m.PostAsync<ImportBatchDto>($"/api/imports/{good.Id}/rollback", new { });
        Assert.Equal(ImportStatus.RolledBack, rolledBack.Status);
        Assert.Equal(0, (await m.GetAsync<PagedResult<ProductDto>>("/api/products")).TotalCount);
    }

    [Fact]
    public async Task One_row_contracts_create_customers_contracts_and_paid_installments()
    {
        var m = await factory.RegisterMerchantAsync("One row shop");
        var headers = ImportDefinitions.Columns(ImportType.OneRowContracts).Select(c => c.HeaderAr).ToArray();

        var batch = await UploadAsync(m, ImportType.OneRowContracts, Workbook(headers,
            ["أحمد علي", "29001011234567", "01001234567", "طنطا", "K-1", "2026-01-15", "ثلاجة", "", "20000", "4000", "12", "1600", "2026-02-15", "3200"]));
        Assert.True(batch.CanCommit, string.Join(" | ", batch.Errors.Select(e => e.MessageAr)));
        Assert.Equal(1, batch.WarningRows); // 4,000 + 19,200 != 20,000: the difference is interest

        await m.PostAsync<ImportBatchDto>($"/api/imports/{batch.Id}/commit", new { });

        var customers = await m.GetAsync<PagedResult<CustomerListItemDto>>("/api/customers");
        var customer = Assert.Single(customers.Items);
        Assert.Equal(19_200 - 3_200, customer.Outstanding);

        var sales = await m.GetAsync<PagedResult<SaleListItemDto>>("/api/sales");
        var sale = await m.GetAsync<SaleDto>($"/api/sales/{Assert.Single(sales.Items).Id}");
        Assert.True(sale.IsLegacy);
        Assert.Equal("K-1", sale.LegacyContractNo);
        Assert.Equal(2, sale.Installments.Count(i => i.Status == InstallmentStatus.Paid));
    }

    [Fact]
    public async Task Template_downloads_as_xlsx()
    {
        var m = await factory.RegisterMerchantAsync();
        var response = await m.Client.GetAsync("/api/imports/template/Customers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var wb = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        Assert.Equal("اسم العميل", wb.Worksheets.First().Cell(1, 1).GetString());
    }
}
