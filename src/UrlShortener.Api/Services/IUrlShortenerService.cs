using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Services;

public interface IUrlShortenerService
{
    Task<ShortenResult> ShortenAsync(ShortenUrlRequest request, CancellationToken cancellationToken = default);

    Task<RedirectLookupResult> ResolveAndTrackClickAsync(string code, CancellationToken cancellationToken = default);

    Task<ShortenedUrl?> GetStatsAsync(string code, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default);
}
