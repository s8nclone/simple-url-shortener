using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Contracts;

public sealed record ShortenUrlRequest(
    string OriginalUrl,
    string? CustomAlias = null,
    int? ExpiresIn = null,
    ExpirationUnit? ExpiresInUnit = null,
    int? MaxClicks = null);
