using System.Linq.Expressions;

namespace Dokkan.Application.Imports;

/// <summary>One data row of the sheet: Excel row number + values by header (trimmed strings; dates as yyyy-MM-dd).</summary>
public sealed record SheetRow(int RowNumber, IReadOnlyDictionary<string, string> Values);

/// <summary>Reads and writes .xlsx files (ClosedXML in Infrastructure).</summary>
public interface IExcelService
{
    /// <summary>Reads the first worksheet; the first non-empty row is the header row. Empty rows are skipped.</summary>
    IReadOnlyList<SheetRow> Read(Stream content);

    /// <summary>A template with the given headers and one example row.</summary>
    byte[] CreateTemplate(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<string> example);
}

/// <summary>Background jobs (Hangfire). When jobs are off, the work runs inline.</summary>
public interface IBackgroundJobs
{
    bool IsEnabled { get; }

    /// <summary>Queues the call and returns the job id.</summary>
    string Enqueue<T>(Expression<Func<T, Task>> call) where T : notnull;
}
