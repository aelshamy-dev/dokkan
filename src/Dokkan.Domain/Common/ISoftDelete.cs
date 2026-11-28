namespace Dokkan.Domain.Common;

/// <summary>Master data that is hidden instead of deleted (products, customers, plans).</summary>
public interface ISoftDelete
{
    bool IsDeleted { get; set; }
}
