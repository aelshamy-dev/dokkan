namespace Dokkan.Domain.Enums;

public enum ImportType : byte
{
    Products = 1,
    Customers = 2,
    LegacyContracts = 3,
    Payments = 4,

    /// <summary>Simple template: one row per contract (customer + contract + paid so far).</summary>
    OneRowContracts = 5,
}

public enum ImportStatus : byte
{
    Uploaded = 1,
    Validating = 2,
    Validated = 3,
    Committing = 4,
    Committed = 5,
    RolledBack = 6,
    Failed = 7,
}

public enum ImportSeverity : byte
{
    Error = 1,
    Warning = 2,
}
