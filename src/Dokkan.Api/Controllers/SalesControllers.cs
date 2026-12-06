using Dokkan.Api.Services;
using Dokkan.Application.Calculator;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Customers;
using Dokkan.Application.Dashboard;
using Dokkan.Application.InstallmentPlans;
using Dokkan.Application.Payments;
using Dokkan.Application.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dokkan.Api.Controllers;

[ApiController]
[Route("api/customers")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class CustomersController(ICustomerService customers) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<CustomerListItemDto>> List([FromQuery] CustomerQuery query, CancellationToken ct) => customers.GetCustomersAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<CustomerDto> Get(int id, CancellationToken ct) => customers.GetCustomerAsync(id, ct);

    /// <summary>Blocked (409 CustomerLimitReached) only when active customers are at the tier limit.</summary>
    [HttpPost]
    public Task<CustomerDto> Create(SaveCustomerRequest request, CancellationToken ct) => customers.CreateCustomerAsync(request, ct);

    [HttpPut("{id:int}")]
    public Task<CustomerDto> Update(int id, SaveCustomerRequest request, CancellationToken ct) => customers.UpdateCustomerAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await customers.DeleteCustomerAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Estimate only: nothing is saved.</summary>
[ApiController]
[Route("api/calculator")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class CalculatorController(ICalculatorService calculator) : ControllerBase
{
    [HttpPost("quote")]
    public Task<QuoteDto> Quote(QuoteRequest request, CancellationToken ct) => calculator.QuoteAsync(request, ct);
}

[ApiController]
[Route("api/installment-plans")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class InstallmentPlansController(IInstallmentPlanService plans) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<InstallmentPlanDto>> List([FromQuery] bool activeOnly, CancellationToken ct) => plans.GetPlansAsync(activeOnly, ct);

    [HttpPost]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<InstallmentPlanDto> Create(SaveInstallmentPlanRequest request, CancellationToken ct) => plans.CreatePlanAsync(request, ct);

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<InstallmentPlanDto> Update(int id, SaveInstallmentPlanRequest request, CancellationToken ct) => plans.UpdatePlanAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await plans.DeletePlanAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/sales")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class SalesController(ISaleService sales) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<SaleListItemDto>> List([FromQuery] SaleQuery query, CancellationToken ct) => sales.GetSalesAsync(query, ct);

    /// <summary>The contract (terms, schedule, payments). Also the data for the printable contract.</summary>
    [HttpGet("{id:int}")]
    public Task<SaleDto> Get(int id, CancellationToken ct) => sales.GetSaleAsync(id, ct);

    /// <summary>Blocked (409 SubscriptionExpired) after the trial/period ended without payment.</summary>
    [HttpPost]
    public Task<CreateSaleResult> Create(CreateSaleRequest request, CancellationToken ct) => sales.CreateSaleAsync(request, ct);

    /// <summary>Cancels the sale, voids its receipts and puts the stock back.</summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<SaleDto> Cancel(int id, CancelSaleRequest request, CancellationToken ct) => sales.CancelSaleAsync(id, request, ct);

    /// <summary>An existing paper contract with its original schedule (no stock impact, never recalculated).</summary>
    [HttpPost("legacy")]
    public Task<SaleDto> CreateLegacy(CreateLegacyContractRequest request, CancellationToken ct) => sales.CreateLegacyContractAsync(request, ct);
}

/// <summary>Collections are never blocked by subscription state or limits.</summary>
[ApiController]
[Route("api/payments")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class PaymentsController(IPaymentService payments) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<PaymentListItemDto>> List([FromQuery] PaymentQuery query, CancellationToken ct) => payments.GetPaymentsAsync(query, ct);

    [HttpPost]
    public Task<ReceiptDto> Record(RecordPaymentRequest request, CancellationToken ct) => payments.RecordPaymentAsync(request, ct);

    /// <summary>Several contracts of one customer in one go: one receipt per contract, all saved or none.</summary>
    [HttpPost("batch")]
    public Task<IReadOnlyList<ReceiptDto>> RecordBatch(RecordBatchPaymentRequest request, CancellationToken ct) => payments.RecordBatchPaymentAsync(request, ct);

    [HttpGet("settlement-quote/{saleId:int}")]
    public Task<SettlementQuoteDto> SettlementQuote(int saleId, [FromQuery] DateOnly? date, CancellationToken ct) => payments.QuoteSettlementAsync(saleId, date, ct);

    [HttpPost("settle")]
    public Task<ReceiptDto> Settle(SettleRequest request, CancellationToken ct) => payments.SettleAsync(request, ct);

    [HttpGet("{id:long}/receipt")]
    public Task<ReceiptDto> Receipt(long id, CancellationToken ct) => payments.GetReceiptAsync(id, ct);

    [HttpPost("{id:long}/void")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<ReceiptDto> Void(long id, VoidPaymentRequest request, CancellationToken ct) => payments.VoidPaymentAsync(id, request, ct);
}

[ApiController]
[Route("api/dashboard")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public Task<DashboardDto> Get(CancellationToken ct) => dashboard.GetAsync(ct);

    /// <summary>Collection list: open installments due up to a date (default today).</summary>
    [HttpGet("due")]
    public Task<IReadOnlyList<DueItemDto>> Due([FromQuery] DateOnly? until, [FromQuery] bool overdueOnly, CancellationToken ct) =>
        dashboard.GetDueAsync(until, overdueOnly, ct);
}
