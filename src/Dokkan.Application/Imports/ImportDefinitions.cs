using System.Globalization;
using System.Text;
using Dokkan.Domain.Enums;

namespace Dokkan.Application.Imports;

public sealed record ImportColumn(string Key, string HeaderAr, string HeaderEn, bool Required, string Example);

/// <summary>Template columns per import type. Headers are matched in Arabic or English, case-insensitively.</summary>
public static class ImportDefinitions
{
    public static IReadOnlyList<ImportColumn> Columns(ImportType type) => type switch
    {
        ImportType.Products =>
        [
            new("sku", "الكود", "SKU", true, "TV-55"),
            new("name", "اسم المنتج", "Name", true, "شاشة 55 بوصة"),
            new("category", "التصنيف", "Category", false, "شاشات"),
            new("sellingPrice", "سعر البيع", "Selling price", true, "18000"),
            new("costPrice", "سعر التكلفة", "Cost price", false, "15000"),
            new("reorderLevel", "حد إعادة الطلب", "Reorder level", false, "2"),
            new("openingQty", "الكمية الحالية", "Opening quantity", false, "5"),
        ],
        ImportType.Customers =>
        [
            new("name", "اسم العميل", "Name", true, "محمد أحمد علي"),
            new("nationalId", "الرقم القومي", "National ID", false, "29001011234567"),
            new("phone", "الموبايل", "Phone", true, "01001234567"),
            new("phone2", "موبايل 2", "Phone 2", false, ""),
            new("address", "العنوان", "Address", false, "شارع النصر، المنصورة"),
            new("notes", "ملاحظات", "Notes", false, ""),
            new("guarantorName", "اسم الضامن", "Guarantor name", false, ""),
            new("guarantorNationalId", "الرقم القومي للضامن", "Guarantor national ID", false, ""),
            new("guarantorPhone", "موبايل الضامن", "Guarantor phone", false, ""),
        ],
        ImportType.LegacyContracts =>
        [
            new("contractNo", "رقم العقد", "Contract no", true, "A-100"),
            new("customer", "الرقم القومي أو موبايل العميل", "Customer national ID or phone", true, "29001011234567"),
            new("contractDate", "تاريخ العقد", "Contract date", true, "2026-01-15"),
            new("item", "الصنف", "Item", true, "ثلاجة 16 قدم"),
            new("sku", "كود المنتج", "Product SKU", false, ""),
            new("price", "السعر", "Price", true, "20000"),
            new("downPayment", "المقدم", "Down payment", false, "4000"),
            new("seqNo", "رقم القسط", "Installment no", true, "1"),
            new("dueDate", "تاريخ الاستحقاق", "Due date", true, "2026-02-15"),
            new("amount", "قيمة القسط", "Installment amount", true, "1600"),
        ],
        ImportType.Payments =>
        [
            new("contractNo", "رقم العقد", "Contract no", true, "A-100"),
            new("paymentDate", "تاريخ الدفع", "Payment date", true, "2026-02-15"),
            new("amount", "المبلغ", "Amount", true, "1600"),
        ],
        ImportType.OneRowContracts =>
        [
            new("name", "اسم العميل", "Customer name", true, "محمد أحمد علي"),
            new("nationalId", "الرقم القومي", "National ID", false, "29001011234567"),
            new("phone", "الموبايل", "Phone", true, "01001234567"),
            new("address", "العنوان", "Address", false, ""),
            new("contractNo", "رقم العقد", "Contract no", true, "A-100"),
            new("contractDate", "تاريخ العقد", "Contract date", true, "2026-01-15"),
            new("item", "الصنف", "Item", true, "ثلاجة 16 قدم"),
            new("sku", "كود المنتج", "Product SKU", false, ""),
            new("price", "السعر", "Price", true, "20000"),
            new("downPayment", "المقدم", "Down payment", false, "4000"),
            new("months", "عدد الأقساط", "Installments", true, "12"),
            new("installmentAmount", "قيمة القسط", "Installment amount", true, "1600"),
            new("firstDueDate", "تاريخ أول قسط", "First due date", true, "2026-02-15"),
            new("paidSoFar", "المدفوع من الأقساط", "Paid so far", false, "3200"),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static string SheetName(ImportType type) => type switch
    {
        ImportType.Products => "المنتجات",
        ImportType.Customers => "العملاء",
        ImportType.LegacyContracts => "العقود القديمة",
        ImportType.Payments => "الأقساط المدفوعة",
        _ => "عقد في صف",
    };
}

/// <summary>Reads typed values out of a sheet row and collects Arabic errors.</summary>
public sealed class RowReader(SheetRow row, IReadOnlyList<ImportColumn> columns, List<RowIssue> issues)
{
    public int RowNumber => row.RowNumber;

    public string? Text(string key, int maxLength = 200)
    {
        var column = Column(key);
        var value = Raw(column);
        if (value is null)
        {
            if (column.Required) Error(column, $"العمود \"{column.HeaderAr}\" مطلوب.");
            return null;
        }

        if (value.Length > maxLength)
        {
            Error(column, $"\"{column.HeaderAr}\" أطول من {maxLength} حرف.");
            return null;
        }

        return value;
    }

    /// <summary>Like <see cref="Text"/>, but returns null when this import type has no such column.</summary>
    public string? TryText(string key, int maxLength = 200) =>
        columns.Any(c => c.Key == key) ? Text(key, maxLength) : null;

    public decimal? Money(string key)
    {
        var column = Column(key);
        var value = Raw(column);
        if (value is null)
        {
            if (column.Required) Error(column, $"العمود \"{column.HeaderAr}\" مطلوب.");
            return null;
        }

        if (!decimal.TryParse(value.Replace(",", "", StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) || number < 0)
        {
            Error(column, $"\"{column.HeaderAr}\" لازم يكون رقم موجب (القيمة: {value}).");
            return null;
        }

        return number;
    }

    public int? Int(string key)
    {
        var number = Money(key);
        if (number is null) return null;
        if (number != decimal.Floor(number.Value))
        {
            Error(Column(key), $"\"{Column(key).HeaderAr}\" لازم يكون رقم صحيح.");
            return null;
        }

        return (int)number.Value;
    }

    public DateOnly? Date(string key)
    {
        var column = Column(key);
        var value = Raw(column);
        if (value is null)
        {
            if (column.Required) Error(column, $"العمود \"{column.HeaderAr}\" مطلوب.");
            return null;
        }

        string[] formats = ["yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "yyyy/M/d"];
        if (DateOnly.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;

        Error(column, $"\"{column.HeaderAr}\" تاريخ غير صحيح (القيمة: {value}). استخدم يوم/شهر/سنة.");
        return null;
    }

    public void Error(string key, string message) => Error(Column(key), message);

    public void Warning(string key, string message) =>
        issues.Add(new RowIssue(row.RowNumber, Column(key).HeaderAr, message, ImportSeverity.Warning));

    private void Error(ImportColumn column, string message) =>
        issues.Add(new RowIssue(row.RowNumber, column.HeaderAr, message, ImportSeverity.Error));

    private ImportColumn Column(string key) => columns.First(c => c.Key == key);

    private string? Raw(ImportColumn column)
    {
        foreach (var header in new[] { column.HeaderAr, column.HeaderEn, column.Key })
        {
            if (row.Values.TryGetValue(header, out var v) && !string.IsNullOrWhiteSpace(v)) return NormalizeDigits(v.Trim());
        }

        return null;
    }

    /// <summary>Arabic-Indic and Persian digits to ASCII; Arabic decimal separator to '.'.</summary>
    public static string NormalizeDigits(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(ch switch
            {
                >= '٠' and <= '٩' => (char)('0' + (ch - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (ch - '۰')),
                '٫' => '.',
                '٬' => ',',
                _ => ch,
            });
        }

        return sb.ToString();
    }
}

public sealed record RowIssue(int RowNumber, string? ColumnName, string Message, ImportSeverity Severity);
