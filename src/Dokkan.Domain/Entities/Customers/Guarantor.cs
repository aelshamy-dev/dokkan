using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Customers;

/// <summary>Optional guarantor of a customer (one per customer).</summary>
public class Guarantor : TenantEntity
{
    public int CustomerId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Relation { get; set; }
}
