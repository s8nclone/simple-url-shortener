using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Endpoints;

public static class UrlShortenerEndpoints
{
    public static IEndpointRouteBuilder MapUrlShortenerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
            .WithName("HealthCheck")
            .WithTags("Health")
            .WithSummary("Health check endpoint")
            .Produces(StatusCodes.Status200OK);

        var apiGroup = app.MapGroup("/api/urls")
            .WithTags("URL Shortener");

        apiGroup.MapPost("/", ShortenUrlAsync)
            .WithName("ShortenUrl")
            .WithSummary("Create or deduplicate a shortened URL")
            .RequireRateLimiting(RateLimitingOptions.ShortenPolicyName)
            .Produces<ShortenUrlResponse>(StatusCodes.Status201Created)
            .Produces<ShortenUrlResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        apiGroup.MapGet("/{code}/stats", GetUrlStatsAsync)
            .WithName("GetUrlStats")
            .WithSummary("Retrieve metadata and click statistics for a shortened URL")
            .RequireRateLimiting(RateLimitingOptions.RedirectPolicyName)
            .Produces<UrlStatsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        apiGroup.MapGet("/{code}/clicks", GetUrlClicksAsync)
            .WithName("GetUrlClicks")
            .WithSummary("Retrieve recent click event logs for a shortened URL")
            .RequireRateLimiting(RateLimitingOptions.RedirectPolicyName)
            .Produces<IReadOnlyList<UrlClickResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        apiGroup.MapDelete("/{code}", DeleteUrlAsync)
            .WithName("DeleteUrl")
            .WithSummary("Delete a shortened URL")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapGet("/{code}", RedirectAsync)
            .WithName("RedirectToOriginalUrl")
            .WithTags("Redirects")
            .WithSummary("Redirect to the original URL and atomically record a click")
            .RequireRateLimiting(RateLimitingOptions.RedirectPolicyName)
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return app;
    }

    private static async Task<IResult> ShortenUrlAsync(
        ShortenUrlRequest request,
        IUrlShortenerService service,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await service.ShortenAsync(request, cancellationToken);

        return result.Outcome switch
        {
            ShortenOutcome.Created => Results.Created(
                $"/api/urls/{result.ShortenedUrl!.ShortCode}/stats",
                ToShortenResponse(httpContext, result.ShortenedUrl!)),

            ShortenOutcome.Deduplicated => Results.Ok(
                ToShortenResponse(httpContext, result.ShortenedUrl!)),

            ShortenOutcome.ValidationFailed => Results.ValidationProblem(
                result.ValidationErrors!),

            ShortenOutcome.Conflict => Results.Problem(
                title: "Alias Conflict",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),

            ShortenOutcome.CodeGenerationFailed => Results.Problem(
                title: "Short Code Generation Failed",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status503ServiceUnavailable),

            _ => Results.Problem(
                title: "Unexpected Error",
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    private static async Task<IResult> RedirectAsync(
        string code,
        IUrlShortenerService service,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var metadata = new ClickMetadata(
            UserAgent: httpContext.Request.Headers.UserAgent.ToString(),
            Referer: httpContext.Request.Headers.Referer.ToString());

        var result = await service.ResolveAndTrackClickAsync(code, metadata, cancellationToken);

        switch (result.Outcome)
        {
            case RedirectOutcome.Found:
                httpContext.Response.Headers.CacheControl = "no-store";
                return Results.Redirect(result.OriginalUrl!, permanent: false);

            case RedirectOutcome.Gone:
                return Results.Problem(
                    title: "Short URL Expired",
                    detail: $"The shortened URL '{code}' has expired.",
                    statusCode: StatusCodes.Status410Gone);

            case RedirectOutcome.NotFound:
            default:
                return Results.Problem(
                    title: "Short URL Not Found",
                    detail: $"No shortened URL was found for code '{code}'.",
                    statusCode: StatusCodes.Status404NotFound);
        }
    }

    private static async Task<IResult> GetUrlStatsAsync(
        string code,
        IUrlShortenerService service,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var entity = await service.GetStatsAsync(code, cancellationToken);
        if (entity is null)
        {
            return Results.Problem(
                title: "Short URL Not Found",
                detail: $"No shortened URL was found for code '{code}'.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var now = timeProvider.GetUtcNow();
        var response = new UrlStatsResponse(
            ShortCode: entity.ShortCode,
            ShortUrl: BuildShortUrl(httpContext, entity.ShortCode),
            OriginalUrl: entity.OriginalUrl,
            IsCustomAlias: entity.IsCustomAlias,
            CreatedAtUtc: entity.CreatedAtUtc,
            ExpiresAtUtc: entity.ExpiresAtUtc,
            MaxClicks: entity.MaxClicks,
            ClickCount: entity.ClickCount,
            RemainingClicks: entity.GetRemainingClicks(),
            LastAccessedAtUtc: entity.LastAccessedAtUtc,
            IsExpired: entity.IsExpired(now));

        return Results.Ok(response);
    }

    private static async Task<IResult> GetUrlClicksAsync(
        string code,
        int? limit,
        IUrlShortenerService service,
        CancellationToken cancellationToken)
    {
        var clicks = await service.GetClicksAsync(code, limit ?? 50, cancellationToken);
        if (clicks is null)
        {
            return Results.Problem(
                title: "Short URL Not Found",
                detail: $"No shortened URL was found for code '{code}'.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var response = clicks
            .Select(c => new UrlClickResponse(c.Id, c.ClickedAtUtc, c.UserAgent, c.Referer))
            .ToList();

        return Results.Ok(response);
    }

    private static async Task<IResult> DeleteUrlAsync(
        string code,
        IUrlShortenerService service,
        CancellationToken cancellationToken)
    {
        var deleted = await service.DeleteAsync(code, cancellationToken);
        if (!deleted)
        {
            return Results.Problem(
                title: "Short URL Not Found",
                detail: $"No shortened URL was found for code '{code}'.",
                statusCode: StatusCodes.Status404NotFound);
        }

        return Results.NoContent();
    }

    private static ShortenUrlResponse ToShortenResponse(HttpContext httpContext, ShortenedUrl entity) =>
        new(
            ShortCode: entity.ShortCode,
            ShortUrl: BuildShortUrl(httpContext, entity.ShortCode),
            OriginalUrl: entity.OriginalUrl,
            IsCustomAlias: entity.IsCustomAlias,
            CreatedAtUtc: entity.CreatedAtUtc,
            ExpiresAtUtc: entity.ExpiresAtUtc,
            MaxClicks: entity.MaxClicks);

    private static string BuildShortUrl(HttpContext httpContext, string shortCode) =>
        $"{httpContext.Request.Scheme}://{httpContext.Request.Host}/{shortCode}";
}
