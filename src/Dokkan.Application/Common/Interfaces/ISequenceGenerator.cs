namespace Dokkan.Application.Common.Interfaces;

/// <summary>Gap-free running numbers per tenant. Call inside the same transaction that uses the number.</summary>
public interface ISequenceGenerator
{
    Task<long> NextAsync(string sequenceName, CancellationToken cancellationToken = default);
}
