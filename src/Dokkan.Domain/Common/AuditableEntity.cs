namespace Dokkan.Domain.Common;

public abstract class AuditableEntity<TKey> : BaseEntity<TKey>, IAuditable
{
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public abstract class AuditableEntity : AuditableEntity<int>;

/// <summary>Auditable entity owned by a tenant. Most business tables derive from this.</summary>
public abstract class TenantEntity<TKey> : AuditableEntity<TKey>, ITenantOwned
{
    public int TenantId { get; set; }
}

public abstract class TenantEntity : TenantEntity<int>;
