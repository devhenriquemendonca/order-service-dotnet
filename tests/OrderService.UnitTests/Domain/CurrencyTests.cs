using OrderService.Domain.Common;
using OrderService.Domain.ValueObjects;

namespace OrderService.UnitTests.Domain;

public class CurrencyTests
{
    [Theory]
    [InlineData("BRL", "BRL")]
    [InlineData("usd", "USD")]
    [InlineData(" eur ", "EUR")]
    public void Codes_are_normalized(string input, string expected) =>
        Assert.Equal(expected, Currency.From(input).Code);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("BR")]
    [InlineData("REAL")]
    [InlineData("B1L")]
    public void Invalid_codes_are_rejected(string? input)
    {
        var ex = Assert.Throws<DomainException>(() => Currency.From(input));
        Assert.Equal(DomainErrors.InvalidCurrency, ex.Code);
    }

    [Fact]
    public void Currencies_with_the_same_code_are_equal() =>
        Assert.Equal(Currency.From("brl"), Currency.From("BRL"));
}