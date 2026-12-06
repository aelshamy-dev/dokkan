using Dokkan.Domain.Common;
using Dokkan.Domain.Enums;

namespace Dokkan.Domain.Entities.Support;

/// <summary>A complaint or suggestion sent from the in-app button.</summary>
public class Feedback : TenantEntity
{
    public FeedbackType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? ImagePath { get; set; }
    public FeedbackStatus Status { get; set; } = FeedbackStatus.New;
    public string CreatedByUserId { get; set; } = string.Empty;

    public List<FeedbackReply> Replies { get; set; } = [];
}
