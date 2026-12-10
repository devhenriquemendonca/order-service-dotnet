using OrderService.Domain.Common;

namespace OrderService.Domain.Orders;

/// <summary>
/// Line of an order. The unit price is a snapshot of the product price at the moment
/// the order was placed, so later catalog price changes do not affect existing orders.
/// The currency is the order's currency.
/// </summary>
public sealed class OrderItem
{
    public Guid ProductId { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }

    public decimal Subtotal => UnitPrice * Quantity;

    private OrderItem() { } // EF Core

    internal OrderItem(Guid productId, decimal unitPrice, int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException(DomainErrors.InvalidQuantity, "Quantity must be greater than zero.");
        }

        ProductId = productId;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }
}