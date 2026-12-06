using Dokkan.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Infrastructure.Persistence;

/// <summary>
/// Atomically takes the next number from TenantSequences (UPDLOCK row lock).
/// Run it inside the transaction that saves the sale/receipt so a rollback also returns the number.
/// </summary>
public sealed class SequenceGenerator(AppDbContext db, ITenantContext tenantContext) : ISequenceGenerator
{
    public async Task<long> NextAsync(string sequenceName, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("A tenant is required to generate numbers.");

        var values = await db.Database
            .SqlQuery<long>($"""
                UPDATE TenantSequences WITH (UPDLOCK, ROWLOCK)
                SET NextValue = NextValue + 1
                OUTPUT deleted.NextValue AS [Value]
                WHERE TenantId = {tenantId} AND Name = {sequenceName}
                """)
            .ToListAsync(cancellationToken);

        return values.Count == 1
            ? values[0]
            : throw new InvalidOperationException($"Sequence '{sequenceName}' is not set up for tenant {tenantId}.");
    }
}
