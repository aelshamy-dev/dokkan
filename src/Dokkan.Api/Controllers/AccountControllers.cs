using Dokkan.Api.Filters;
using Dokkan.Api.Services;
using Dokkan.Application.Auth;
using Dokkan.Application.Common.Models;
using Dokkan.Application.Imports;
using Dokkan.Application.Reports;
using Dokkan.Application.Subscriptions;
using Dokkan.Application.Support;
using Dokkan.Domain;
using Dokkan.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dokkan.Api.Controllers;

/// <summary>Profit &amp; Reports add-on. Owner only: it uses cost prices.</summary>
[ApiController]
[Route("api/reports")]
[Authorize(Policy = Policies.OwnerOnly)]
[RequireFeature(FeatureCodes.ProfitReports)]
public sealed class ReportsController(IReportService reports) : ControllerBase
{
    [HttpGet("profit")]
    public Task<ProfitReportDto> Profit([FromQuery] ProfitQuery query, CancellationToken ct) => reports.GetProfitAsync(query, ct);

    [HttpGet("transactions")]
    public Task<PagedResult<TransactionLogItemDto>> Transactions([FromQuery] TransactionLogQuery query, CancellationToken ct) =>
        reports.GetTransactionLogAsync(query, ct);
}

[ApiController]
[Route("api/subscription")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class SubscriptionController(ISubscriptionService subscriptions) : ControllerBase
{
    /// <summary>Public pricing page (shown before sign-up too).</summary>
    [HttpGet("pricing")]
    [AllowAnonymous]
    public Task<PricingDto> Pricing(CancellationToken ct) => subscriptions.GetPricingAsync(ct);

    [HttpGet("usage")]
    public Task<UsageDto> Usage(CancellationToken ct) => subscriptions.GetUsageAsync(ct);

    [HttpGet("history")]
    public Task<IReadOnlyList<SubscriptionDto>> History(CancellationToken ct) => subscriptions.GetHistoryAsync(ct);

    /// <summary>Tier from the current active-customer count, add-ons, bundle discount and total. Saves nothing.</summary>
    [HttpPost("quote")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public Task<SubscriptionQuoteDto> Quote(QuoteSubscriptionRequest request, CancellationToken ct) => subscriptions.QuoteAsync(request, ct);

    /// <summary>
    /// The merchant confirms the shown price with a screenshot of the transfer (multipart: billingCycle, addOnCodes, proof);
    /// the platform admin checks the payment and activates.
    /// </summary>
    [HttpPost("confirm")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [RequestSizeLimit(ImageFiles.MaxBytes + 64 * 1024)]
    public async Task<SubscriptionDto> Confirm(
        [FromForm] BillingCycle billingCycle, [FromForm] List<string>? addOnCodes, IFormFile? proof, CancellationToken ct)
    {
        await using var stream = proof?.OpenReadStream();
        return await subscriptions.ConfirmAsync(new QuoteSubscriptionRequest(billingCycle, addOnCodes ?? []), stream, proof?.FileName, ct);
    }

    /// <summary>Uploads or replaces the transfer screenshot while the subscription waits for activation.</summary>
    [HttpPut("{id:int}/payment-proof")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [RequestSizeLimit(ImageFiles.MaxBytes + 64 * 1024)]
    public async Task<SubscriptionDto> SetPaymentProof(int id, IFormFile proof, CancellationToken ct)
    {
        await using var stream = proof.OpenReadStream();
        return await subscriptions.SetPaymentProofAsync(id, stream, proof.FileName, ct);
    }

    [HttpGet("{id:int}/payment-proof")]
    public async Task<FileStreamResult> PaymentProof(int id, CancellationToken ct)
    {
        var (content, fileName) = await subscriptions.GetPaymentProofAsync(id, ct);
        return File(content, ImageFiles.ContentType(fileName));
    }
}

/// <summary>Uploaded screenshots and photos: size limit and the content type to serve them with.</summary>
internal static class ImageFiles
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static string ContentType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };
}

[ApiController]
[Route("api/users")]
[Authorize(Policy = Policies.OwnerOnly)]
public sealed class UsersController(IUserManagementService users) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<TenantUserDto>> List(CancellationToken ct) => users.GetUsersAsync(ct);

    [HttpPost]
    public Task<TenantUserDto> CreateStaff(CreateStaffRequest request, CancellationToken ct) => users.CreateStaffAsync(request, ct);

    [HttpPut("{id}/active")]
    public Task<TenantUserDto> SetActive(string id, SetUserActiveRequest request, CancellationToken ct) => users.SetActiveAsync(id, request, ct);

    [HttpPut("{id}/password")]
    public async Task<NoContentResult> ResetPassword(string id, ResetPasswordRequest request, CancellationToken ct)
    {
        await users.ResetPasswordAsync(id, request, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/imports")]
[Authorize(Policy = Policies.OwnerOnly)]
public sealed class ImportsController(IImportService imports) : ControllerBase
{
    private const long MaxFileBytes = 20 * 1024 * 1024;

    [HttpGet]
    public Task<IReadOnlyList<ImportBatchDto>> List(CancellationToken ct) => imports.GetBatchesAsync(ct);

    [HttpGet("{id:int}")]
    public Task<ImportBatchDto> Get(int id, CancellationToken ct) => imports.GetBatchAsync(id, ct);

    [HttpGet("template/{type}")]
    public FileContentResult Template(ImportType type)
    {
        var (content, fileName) = imports.GetTemplate(type);
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    /// <summary>Uploads and validates. Large files are validated in the background (poll GET /{id}).</summary>
    [HttpPost("{type}")]
    [RequestSizeLimit(MaxFileBytes)]
    public async Task<ImportBatchDto> Upload(ImportType type, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await imports.UploadAsync(type, stream, file.FileName, ct);
    }

    [HttpPost("{id:int}/commit")]
    public Task<ImportBatchDto> Commit(int id, CancellationToken ct) => imports.CommitAsync(id, ct);

    [HttpPost("{id:int}/rollback")]
    public Task<ImportBatchDto> Rollback(int id, CancellationToken ct) => imports.RollbackAsync(id, ct);
}

[ApiController]
[Route("api/feedback")]
[Authorize(Policy = Policies.TenantMember)]
public sealed class FeedbackController(IFeedbackService feedback) : ControllerBase
{
    private const long MaxImageBytes = 5 * 1024 * 1024;

    [HttpGet]
    public Task<IReadOnlyList<FeedbackDto>> Mine(CancellationToken ct) => feedback.GetMineAsync(ct);

    /// <summary>Multipart form: type, description, optional image.</summary>
    [HttpPost]
    [RequestSizeLimit(MaxImageBytes + 64 * 1024)]
    public async Task<FeedbackDto> Create([FromForm] FeedbackType type, [FromForm] string description, IFormFile? image, CancellationToken ct)
    {
        await using var stream = image?.OpenReadStream();
        return await feedback.CreateAsync(new CreateFeedbackRequest(type, description), stream, image?.FileName, ct);
    }

    [HttpPost("{id:int}/replies")]
    public Task<FeedbackDto> Reply(int id, FeedbackReplyRequest request, CancellationToken ct) => feedback.ReplyAsync(id, request, ct);

    [HttpGet("{id:int}/image")]
    public async Task<FileStreamResult> Image(int id, CancellationToken ct)
    {
        var (content, fileName) = await feedback.GetImageAsync(id, ct);
        return File(content, fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
    }
}

/// <summary>Platform admin: subscriptions and complaints across all tenants.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.PlatformAdmin)]
public sealed class AdminController(ISubscriptionAdminService subscriptions, IPricingAdminService pricing, IFeedbackService feedback) : ControllerBase
{
    [HttpGet("overview")]
    public Task<AdminOverviewDto> Overview(CancellationToken ct) => subscriptions.GetOverviewAsync(ct);

    [HttpGet("tenants")]
    public Task<IReadOnlyList<AdminTenantDto>> Tenants([FromQuery] string? search, [FromQuery] AdminTenantFilter? filter, CancellationToken ct) =>
        subscriptions.GetTenantsAsync(search, filter, ct);

    // ---- Pricing: every change is a new dated row; confirmed subscriptions keep their frozen prices. ----

    [HttpGet("pricing")]
    public Task<AdminPricingDto> Pricing(CancellationToken ct) => pricing.GetAsync(ct);

    [HttpPut("pricing/tiers/{id:int}")]
    public Task<AdminPricingDto> UpdateTier(int id, UpdateTierRequest request, CancellationToken ct) => pricing.UpdateTierAsync(id, request, ct);

    [HttpPut("pricing/tiers/{id:int}/price")]
    public Task<AdminPricingDto> SetTierPrice(int id, SetDatedValueRequest request, CancellationToken ct) => pricing.SetTierPriceAsync(id, request, ct);

    [HttpPut("pricing/add-ons/{featureId:int}/tiers/{tierId:int}/price")]
    public Task<AdminPricingDto> SetAddOnPrice(int featureId, int tierId, SetDatedValueRequest request, CancellationToken ct) =>
        pricing.SetAddOnPriceAsync(featureId, tierId, request, ct);

    [HttpPut("pricing/bundle-discounts/{addOnCount:int}")]
    public Task<AdminPricingDto> SetBundleDiscount(int addOnCount, SetDatedValueRequest request, CancellationToken ct) =>
        pricing.SetBundleDiscountAsync(addOnCount, request, ct);

    [HttpPut("pricing/settings/{key}")]
    public Task<AdminPricingDto> UpdateSetting(string key, UpdatePlatformSettingRequest request, CancellationToken ct) => pricing.UpdateSettingAsync(key, request, ct);

    [HttpPost("subscriptions/{id:int}/activate")]
    public Task<SubscriptionDto> Activate(int id, ActivateSubscriptionRequest request, CancellationToken ct) => subscriptions.ActivateAsync(id, request, ct);

    [HttpGet("subscriptions/{id:int}/payment-proof")]
    public async Task<FileStreamResult> PaymentProof(int id, CancellationToken ct)
    {
        var (content, fileName) = await subscriptions.AdminGetPaymentProofAsync(id, ct);
        return File(content, ImageFiles.ContentType(fileName));
    }

    [HttpGet("feedback")]
    public Task<IReadOnlyList<FeedbackDto>> Feedback([FromQuery] FeedbackStatus? status, CancellationToken ct) => feedback.AdminListAsync(status, ct);

    [HttpPost("feedback/{id:int}/replies")]
    public Task<FeedbackDto> Reply(int id, FeedbackReplyRequest request, CancellationToken ct) => feedback.AdminReplyAsync(id, request, ct);

    [HttpPut("feedback/{id:int}/status")]
    public Task<FeedbackDto> SetStatus(int id, UpdateFeedbackStatusRequest request, CancellationToken ct) => feedback.AdminSetStatusAsync(id, request, ct);

    [HttpGet("feedback/{id:int}/image")]
    public async Task<FileStreamResult> Image(int id, CancellationToken ct)
    {
        var (content, fileName) = await feedback.GetImageAsync(id, ct);
        return File(content, fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
    }
}
