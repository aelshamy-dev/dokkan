using Dokkan.Application.Calculator;
using Dokkan.Application.Common.Models;
using Dokkan.Domain.Enums;

namespace Dokkan.Application.Sales;

public sealed record SaleLineRequest(int ProductId, int Quantity, decimal? UnitPrice);

/// <summary>
/// New sale. Cash: lines + optional customer. Installment: customer + terms are required.
/// InstallmentPlanId only records which template prefilled the form; Terms are what count.
/// </summary>
public sealed record CreateSaleRequest(
    SaleType SaleType,
    int? CustomerId,
    DateOnly? SaleDate,
    IReadOnlyList<SaleLineRequest> Lines,
    decimal DiscountAmount,
    int? InstallmentPlanId,
    TermsDto? Terms,
    PaymentMethod PaymentMethod,
    string? Notes);

public sealed record CreateSaleResult(SaleDto Sale, IReadOnlyList<string> Warnings, long? ReceiptId);

public sealed record CancelSaleRequest(string Reason);

public sealed record SaleLineDto(int Id, int? ProductId, string Description, int Quantity, decimal UnitPrice, decimal? UnitCost, decimal LineTotal);

public sealed record InstallmentDto(
    int Id, int SeqNo, DateOnly DueDate, decimal Amount, decimal PrincipalPart, decimal InterestPart, decimal FeePart,
    decimal PaidAmount, decimal RebateAmount, decimal Remaining, InstallmentStatus Status, DateTime? PaidAt, bool IsOverdue);

public sealed record PaymentSummaryDto(
    long Id, string ReceiptNo, DateOnly PaymentDate, decimal Amount, decimal RebateAmount, PaymentType PaymentType,
    PaymentMethod Method, bool IsVoided, string? VoidReason, bool IsLegacy);

public sealed record SaleTermsDto(
    DownPaymentType DownPaymentType, decimal DownPaymentValue, decimal DownPaymentAmount, int Months,
    InterestMethod InterestMethod, decimal AnnualRate, decimal InterestAmount,
    AdminFeeType AdminFeeType, decimal AdminFeeValue, AdminFeeTiming AdminFeeTiming, decimal AdminFeeAmount,
    RebateMethod RebateMethod, decimal FinancedAmount, decimal InstallmentAmount, decimal TotalPayable, DateOnly FirstDueDate,
    decimal FixedInterestAmount = 0);

public sealed record SaleCustomerDto(int Id, string FullName, string Phone, string? NationalId, string? Address);

public sealed record SaleDto(
    int Id,
    string SaleNo,
    SaleType SaleType,
    SaleStatus Status,
    DateOnly SaleDate,
    SaleCustomerDto? Customer,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal TotalPrice,
    SaleTermsDto? Terms,
    bool IsLegacy,
    string? LegacyContractNo,
    string? Notes,
    DateTime? CancelledAt,
    string? CancelReason,
    decimal PaidTotal,
    decimal Outstanding,
    IReadOnlyList<SaleLineDto> Lines,
    IReadOnlyList<InstallmentDto> Installments,
    IReadOnlyList<PaymentSummaryDto> Payments);

public sealed record SaleListItemDto(
    int Id,
    string SaleNo,
    SaleType SaleType,
    SaleStatus Status,
    DateOnly SaleDate,
    int? CustomerId,
    string? CustomerName,
    decimal TotalPrice,
    decimal TotalPayable,
    decimal Outstanding,
    bool IsLegacy);

public sealed record SaleQuery : PageQuery
{
    public SaleType? SaleType { get; init; }
    public SaleStatus? Status { get; init; }
    public int? CustomerId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}

// ---- Legacy contracts ----

public sealed record LegacyScheduleRow(DateOnly DueDate, decimal Amount);

public sealed record LegacyPaymentRow(DateOnly PaymentDate, decimal Amount);

/// <summary>An existing paper contract. The schedule is stored as given and never recalculated; no stock impact.</summary>
public sealed record CreateLegacyContractRequest(
    int CustomerId,
    string LegacyContractNo,
    DateOnly SaleDate,
    string ItemDescription,
    int? ProductId,
    decimal TotalPrice,
    decimal DownPayment,
    IReadOnlyList<LegacyScheduleRow> Schedule,
    IReadOnlyList<LegacyPaymentRow> Payments,
    string? Notes);
