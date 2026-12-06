using Dokkan.Application.Common.Models;

namespace Dokkan.Application.Customers;

public sealed record GuarantorDto(string FullName, string? NationalId, string? Phone, string? Address, string? Relation);

public sealed record CustomerListItemDto(
    int Id,
    string FullName,
    string? NationalId,
    string Phone,
    string? Address,
    int ActiveContracts,
    decimal Outstanding);

public sealed record CustomerDto(
    int Id,
    string FullName,
    string? NationalId,
    string Phone,
    string? Phone2,
    string? Address,
    string? Notes,
    GuarantorDto? Guarantor);

public sealed record SaveCustomerRequest(
    string FullName,
    string? NationalId,
    string Phone,
    string? Phone2,
    string? Address,
    string? Notes,
    GuarantorDto? Guarantor);

public sealed record CustomerQuery : PageQuery
{
    /// <summary>Only customers with unfinished installments ("active customers").</summary>
    public bool ActiveOnly { get; init; }
}
