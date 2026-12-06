using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Common.Validation;
using Dokkan.Application.Subscriptions;
using Dokkan.Domain.Entities.Customers;
using Dokkan.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Customers;

public interface ICustomerService
{
    Task<PagedResult<CustomerListItemDto>> GetCustomersAsync(CustomerQuery query, CancellationToken ct = default);
    Task<CustomerDto> GetCustomerAsync(int id, CancellationToken ct = default);
    Task<CustomerDto> CreateCustomerAsync(SaveCustomerRequest request, CancellationToken ct = default);
    Task<CustomerDto> UpdateCustomerAsync(int id, SaveCustomerRequest request, CancellationToken ct = default);
    Task DeleteCustomerAsync(int id, CancellationToken ct = default);
}

public sealed class CustomerService(
    IAppDbContext db,
    ISubscriptionGuard guard,
    IValidator<SaveCustomerRequest> validator) : ICustomerService
{
    public async Task<PagedResult<CustomerListItemDto>> GetCustomersAsync(CustomerQuery query, CancellationToken ct = default)
    {
        var customers = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            customers = customers.Where(c => c.FullName.Contains(s) || c.Phone.Contains(s) || (c.NationalId != null && c.NationalId.Contains(s)));
        }

        if (query.ActiveOnly)
        {
            customers = customers.Where(c => db.Sales.Any(s => s.CustomerId == c.Id && s.Status == SaleStatus.Active));
        }

        var projected = customers
            .OrderBy(c => c.FullName)
            .Select(c => new CustomerListItemDto(
                c.Id,
                c.FullName,
                c.NationalId,
                c.Phone,
                c.Address,
                db.Sales.Count(s => s.CustomerId == c.Id && s.Status == SaleStatus.Active),
                db.Installments
                    .Where(i => i.Sale.CustomerId == c.Id && i.Sale.Status == SaleStatus.Active)
                    .Sum(i => (decimal?)(i.Amount - i.PaidAmount - i.RebateAmount)) ?? 0m));

        return await projected.ToPagedAsync(query, ct);
    }

    public async Task<CustomerDto> GetCustomerAsync(int id, CancellationToken ct = default)
    {
        var c = await db.Customers.AsNoTracking().Include(x => x.Guarantor).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException(nameof(Customer), id);
        return ToDto(c);
    }

    public async Task<CustomerDto> CreateCustomerAsync(SaveCustomerRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        await guard.EnsureCanAddCustomerAsync(ct);
        await EnsureNationalIdIsFreeAsync(request.NationalId, null, ct);

        var customer = new Customer();
        Apply(customer, request);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return ToDto(customer);
    }

    public async Task<CustomerDto> UpdateCustomerAsync(int id, SaveCustomerRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var customer = await db.Customers.Include(c => c.Guarantor).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException(nameof(Customer), id);
        await EnsureNationalIdIsFreeAsync(request.NationalId, id, ct);

        Apply(customer, request);
        await db.SaveChangesAsync(ct);
        return ToDto(customer);
    }

    public async Task DeleteCustomerAsync(int id, CancellationToken ct = default)
    {
        var customer = await db.Customers.FindAsync([id], ct) ?? throw new NotFoundException(nameof(Customer), id);
        if (await db.Sales.AnyAsync(s => s.CustomerId == id && s.Status == SaleStatus.Active, ct))
        {
            throw new BusinessRuleException("CustomerHasActiveContracts", "مينفعش تمسح عميل عليه أقساط لسه ما خلصتش.");
        }

        customer.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    private void Apply(Customer customer, SaveCustomerRequest request)
    {
        customer.FullName = request.FullName.Trim();
        customer.NationalId = NullIfEmpty(request.NationalId);
        customer.Phone = request.Phone.Trim();
        customer.Phone2 = NullIfEmpty(request.Phone2);
        customer.Address = NullIfEmpty(request.Address);
        customer.Notes = NullIfEmpty(request.Notes);

        if (request.Guarantor is { } g)
        {
            customer.Guarantor ??= new Guarantor();
            customer.Guarantor.FullName = g.FullName.Trim();
            customer.Guarantor.NationalId = NullIfEmpty(g.NationalId);
            customer.Guarantor.Phone = NullIfEmpty(g.Phone);
            customer.Guarantor.Address = NullIfEmpty(g.Address);
            customer.Guarantor.Relation = NullIfEmpty(g.Relation);
        }
        else if (customer.Guarantor is not null)
        {
            db.Guarantors.Remove(customer.Guarantor);
            customer.Guarantor = null;
        }
    }

    private async Task EnsureNationalIdIsFreeAsync(string? nationalId, int? exceptId, CancellationToken ct)
    {
        var value = NullIfEmpty(nationalId);
        if (value is not null && await db.Customers.IgnoreQueryFilters([QueryFilters.SoftDelete]).AnyAsync(c => c.NationalId == value && c.Id != exceptId, ct))
        {
            throw new BusinessRuleException("NationalIdTaken", "الرقم القومي ده مسجل لعميل تاني.");
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static CustomerDto ToDto(Customer c) => new(
        c.Id, c.FullName, c.NationalId, c.Phone, c.Phone2, c.Address, c.Notes,
        c.Guarantor is { } g ? new GuarantorDto(g.FullName, g.NationalId, g.Phone, g.Address, g.Relation) : null);
}
