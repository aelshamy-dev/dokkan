namespace Dokkan.Domain.Entities.Platform;

/// <summary>Key/value settings owned by the platform admin (trial days, annual months, limits).</summary>
public class PlatformSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
}
