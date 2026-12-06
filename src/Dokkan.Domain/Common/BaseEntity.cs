namespace Dokkan.Domain.Common;

/// <summary>Base class for all entities. Default key is an int identity.</summary>
public abstract class BaseEntity<TKey>
{
    public TKey Id { get; set; } = default!;
}

public abstract class BaseEntity : BaseEntity<int>;
