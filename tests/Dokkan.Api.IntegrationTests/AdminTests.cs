using System.Net;
using Dokkan.Application.Subscriptions;
using Dokkan.Domain.Enums;

namespace Dokkan.Api.IntegrationTests;

/// <summary>Platform admin: pricing management (dated, never retroactive) and subscription monitoring.</summary>
[Collection(ApiCollection.Name)]
public class AdminTests(ApiFactory factory)
{
    private const int Starter = 1;
    private const int Enterprise = 4;

    private Task<Merchant> AdminAsync() => factory.LoginAsync("admin@dokkan.local", "Admin12345");

    [Fact]
    public async Task Price_changes_are_dated_and_leave_todays_price_alone()
    {
        var admin = await AdminAsync();
        var before = await admin.GetAsync<AdminPricingDto>("/api/admin/pricing");
        var today = before.Today;
        var starter = before.Tiers.Single(t => t.Id == Starter);
        var currentPrice = starter.Price.Current;

        // Future dates only (the shared test database quotes today's prices elsewhere).
        var in30 = today.AddDays(30);
        var after = await admin.PutAsync<AdminPricingDto>($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(249, in30));
        var price = after.Tiers.Single(t => t.Id == Starter).Price;
        Assert.Equal(currentPrice, price.Current);
        Assert.Equal(249, price.Scheduled!.Value);
        Assert.Equal(in30, price.Scheduled.EffectiveFrom);
        Assert.Contains(price.History, h => h.Value == currentPrice && h.EffectiveTo == in30.AddDays(-1));

        // Same start date again: updates that row instead of adding one.
        after = await admin.PutAsync<AdminPricingDto>($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(259, in30));
        price = after.Tiers.Single(t => t.Id == Starter).Price;
        Assert.Equal(259, price.Scheduled!.Value);
        Assert.Single(price.History, h => h.EffectiveFrom == in30);

        // An earlier start replaces what was scheduled after it.
        var in10 = today.AddDays(10);
        after = await admin.PutAsync<AdminPricingDto>($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(229, in10));
        price = after.Tiers.Single(t => t.Id == Starter).Price;
        Assert.Equal(in10, price.Scheduled!.EffectiveFrom);
        Assert.DoesNotContain(price.History, h => h.EffectiveFrom == in30);

        var past = await admin.PutRawAsync($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(100, today.AddDays(-1)));
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        var enterprise = await admin.PutRawAsync($"/api/admin/pricing/tiers/{Enterprise}/price", new SetDatedValueRequest(100, null));
        Assert.Equal(HttpStatusCode.Conflict, enterprise.StatusCode);

        // Clean up: back to today's price from the scheduled date.
        await admin.PutAsync<AdminPricingDto>($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(currentPrice!.Value, in10));
    }

    [Fact]
    public async Task Tier_limits_and_settings_are_validated()
    {
        var admin = await AdminAsync();
        var pricing = await admin.GetAsync<AdminPricingDto>("/api/admin/pricing");
        var starter = pricing.Tiers.Single(t => t.Id == Starter);

        var tooHigh = await admin.PutRawAsync($"/api/admin/pricing/tiers/{Starter}", new UpdateTierRequest(starter.NameAr, starter.NameEn, 100_000));
        Assert.Equal(HttpStatusCode.Conflict, tooHigh.StatusCode);

        var renamed = await admin.PutAsync<AdminPricingDto>($"/api/admin/pricing/tiers/{Starter}", new UpdateTierRequest(starter.NameAr, "Starter", starter.MaxActiveCustomers));
        Assert.Equal(starter.MaxActiveCustomers, renamed.Tiers.Single(t => t.Id == Starter).MaxActiveCustomers);

        var bad = await admin.PutRawAsync("/api/admin/pricing/settings/TrialDays", new UpdatePlatformSettingRequest("forever"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var unknown = await admin.PutRawAsync("/api/admin/pricing/settings/Nope", new UpdatePlatformSettingRequest("1"));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var saved = await admin.PutAsync<AdminPricingDto>("/api/admin/pricing/settings/TrialDays", new UpdatePlatformSettingRequest("14"));
        Assert.Equal("14", saved.Settings.Single(s => s.Key == "TrialDays").Value);
    }

    [Fact]
    public async Task Merchants_can_not_reach_admin_pricing()
    {
        var m = await factory.RegisterMerchantAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await m.Client.GetAsync("/api/admin/pricing")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.PutRawAsync($"/api/admin/pricing/tiers/{Starter}/price", new SetDatedValueRequest(1, null))).StatusCode);
    }

