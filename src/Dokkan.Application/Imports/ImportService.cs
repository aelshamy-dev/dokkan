using System.Globalization;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Inventory;
using Dokkan.Application.Sales;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Catalog;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Entities.Imports;
using Dokkan.Domain.Entities.Sales;
using Dokkan.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Imports;

public sealed record ImportRowErrorDto(int RowNumber, string? ColumnName, string MessageAr, ImportSeverity Severity);

public sealed record ImportBatchDto(
    int Id, ImportType ImportType, string FileName, ImportStatus Status, int TotalRows, int ValidRows, int WarningRows, int ErrorRows,
    string? FailureMessage, DateTime CreatedAt, DateTime? CommittedAt, DateTime? RolledBackAt, bool CanCommit, bool CanRollback,
    IReadOnlyList<ImportRowErrorDto> Errors);

/// <summary>
/// Excel import: upload -> validate (per-row Arabic errors) -> preview -> confirm (one transaction) -> optional rollback.
/// Large files run as Hangfire jobs. Every created row carries the ImportBatchId.
/// </summary>
public interface IImportService
{
    Task<ImportBatchDto> UploadAsync(ImportType type, Stream content, string fileName, CancellationToken ct = default);
    Task<IReadOnlyList<ImportBatchDto>> GetBatchesAsync(CancellationToken ct = default);
    Task<ImportBatchDto> GetBatchAsync(int id, CancellationToken ct = default);
    Task<ImportBatchDto> CommitAsync(int id, CancellationToken ct = default);
    Task<ImportBatchDto> RollbackAsync(int id, CancellationToken ct = default);
    (byte[] Content, string FileName) GetTemplate(ImportType type);

    /// <summary>Job entry points (also called inline for small files).</summary>
    Task ValidateBatchAsync(int id, CancellationToken ct = default);
    Task CommitBatchAsync(int id, CancellationToken ct = default);
}

/// <summary>Hangfire entry: sets the tenant of the job scope, then runs the import step.</summary>
public sealed class ImportJobs(TenantOverride tenant, IImportService imports)
{
    public Task ValidateAsync(int batchId, int tenantId, string? userId)
    {
        tenant.Set(tenantId, userId);
        return imports.ValidateBatchAsync(batchId);
    }

    public Task CommitAsync(int batchId, int tenantId, string? userId)
    {
        tenant.Set(tenantId, userId);
        return imports.CommitBatchAsync(batchId);
    }
}

