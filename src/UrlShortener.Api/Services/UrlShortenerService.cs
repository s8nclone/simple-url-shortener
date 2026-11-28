using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Contracts;
using UrlShortener.Api.Data;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Options;

namespace UrlShortener.Api.Services;

public sealed class UrlShortenerService(
    UrlShortenerDbContext dbContext,
    IShortCodeGenerator shortCodeGenerator,
    IUrlValidator urlValidator,
    TimeProvider timeProvider,
    IOptions<UrlShortenerOptions> options) : IUrlShortenerService
{
    public async Task<ShortenResult> ShortenAsync(ShortenUrlRequest request, CancellationToken cancellationToken = default)
    {
        var validation = urlValidator.Validate(request);
        if (!validation.IsValid || validation.Value is null)
        {
            return ShortenResult.ValidationFailed(validation.Errors);
        }

        var validated = validation.Value;
        var now = timeProvider.GetUtcNow();
        DateTimeOffset? expiresAtUtc = validated.ExpirationDuration is { } duration
            ? now.Add(duration)
            : null;

        if (validated.CustomAlias is not null)
        {
            return await ShortenWithCustomAliasAsync(validated, now, expiresAtUtc, cancellationToken);
        }

        return await ShortenWithGeneratedCodeAsync(validated, now, expiresAtUtc, cancellationToken);
    }

    public async Task<RedirectLookupResult> ResolveAndTrackClickAsync(string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return RedirectLookupResult.NotFound();
        }

        var now = timeProvider.GetUtcNow();

        var rowsAffected = await dbContext.ShortenedUrls
            .Where(u => u.ShortCode == code
                && (u.ExpiresAtUtc == null || u.ExpiresAtUtc > now)
                && (u.MaxClicks == null || u.ClickCount < u.MaxClicks))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.ClickCount, u => u.ClickCount + 1)
                .SetProperty(u => u.LastAccessedAtUtc, now), cancellationToken);

        if (rowsAffected == 1)
        {
            var originalUrl = await dbContext.ShortenedUrls
                .AsNoTracking()
                .Where(u => u.ShortCode == code)
                .Select(u => u.OriginalUrl)
                .FirstOrDefaultAsync(cancellationToken);

            return originalUrl is not null
                ? RedirectLookupResult.Found(originalUrl)
                : RedirectLookupResult.NotFound();
        }

        var exists = await dbContext.ShortenedUrls
            .AsNoTracking()
            .AnyAsync(u => u.ShortCode == code, cancellationToken);

        return exists
            ? RedirectLookupResult.Gone()
            : RedirectLookupResult.NotFound();
    }

    public async Task<ShortenedUrl?> GetStatsAsync(string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        return await dbContext.ShortenedUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.ShortCode == code, cancellationToken);
    }

    public async Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var deletedRows = await dbContext.ShortenedUrls
            .Where(u => u.ShortCode == code)
            .ExecuteDeleteAsync(cancellationToken);

        return deletedRows > 0;
    }

    private async Task<ShortenResult> ShortenWithCustomAliasAsync(
        ValidatedShortenRequest validated,
        DateTimeOffset now,
        DateTimeOffset? expiresAtUtc,
        CancellationToken cancellationToken)
    {
        var alias = validated.CustomAlias!;
        var existing = await dbContext.ShortenedUrls
            .FirstOrDefaultAsync(u => u.ShortCode == alias, cancellationToken);

        if (existing is not null)
        {
            if (!existing.IsExpired(now))
            {
                if (string.Equals(existing.OriginalUrl, validated.NormalizedUrl, StringComparison.Ordinal))
                {
                    return ShortenResult.Deduplicated(existing);
                }

                return ShortenResult.Conflict($"The custom alias '{alias}' is already in use by another active URL.");
            }

            // Reclaim expired alias by deleting the old record before creating the new one.
            dbContext.ShortenedUrls.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var entity = new ShortenedUrl
        {
            OriginalUrl = validated.NormalizedUrl,
            ShortCode = alias,
            IsCustomAlias = true,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc,
            MaxClicks = validated.MaxClicks,
            ClickCount = 0
        };

        dbContext.ShortenedUrls.Add(entity);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return ShortenResult.Created(entity);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(entity).State = EntityState.Detached;

            var concurrent = await dbContext.ShortenedUrls
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.ShortCode == alias, cancellationToken);

            if (concurrent is not null
                && !concurrent.IsExpired(now)
                && string.Equals(concurrent.OriginalUrl, validated.NormalizedUrl, StringComparison.Ordinal))
            {
                return ShortenResult.Deduplicated(concurrent);
            }

            return ShortenResult.Conflict($"The custom alias '{alias}' is already in use.");
        }
    }

    private async Task<ShortenResult> ShortenWithGeneratedCodeAsync(
        ValidatedShortenRequest validated,
        DateTimeOffset now,
        DateTimeOffset? expiresAtUtc,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.ShortenedUrls
            .AsNoTracking()
            .Where(u => u.OriginalUrl == validated.NormalizedUrl
                && !u.IsCustomAlias
                && (u.ExpiresAtUtc == null || u.ExpiresAtUtc > now)
                && (u.MaxClicks == null || u.ClickCount < u.MaxClicks))
            .OrderByDescending(u => u.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            return ShortenResult.Deduplicated(existing);
        }

        var maxRetries = Math.Max(1, options.Value.MaxCollisionRetries);

        for (var attempt = 0; attempt < maxRetries; attempt++)
        {
            var code = shortCodeGenerator.Generate();
            var entity = new ShortenedUrl
            {
                OriginalUrl = validated.NormalizedUrl,
                ShortCode = code,
                IsCustomAlias = false,
                CreatedAtUtc = now,
                ExpiresAtUtc = expiresAtUtc,
                MaxClicks = validated.MaxClicks,
                ClickCount = 0
            };

            dbContext.ShortenedUrls.Add(entity);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return ShortenResult.Created(entity);
            }
            catch (DbUpdateException)
            {
                dbContext.Entry(entity).State = EntityState.Detached;
            }
        }

        return ShortenResult.CodeGenerationFailed("Failed to generate a unique short code after multiple attempts.");
    }
}
