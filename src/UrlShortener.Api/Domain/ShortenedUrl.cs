namespace UrlShortener.Api.Domain;

public sealed class ShortenedUrl
{
    public long Id { get; set; }

    public required string OriginalUrl { get; set; }

    public required string ShortCode { get; set; }

    public bool IsCustomAlias { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ExpiresAtUtc { get; set; }

    public int? MaxClicks { get; set; }

    public long ClickCount { get; set; }

    public DateTimeOffset? LastAccessedAtUtc { get; set; }

    public ICollection<UrlClick> Clicks { get; set; } = [];

    public bool IsTimeExpired(DateTimeOffset now) =>
        ExpiresAtUtc.HasValue && ExpiresAtUtc.Value <= now;

    public bool IsClickExpired() =>
        MaxClicks.HasValue && ClickCount >= MaxClicks.Value;

    public bool IsExpired(DateTimeOffset now) =>
        IsTimeExpired(now) || IsClickExpired();

    public long? GetRemainingClicks() =>
        MaxClicks.HasValue ? Math.Max(0, MaxClicks.Value - ClickCount) : null;
}
