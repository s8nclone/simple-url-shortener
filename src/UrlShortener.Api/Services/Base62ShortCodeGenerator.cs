using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Options;

namespace UrlShortener.Api.Services;

public sealed class Base62ShortCodeGenerator(IOptions<UrlShortenerOptions> options) : IShortCodeGenerator
{
    public const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public string Generate(int? length = null)
    {
        var codeLength = length ?? options.Value.CodeLength;
        if (codeLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Short code length must be greater than zero.");
        }

        return string.Create(codeLength, Alphabet, static (span, alphabet) =>
        {
            RandomNumberGenerator.GetItems(alphabet.AsSpan(), span);
        });
    }
}
