using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Imports;

public class ImportRowError : TenantEntity
{
    public int ImportBatchId { get; set; }
    public int RowNumber { get; set; }
    public string? ColumnName { get; set; }
    public string MessageAr { get; set; } = string.Empty;
    public ImportSeverity Severity { get; set; }
}
