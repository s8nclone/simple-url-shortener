using UrlShortener.Api.Contracts;

namespace UrlShortener.Api.Services;

public sealed record ValidatedShortenRequest(
    string NormalizedUrl,
    string? CustomAlias,
    TimeSpan? ExpirationDuration,
    int? MaxClicks);

public sealed record UrlValidationResult(
    bool IsValid,
    ValidatedShortenRequest? Value,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static UrlValidationResult Success(ValidatedShortenRequest value) =>
        new(true, value, new Dictionary<string, string[]>());

    public static UrlValidationResult Failure(IReadOnlyDictionary<string, string[]> errors) =>
        new(false, null, errors);
}

public interface IUrlValidator
{
    UrlValidationResult Validate(ShortenUrlRequest request);
}
