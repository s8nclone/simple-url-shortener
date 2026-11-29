using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;

namespace UrlShortener.Tests.Integration;

public sealed class ExpirationAndConcurrencyTests
{
    [Fact]
    public async Task TimeBasedExpiration_Returns410GoneAfterExpiry()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest(
                "https://example.com/timed",
                ExpiresIn: 2,
                ExpiresInUnit: ExpirationUnit.Hours));

        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);

        // Active before 2 hours
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(119));
        var activeRedirect = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Found, activeRedirect.StatusCode);

        // Expired at/after 2 hours
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(1));
        var expiredRedirect = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Gone, expiredRedirect.StatusCode);

        var problem = await expiredRedirect.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(410, problem.Status);

        var stats = await client.GetFromJsonAsync<UrlStatsResponse>($"/api/urls/{created.ShortCode}/stats");
        Assert.NotNull(stats);
        Assert.True(stats.IsExpired);
        Assert.Equal(1, stats.ClickCount);
    }

    [Fact]
    public async Task MaxClicksExpiration_ServesExactLimitThenReturns410Gone()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/two-uses", MaxClicks: 2));

        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);

        var first = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Found, first.StatusCode);

        var midStats = await client.GetFromJsonAsync<UrlStatsResponse>($"/api/urls/{created.ShortCode}/stats");
        Assert.Equal(1, midStats?.RemainingClicks);
        Assert.False(midStats?.IsExpired);

        var second = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Found, second.StatusCode);

        var third = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Gone, third.StatusCode);

        var finalStats = await client.GetFromJsonAsync<UrlStatsResponse>($"/api/urls/{created.ShortCode}/stats");
        Assert.Equal(2, finalStats?.ClickCount);
        Assert.Equal(0, finalStats?.RemainingClicks);
        Assert.True(finalStats?.IsExpired);
    }

    [Fact]
    public async Task ParallelRedirects_IncrementClickCountAccurately()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/concurrent-unlimited"));

        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);

        const int parallelRequests = 20;
        var tasks = Enumerable.Range(0, parallelRequests)
            .Select(_ => client.GetAsync($"/{created.ShortCode}"))
            .ToArray();

        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Found, r.StatusCode));

        var stats = await client.GetFromJsonAsync<UrlStatsResponse>($"/api/urls/{created.ShortCode}/stats");
        Assert.NotNull(stats);
        Assert.Equal(parallelRequests, stats.ClickCount);
    }

    [Fact]
    public async Task ParallelRedirects_StrictlyEnforceMaxClicksWithoutOverserving()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        const int maxClicks = 3;
        const int parallelRequests = 20;

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/concurrent-limited", MaxClicks: maxClicks));

        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);

        var tasks = Enumerable.Range(0, parallelRequests)
            .Select(_ => client.GetAsync($"/{created.ShortCode}"))
            .ToArray();

        var responses = await Task.WhenAll(tasks);

        var foundCount = responses.Count(r => r.StatusCode == HttpStatusCode.Found);
        var goneCount = responses.Count(r => r.StatusCode == HttpStatusCode.Gone);

        Assert.Equal(maxClicks, foundCount);
        Assert.Equal(parallelRequests - maxClicks, goneCount);

        var stats = await client.GetFromJsonAsync<UrlStatsResponse>($"/api/urls/{created.ShortCode}/stats");
        Assert.NotNull(stats);
        Assert.Equal(maxClicks, stats.ClickCount);
        Assert.Equal(0, stats.RemainingClicks);
        Assert.True(stats.IsExpired);
    }
}
