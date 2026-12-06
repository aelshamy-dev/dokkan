using System.Net;
using Dokkan.Application.Common.Exceptions;
using Dokkan.Application.Common.Interfaces;
using Dokkan.Application.Common.Validation;
using Dokkan.Domain;
using Dokkan.Domain.Entities.Support;
using Dokkan.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Dokkan.Application.Support;

public sealed record CreateFeedbackRequest(FeedbackType Type, string Description);

public sealed record FeedbackReplyRequest(string Body);

public sealed record UpdateFeedbackStatusRequest(FeedbackStatus Status);

public sealed record FeedbackReplyDto(int Id, bool IsFromAdmin, string Body, DateTime CreatedAt);

public sealed record FeedbackDto(
    int Id, int TenantId, string? TenantName, FeedbackType Type, string Description, bool HasImage, FeedbackStatus Status,
    DateTime CreatedAt, IReadOnlyList<FeedbackReplyDto> Replies);

public sealed class CreateFeedbackRequestValidator : AbstractValidator<CreateFeedbackRequest>
{
    public CreateFeedbackRequestValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
    }
}

public sealed class FeedbackReplyRequestValidator : AbstractValidator<FeedbackReplyRequest>
{
    public FeedbackReplyRequestValidator() => RuleFor(x => x.Body).NotEmpty().MaximumLength(4000);
}

/// <summary>Complaints &amp; suggestions. Merchant side is tenant-filtered; admin side bypasses the filter explicitly.</summary>
public interface IFeedbackService
{
    Task<IReadOnlyList<FeedbackDto>> GetMineAsync(CancellationToken ct = default);
    Task<FeedbackDto> CreateAsync(CreateFeedbackRequest request, Stream? image, string? imageName, CancellationToken ct = default);
    Task<FeedbackDto> ReplyAsync(int id, FeedbackReplyRequest request, CancellationToken ct = default);
    Task<(Stream Content, string FileName)> GetImageAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<FeedbackDto>> AdminListAsync(FeedbackStatus? status, CancellationToken ct = default);
    Task<FeedbackDto> AdminReplyAsync(int id, FeedbackReplyRequest request, CancellationToken ct = default);
    Task<FeedbackDto> AdminSetStatusAsync(int id, UpdateFeedbackStatusRequest request, CancellationToken ct = default);
}

