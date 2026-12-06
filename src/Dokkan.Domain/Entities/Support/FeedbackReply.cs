using Dokkan.Domain.Common;

namespace Dokkan.Domain.Entities.Support;

public class FeedbackReply : TenantEntity
{
    public int FeedbackId { get; set; }
    public string AuthorUserId { get; set; } = string.Empty;
    public bool IsFromAdmin { get; set; }
    public string Body { get; set; } = string.Empty;
}
