using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Options;

public sealed class UrlShortenerOptions
{
    public const string SectionName = "UrlShortener";

    public int CodeLength { get; set; } = 7;

    public int MaxCollisionRetries { get; set; } = 5;

    public int MaxExpirationDays { get; set; } = 365;

    public ExpirationUnit DefaultExpirationUnit { get; set; } = ExpirationUnit.Minutes;

    public int MaxUrlLength { get; set; } = 2048;

    public int MinCustomAliasLength { get; set; } = 3;

    public int MaxCustomAliasLength { get; set; } = 32;
}
