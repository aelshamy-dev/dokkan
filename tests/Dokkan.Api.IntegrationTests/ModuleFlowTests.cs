using System.Net;
using System.Net.Http.Json;
using Dokkan.Application.Auth;
using Dokkan.Application.Calculator;
using Dokkan.Application.Catalog;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Customers;
using Dokkan.Application.Dashboard;
using Dokkan.Application.Inventory;
using Dokkan.Application.Payments;
using Dokkan.Application.Reports;
using Dokkan.Application.Sales;
using Dokkan.Application.Subscriptions;
using Dokkan.Application.Support;
using Dokkan.Domain.Enums;

namespace Dokkan.Api.IntegrationTests;

/// <summary>End-to-end flows through the real API and SQL Server: products -> customers -> sale -> payments.</summary>
[Collection(ApiCollection.Name)]
public class ModuleFlowTests(ApiFactory factory)
{
    private static readonly TermsDto Flat20 = new(DownPaymentType.Percent, 20, 12, InterestMethod.Flat, 20, AdminFeeType.None, 0, AdminFeeTiming.Upfront, RebateMethod.Proportional, null);

    private static async Task<ProductDto> AddProductAsync(Merchant m, string sku, decimal price = 20_000, decimal cost = 15_000, int qty = 5) =>
        await m.PostAsync<ProductDto>("/api/products", new SaveProductRequest(sku, "Product " + sku, null, price, cost, 1, true, qty));

    private static async Task<CustomerDto> AddCustomerAsync(Merchant m, string? nationalId = null) =>
        await m.PostAsync<CustomerDto>("/api/customers", new SaveCustomerRequest("عميل " + Guid.NewGuid().ToString("N")[..6], nationalId, "01011112222", null, "المنصورة", null, null));

    private static Task<CreateSaleResult> SellOnInstallmentsAsync(Merchant m, int productId, int customerId, TermsDto? terms = null) =>
        m.PostAsync<CreateSaleResult>("/api/sales", new CreateSaleRequest(SaleType.Installment, customerId, null, [new SaleLineRequest(productId, 1, null)], 0, null, terms ?? Flat20, PaymentMethod.Cash, null));

    [Fact]
    public async Task Calculator_quote_matches_engine_table()
    {
        var m = await factory.RegisterMerchantAsync();
        var quote = await m.PostAsync<QuoteDto>("/api/calculator/quote", new QuoteRequest(20_000, Flat20));

        Assert.Equal(16_000, quote.FinancedAmount);
        Assert.Equal(3_200, quote.InterestAmount);
        Assert.Equal(1_600, quote.InstallmentAmount);
        Assert.Equal(12, quote.Schedule.Count);
    }

