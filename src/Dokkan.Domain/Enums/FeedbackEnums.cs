namespace Dokkan.Domain.Enums;

public enum FeedbackType : byte
{
    Complaint = 1,
    Suggestion = 2,
}

public enum FeedbackStatus : byte
{
    New = 1,
    InProgress = 2,
    Resolved = 3,
}
