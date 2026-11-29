namespace UrlShortener.Api.Options;

public sealed class CleanupOptions
{
    public const string SectionName = "Cleanup";

    public bool Enabled { get; set; } = true;

    public int IntervalMinutes { get; set; } = 60;

    public int GracePeriodMinutes { get; set; } = 60;
}
