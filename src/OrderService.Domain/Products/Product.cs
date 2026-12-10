using OrderService.Domain.Common;
using OrderService.Domain.ValueObjects;

namespace OrderService.Domain.Products;

/// <summary>
/// Catalog product with its stock level. Stock is only decremented when an order
/// is confirmed and restored when a confirmed order is canceled.
/// </summary>
public sealed class Product : Entity<Guid>
{
    public string Name { get; private set; } = null!;
    public decimal UnitPrice { get; private set; }
    public Currency Currency { get; private set; } = null!;
    public int AvailableQuantity { get; private set; }

    private Product() { } // EF Core

    public Product(Guid id, string name, decimal unitPrice, Currency currency, int availableQuantity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(currency);

        if (unitPrice < 0)
        {
            throw new DomainException(DomainErrors.InvalidPrice, "Unit price cannot be negative.");
        }

        if (availableQuantity < 0)
        {
            throw new DomainException(DomainErrors.InvalidQuantity, "Available quantity cannot be negative.");
        }

        Id = id;
        Name = name;
        UnitPrice = unitPrice;
        Currency = currency;
        AvailableQuantity = availableQuantity;
    }

    public bool HasStockFor(int quantity) => quantity <= AvailableQuantity;

    public void DecreaseStock(int quantity)
    {
        EnsurePositive(quantity);

        if (!HasStockFor(quantity))
        {
            throw InsufficientStock(quantity);
        }

        AvailableQuantity -= quantity;
    }

    public void IncreaseStock(int quantity)
    {
        EnsurePositive(quantity);
        AvailableQuantity += quantity;
    }

    internal DomainException InsufficientStock(int requested) =>
        new(DomainErrors.InsufficientStock,
            $"Insufficient stock for product {Id}: requested {requested}, available {AvailableQuantity}.");

    private static void EnsurePositive(int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException(DomainErrors.InvalidQuantity, "Quantity must be greater than zero.");
        }
    }
}