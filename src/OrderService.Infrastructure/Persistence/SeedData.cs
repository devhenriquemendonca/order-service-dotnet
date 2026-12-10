using OrderService.Domain.Products;
using OrderService.Domain.ValueObjects;

namespace OrderService.Infrastructure.Persistence;

/// <summary>Demo catalog created by the initial migration.</summary>
public static class SeedData
{
    public static readonly Guid Keyboard = Guid.Parse("0196a1b0-0000-7000-8000-000000000001");
    public static readonly Guid Mouse = Guid.Parse("0196a1b0-0000-7000-8000-000000000002");
    public static readonly Guid Monitor = Guid.Parse("0196a1b0-0000-7000-8000-000000000003");
    public static readonly Guid Headset = Guid.Parse("0196a1b0-0000-7000-8000-000000000004");
    public static readonly Guid Webcam = Guid.Parse("0196a1b0-0000-7000-8000-000000000005");
    public static readonly Guid UsdLaptop = Guid.Parse("0196a1b0-0000-7000-8000-000000000006");

    internal static Product[] Products =>
    [
        new(Keyboard, "Teclado mecânico", 349.90m, Currency.From("BRL"), 100),
        new(Mouse, "Mouse sem fio", 129.90m, Currency.From("BRL"), 200),
        new(Monitor, "Monitor 27\" 4K", 2199.00m, Currency.From("BRL"), 25),
        new(Headset, "Headset USB", 299.00m, Currency.From("BRL"), 50),
        new(Webcam, "Webcam Full HD", 249.90m, Currency.From("BRL"), 5),
        new(UsdLaptop, "Laptop (importado)", 1299.00m, Currency.From("USD"), 10),
    ];
}