using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Dokkan.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Second line of defence for multi-tenancy (the first is the query filter):
/// stamps TenantId on new rows and refuses to write a row that belongs to another tenant.
/// </summary>
public sealed class TenantStampInterceptor(ITenantContext tenantContext) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var current = tenantContext.TenantId;

        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity.TenantId == 0)
                    {
                        entry.Entity.TenantId = current
                            ?? throw new InvalidOperationException($"Cannot add {entry.Metadata.ClrType.Name} without a tenant.");
                    }
                    else if (current is not null && entry.Entity.TenantId != current)
                    {
                        throw new InvalidOperationException($"Cannot add {entry.Metadata.ClrType.Name} for another tenant.");
                    }

                    break;

                case EntityState.Modified or EntityState.Deleted:
                    if (entry.Property(e => e.TenantId).IsModified)
                    {
                        throw new InvalidOperationException("TenantId cannot be changed.");
                    }

                    if (current is not null && entry.Entity.TenantId != current)
                    {
                        throw new InvalidOperationException($"Cannot change {entry.Metadata.ClrType.Name} of another tenant.");
                    }

                    break;
            }
        }
    }
}
