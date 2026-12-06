using System.Globalization;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Sales;

/// <summary>Sale and receipt numbers: tenant prefix + gap-free running number. Call inside the saving transaction.</summary>
public sealed class DocumentNumbers(IAppDbContext db, ISequenceGenerator sequences)
{
    public async Task<string> NextSaleNoAsync(CancellationToken ct)
    {
        var prefix = await db.TenantSettings.Select(s => s.ContractPrefix).FirstOrDefaultAsync(ct);
        return Format(prefix, await sequences.NextAsync(SequenceNames.Sale, ct));
    }

    public async Task<string> NextReceiptNoAsync(CancellationToken ct)
    {
        var prefix = await db.TenantSettings.Select(s => s.ReceiptPrefix).FirstOrDefaultAsync(ct);
        return Format(prefix, await sequences.NextAsync(SequenceNames.Receipt, ct));
    }

    private static string Format(string? prefix, long number) =>
        (prefix ?? string.Empty) + number.ToString("D5", CultureInfo.InvariantCulture);
}
