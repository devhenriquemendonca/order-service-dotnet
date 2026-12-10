using OrderService.Domain.Orders;

namespace OrderService.Application.Orders;

public sealed record OrderItemDto(Guid ProductId, decimal UnitPrice, int Quantity, decimal Subtotal);

public sealed record OrderDto(
    Guid Id,
    Guid CustomerId,
    OrderStatus Status,
    string Currency,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CanceledAt,
    IReadOnlyList<OrderItemDto> Items);

public sealed record OrderSummaryDto(
    Guid Id,
    Guid CustomerId,
    OrderStatus Status,
    string Currency,
    decimal Total,
    int ItemCount,
    DateTimeOffset CreatedAt);

public static class OrderMappings
{
    public static OrderDto ToDto(this Order order) => new(
        order.Id,
        order.CustomerId,
        order.Status,
        order.Currency.Code,
        order.Total,
        order.CreatedAt,
        order.ConfirmedAt,
        order.CanceledAt,
        order.Items.Select(i => new OrderItemDto(i.ProductId, i.UnitPrice, i.Quantity, i.Subtotal)).ToList());
}