public sealed class FeedbackService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IFileStorage files,
    IEmailSender email,
    IValidator<CreateFeedbackRequest> createValidator,
    IValidator<FeedbackReplyRequest> replyValidator) : IFeedbackService
{
    private const string ImageFolder = "feedback";
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    private bool IsAdmin => currentUser.IsInRole(Roles.PlatformAdmin);

    private IQueryable<Feedback> Visible => IsAdmin ? db.Feedback.IgnoreQueryFilters([QueryFilters.Tenant]) : db.Feedback;

    public Task<IReadOnlyList<FeedbackDto>> GetMineAsync(CancellationToken ct = default) => ListAsync(db.Feedback, ct);

    public async Task<FeedbackDto> CreateAsync(CreateFeedbackRequest request, Stream? image, string? imageName, CancellationToken ct = default)
    {
        await createValidator.EnsureValidAsync(request, ct);
        var feedback = new Feedback
        {
            Type = request.Type,
            Description = request.Description.Trim(),
            CreatedByUserId = currentUser.UserId ?? string.Empty,
        };

        if (image is not null && imageName is not null)
        {
            if (!ImageExtensions.Contains(Path.GetExtension(imageName).ToLowerInvariant()))
            {
                throw new InvalidRequestException(new Dictionary<string, string[]> { ["image"] = ["الصورة لازم تكون JPG أو PNG أو WEBP."] });
            }

            feedback.ImagePath = await files.SaveAsync(image, imageName, ImageFolder, ct);
        }

        db.Feedback.Add(feedback);
        await db.SaveChangesAsync(ct);
        await NotifyAdminAsync(feedback, ct);
        return await GetAsync(feedback.Id, ct);
    }

    public async Task<FeedbackDto> ReplyAsync(int id, FeedbackReplyRequest request, CancellationToken ct = default)
    {
        await replyValidator.EnsureValidAsync(request, ct);
        var feedback = await db.Feedback.FirstOrDefaultAsync(f => f.Id == id, ct) ?? throw new NotFoundException(nameof(Feedback), id);
        db.FeedbackReplies.Add(new FeedbackReply { FeedbackId = feedback.Id, AuthorUserId = currentUser.UserId ?? string.Empty, Body = request.Body.Trim() });
        if (feedback.Status == FeedbackStatus.Resolved)
        {
            feedback.Status = FeedbackStatus.InProgress;
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<(Stream Content, string FileName)> GetImageAsync(int id, CancellationToken ct = default)
    {
        var path = await Visible.Where(f => f.Id == id).Select(f => f.ImagePath).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("FeedbackImage", id);
        return (await files.OpenReadAsync(path, ct), Path.GetFileName(path));
    }

    public Task<IReadOnlyList<FeedbackDto>> AdminListAsync(FeedbackStatus? status, CancellationToken ct = default)
    {
        var query = db.Feedback.IgnoreQueryFilters([QueryFilters.Tenant]);
        if (status is { } s) query = query.Where(f => f.Status == s);
        return ListAsync(query, ct);
    }

    public async Task<FeedbackDto> AdminReplyAsync(int id, FeedbackReplyRequest request, CancellationToken ct = default)
    {
        await replyValidator.EnsureValidAsync(request, ct);
        var feedback = await db.Feedback.IgnoreQueryFilters([QueryFilters.Tenant]).FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw new NotFoundException(nameof(Feedback), id);
        db.FeedbackReplies.Add(new FeedbackReply
        {
            TenantId = feedback.TenantId,
            FeedbackId = feedback.Id,
            AuthorUserId = currentUser.UserId ?? string.Empty,
            IsFromAdmin = true,
            Body = request.Body.Trim(),
        });
        if (feedback.Status == FeedbackStatus.New)
        {
            feedback.Status = FeedbackStatus.InProgress;
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<FeedbackDto> AdminSetStatusAsync(int id, UpdateFeedbackStatusRequest request, CancellationToken ct = default)
    {
        var feedback = await db.Feedback.IgnoreQueryFilters([QueryFilters.Tenant]).FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw new NotFoundException(nameof(Feedback), id);
        feedback.Status = request.Status;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<FeedbackDto> GetAsync(int id, CancellationToken ct) =>
        (await ListAsync(Visible.Where(f => f.Id == id), ct)).Single();

    private async Task<IReadOnlyList<FeedbackDto>> ListAsync(IQueryable<Feedback> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking()
            .OrderByDescending(f => f.Id)
            .Take(500)
            .Select(f => new
            {
                f.Id, f.TenantId, f.Type, f.Description, HasImage = f.ImagePath != null, f.Status, f.CreatedAt,
                TenantName = db.Tenants.Where(t => t.Id == f.TenantId).Select(t => t.Name).FirstOrDefault(),
            })
            .ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var replies = await db.FeedbackReplies.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Where(r => ids.Contains(r.FeedbackId) && (IsAdmin || r.TenantId == currentUser.TenantId))
            .OrderBy(r => r.Id)
            .ToListAsync(ct);
        var byFeedback = replies.ToLookup(r => r.FeedbackId);

        return [.. rows.Select(f => new FeedbackDto(f.Id, f.TenantId, f.TenantName, f.Type, f.Description, f.HasImage, f.Status, f.CreatedAt,
            [.. byFeedback[f.Id].Select(r => new FeedbackReplyDto(r.Id, r.IsFromAdmin, r.Body, r.CreatedAt))]))];
    }

    private async Task NotifyAdminAsync(Feedback feedback, CancellationToken ct)
    {
        var to = await db.PlatformSettings.Where(s => s.Key == PlatformSettingKeys.AdminEmail).Select(s => s.Value).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(to))
        {
            return;
        }

        var tenant = await db.Tenants.Where(t => t.Id == feedback.TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct);
        var kind = feedback.Type == FeedbackType.Complaint ? "شكوى" : "اقتراح";
        await email.SendAsync(
            to,
            $"دفتر قسط: {kind} جديدة من {tenant}",
            $"<p dir=\"rtl\"><b>{WebUtility.HtmlEncode(tenant)}</b> ({kind} #{feedback.Id})</p><p dir=\"rtl\">{WebUtility.HtmlEncode(feedback.Description)}</p>",
            ct);
    }
}