    [Fact]
    public async Task Installment_sale_freezes_terms_takes_down_payment_and_deducts_stock()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "TV-1");
        var customer = await AddCustomerAsync(m);

        var result = await SellOnInstallmentsAsync(m, product.Id, customer.Id);
        var sale = result.Sale;

        Assert.Equal(SaleStatus.Active, sale.Status);
        Assert.Equal(12, sale.Installments.Count);
        Assert.Equal(1_600, sale.Terms!.InstallmentAmount);
        Assert.Equal(15_000, sale.Lines[0].UnitCost); // cost snapshot, visible to the Owner
        Assert.Equal(4_000, sale.PaidTotal);           // down payment receipt
        Assert.Equal(19_200, sale.Outstanding);
        Assert.NotNull(result.ReceiptId);

        var after = await m.GetAsync<ProductDto>($"/api/products/{product.Id}");
        Assert.Equal(4, after.QuantityOnHand);
    }

    [Fact]
    public async Task Partial_payment_then_full_payments_complete_the_contract()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "P-1");
        var customer = await AddCustomerAsync(m);
        var sale = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;

        var partial = await m.PostAsync<ReceiptDto>("/api/payments", new RecordPaymentRequest(sale.Id, 1_000, null, PaymentMethod.Cash, null));
        Assert.Equal(18_200, partial.OutstandingAfter);

        var detail = await m.GetAsync<SaleDto>($"/api/sales/{sale.Id}");
        Assert.Equal(InstallmentStatus.Partial, detail.Installments[0].Status);

        await m.PostAsync<ReceiptDto>("/api/payments", new RecordPaymentRequest(sale.Id, 18_200, null, PaymentMethod.Cash, null));
        detail = await m.GetAsync<SaleDto>($"/api/sales/{sale.Id}");
        Assert.Equal(SaleStatus.Completed, detail.Status);
        Assert.All(detail.Installments, i => Assert.Equal(InstallmentStatus.Paid, i.Status));

        var over = await m.PostRawAsync("/api/payments", new RecordPaymentRequest(sale.Id, 1, null, PaymentMethod.Cash, null));
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
    }

    [Fact]
    public async Task Batch_collection_covers_several_contracts_of_one_customer_atomically()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "B-1", qty: 5);
        var customer = await AddCustomerAsync(m);
        var first = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;
        var second = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;

        var receipts = await m.PostAsync<List<ReceiptDto>>("/api/payments/batch", new RecordBatchPaymentRequest(
            [new BatchPaymentLine(first.Id, 3_200), new BatchPaymentLine(second.Id, 1_600)], null, PaymentMethod.Cash, null));

        Assert.Equal(2, receipts.Count);
        Assert.NotEqual(receipts[0].ReceiptNo, receipts[1].ReceiptNo);
        Assert.Equal(2, receipts[0].Allocations.Count); // two installments in one receipt
        Assert.Equal(16_000, receipts[0].OutstandingAfter);
        Assert.Equal(17_600, receipts[1].OutstandingAfter);

        // Overpaying one contract rolls the whole batch back.
        var bad = await m.PostRawAsync("/api/payments/batch", new RecordBatchPaymentRequest(
            [new BatchPaymentLine(first.Id, 1_600), new BatchPaymentLine(second.Id, 999_999)], null, PaymentMethod.Cash, null));
        Assert.Equal(HttpStatusCode.Conflict, bad.StatusCode);
        Assert.Equal(16_000, (await m.GetAsync<SaleDto>($"/api/sales/{first.Id}")).Outstanding);

        // Another customer's contract can't join the batch.
        var other = await AddCustomerAsync(m);
        var third = (await SellOnInstallmentsAsync(m, product.Id, other.Id)).Sale;
        var mixed = await m.PostRawAsync("/api/payments/batch", new RecordBatchPaymentRequest(
            [new BatchPaymentLine(first.Id, 100), new BatchPaymentLine(third.Id, 100)], null, PaymentMethod.Cash, null));
        Assert.Equal(HttpStatusCode.Conflict, mixed.StatusCode);
    }

    [Fact]
    public async Task A_customer_pays_oldest_installments_first_across_contracts()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "O-1", qty: 5);
        var customer = await AddCustomerAsync(m);
        var x = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;
        var y = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;

        // X's 1st installment is due with Y's 1st: either may go first.
        await m.PostAsync<ReceiptDto>("/api/payments", new RecordPaymentRequest(x.Id, 1_600, null, PaymentMethod.Cash, null));

        // X's 2nd while Y's 1st (older) is still open: refused.
        var skip = await m.PostRawAsync("/api/payments", new RecordPaymentRequest(x.Id, 1_600, null, PaymentMethod.Cash, null));
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);

        // Same in a batch that pays Y's 1st only partly.
        var partly = await m.PostRawAsync("/api/payments/batch", new RecordBatchPaymentRequest(
            [new BatchPaymentLine(y.Id, 1_000), new BatchPaymentLine(x.Id, 1_600)], null, PaymentMethod.Cash, null));
        Assert.Equal(HttpStatusCode.Conflict, partly.StatusCode);

        // Covering Y's 1st in the same batch makes X's 2nd fine.
        var ok = await m.PostAsync<List<ReceiptDto>>("/api/payments/batch", new RecordBatchPaymentRequest(
            [new BatchPaymentLine(y.Id, 1_600), new BatchPaymentLine(x.Id, 1_600)], null, PaymentMethod.Cash, null));
        Assert.Equal(2, ok.Count);
    }

    [Fact]
    public async Task Early_settlement_rebates_interest_and_closes_contract()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "S-1");
        var customer = await AddCustomerAsync(m);
        var sale = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;

        var quote = await m.GetAsync<SettlementQuoteDto>($"/api/payments/settlement-quote/{sale.Id}");
        Assert.Equal(19_200, quote.Outstanding);
        Assert.Equal(12, quote.RemainingInstallments);
        Assert.True(quote.Rebate > 3_000); // nearly all 3,200 interest is unearned on day one

        var receipt = await m.PostAsync<ReceiptDto>("/api/payments/settle", new SettleRequest(sale.Id, null, PaymentMethod.Cash, null));
        Assert.Equal(quote.AmountDue, receipt.Amount);
        Assert.Equal(quote.Rebate, receipt.RebateAmount);

        var detail = await m.GetAsync<SaleDto>($"/api/sales/{sale.Id}");
        Assert.Equal(SaleStatus.Settled, detail.Status);
        Assert.Equal(0, detail.Outstanding);
    }

    [Fact]
    public async Task Voiding_a_payment_reopens_the_installments()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "V-1");
        var customer = await AddCustomerAsync(m);
        var sale = (await SellOnInstallmentsAsync(m, product.Id, customer.Id)).Sale;

        var receipt = await m.PostAsync<ReceiptDto>("/api/payments", new RecordPaymentRequest(sale.Id, 1_600, null, PaymentMethod.Cash, null));
        var voided = await m.PostAsync<ReceiptDto>($"/api/payments/{receipt.Id}/void", new VoidPaymentRequest("خطأ في الإدخال"));

        Assert.True(voided.IsVoided);
        var detail = await m.GetAsync<SaleDto>($"/api/sales/{sale.Id}");
        Assert.Equal(InstallmentStatus.Pending, detail.Installments[0].Status);
        Assert.Equal(19_200, detail.Outstanding);
    }

    [Fact]
    public async Task Cancel_restores_stock_and_voids_receipts()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "C-1", qty: 3);
        var sale = (await m.PostAsync<CreateSaleResult>("/api/sales",
            new CreateSaleRequest(SaleType.Cash, null, null, [new SaleLineRequest(product.Id, 2, null)], 0, null, null, PaymentMethod.Cash, null))).Sale;

        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(1, (await m.GetAsync<ProductDto>($"/api/products/{product.Id}")).QuantityOnHand);

        var cancelled = await m.PostAsync<SaleDto>($"/api/sales/{sale.Id}/cancel", new CancelSaleRequest("رجّع البضاعة"));
        Assert.Equal(SaleStatus.Cancelled, cancelled.Status);
        Assert.All(cancelled.Payments, p => Assert.True(p.IsVoided));
        Assert.Equal(3, (await m.GetAsync<ProductDto>($"/api/products/{product.Id}")).QuantityOnHand);
    }

    [Fact]
    public async Task Insufficient_stock_warns_by_default_and_blocks_when_set()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "W-1", qty: 1);
        var request = new CreateSaleRequest(SaleType.Cash, null, null, [new SaleLineRequest(product.Id, 2, null)], 0, null, null, PaymentMethod.Cash, null);

        var warned = await m.PostAsync<CreateSaleResult>("/api/sales", request);
        Assert.Single(warned.Warnings);

        await m.PutAsync<InventorySettingsDto>("/api/inventory/settings", new InventorySettingsDto(InsufficientStockMode.Block));
        var blocked = await m.PostRawAsync("/api/sales", request);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Legacy_contract_keeps_schedule_and_records_paid_installments()
    {
        var m = await factory.RegisterMerchantAsync();
        var customer = await AddCustomerAsync(m);
        var schedule = Enumerable.Range(0, 10).Select(i => new LegacyScheduleRow(new DateOnly(2026, 1, 10).AddMonths(i), 1_150)).ToList();

        var sale = await m.PostAsync<SaleDto>("/api/sales/legacy", new CreateLegacyContractRequest(
            customer.Id, "OLD-7", new DateOnly(2025, 12, 10), "غسالة", null, 12_000, 2_000, schedule,
            [new LegacyPaymentRow(new DateOnly(2026, 1, 10), 1_150), new LegacyPaymentRow(new DateOnly(2026, 2, 10), 1_150)], null));

        Assert.True(sale.IsLegacy);
        Assert.Equal(10, sale.Installments.Count);
        Assert.All(sale.Installments, i => Assert.Equal(1_150, i.Amount)); // as given, never recalculated
        Assert.Equal(1_500, sale.Terms!.InterestAmount);                   // 11,500 schedule - 10,000 financed
        Assert.Equal(2, sale.Installments.Count(i => i.Status == InstallmentStatus.Paid));
        Assert.Equal(2_000 + 2_300, sale.PaidTotal);
        Assert.Equal(new DateOnly(2026, 2, 10), sale.Payments[^1].PaymentDate);
    }

    [Fact]
    public async Task Staff_never_receives_cost_and_cannot_change_it()
    {
        var owner = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(owner, "ST-1", cost: 15_000);
        var email = $"{Guid.NewGuid():N}@test.local";
        await owner.PostAsync<TenantUserDto>("/api/users", new CreateStaffRequest("موظف", email, null, FactoryExtensions.Password));
        var staff = await factory.LoginAsync(email, FactoryExtensions.Password);

        var seen = await staff.GetAsync<ProductDto>($"/api/products/{product.Id}");
        Assert.Null(seen.CostPrice);

        await staff.PutAsync<ProductDto>($"/api/products/{product.Id}", new SaveProductRequest("ST-1", "renamed", null, 21_000, 1, 1, true, null));
        Assert.Equal(15_000, (await owner.GetAsync<ProductDto>($"/api/products/{product.Id}")).CostPrice);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Client.GetAsync("/api/reports/profit?from=2026-01-01&to=2026-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Products_and_customers_are_isolated_per_tenant()
    {
        var a = await factory.RegisterMerchantAsync("Iso A");
        var b = await factory.RegisterMerchantAsync("Iso B");
        var product = await AddProductAsync(a, "ISO-1");
        var customer = await AddCustomerAsync(a);

        Assert.Equal(HttpStatusCode.NotFound, (await b.Client.GetAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Client.GetAsync($"/api/customers/{customer.Id}")).StatusCode);
        Assert.Empty((await b.GetAsync<PagedResult<ProductDto>>("/api/products")).Items);

        // The same SKU is fine in another shop.
        await AddProductAsync(b, "ISO-1");
    }

    [Fact]
    public async Task Duplicate_sku_and_national_id_are_rejected()
    {
        var m = await factory.RegisterMerchantAsync();
        await AddProductAsync(m, "DUP");
        var dupSku = await m.PostRawAsync("/api/products", new SaveProductRequest("DUP", "x", null, 1, 1, 0, true, null));
        Assert.Equal(HttpStatusCode.Conflict, dupSku.StatusCode);

        await AddCustomerAsync(m, "29001011234567");
        var dupId = await m.PostRawAsync("/api/customers", new SaveCustomerRequest("y", "29001011234567", "0100", null, null, null, null));
        Assert.Equal(HttpStatusCode.Conflict, dupId.StatusCode);
    }

    [Fact]
    public async Task Dashboard_counts_active_customer_and_expected_collections()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "D-1");
        var customer = await AddCustomerAsync(m);
        await SellOnInstallmentsAsync(m, product.Id, customer.Id);

        var dashboard = await m.GetAsync<DashboardDto>("/api/dashboard");
        Assert.Equal(1, dashboard.Usage.ActiveCustomers);
        Assert.True(dashboard.Usage.IsTrial);
        Assert.True(dashboard.CollectedToday >= 4_000);
        Assert.Equal(0, dashboard.OverdueCount);
    }

    [Fact]
    public async Task Profit_report_shows_booked_and_realized_profit()
    {
        var m = await factory.RegisterMerchantAsync();
        var product = await AddProductAsync(m, "R-1", price: 20_000, cost: 15_000);
        var customer = await AddCustomerAsync(m);
        await SellOnInstallmentsAsync(m, product.Id, customer.Id);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await m.GetAsync<ProfitReportDto>($"/api/reports/profit?from={today.AddDays(-2):yyyy-MM-dd}&to={today.AddDays(2):yyyy-MM-dd}");

        Assert.Equal(5_000, report.Summary.GoodsProfit);
        Assert.Equal(3_200, report.Summary.InterestIncome);
        Assert.Equal(8_200, report.Summary.BookedProfit);
        // 4,000 collected of 23,200 payable -> 8,200 x 4,000 / 23,200
        Assert.Equal(Math.Round(8_200m * 4_000 / 23_200, 2), report.Summary.RealizedProfit);
    }

    [Fact]
    public async Task Subscription_quote_confirm_and_admin_activation()
    {
        var m = await factory.RegisterMerchantAsync("Sub shop");
        var quote = await m.PostAsync<SubscriptionQuoteDto>("/api/subscription/quote", new QuoteSubscriptionRequest(BillingCycle.Monthly, ["Inventory", "ProfitReports"]));

        Assert.Equal("Starter", quote.TierCode);
        Assert.Equal(199 + 99 + 99, quote.BaseAmount + quote.AddOnsAmount);
        Assert.Equal(20, quote.DiscountPercent);
        Assert.Equal(317.6m, quote.TotalAmount);

        var annual = await m.PostAsync<SubscriptionQuoteDto>("/api/subscription/quote", new QuoteSubscriptionRequest(BillingCycle.Annual, []));
        Assert.Equal(1_990, annual.TotalAmount); // 10 months charged

        var pending = await m.ConfirmSubscriptionAsync(BillingCycle.Monthly, "Inventory");
        Assert.Equal(SubscriptionStatus.PendingActivation, pending.Status);

        var admin = await factory.LoginAsync("admin@dokkan.local", "Admin12345");
        var active = await admin.PostAsync<SubscriptionDto>($"/api/admin/subscriptions/{pending.Id}/activate", new ActivateSubscriptionRequest(null, null, null));
        Assert.Equal(SubscriptionStatus.Active, active.Status);

        var features = await m.GetAsync<List<Application.Features.TenantFeatureDto>>("/api/features/me");
        Assert.True(features.Single(f => f.Code == "Inventory").IsEnabled);
        Assert.False(features.Single(f => f.Code == "ProfitReports").IsEnabled);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.Client.GetAsync("/api/reports/profit?from=2026-01-01&to=2026-12-31")).StatusCode);
    }

    [Fact]
    public async Task Pricing_is_public()
    {
        var pricing = await factory.CreateClient().GetFromJsonAsync<PricingDto>("/api/subscription/pricing", Merchant.Json);
        Assert.Equal(4, pricing!.Tiers.Count);
        Assert.Equal(14, pricing.TrialDays);
    }

    [Fact]
    public async Task Feedback_round_trip_between_merchant_and_admin()
    {
        var m = await factory.RegisterMerchantAsync("FB shop");
        using var form = new MultipartFormDataContent { { new StringContent("Complaint"), "type" }, { new StringContent("الطباعة مش شغالة"), "description" } };
        var created = await m.Client.PostAsync("/api/feedback", form);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var item = (await created.Content.ReadFromJsonAsync<FeedbackDto>(Merchant.Json))!;

        var admin = await factory.LoginAsync("admin@dokkan.local", "Admin12345");
        await admin.PostAsync<FeedbackDto>($"/api/admin/feedback/{item.Id}/replies", new FeedbackReplyRequest("هنصلحها النهارده"));
        await admin.PutAsync<FeedbackDto>($"/api/admin/feedback/{item.Id}/status", new UpdateFeedbackStatusRequest(FeedbackStatus.Resolved));

        var mine = await m.GetAsync<List<FeedbackDto>>("/api/feedback");
        Assert.Equal(FeedbackStatus.Resolved, mine.Single().Status);
        Assert.Single(mine.Single().Replies, r => r.IsFromAdmin);
    }
}
