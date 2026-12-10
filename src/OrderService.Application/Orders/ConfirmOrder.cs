using OrderService.Application.Abstractions;
using OrderService.Application.Common;
using OrderService.Domain.Orders;

namespace OrderService.Application.Orders;

/// <summary>
/// Confirms an order and takes its items out of stock. Runs in a transaction holding row
/// locks on the order and its products, so concurrent confirmations/cancellations are
/// serialized: a repeated call sees the order already confirmed and returns it unchanged.
/// </summary>
public sealed class ConfirmOrderHandler(
    OrderAccessPolicy accessPolicy,
    IOrderRepository orders,
    IProductRepository products,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public Task<OrderDto> HandleAsync(Guid orderId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var order = await orders.GetForUpdateAsync(orderId, ct) ?? throw new NotFoundException("Order", orderId);
            accessPolicy.EnsureCanAccess(order.Id, order.CustomerId);

            if (order.Status == OrderStatus.Confirmed)
            {
                return order.ToDto();
            }

            var stock = await products.GetForUpdateAsync(order.ProductIds, ct);
            order.Confirm(stock, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(ct);

            return order.ToDto();
        }, cancellationToken);
}