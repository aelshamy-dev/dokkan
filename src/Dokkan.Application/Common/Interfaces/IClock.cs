namespace Dokkan.Application.Common.Interfaces;

/// <summary>Time source. Use this instead of DateTime.Now so tests can control time.</summary>
public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>Today's date in the merchant's time zone (Africa/Cairo). Used for due dates.</summary>
    DateOnly Today { get; }
}
