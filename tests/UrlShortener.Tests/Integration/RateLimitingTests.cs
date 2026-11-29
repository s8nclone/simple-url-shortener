using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using UrlShortener.Api.Contracts;

namespace UrlShortener.Tests.Integration;

public sealed class RateLimitingTests
{
    [Fact]
    public async Task ShortenEndpoint_ExceedingLimit_Returns429WithRetryAfterAndProblemDetails()
    {
        await using var factory = new UrlShortenerApiFactory(
            shortenPermitLimit: 2,
            shortenWindowSeconds: 60);

        using var client = factory.CreateNoRedirectClient();

        var first = await client.PostAsJsonAsync("/api/urls", new ShortenUrlRequest("https://example.com/rl-1"));
        var second = await client.PostAsJsonAsync("/api/urls", new ShortenUrlRequest("https://example.com/rl-2"));
        var third = await client.PostAsJsonAsync("/api/urls", new ShortenUrlRequest("https://example.com/rl-3"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);

        Assert.True(third.Headers.Contains("Retry-After"));
        var problem = await third.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(429, problem.Status);
        Assert.Equal("Too Many Requests", problem.Title);
    }
}
