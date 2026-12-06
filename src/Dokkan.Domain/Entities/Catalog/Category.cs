using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Catalog;

public class Category : TenantEntity, ISoftDelete
{
    public string Name { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
}
