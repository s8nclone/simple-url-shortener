using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Services;

namespace UrlShortener.Tests.Integration;

public sealed class EnhancementsTests
{
    [Fact]
    public async Task HealthEndpoint_Returns200Healthy()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Redirect_LogsClickEventsWithUserAgentAndReferer()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/analytics-target"));

        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);

        using (var firstReq = new HttpRequestMessage(HttpMethod.Get, $"/{created.ShortCode}"))
        {
            firstReq.Headers.TryAddWithoutValidation("User-Agent", "TestBrowser/1.0");
            firstReq.Headers.TryAddWithoutValidation("Referer", "https://news.example.com/post");

            var firstResp = await client.SendAsync(firstReq);
            Assert.Equal(HttpStatusCode.Found, firstResp.StatusCode);
        }

        factory.TimeProvider.Advance(TimeSpan.FromSeconds(30));

        using (var secondReq = new HttpRequestMessage(HttpMethod.Get, $"/{created.ShortCode}"))
        {
            secondReq.Headers.TryAddWithoutValidation("User-Agent", "MobileClient/2.0");

            var secondResp = await client.SendAsync(secondReq);
            Assert.Equal(HttpStatusCode.Found, secondResp.StatusCode);
        }

        var clicksResponse = await client.GetAsync($"/api/urls/{created.ShortCode}/clicks?limit=10");
        Assert.Equal(HttpStatusCode.OK, clicksResponse.StatusCode);

        var clicks = await clicksResponse.Content.ReadFromJsonAsync<List<UrlClickResponse>>();
        Assert.NotNull(clicks);
        Assert.Equal(2, clicks.Count);

        // Ordered most-recent first
        Assert.Equal("MobileClient/2.0", clicks[0].UserAgent);
        Assert.Null(clicks[0].Referer);

        Assert.Equal("TestBrowser/1.0", clicks[1].UserAgent);
        Assert.Equal("https://news.example.com/post", clicks[1].Referer);
    }

    [Fact]
    public async Task GetClicks_UnknownCode_Returns404()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/api/urls/doesnotexist/clicks");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CleanupService_PurgesExpiredLinksPastGracePeriod_AndKeepsActiveAndGraceLinks()
    {
        await using var factory = new UrlShortenerApiFactory(cleanupGracePeriodMinutes: 30);
        using var client = factory.CreateNoRedirectClient();

        // Active link (never expires)
        var active = await (await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/keep-active"))).Content.ReadFromJsonAsync<ShortenUrlResponse>();

        // Time-expired link (expires in 10 minutes)
        var timeExpired = await (await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest(
                "https://example.com/purge-time",
                ExpiresIn: 10,
                ExpiresInUnit: ExpirationUnit.Minutes))).Content.ReadFromJsonAsync<ShortenUrlResponse>();

        // Click-expired link (1 click max)
        var clickExpired = await (await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/purge-clicks", MaxClicks: 1))).Content.ReadFromJsonAsync<ShortenUrlResponse>();

        // Exhaust click-expired link at t = 0
        var clickResp = await client.GetAsync($"/{clickExpired!.ShortCode}");
        Assert.Equal(HttpStatusCode.Found, clickResp.StatusCode);

        var cleanupService = factory.Services.GetRequiredService<ExpiredUrlCleanupService>();

        // Advance 20 minutes: timeExpired expired 10m ago (within 30m grace), clickExpired exhausted 20m ago (within 30m grace)
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        var purgedDuringGrace = await cleanupService.PurgeExpiredUrlsAsync();
        Assert.Equal(0, purgedDuringGrace);

        // Advance another 25 minutes (total 45m): both are now past the 30m grace period
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(25));
        var purgedAfterGrace = await cleanupService.PurgeExpiredUrlsAsync();
        Assert.Equal(2, purgedAfterGrace);

        // Active link still works
        Assert.Equal(HttpStatusCode.Found, (await client.GetAsync($"/{active!.ShortCode}")).StatusCode);

        // Purged links now return 404 Not Found
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/{timeExpired!.ShortCode}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/{clickExpired.ShortCode}")).StatusCode);
    }
}
