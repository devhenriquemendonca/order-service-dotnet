using OrderService.Domain.Common;

namespace OrderService.Domain.ValueObjects;

/// <summary>ISO-4217 currency code (three upper-case letters).</summary>
public sealed record Currency
{
    public string Code { get; }

    private Currency(string code) => Code = code;

    public static Currency From(string? code)
    {
        var normalized = code?.Trim().ToUpperInvariant();

        if (normalized is not { Length: 3 } || !normalized.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException(DomainErrors.InvalidCurrency, $"'{code}' is not a valid ISO-4217 currency code.");
        }

        return new Currency(normalized);
    }

    public override string ToString() => Code;
}