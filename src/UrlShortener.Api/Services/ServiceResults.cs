using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Services;

public enum ShortenOutcome
{
    Created,
    Deduplicated,
    ValidationFailed,
    Conflict,
    CodeGenerationFailed
}

public sealed record ShortenResult(
    ShortenOutcome Outcome,
    ShortenedUrl? ShortenedUrl = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null,
    string? ErrorMessage = null)
{
    public static ShortenResult Created(ShortenedUrl entity) =>
        new(ShortenOutcome.Created, entity);

    public static ShortenResult Deduplicated(ShortenedUrl entity) =>
        new(ShortenOutcome.Deduplicated, entity);

    public static ShortenResult ValidationFailed(IReadOnlyDictionary<string, string[]> errors) =>
        new(ShortenOutcome.ValidationFailed, ValidationErrors: errors);

    public static ShortenResult Conflict(string message) =>
        new(ShortenOutcome.Conflict, ErrorMessage: message);

    public static ShortenResult CodeGenerationFailed(string message) =>
        new(ShortenOutcome.CodeGenerationFailed, ErrorMessage: message);
}

public enum RedirectOutcome
{
    Found,
    NotFound,
    Gone
}

public sealed record RedirectLookupResult(
    RedirectOutcome Outcome,
    string? OriginalUrl = null)
{
    public static RedirectLookupResult Found(string originalUrl) =>
        new(RedirectOutcome.Found, originalUrl);

    public static RedirectLookupResult NotFound() =>
        new(RedirectOutcome.NotFound);

    public static RedirectLookupResult Gone() =>
        new(RedirectOutcome.Gone);
}
