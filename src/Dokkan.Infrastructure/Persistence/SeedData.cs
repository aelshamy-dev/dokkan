using Dokkan.Domain;

namespace Dokkan.Infrastructure.Persistence;

/// <summary>
/// Fixed ids for reference data seeded by migrations (HasData).
/// Prices are seed values only: after go-live the admin changes them in the database.
/// </summary>
public static class SeedData
{
    public static readonly DateOnly PricesEffectiveFrom = new(2026, 1, 1);

    public static class FeatureIds
    {
        public const int Inventory = 1;
        public const int ProfitReports = 2;
    }

    public static class PlanTierIds
    {
        public const int Starter = 1;
        public const int Growth = 2;
        public const int Pro = 3;
        public const int Enterprise = 4;
    }

    public static class RoleIds
    {
        public const string Owner = "8d1c4c2e-0a52-4c8b-9a41-0f7f3d0b1a01";
        public const string Staff = "8d1c4c2e-0a52-4c8b-9a41-0f7f3d0b1a02";
        public const string PlatformAdmin = "8d1c4c2e-0a52-4c8b-9a41-0f7f3d0b1a03";
    }

    public static readonly (string Id, string Name)[] RolesSeed =
    [
        (RoleIds.Owner, Roles.Owner),
        (RoleIds.Staff, Roles.Staff),
        (RoleIds.PlatformAdmin, Roles.PlatformAdmin),
    ];
}
