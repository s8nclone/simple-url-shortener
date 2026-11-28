using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Options;

namespace UrlShortener.Api.Services;

public sealed partial class UrlValidator(IOptions<UrlShortenerOptions> options) : IUrlValidator
{
    private static readonly HashSet<string> ReservedAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        "api",
        "swagger",
        "openapi",
        "scalar",
        "health",
        "favicon.ico"
    };

    [GeneratedRegex("^[a-zA-Z0-9_-]+$", RegexOptions.Compiled)]
    private static partial Regex AliasRegex();

    public UrlValidationResult Validate(ShortenUrlRequest request)
    {
        var opts = options.Value;
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        string? normalizedUrl = ValidateOriginalUrl(request.OriginalUrl, opts, errors);
        string? customAlias = ValidateCustomAlias(request.CustomAlias, opts, errors);
        TimeSpan? expirationDuration = ValidateExpiration(request.ExpiresIn, request.ExpiresInUnit, opts, errors);
        ValidateMaxClicks(request.MaxClicks, errors);

        if (errors.Count > 0 || normalizedUrl is null)
        {
            return UrlValidationResult.Failure(
                errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal));
        }

        return UrlValidationResult.Success(new ValidatedShortenRequest(
            normalizedUrl,
            customAlias,
            expirationDuration,
            request.MaxClicks));
    }

    private static string? ValidateOriginalUrl(
        string? originalUrl,
        UrlShortenerOptions opts,
        Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(originalUrl))
        {
            AddError(errors, nameof(ShortenUrlRequest.OriginalUrl), "OriginalUrl is required.");
            return null;
        }

        var trimmed = originalUrl.Trim();
        if (trimmed.Length > opts.MaxUrlLength)
        {
            AddError(errors, nameof(ShortenUrlRequest.OriginalUrl), $"OriginalUrl must not exceed {opts.MaxUrlLength} characters.");
            return null;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            AddError(errors, nameof(ShortenUrlRequest.OriginalUrl), "OriginalUrl must be a valid absolute http or https URL.");
            return null;
        }

        var normalized = uri.AbsoluteUri;
        if (normalized.Length > opts.MaxUrlLength)
        {
            AddError(errors, nameof(ShortenUrlRequest.OriginalUrl), $"Normalized OriginalUrl must not exceed {opts.MaxUrlLength} characters.");
            return null;
        }

        return normalized;
    }

    private static string? ValidateCustomAlias(
        string? customAlias,
        UrlShortenerOptions opts,
        Dictionary<string, List<string>> errors)
    {
        if (customAlias is null)
        {
            return null;
        }

        var trimmed = customAlias.Trim();
        if (trimmed.Length == 0)
        {
            AddError(errors, nameof(ShortenUrlRequest.CustomAlias), "CustomAlias cannot be empty or whitespace.");
            return null;
        }

        if (trimmed.Length < opts.MinCustomAliasLength || trimmed.Length > opts.MaxCustomAliasLength)
        {
            AddError(
                errors,
                nameof(ShortenUrlRequest.CustomAlias),
                $"CustomAlias must be between {opts.MinCustomAliasLength} and {opts.MaxCustomAliasLength} characters.");
        }

        if (ReservedAliases.Contains(trimmed))
        {
            AddError(errors, nameof(ShortenUrlRequest.CustomAlias), $"CustomAlias '{trimmed}' is a reserved path.");
        }
        else if (!AliasRegex().IsMatch(trimmed))
        {
            AddError(
                errors,
                nameof(ShortenUrlRequest.CustomAlias),
                "CustomAlias may only contain letters, digits, hyphens (-), and underscores (_).");
        }

        return trimmed;
    }

    private static TimeSpan? ValidateExpiration(
        int? expiresIn,
        ExpirationUnit? expiresInUnit,
        UrlShortenerOptions opts,
        Dictionary<string, List<string>> errors)
    {
        if (!expiresIn.HasValue && !expiresInUnit.HasValue)
        {
            return null;
        }

        if (!expiresIn.HasValue || !expiresInUnit.HasValue)
        {
            AddError(
                errors,
                nameof(ShortenUrlRequest.ExpiresIn),
                "Both ExpiresIn and ExpiresInUnit must be provided together.");
            return null;
        }

        if (expiresIn.Value <= 0)
        {
            AddError(errors, nameof(ShortenUrlRequest.ExpiresIn), "ExpiresIn must be greater than zero.");
            return null;
        }

        if (!Enum.IsDefined(expiresInUnit.Value))
        {
            AddError(errors, nameof(ShortenUrlRequest.ExpiresInUnit), "ExpiresInUnit must be Minutes, Hours, or Days.");
            return null;
        }

        var maxDuration = TimeSpan.FromDays(opts.MaxExpirationDays);
        double totalMinutes = expiresInUnit.Value switch
        {
            ExpirationUnit.Minutes => expiresIn.Value,
            ExpirationUnit.Hours => expiresIn.Value * 60d,
            ExpirationUnit.Days => expiresIn.Value * 1440d,
            _ => -1
        };

        if (totalMinutes > maxDuration.TotalMinutes)
        {
            AddError(
                errors,
                nameof(ShortenUrlRequest.ExpiresIn),
                $"Expiration duration cannot exceed {opts.MaxExpirationDays} days.");
            return null;
        }

        return TimeSpan.FromMinutes(totalMinutes);
    }

    private static void ValidateMaxClicks(int? maxClicks, Dictionary<string, List<string>> errors)
    {
        if (maxClicks.HasValue && maxClicks.Value <= 0)
        {
            AddError(errors, nameof(ShortenUrlRequest.MaxClicks), "MaxClicks must be greater than zero.");
        }
    }

    private static void AddError(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            list = [];
            errors[key] = list;
        }

        list.Add(message);
    }
}
