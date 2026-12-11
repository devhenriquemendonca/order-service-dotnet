using OrderService.Domain.Common;
using OrderService.Domain.Products;
using OrderService.Domain.ValueObjects;

namespace OrderService.Domain.Orders;

/// <summary>
/// Order aggregate root. All state changes go through its methods, which enforce the
/// business invariants (non-empty, positive quantities, single currency, stock and
/// valid status transitions).
/// </summary>
public sealed class Order : Entity<Guid>
{
    private readonly List<OrderItem> _items = [];

    public Guid CustomerId { get; private set; }
    public OrderStatus Status { get; private set; }
    public Currency Currency { get; private set; } = null!;
    public decimal Total { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

    private Order() { } // EF Core

    /// <summary>
    /// Places a new order. <paramref name="lines"/> pairs each product with the requested
    /// quantity; repeated products are merged into a single line.
    /// </summary>
    public static Order Place(
        Guid customerId,
        Currency currency,
        IReadOnlyCollection<(Product Product, int Quantity)> lines,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(lines);

        if (customerId == Guid.Empty)
        {
            throw new DomainException(DomainErrors.InvalidCustomer, "Customer is required.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException(DomainErrors.OrderWithoutItems, "An order must have at least one item.");
        }

        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            CustomerId = customerId,
            Currency = currency,
            Status = OrderStatus.Placed,
            CreatedAt = ToMicroseconds(now),
        };

        foreach (var group in lines.GroupBy(l => l.Product.Id))
        {
            var product = group.First().Product;
            var quantity = group.Sum(l => l.Quantity);

            if (group.Any(l => l.Quantity <= 0))
            {
                throw new DomainException(DomainErrors.InvalidQuantity, $"Quantity for product {product.Id} must be greater than zero.");
            }

            if (product.Currency != currency)
            {
                throw new DomainException(
                    DomainErrors.CurrencyMismatch,
                    $"Product {product.Id} is priced in {product.Currency}, but the order currency is {currency}.");
            }

            if (!product.HasStockFor(quantity))
            {
                throw product.InsufficientStock(quantity);
            }

            order._items.Add(new OrderItem(product.Id, product.UnitPrice, quantity));
        }

        order.Total = order._items.Sum(i => i.Subtotal);

        return order;
    }

    /// <summary>
    /// Confirms the order, decrementing stock of every product. Idempotent: confirming
    /// an already confirmed order is a no-op.
    /// </summary>
    /// <returns><c>true</c> when the state changed; <c>false</c> when it was already confirmed.</returns>
    public bool Confirm(IReadOnlyDictionary<Guid, Product> products, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(products);

        if (Status == OrderStatus.Confirmed)
        {
            return false;
        }

        if (Status != OrderStatus.Placed)
        {
            throw InvalidTransition(OrderStatus.Confirmed);
        }

        // Validate everything first so a failure never leaves stock partially decremented.
        foreach (var item in _items)
        {
            var product = GetProduct(products, item.ProductId);
            if (!product.HasStockFor(item.Quantity))
            {
                throw product.InsufficientStock(item.Quantity);
            }
        }

        foreach (var item in _items)
        {
            GetProduct(products, item.ProductId).DecreaseStock(item.Quantity);
        }

        Status = OrderStatus.Confirmed;
        ConfirmedAt = ToMicroseconds(now);
        return true;
    }

    /// <summary>
    /// Cancels the order. Stock is restored only if it had been decremented (confirmed
    /// orders). Idempotent: canceling an already canceled order is a no-op.
    /// </summary>
    /// <returns><c>true</c> when the state changed; <c>false</c> when it was already canceled.</returns>
    public bool Cancel(IReadOnlyDictionary<Guid, Product> products, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(products);

        switch (Status)
        {
            case OrderStatus.Canceled:
                return false;

            case OrderStatus.Confirmed:
                foreach (var item in _items)
                {
                    GetProduct(products, item.ProductId).IncreaseStock(item.Quantity);
                }
                break;

            case OrderStatus.Placed:
                break;

            default:
                throw InvalidTransition(OrderStatus.Canceled);
        }

        Status = OrderStatus.Canceled;
        CanceledAt = ToMicroseconds(now);
        return true;
    }

    /// <summary>Whether a cancellation of this order needs to touch stock.</summary>
    public bool RequiresStockToCancel => Status == OrderStatus.Confirmed;

    public IReadOnlyCollection<Guid> ProductIds => _items.Select(i => i.ProductId).ToArray();

    /// <summary>
    /// Timestamps are kept at microsecond precision (what PostgreSQL stores), so an order
    /// returned right after a change has the same timestamps as the one read back later.
    /// </summary>
    private static DateTimeOffset ToMicroseconds(DateTimeOffset value) =>
        value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));

    private static Product GetProduct(IReadOnlyDictionary<Guid, Product> products, Guid productId) =>
        products.TryGetValue(productId, out var product)
            ? product
            : throw new InvalidOperationException($"Product {productId} was not loaded.");

    private DomainException InvalidTransition(OrderStatus target) =>
        new(DomainErrors.InvalidStatusTransition, $"Cannot change order {Id} from {Status} to {target}.");
}