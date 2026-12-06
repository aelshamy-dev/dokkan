using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Customers;

public class Customer : TenantEntity, ISoftDelete
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Egyptian national ID (14 digits). Unique per tenant when present.</summary>
    public string? NationalId { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string? Phone2 { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    public int? ImportBatchId { get; set; }
    public bool IsDeleted { get; set; }

    public Guarantor? Guarantor { get; set; }
}
