using OrderService.Domain.Products;
using OrderService.Domain.ValueObjects;

namespace OrderService.UnitTests;

internal static class TestData
{
    public static readonly Currency Brl = Currency.From("BRL");
    public static readonly Currency Usd = Currency.From("USD");
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public static Product Product(decimal price = 10m, int stock = 10, Currency? currency = null) =>
        new(Guid.NewGuid(), "Product", price, currency ?? Brl, stock);

    public static Dictionary<Guid, Product> ById(params Product[] products) => products.ToDictionary(p => p.Id);
}