using Microsoft.Extensions.Options;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

namespace UrlShortener.Tests.Unit;

public sealed class Base62ShortCodeGeneratorTests
{
    private static Base62ShortCodeGenerator CreateGenerator(int defaultLength = 7) =>
        new(Microsoft.Extensions.Options.Options.Create(new UrlShortenerOptions { CodeLength = defaultLength }));

    [Fact]
    public void Generate_UsesConfiguredDefaultLength_AndBase62Alphabet()
    {
        var generator = CreateGenerator(defaultLength: 7);

        var code = generator.Generate();

        Assert.Equal(7, code.Length);
        Assert.All(code, ch => Assert.Contains(ch, Base62ShortCodeGenerator.Alphabet));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(16)]
    public void Generate_RespectsExplicitLengthOverride(int length)
    {
        var generator = CreateGenerator();

        var code = generator.Generate(length);

        Assert.Equal(length, code.Length);
        Assert.All(code, ch => Assert.Contains(ch, Base62ShortCodeGenerator.Alphabet));
    }

    [Fact]
    public void Generate_ProducesUniqueCodesAcrossBatch()
    {
        var generator = CreateGenerator();

        var codes = Enumerable.Range(0, 500)
            .Select(_ => generator.Generate())
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(500, codes.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Generate_ThrowsForNonPositiveLength(int invalidLength)
    {
        var generator = CreateGenerator();

        Assert.Throws<ArgumentOutOfRangeException>(() => generator.Generate(invalidLength));
    }
}
