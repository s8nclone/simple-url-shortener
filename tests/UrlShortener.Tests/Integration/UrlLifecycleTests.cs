using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using UrlShortener.Api.Contracts;

namespace UrlShortener.Tests.Integration;

public sealed class UrlLifecycleTests
{
    [Fact]
    public async Task FullLifecycle_CreateRedirectStatsAndDelete_WorksEndToEnd()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        // 1. Create
        var createResponse = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://example.com/articles/dotnet-10"));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        Assert.NotNull(created);
        Assert.Equal(7, created.ShortCode.Length);
        Assert.Equal("https://example.com/articles/dotnet-10", created.OriginalUrl);
        Assert.False(created.IsCustomAlias);
        Assert.Equal($"/api/urls/{created.ShortCode}/stats", createResponse.Headers.Location?.OriginalString);

        // 2. Redirect
        var redirectResponse = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.Found, redirectResponse.StatusCode);
        Assert.Equal("https://example.com/articles/dotnet-10", redirectResponse.Headers.Location?.AbsoluteUri);
        Assert.True(redirectResponse.Headers.CacheControl?.NoStore);

        // 3. Stats
        var statsResponse = await client.GetAsync($"/api/urls/{created.ShortCode}/stats");
        Assert.Equal(HttpStatusCode.OK, statsResponse.StatusCode);
        var stats = await statsResponse.Content.ReadFromJsonAsync<UrlStatsResponse>();
        Assert.NotNull(stats);
        Assert.Equal(1, stats.ClickCount);
        Assert.Null(stats.RemainingClicks);
        Assert.NotNull(stats.LastAccessedAtUtc);
        Assert.False(stats.IsExpired);

        // 4. Delete
        var deleteResponse = await client.DeleteAsync($"/api/urls/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        // 5. Subsequent redirect & delete return 404 ProblemDetails
        var afterDeleteRedirect = await client.GetAsync($"/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.NotFound, afterDeleteRedirect.StatusCode);
        var notFoundProblem = await afterDeleteRedirect.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(notFoundProblem);
        Assert.Equal(404, notFoundProblem.Status);

        var secondDelete = await client.DeleteAsync($"/api/urls/{created.ShortCode}");
        Assert.Equal(HttpStatusCode.NotFound, secondDelete.StatusCode);
    }

    [Fact]
    public async Task Create_WithInvalidPayload_Returns400ValidationProblem()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var response = await client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("ftp://invalid-scheme.example.com", MaxClicks: 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.Contains(nameof(ShortenUrlRequest.OriginalUrl), problem.Errors.Keys);
        Assert.Contains(nameof(ShortenUrlRequest.MaxClicks), problem.Errors.Keys);
    }

    [Fact]
    public async Task DevelopmentEnvironment_ExposesOpenApiAndSwaggerUi()
    {
        await using var factory = new UrlShortenerApiFactory();
        using var client = factory.CreateNoRedirectClient();

        var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);

        var swaggerUiResponse = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swaggerUiResponse.StatusCode);
    }
}
