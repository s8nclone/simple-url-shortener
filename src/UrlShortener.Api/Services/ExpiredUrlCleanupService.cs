using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Data;
using UrlShortener.Api.Options;

namespace UrlShortener.Api.Services;

public sealed class ExpiredUrlCleanupService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<CleanupOptions> options,
    ILogger<ExpiredUrlCleanupService> logger) : BackgroundService
{
    public async Task<int> PurgeExpiredUrlsAsync(CancellationToken cancellationToken = default)
    {
        var opts = options.Value;
        var cutoff = timeProvider.GetUtcNow().AddMinutes(-Math.Max(0, opts.GracePeriodMinutes));

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<UrlShortenerDbContext>();

        var deletedCount = await dbContext.ShortenedUrls
            .Where(u =>
                (u.ExpiresAtUtc != null && u.ExpiresAtUtc <= cutoff)
                || (u.MaxClicks != null
                    && u.ClickCount >= u.MaxClicks
                    && (u.LastAccessedAtUtc == null || u.LastAccessedAtUtc <= cutoff)))
            .ExecuteDeleteAsync(cancellationToken);

        if (deletedCount > 0)
        {
            logger.LogInformation("Purged {DeletedCount} expired shortened URLs (cutoff: {CutoffUtc}).", deletedCount, cutoff);
        }

        return deletedCount;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        if (!opts.Enabled)
        {
            logger.LogInformation("Expired URL cleanup background worker is disabled.");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, opts.IntervalMinutes));
        using var timer = new PeriodicTimer(interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await PurgeExpiredUrlsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while purging expired shortened URLs.");
            }
        }
    }
}
