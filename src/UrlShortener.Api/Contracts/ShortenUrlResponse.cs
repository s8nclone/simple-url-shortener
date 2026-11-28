namespace UrlShortener.Api.Contracts;

public sealed record ShortenUrlResponse(
    string ShortCode,
    string ShortUrl,
    string OriginalUrl,
    bool IsCustomAlias,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    int? MaxClicks);
