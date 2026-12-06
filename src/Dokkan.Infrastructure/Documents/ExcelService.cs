using System.Globalization;
using ClosedXML.Excel;
using Dokkan.Application.Imports;

namespace Dokkan.Infrastructure.Documents;

/// <summary>ClosedXML-based .xlsx reader/writer.</summary>
public sealed class ExcelService : IExcelService
{
    public IReadOnlyList<SheetRow> Read(Stream content)
    {
        using var workbook = new XLWorkbook(content);
        var sheet = workbook.Worksheets.First();
        var used = sheet.RangeUsed();
        if (used is null)
        {
            return [];
        }

        var headerRow = used.FirstRow();
        var headers = headerRow.Cells().Select(c => (c.Address.ColumnNumber, Name: c.GetString().Trim())).Where(h => h.Name.Length > 0).ToList();
        var rows = new List<SheetRow>();

        foreach (var row in used.RowsUsed().Skip(1))
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (column, name) in headers)
            {
                var cell = row.WorksheetRow().Cell(column);
                values[name] = CellText(cell);
            }

            if (values.Values.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new SheetRow(row.RowNumber(), values));
        }

        return rows;
    }

    public byte[] CreateTemplate(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<string> example)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(sheetName.Length > 31 ? sheetName[..31] : sheetName);
        sheet.RightToLeft = true;

        for (var i = 0; i < headers.Count; i++)
        {
            var header = sheet.Cell(1, i + 1);
            header.Value = headers[i];
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0F2F1");
            sheet.Cell(2, i + 1).Value = i < example.Count ? example[i] : string.Empty;
            sheet.Column(i + 1).Style.NumberFormat.Format = "@"; // text: keeps leading zeros of phones and national IDs
        }

        sheet.Columns().AdjustToContents(8.0, 40.0);
        sheet.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string CellText(IXLCell cell)
    {
        var value = cell.Value;
        if (value.IsDateTime)
        {
            return value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (value.IsNumber)
        {
            var number = value.GetNumber();
            return number.ToString(number == Math.Floor(number) ? "0" : "0.##########", CultureInfo.InvariantCulture);
        }

        return cell.GetString().Trim();
    }
}