    [Fact]
    public async Task Confirming_a_subscription_needs_a_transfer_screenshot_that_the_admin_can_see()
    {
        var m = await factory.RegisterMerchantAsync("Proof shop " + Guid.NewGuid().ToString("N")[..6]);
        var admin = await AdminAsync();

        var missing = await m.ConfirmSubscriptionRawAsync(BillingCycle.Monthly, [], null);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("proof", await missing.Content.ReadAsStringAsync());

        var notImage = await m.ConfirmSubscriptionRawAsync(BillingCycle.Monthly, [], [1, 2, 3], "transfer.pdf");
        Assert.Equal(HttpStatusCode.BadRequest, notImage.StatusCode);
        Assert.False((await m.GetAsync<UsageDto>("/api/subscription/usage")).HasPendingConfirmation);

        var pending = await m.ConfirmSubscriptionAsync(BillingCycle.Monthly);
        Assert.True(pending.HasPaymentProof);
        Assert.NotNull(pending.PaymentProofUploadedAt);

        // The admin sees the same picture, as an image.
        var shown = await admin.Client.GetAsync($"/api/admin/subscriptions/{pending.Id}/payment-proof");
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.Equal("image/png", shown.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Merchant.Screenshot, await shown.Content.ReadAsByteArrayAsync());
        var row = Assert.Single(await admin.GetAsync<List<AdminTenantDto>>($"/api/admin/tenants?search={Uri.EscapeDataString(m.Auth.User.TenantName!)}"));
        Assert.True(row.Pending!.HasPaymentProof);

        // The merchant can replace it while waiting; another merchant cannot see it.
        using (var form = new MultipartFormDataContent { { new ByteArrayContent([0xFF, 0xD8, 0xFF]), "proof", "again.jpg" } })
        {
            var replaced = await m.Client.PutAsync($"/api/subscription/{pending.Id}/payment-proof", form);
            Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        }

        var mine = await m.Client.GetAsync($"/api/subscription/{pending.Id}/payment-proof");
        Assert.Equal("image/jpeg", mine.Content.Headers.ContentType?.MediaType);
        var other = await factory.RegisterMerchantAsync("Other shop " + Guid.NewGuid().ToString("N")[..6]);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/api/subscription/{pending.Id}/payment-proof")).StatusCode);

        // Once active, the screenshot is kept but can no longer be changed.
        await admin.PostAsync<SubscriptionDto>($"/api/admin/subscriptions/{pending.Id}/activate", new ActivateSubscriptionRequest(null, null, null));
        using (var form = new MultipartFormDataContent { { new ByteArrayContent(Merchant.Screenshot), "proof", "late.png" } })
        {
            var late = await m.Client.PutAsync($"/api/subscription/{pending.Id}/payment-proof", form);
            Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        }
    }

    [Fact]
    public async Task Overview_and_filters_follow_a_merchant_from_trial_to_paid()
    {
        var m = await factory.RegisterMerchantAsync("Monitor shop " + Guid.NewGuid().ToString("N")[..6]);
        var admin = await AdminAsync();
        var name = m.Auth.User.TenantName!;

        var trial = await admin.GetAsync<List<AdminTenantDto>>($"/api/admin/tenants?search={Uri.EscapeDataString(name)}&filter=Trial");
        var row = Assert.Single(trial);
        Assert.Equal(AdminTenantState.Trial, row.State);
        Assert.False(row.EndingSoon); // a fresh 14-day trial

        var before = await admin.GetAsync<AdminOverviewDto>("/api/admin/overview");
        var pending = await m.ConfirmSubscriptionAsync(BillingCycle.Annual);

        var overview = await admin.GetAsync<AdminOverviewDto>("/api/admin/overview");
        Assert.Equal(before.PendingActivation + 1, overview.PendingActivation);
        Assert.Equal(before.PendingAmount + pending.TotalAmount, overview.PendingAmount);
        Assert.Single(await admin.GetAsync<List<AdminTenantDto>>($"/api/admin/tenants?search={Uri.EscapeDataString(name)}&filter=PendingActivation"));

        await admin.PostAsync<SubscriptionDto>($"/api/admin/subscriptions/{pending.Id}/activate", new ActivateSubscriptionRequest(null, null, null));

        overview = await admin.GetAsync<AdminOverviewDto>("/api/admin/overview");
        Assert.Equal(before.Active + 1, overview.Active);
        Assert.InRange(overview.MonthlyRecurringRevenue - before.MonthlyRecurringRevenue - pending.TotalAmount / 12m, -0.02m, 0.02m);
        Assert.Equal(before.ActivatedThisMonth + pending.TotalAmount, overview.ActivatedThisMonth);
        Assert.Equal(6, overview.Revenue.Count);

        var active = Assert.Single(await admin.GetAsync<List<AdminTenantDto>>($"/api/admin/tenants?search={Uri.EscapeDataString(name)}&filter=Active"));
        Assert.Null(active.Pending);
        Assert.Equal(overview.Today.AddMonths(12).AddDays(-1), active.EndsOn);
    }
}
