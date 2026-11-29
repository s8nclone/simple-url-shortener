using UrlShortener.Api.Contracts;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

namespace UrlShortener.Tests.Unit;

public sealed class UrlValidatorTests
{
    private readonly UrlValidator _validator =
        new(Microsoft.Extensions.Options.Options.Create(new UrlShortenerOptions()));

    [Theory]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("http://example.com/docs?q=1#top", "http://example.com/docs?q=1#top")]
    [InlineData("  HTTPS://EXAMPLE.COM/Path  ", "https://example.com/Path")]
    public void Validate_AcceptsAndNormalizesValidHttpUrls(string input, string expectedNormalized)
    {
        var result = _validator.Validate(new ShortenUrlRequest(input));

        Assert.True(result.IsValid);
        Assert.NotNull(result.Value);
        Assert.Equal(expectedNormalized, result.Value.NormalizedUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/relative/path")]
    [InlineData("ftp://example.com/file.zip")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not-a-url")]
    public void Validate_RejectsInvalidOrNonHttpUrls(string invalidUrl)
    {
        var result = _validator.Validate(new ShortenUrlRequest(invalidUrl));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.OriginalUrl), result.Errors.Keys);
    }

    [Fact]
    public void Validate_RejectsUrlExceedingMaxLength()
    {
        var longUrl = "https://example.com/" + new string('a', 2050);

        var result = _validator.Validate(new ShortenUrlRequest(longUrl));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.OriginalUrl), result.Errors.Keys);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("my-custom_Alias-2026")]
    public void Validate_AcceptsValidCustomAliases(string alias)
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", CustomAlias: alias));

        Assert.True(result.IsValid);
        Assert.Equal(alias, result.Value!.CustomAlias);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("this-alias-is-definitely-longer-than-thirty-two-chars")]
    [InlineData("bad/alias")]
    [InlineData("bad alias")]
    [InlineData("bad@alias")]
    public void Validate_RejectsInvalidCustomAliases(string invalidAlias)
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", CustomAlias: invalidAlias));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.CustomAlias), result.Errors.Keys);
    }

    [Theory]
    [InlineData("api")]
    [InlineData("API")]
    [InlineData("swagger")]
    [InlineData("Swagger")]
    [InlineData("openapi")]
    [InlineData("scalar")]
    [InlineData("health")]
    [InlineData("favicon.ico")]
    public void Validate_RejectsReservedCustomAliases(string reservedAlias)
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", CustomAlias: reservedAlias));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.CustomAlias), result.Errors.Keys);
    }

    [Theory]
    [InlineData(15, ExpirationUnit.Minutes, 15)]
    [InlineData(2, ExpirationUnit.Hours, 120)]
    [InlineData(3, ExpirationUnit.Days, 4320)]
    public void Validate_ComputesExpirationDuration(int value, ExpirationUnit unit, double expectedMinutes)
    {
        var result = _validator.Validate(new ShortenUrlRequest(
            "https://example.com",
            ExpiresIn: value,
            ExpiresInUnit: unit));

        Assert.True(result.IsValid);
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), result.Value!.ExpirationDuration);
    }

    [Fact]
    public void Validate_DefaultsExpirationUnit_WhenExpiresInProvidedWithoutUnit()
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", ExpiresIn: 10));

        Assert.True(result.IsValid);
        Assert.Equal(TimeSpan.FromMinutes(10), result.Value!.ExpirationDuration);
    }

    [Fact]
    public void Validate_TreatsMissingExpiresInAsNoTimeExpiration_EvenWhenUnitIsProvided()
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", ExpiresInUnit: ExpirationUnit.Hours));

        Assert.True(result.IsValid);
        Assert.Null(result.Value!.ExpirationDuration);
    }

    [Theory]
    [InlineData(0, ExpirationUnit.Minutes)]
    [InlineData(-5, ExpirationUnit.Hours)]
    [InlineData(366, ExpirationUnit.Days)]
    public void Validate_RejectsOutOfRangeExpiration(int value, ExpirationUnit unit)
    {
        var result = _validator.Validate(new ShortenUrlRequest(
            "https://example.com",
            ExpiresIn: value,
            ExpiresInUnit: unit));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.ExpiresIn), result.Errors.Keys);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Validate_RejectsNonPositiveMaxClicks(int maxClicks)
    {
        var result = _validator.Validate(new ShortenUrlRequest("https://example.com", MaxClicks: maxClicks));

        Assert.False(result.IsValid);
        Assert.Contains(nameof(ShortenUrlRequest.MaxClicks), result.Errors.Keys);
    }
}