public sealed class ImportService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IClock clock,
    IFileStorage files,
    IExcelService excel,
    IBackgroundJobs jobs,
    IStockService stock,
    SaleService sales,
    DocumentNumbers numbers) : IImportService
{
    private const string Folder = "imports";
    private const long BackgroundFileBytes = 200 * 1024;
    private const int BackgroundRows = 1000;

    public async Task<ImportBatchDto> UploadAsync(ImportType type, Stream content, string fileName, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(type)) throw new InvalidRequestException(new Dictionary<string, string[]> { ["type"] = ["نوع الاستيراد غير معروف."] });
        if (!string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidRequestException(new Dictionary<string, string[]> { ["file"] = ["الملف لازم يكون Excel بامتداد ‎.xlsx"] });
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        var batch = new ImportBatch
        {
            ImportType = type,
            FileName = Path.GetFileName(fileName),
            FilePath = await files.SaveAsync(buffer, fileName, Folder, ct),
            Status = ImportStatus.Validating,
        };
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync(ct);

        if (jobs.IsEnabled && buffer.Length > BackgroundFileBytes)
        {
            batch.JobId = jobs.Enqueue<ImportJobs>(j => j.ValidateAsync(batch.Id, batch.TenantId, currentUser.UserId));
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await ValidateBatchAsync(batch.Id, ct);
        }

        return await GetBatchAsync(batch.Id, ct);
    }

    public async Task<IReadOnlyList<ImportBatchDto>> GetBatchesAsync(CancellationToken ct = default)
    {
        var batches = await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.Id).Take(100).ToListAsync(ct);
        return [.. batches.Select(b => ToDto(b, []))];
    }

    public async Task<ImportBatchDto> GetBatchAsync(int id, CancellationToken ct = default)
    {
        var batch = await db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException(nameof(ImportBatch), id);
        var errors = await db.ImportRowErrors.AsNoTracking()
            .Where(e => e.ImportBatchId == id)
            .OrderBy(e => e.Severity).ThenBy(e => e.RowNumber)
            .Take(1000)
            .Select(e => new ImportRowErrorDto(e.RowNumber, e.ColumnName, e.MessageAr, e.Severity))
            .ToListAsync(ct);
        var dto = ToDto(batch, errors);
        return batch.Status == ImportStatus.Committed ? dto with { CanRollback = await CanRollbackAsync(batch, ct) } : dto;
    }

    public async Task<ImportBatchDto> CommitAsync(int id, CancellationToken ct = default)
    {
        var batch = await db.ImportBatches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException(nameof(ImportBatch), id);
        if (batch.Status != ImportStatus.Validated) throw new BusinessRuleException("ImportNotReady", "الملف لازم يتراجع الأول وميكونش فيه أخطاء.");
        if (batch.ErrorRows > 0) throw new BusinessRuleException("ImportHasErrors", "صلّح الأخطاء في الملف وارفعه تاني.");

        batch.Status = ImportStatus.Committing;
        await db.SaveChangesAsync(ct);

        if (jobs.IsEnabled && batch.TotalRows > BackgroundRows)
        {
            batch.JobId = jobs.Enqueue<ImportJobs>(j => j.CommitAsync(batch.Id, batch.TenantId, currentUser.UserId));
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await CommitBatchAsync(id, ct);
        }

        return await GetBatchAsync(id, ct);
    }

    public async Task ValidateBatchAsync(int id, CancellationToken ct = default)
    {
        var batch = await db.ImportBatches.FirstAsync(b => b.Id == id, ct);
        try
        {
            var analysis = await AnalyzeAsync(batch, ct);
            await db.ImportRowErrors.Where(e => e.ImportBatchId == id).ExecuteDeleteAsync(ct);
            db.ImportRowErrors.AddRange(analysis.Issues.Select(i => new ImportRowError
            {
                ImportBatchId = id,
                RowNumber = i.RowNumber,
                ColumnName = i.ColumnName,
                MessageAr = i.Message.Length > 500 ? i.Message[..500] : i.Message,
                Severity = i.Severity,
            }));

            var errorRows = analysis.Issues.Where(i => i.Severity == ImportSeverity.Error).Select(i => i.RowNumber).Distinct().Count();
            var warningRows = analysis.Issues.Where(i => i.Severity == ImportSeverity.Warning).Select(i => i.RowNumber).Distinct().Count();
            batch.TotalRows = analysis.TotalRows;
            batch.ErrorRows = errorRows;
            batch.WarningRows = warningRows;
            batch.ValidRows = analysis.TotalRows - errorRows;
            batch.Status = ImportStatus.Validated;
            batch.FailureMessage = null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            batch.Status = ImportStatus.Failed;
            batch.FailureMessage = e is BusinessRuleException ? e.Message : "تعذر قراءة الملف. اتأكد إنه ملف Excel سليم ومبني على القالب.";
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task CommitBatchAsync(int id, CancellationToken ct = default)
    {
        try
        {
            await db.InTransactionAsync(async token =>
            {
                var batch = await db.ImportBatches.FirstAsync(b => b.Id == id, token);
                var analysis = await AnalyzeAsync(batch, token);
                if (analysis.Issues.Any(i => i.Severity == ImportSeverity.Error))
                {
                    throw new BusinessRuleException("ImportHasErrors", "البيانات اتغيرت من وقت المراجعة وفيه أخطاء جديدة. ارفع الملف تاني.");
                }

                await analysis.Commit(token);
                batch.Status = ImportStatus.Committed;
                batch.CommittedAt = clock.UtcNow;
                await db.SaveChangesAsync(token);
                return true;
            }, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            db.ClearChangeTracker();
            var batch = await db.ImportBatches.FirstAsync(b => b.Id == id, ct);
            batch.Status = e is BusinessRuleException ? ImportStatus.Validated : ImportStatus.Failed;
            batch.FailureMessage = e is BusinessRuleException ? e.Message : "حصل خطأ أثناء الحفظ ومفيش أي بيانات اتسجلت. جرب تاني.";
            await db.SaveChangesAsync(ct);
            if (e is BusinessRuleException) throw;
        }
    }

    public async Task<ImportBatchDto> RollbackAsync(int id, CancellationToken ct = default)
    {
        await db.InTransactionAsync(async token =>
        {
            var batch = await db.ImportBatches.FirstOrDefaultAsync(b => b.Id == id, token) ?? throw new NotFoundException(nameof(ImportBatch), id);
            if (batch.Status != ImportStatus.Committed) throw new BusinessRuleException("NotCommitted", "الاستيراد ده مش متسجل.");
            if (!await CanRollbackAsync(batch, token))
            {
                throw new BusinessRuleException("RollbackBlocked", "مينفعش تتراجع: فيه حركات جديدة (تحصيل أو بيع) على البيانات دي بعد الاستيراد.");
            }

            var saleIds = await db.Sales.Where(s => s.ImportBatchId == id).Select(s => s.Id).ToListAsync(token);

            // Payments imported onto contracts that existed before: take their amounts back off the installments first.
            var allocations = await db.PaymentAllocations.Include(a => a.Installment)
                .Where(a => db.Payments.Any(p => p.Id == a.PaymentId && p.ImportBatchId == id && !saleIds.Contains(p.SaleId)))
                .ToListAsync(token);
            foreach (var a in allocations)
            {
                Domain.Services.PaymentAllocator.Reverse(a.Installment, a.PrincipalAmount + a.InterestAmount + a.FeeAmount, a.RebateAmount);
            }

            await db.SaveChangesAsync(token);

            var paymentIds = db.Payments.Where(p => p.ImportBatchId == id || saleIds.Contains(p.SaleId)).Select(p => p.Id);
            await db.PaymentAllocations.Where(a => paymentIds.Contains(a.PaymentId)).ExecuteDeleteAsync(token);
            await db.Payments.Where(p => p.ImportBatchId == id || saleIds.Contains(p.SaleId)).ExecuteDeleteAsync(token);
            await db.Installments.Where(i => saleIds.Contains(i.SaleId)).ExecuteDeleteAsync(token);
            await db.SaleLines.Where(l => saleIds.Contains(l.SaleId)).ExecuteDeleteAsync(token);
            await db.Sales.Where(s => s.ImportBatchId == id).ExecuteDeleteAsync(token);

            var customerIds = db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(c => c.ImportBatchId == id).Select(c => c.Id);
            await db.Guarantors.Where(g => customerIds.Contains(g.CustomerId)).ExecuteDeleteAsync(token);
            await db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(c => c.ImportBatchId == id).ExecuteDeleteAsync(token);

            await db.StockMovements.Where(m => m.ImportBatchId == id).ExecuteDeleteAsync(token);
            await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(p => p.ImportBatchId == id).ExecuteDeleteAsync(token);

            batch.Status = ImportStatus.RolledBack;
            batch.RolledBackAt = clock.UtcNow;
            await db.SaveChangesAsync(token);

            // Reopen contracts whose imported payments were removed.
            var touched = allocations.Select(a => a.Installment.SaleId).Distinct().ToList();
            await db.Sales.Where(s => touched.Contains(s.Id) && s.Status == SaleStatus.Completed)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SaleStatus.Active), token);
            return true;
        }, ct);

        return await GetBatchAsync(id, ct);
    }

    public (byte[] Content, string FileName) GetTemplate(ImportType type)
    {
        var columns = ImportDefinitions.Columns(type);
        var bytes = excel.CreateTemplate(ImportDefinitions.SheetName(type), [.. columns.Select(c => c.HeaderAr)], [.. columns.Select(c => c.Example)]);
        return (bytes, $"dokkan-{type.ToString().ToLowerInvariant()}-template.xlsx");
    }

    // ---- Rollback guard ----

    /// <summary>Rollback is allowed only while nothing new happened on the imported data.</summary>
    private async Task<bool> CanRollbackAsync(ImportBatch batch, CancellationToken ct)
    {
        var id = batch.Id;
        var since = batch.CommittedAt ?? DateTime.MinValue;

        var productIds = await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(p => p.ImportBatchId == id).Select(p => (int?)p.Id).ToListAsync(ct);
        var customerIds = await db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(c => c.ImportBatchId == id).Select(c => (int?)c.Id).ToListAsync(ct);

        var newPayments = await db.Payments.AnyAsync(p => p.ImportBatchId != id && !p.IsVoided && p.CreatedAt >= since
            && db.Sales.Any(s => s.Id == p.SaleId && s.ImportBatchId == id), ct);
        var newSalesOfProducts = productIds.Count > 0 && await db.SaleLines.AnyAsync(l => productIds.Contains(l.ProductId), ct);
        var newSalesOfCustomers = customerIds.Count > 0 && await db.Sales.AnyAsync(s => s.ImportBatchId != id && customerIds.Contains(s.CustomerId), ct);
        var laterPaymentsOnTouchedContracts = await db.Payments.AnyAsync(p => p.ImportBatchId != id && !p.IsVoided && p.CreatedAt >= since
            && db.Payments.Any(ip => ip.ImportBatchId == id && ip.SaleId == p.SaleId), ct);

        return !newPayments && !newSalesOfProducts && !newSalesOfCustomers && !laterPaymentsOnTouchedContracts;
    }

    // ---- Analysis (validate) + commit plan, shared so commit re-checks against the current data ----

    private sealed record Analysis(int TotalRows, List<RowIssue> Issues, Func<CancellationToken, Task> Commit);

    private async Task<Analysis> AnalyzeAsync(ImportBatch batch, CancellationToken ct)
    {
        IReadOnlyList<SheetRow> rows;
        await using (var stream = await files.OpenReadAsync(batch.FilePath, ct))
        {
            rows = excel.Read(stream);
        }

        var max = await MaxRowsAsync(ct);
        if (rows.Count > max) throw new BusinessRuleException("TooManyRows", $"الملف فيه {rows.Count} صف، والحد الأقصى {max}.");
        if (rows.Count == 0) throw new BusinessRuleException("EmptyFile", "الملف فاضي.");

        var columns = ImportDefinitions.Columns(batch.ImportType);
        var issues = new List<RowIssue>();
        var readers = rows.Select(r => new RowReader(r, columns, issues)).ToList();

        Func<CancellationToken, Task> commit = batch.ImportType switch
        {
            ImportType.Products => await AnalyzeProductsAsync(batch.Id, readers, ct),
            ImportType.Customers => await AnalyzeCustomersAsync(batch.Id, readers, ct),
            ImportType.LegacyContracts => await AnalyzeLegacyAsync(batch.Id, readers, issues, ct),
            ImportType.Payments => await AnalyzePaymentsAsync(batch.Id, readers, ct),
            _ => await AnalyzeOneRowAsync(batch.Id, readers, ct),
        };

        return new Analysis(rows.Count, issues, commit);
    }

    private async Task<Func<CancellationToken, Task>> AnalyzeProductsAsync(int batchId, List<RowReader> rows, CancellationToken ct)
    {
        var existingSkus = (await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).Select(p => p.Sku).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var categories = await db.Categories.ToDictionaryAsync(c => c.Name, StringComparer.OrdinalIgnoreCase, ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parsed = new List<(string Sku, string Name, string? Category, decimal Price, decimal Cost, int Reorder, int Qty)>();

        foreach (var r in rows)
        {
            var sku = r.Text("sku", 50);
            var name = r.Text("name");
            var category = r.Text("category", 100);
            var price = r.Money("sellingPrice");
            var cost = r.Money("costPrice") ?? 0;
            var reorder = r.Int("reorderLevel") ?? 0;
            var qty = r.Int("openingQty") ?? 0;

            if (sku is not null && existingSkus.Contains(sku)) r.Error("sku", $"الكود {sku} موجود بالفعل.");
            else if (sku is not null && !seen.Add(sku)) r.Error("sku", $"الكود {sku} متكرر في الملف.");
            if (price is not null && cost > price) r.Warning("costPrice", "سعر التكلفة أكبر من سعر البيع.");

            if (sku is not null && name is not null && price is not null)
            {
                parsed.Add((sku, name, category, price.Value, cost, reorder, qty));
            }
        }

        return async token =>
        {
            foreach (var p in parsed)
            {
                Category? category = null;
                if (p.Category is not null && !categories.TryGetValue(p.Category, out category))
                {
                    category = new Category { Name = p.Category };
                    categories[p.Category] = category;
                    db.Categories.Add(category);
                }

                var product = new Product
                {
                    Sku = p.Sku, Name = p.Name, Category = category, SellingPrice = p.Price, CostPrice = p.Cost,
                    ReorderLevel = p.Reorder, ImportBatchId = batchId,
                };
                db.Products.Add(product);
                if (p.Qty > 0) stock.Record(product, StockMovementType.OpeningBalance, p.Qty, p.Cost, importBatchId: batchId, note: "استيراد Excel");
            }

            await db.SaveChangesAsync(token);
        };
    }

    private async Task<Func<CancellationToken, Task>> AnalyzeCustomersAsync(int batchId, List<RowReader> rows, CancellationToken ct)
    {
        var existingIds = (await db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(c => c.NationalId != null)
            .Select(c => c.NationalId!).ToListAsync(ct)).ToHashSet();
        var seen = new HashSet<string>();
        var parsed = new List<Customer>();

        foreach (var r in rows)
        {
            var customer = ReadCustomer(r, existingIds, seen);
            if (customer is not null)
            {
                customer.ImportBatchId = batchId;
                parsed.Add(customer);
            }
        }

        await Task.CompletedTask;
        return async token =>
        {
            db.Customers.AddRange(parsed);
            await db.SaveChangesAsync(token);
        };
    }

    private static Customer? ReadCustomer(RowReader r, HashSet<string> existingIds, HashSet<string> seen)
    {
        var name = r.Text("name");
        var nationalId = r.Text("nationalId", 14);
        var phone = r.Text("phone", 20);
        var phone2 = r.TryText("phone2", 20);
        var address = r.TryText("address", 500);
        var notes = r.TryText("notes", 1000);

        if (nationalId is not null && !IsNationalId(nationalId)) r.Error("nationalId", "الرقم القومي لازم يكون 14 رقم.");
        else if (nationalId is not null && existingIds.Contains(nationalId)) r.Error("nationalId", $"الرقم القومي {nationalId} مسجل لعميل موجود.");
        else if (nationalId is not null && !seen.Add(nationalId)) r.Error("nationalId", $"الرقم القومي {nationalId} متكرر في الملف.");

        if (name is null || phone is null) return null;

        var customer = new Customer { FullName = name, NationalId = nationalId, Phone = phone, Phone2 = phone2, Address = address, Notes = notes };
        var guarantorName = r.TryText("guarantorName");
        if (guarantorName is not null)
        {
            var gid = r.TryText("guarantorNationalId", 14);
            if (gid is not null && !IsNationalId(gid)) r.Error("guarantorNationalId", "الرقم القومي للضامن لازم يكون 14 رقم.");
            customer.Guarantor = new Guarantor { FullName = guarantorName, NationalId = gid, Phone = r.TryText("guarantorPhone", 20) };
        }

        return customer;
    }

    private async Task<Func<CancellationToken, Task>> AnalyzeLegacyAsync(int batchId, List<RowReader> rows, List<RowIssue> issues, CancellationToken ct)
    {
        var lookup = await CustomerLookupAsync(ct);
        var products = await db.Products.ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var takenNos = (await db.Sales.Where(s => s.LegacyContractNo != null && s.Status != SaleStatus.Cancelled)
            .Select(s => s.LegacyContractNo!).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var parsed = new List<(RowReader Row, string ContractNo, int CustomerId, DateOnly Date, string Item, Product? Product, decimal Price, decimal Down, int Seq, DateOnly Due, decimal Amount)>();
        foreach (var r in rows)
        {
            var no = r.Text("contractNo", 50);
            var customerKey = r.Text("customer", 20);
            var date = r.Date("contractDate");
            var item = r.Text("item");
            var sku = r.TryText("sku", 50);
            var price = r.Money("price");
            var down = r.Money("downPayment") ?? 0;
            var seq = r.Int("seqNo");
            var due = r.Date("dueDate");
            var amount = r.Money("amount");

            int? customerId = null;
            if (customerKey is not null)
            {
                customerId = lookup(customerKey);
                if (customerId is null) r.Error("customer", $"مفيش عميل بالرقم {customerKey}. استورد العملاء الأول.");
            }

            Product? product = null;
            if (sku is not null && !products.TryGetValue(sku, out product)) r.Error("sku", $"مفيش منتج بالكود {sku}.");
            if (no is not null && takenNos.Contains(no)) r.Error("contractNo", $"رقم العقد {no} متسجل قبل كده.");
            if (amount is 0) r.Error("amount", "قيمة القسط لازم تكون أكبر من صفر.");

            if (no is not null && customerId is not null && date is not null && item is not null && price is not null && seq is not null && due is not null && amount is not null)
            {
                parsed.Add((r, no, customerId.Value, date.Value, item, product, price.Value, down, seq.Value, due.Value, amount.Value));
            }
        }

        var contracts = parsed.GroupBy(p => p.ContractNo, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var contract in contracts)
        {
            var first = contract.First();
            foreach (var p in contract.Where(p => p.CustomerId != first.CustomerId || p.Price != first.Price || p.Down != first.Down || p.Date != first.Date))
            {
                p.Row.Error("contractNo", $"بيانات العقد {contract.Key} (العميل/السعر/المقدم/التاريخ) مختلفة عن أول صف ليه.");
            }

            foreach (var dup in contract.GroupBy(p => p.Seq).Where(g => g.Count() > 1))
            {
                dup.Skip(1).First().Row.Error("seqNo", $"رقم القسط {dup.Key} متكرر في العقد {contract.Key}.");
            }

            if (first.Down > first.Price) first.Row.Error("downPayment", "المقدم أكبر من السعر.");
            var total = contract.Sum(p => p.Amount);
            if (total + first.Down < first.Price)
            {
                first.Row.Warning("amount", $"إجمالي الأقساط + المقدم ({total + first.Down:N0}) أقل من السعر ({first.Price:N0}).");
            }
            else if (total + first.Down != first.Price)
            {
                first.Row.Warning("amount", $"إجمالي الأقساط + المقدم ({total + first.Down:N0}) مختلف عن السعر ({first.Price:N0}): الفرق هيتسجل فوايد.");
            }
        }

        _ = issues;
        return async token =>
        {
            foreach (var contract in contracts)
            {
                var first = contract.First();
                var request = new CreateLegacyContractRequest(
                    first.CustomerId, first.ContractNo, first.Date, first.Item, first.Product?.Id, first.Price, first.Down,
                    [.. contract.OrderBy(p => p.Seq).Select(p => new LegacyScheduleRow(p.Due, p.Amount))], [], null);
                await AddLegacySaleAsync(request, first.Product?.CostPrice ?? 0, [], batchId, token);
            }
        };
    }

    private async Task<Func<CancellationToken, Task>> AnalyzePaymentsAsync(int batchId, List<RowReader> rows, CancellationToken ct)
    {
        var contracts = await db.Sales
            .Where(s => s.LegacyContractNo != null && s.Status == SaleStatus.Active)
            .Select(s => new { s.Id, No = s.LegacyContractNo!, Owed = s.Installments.Sum(i => i.Amount - i.PaidAmount - i.RebateAmount) })
            .ToListAsync(ct);
        var byNo = contracts.GroupBy(c => c.No, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var owedLeft = contracts.ToDictionary(c => c.Id, c => c.Owed);
        var parsed = new List<(int SaleId, DateOnly Date, decimal Amount)>();

        foreach (var r in rows)
        {
            var no = r.Text("contractNo", 50);
            var date = r.Date("paymentDate");
            var amount = r.Money("amount");
            if (amount is 0) r.Error("amount", "المبلغ لازم يكون أكبر من صفر.");

            if (no is null || date is null || amount is null or 0) continue;
            if (!byNo.TryGetValue(no, out var contract))
            {
                r.Error("contractNo", $"مفيش عقد مفتوح برقم {no}.");
                continue;
            }

            if (amount > owedLeft[contract.Id])
            {
                r.Error("amount", $"المبلغ أكبر من المتبقي على العقد {no} ({owedLeft[contract.Id]:N2}).");
                continue;
            }

            owedLeft[contract.Id] -= amount.Value;
            parsed.Add((contract.Id, date.Value, amount.Value));
        }

        return async token =>
        {
            foreach (var group in parsed.GroupBy(p => p.SaleId))
            {
                var sale = await db.Sales.Include(s => s.Installments).FirstAsync(s => s.Id == group.Key, token);
                await sales.AddLegacyPaymentsAsync(sale, 0, [.. group.Select(p => new LegacyPaymentRow(p.Date, p.Amount))], batchId, token);
                await db.SaveChangesAsync(token);
            }
        };
    }

    private async Task<Func<CancellationToken, Task>> AnalyzeOneRowAsync(int batchId, List<RowReader> rows, CancellationToken ct)
    {
        var lookup = await CustomerLookupAsync(ct);
        var existingIds = (await db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(c => c.NationalId != null)
            .Select(c => c.NationalId!).ToListAsync(ct)).ToHashSet();
        var products = await db.Products.ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var takenNos = (await db.Sales.Where(s => s.LegacyContractNo != null && s.Status != SaleStatus.Cancelled)
            .Select(s => s.LegacyContractNo!).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seenNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenIds = new HashSet<string>();
        var newCustomers = new Dictionary<string, Customer>(StringComparer.OrdinalIgnoreCase);
        var parsed = new List<(int? CustomerId, Customer? NewCustomer, CreateLegacyContractRequest Request, decimal Cost, decimal PaidSoFar)>();

        foreach (var r in rows)
        {
            var nationalId = r.Text("nationalId", 14);
            var phone = r.Text("phone", 20);
            var no = r.Text("contractNo", 50);
            var date = r.Date("contractDate");
            var item = r.Text("item");
            var sku = r.TryText("sku", 50);
            var price = r.Money("price");
            var down = r.Money("downPayment") ?? 0;
            var months = r.Int("months");
            var installment = r.Money("installmentAmount");
            var firstDue = r.Date("firstDueDate");
            var paid = r.Money("paidSoFar") ?? 0;

            if (no is not null && (takenNos.Contains(no) || !seenNos.Add(no))) r.Error("contractNo", $"رقم العقد {no} متكرر أو متسجل قبل كده.");
            if (months is < 1 or > 120) r.Error("months", "عدد الأقساط من 1 لـ 120.");
            if (installment is 0) r.Error("installmentAmount", "قيمة القسط لازم تكون أكبر من صفر.");
            Product? product = null;
            if (sku is not null && !products.TryGetValue(sku, out product)) r.Error("sku", $"مفيش منتج بالكود {sku}.");

            // Existing customer (national ID first, then phone) or a new one from this row.
            int? customerId = nationalId is not null ? lookup(nationalId) : null;
            customerId ??= phone is not null ? lookup(phone) : null;
            Customer? newCustomer = null;
            if (customerId is null)
            {
                var key = nationalId ?? phone;
                if (key is not null && newCustomers.TryGetValue(key, out var already))
                {
                    newCustomer = already;
                }
                else
                {
                    newCustomer = ReadCustomer(r, existingIds, seenIds);
                    if (newCustomer is not null && key is not null) newCustomers[key] = newCustomer;
                }
            }

            if (no is null || date is null || item is null || price is null || months is null or < 1 or > 120 || installment is null or 0 || firstDue is null) continue;
            if (customerId is null && newCustomer is null) continue;

            var schedule = Enumerable.Range(0, months.Value).Select(i => new LegacyScheduleRow(firstDue.Value.AddMonths(i), installment.Value)).ToList();
            var total = installment.Value * months.Value;
            if (down > price) r.Error("downPayment", "المقدم أكبر من السعر.");
            if (paid > total) r.Error("paidSoFar", $"المدفوع ({paid:N0}) أكبر من إجمالي الأقساط ({total:N0}).");
            if (total + down < price) r.Warning("installmentAmount", $"المقدم + الأقساط ({total + down:N0}) أقل من السعر ({price:N0}).");
            else if (total + down != price) r.Warning("installmentAmount", $"المقدم + الأقساط ({total + down:N0}) مختلف عن السعر ({price:N0}): الفرق هيتسجل فوايد.");

            parsed.Add((customerId, newCustomer,
                new CreateLegacyContractRequest(customerId ?? 0, no, date.Value, item, product?.Id, price.Value, down, schedule, [], null),
                product?.CostPrice ?? 0, paid));
        }

        return async token =>
        {
            foreach (var c in newCustomers.Values)
            {
                c.ImportBatchId = batchId;
                db.Customers.Add(c);
            }

            await db.SaveChangesAsync(token);
            foreach (var p in parsed)
            {
                var request = p.Request with { CustomerId = p.CustomerId ?? p.NewCustomer!.Id };

                // Paid so far: one legacy payment per installment it covers, dated on that installment's due date.
                var payments = new List<LegacyPaymentRow>();
                var left = p.PaidSoFar;
                foreach (var row in request.Schedule)
                {
                    if (left <= 0) break;
                    var pay = Math.Min(left, row.Amount);
                    payments.Add(new LegacyPaymentRow(row.DueDate, pay));
                    left -= pay;
                }

                await AddLegacySaleAsync(request, p.Cost, payments, batchId, token);
            }
        };
    }

    private async Task AddLegacySaleAsync(CreateLegacyContractRequest request, decimal unitCost, IReadOnlyList<LegacyPaymentRow> payments, int batchId, CancellationToken ct)
    {
        var sale = SaleService.BuildLegacySale(request, unitCost, batchId);
        sale.SaleNo = await numbers.NextSaleNoAsync(ct);
        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        await sales.AddLegacyPaymentsAsync(sale, request.DownPayment, payments, batchId, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Finds a customer id by national ID or phone.</summary>
    private async Task<Func<string, int?>> CustomerLookupAsync(CancellationToken ct)
    {
        var customers = await db.Customers.Select(c => new { c.Id, c.NationalId, c.Phone }).ToListAsync(ct);
        var byNationalId = customers.Where(c => c.NationalId != null).GroupBy(c => c.NationalId!).ToDictionary(g => g.Key, g => g.First().Id);
        var byPhone = customers.GroupBy(c => c.Phone).ToDictionary(g => g.Key, g => g.First().Id);
        return key => byNationalId.TryGetValue(key, out var id) ? id : byPhone.TryGetValue(key, out var pid) ? pid : null;
    }

    private async Task<int> MaxRowsAsync(CancellationToken ct)
    {
        var value = await db.PlatformSettings.Where(s => s.Key == PlatformSettingKeys.ImportMaxRows).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var max) ? max : 10_000;
    }

    private static bool IsNationalId(string value) => value.Length == 14 && value.All(char.IsAsciiDigit);

    private static ImportBatchDto ToDto(ImportBatch b, IReadOnlyList<ImportRowErrorDto> errors) => new(
        b.Id, b.ImportType, b.FileName, b.Status, b.TotalRows, b.ValidRows, b.WarningRows, b.ErrorRows, b.FailureMessage,
        b.CreatedAt, b.CommittedAt, b.RolledBackAt,
        CanCommit: b.Status == ImportStatus.Validated && b.ErrorRows == 0,
        CanRollback: false,
        errors);
}
