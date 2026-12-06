namespace Dokkan.Domain;

/// <summary>Role names. Stored in AspNetRoles and carried in the JWT "role" claim.</summary>
public static class Roles
{
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string PlatformAdmin = "PlatformAdmin";
}

/// <summary>Codes of rows in the Features table. Data is always recorded; flags control visibility only.</summary>
public static class FeatureCodes
{
    public const string Inventory = "Inventory";
    public const string ProfitReports = "ProfitReports";
}

/// <summary>Keys of rows in the PlatformSettings table.</summary>
public static class PlatformSettingKeys
{
    public const string TrialDays = "TrialDays";
    public const string AnnualMonthsCharged = "AnnualMonthsCharged";
    public const string ImportMaxRows = "ImportMaxRows";
    public const string UsageWarningPercent = "UsageWarningPercent";
    public const string AdminEmail = "AdminEmail";
}

/// <summary>Names of per-tenant number sequences in TenantSequences.</summary>
public static class SequenceNames
{
    public const string Sale = "Sale";
    public const string Receipt = "Receipt";
}
