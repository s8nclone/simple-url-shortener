namespace UrlShortener.Api.Contracts;

public sealed record UrlClickResponse(
    long Id,
    DateTimeOffset ClickedAtUtc,
    string? UserAgent,
    string? Referer);
