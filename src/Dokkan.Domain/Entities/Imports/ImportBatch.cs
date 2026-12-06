using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Imports;

/// <summary>One uploaded Excel file. Every row it creates carries its ImportBatchId so it can be rolled back.</summary>
public class ImportBatch : TenantEntity
{
    public ImportType ImportType { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public ImportStatus Status { get; set; } = ImportStatus.Uploaded;
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int WarningRows { get; set; }
    public int ErrorRows { get; set; }
    public string? JobId { get; set; }
    public string? FailureMessage { get; set; }
    public DateTime? CommittedAt { get; set; }
    public DateTime? RolledBackAt { get; set; }

    public List<ImportRowError> Errors { get; set; } = [];
}
