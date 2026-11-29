namespace UrlShortener.Api.Options;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public const string ShortenPolicyName = "shorten";

    public const string RedirectPolicyName = "redirect";

    public FixedWindowPolicyOptions Shorten { get; set; } = new()
    {
        PermitLimit = 20,
        WindowSeconds = 60,
        QueueLimit = 0
    };

    public FixedWindowPolicyOptions Redirect { get; set; } = new()
    {
        PermitLimit = 120,
        WindowSeconds = 60,
        QueueLimit = 0
    };
}

public sealed class FixedWindowPolicyOptions
{
    public int PermitLimit { get; set; } = 60;

    public int WindowSeconds { get; set; } = 60;

    public int QueueLimit { get; set; } = 0;
}
