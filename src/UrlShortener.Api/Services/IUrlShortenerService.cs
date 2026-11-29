using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Services;

public sealed record ClickMetadata(string? UserAgent, string? Referer);

public interface IUrlShortenerService
{
    Task<ShortenResult> ShortenAsync(ShortenUrlRequest request, CancellationToken cancellationToken = default);

    Task<RedirectLookupResult> ResolveAndTrackClickAsync(
        string code,
        ClickMetadata? clickMetadata = null,
        CancellationToken cancellationToken = default);

    Task<ShortenedUrl?> GetStatsAsync(string code, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UrlClick>?> GetClicksAsync(
        string code,
        int limit = 50,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default);
}
