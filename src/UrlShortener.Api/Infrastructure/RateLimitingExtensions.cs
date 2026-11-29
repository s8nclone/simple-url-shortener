using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Options;

namespace UrlShortener.Api.Infrastructure;

public static class RateLimitingExtensions
{
    public static IServiceCollection AddUrlShortenerRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<RateLimitingOptions>(
            configuration.GetSection(RateLimitingOptions.SectionName));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, cancellationToken) =>
            {
                var httpContext = context.HttpContext;
                httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

                int? retryAfterSeconds = null;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    httpContext.Response.Headers.RetryAfter = retryAfterSeconds.Value.ToString(CultureInfo.InvariantCulture);
                }

                var problemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too Many Requests",
                    Detail = retryAfterSeconds.HasValue
                        ? $"Rate limit exceeded. Retry after {retryAfterSeconds.Value} seconds."
                        : "Rate limit exceeded. Please try again later.",
                    Instance = httpContext.Request.Path
                };

                var problemDetailsService = httpContext.RequestServices.GetService<IProblemDetailsService>();
                if (problemDetailsService is not null)
                {
                    await problemDetailsService.WriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = httpContext,
                        ProblemDetails = problemDetails
                    });
                }
                else
                {
                    httpContext.Response.ContentType = "application/problem+json";
                    await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
                }
            };

            options.AddPolicy(RateLimitingOptions.ShortenPolicyName, httpContext =>
            {
                var currentOptions = httpContext.RequestServices
                    .GetRequiredService<IOptions<RateLimitingOptions>>().Value;
                var partitionKey = GetClientPartitionKey(httpContext);
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, currentOptions.Shorten.PermitLimit),
                    Window = TimeSpan.FromSeconds(Math.Max(1, currentOptions.Shorten.WindowSeconds)),
                    QueueLimit = Math.Max(0, currentOptions.Shorten.QueueLimit),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                });
            });

            options.AddPolicy(RateLimitingOptions.RedirectPolicyName, httpContext =>
            {
                var currentOptions = httpContext.RequestServices
                    .GetRequiredService<IOptions<RateLimitingOptions>>().Value;
                var partitionKey = GetClientPartitionKey(httpContext);
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, currentOptions.Redirect.PermitLimit),
                    Window = TimeSpan.FromSeconds(Math.Max(1, currentOptions.Redirect.WindowSeconds)),
                    QueueLimit = Math.Max(0, currentOptions.Redirect.QueueLimit),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                });
            });
        });

        return services;
    }

    private static string GetClientPartitionKey(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
