namespace UrlShortener.Api.Domain;

public sealed class UrlClick
{
    public long Id { get; set; }

    public long ShortenedUrlId { get; set; }

    public ShortenedUrl ShortenedUrl { get; set; } = null!;

    public DateTimeOffset ClickedAtUtc { get; set; }

    public string? UserAgent { get; set; }

    public string? Referer { get; set; }
}
