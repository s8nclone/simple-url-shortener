using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UrlShortener.Tests.Integration;

public sealed class UrlShortenerApiFactory(
    int shortenPermitLimit = 1000,
    int shortenWindowSeconds = 60,
    int redirectPermitLimit = 1000,
    int redirectWindowSeconds = 60,
    int cleanupGracePeriodMinutes = 60) : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"urlshortener-tests-{Guid.NewGuid():N}.db");

    public FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));

    public HttpClient CreateNoRedirectClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_databasePath}");
        builder.UseSetting("RateLimiting:Shorten:PermitLimit", shortenPermitLimit.ToString());
        builder.UseSetting("RateLimiting:Shorten:WindowSeconds", shortenWindowSeconds.ToString());
        builder.UseSetting("RateLimiting:Redirect:PermitLimit", redirectPermitLimit.ToString());
        builder.UseSetting("RateLimiting:Redirect:WindowSeconds", redirectWindowSeconds.ToString());
        builder.UseSetting("Cleanup:Enabled", "false");
        builder.UseSetting("Cleanup:GracePeriodMinutes", cleanupGracePeriodMinutes.ToString());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(TimeProvider);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();

        TryDeleteFile(_databasePath);
        TryDeleteFile($"{_databasePath}-wal");
        TryDeleteFile($"{_databasePath}-shm");
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Ignore transient cleanup lock on Windows temp files.
        }
    }
}
