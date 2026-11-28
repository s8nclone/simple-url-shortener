namespace UrlShortener.Api.Contracts;

public sealed record UrlStatsResponse(
    string ShortCode,
    string ShortUrl,
    string OriginalUrl,
    bool IsCustomAlias,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    int? MaxClicks,
    long ClickCount,
    long? RemainingClicks,
    DateTimeOffset? LastAccessedAtUtc,
    bool IsExpired);
