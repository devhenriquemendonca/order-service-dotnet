using OrderService.Application.Abstractions;
using OrderService.Application.Common;
using OrderService.Domain.Products;

namespace OrderService.Application.Orders;

/// <summary>
/// Cancels an order, giving stock back when it had been confirmed. Idempotent and
/// serialized the same way as <see cref="ConfirmOrderHandler"/>.
/// </summary>
public sealed class CancelOrderHandler(
    OrderAccessPolicy accessPolicy,
    IOrderRepository orders,
    IProductRepository products,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private static readonly IReadOnlyDictionary<Guid, Product> NoProducts = new Dictionary<Guid, Product>();

    public Task<OrderDto> HandleAsync(Guid orderId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var order = await orders.GetForUpdateAsync(orderId, ct) ?? throw new NotFoundException("Order", orderId);
            accessPolicy.EnsureCanAccess(order.Id, order.CustomerId);

            var stock = order.RequiresStockToCancel
                ? await products.GetForUpdateAsync(order.ProductIds, ct)
                : NoProducts;

            if (order.Cancel(stock, clock.GetUtcNow()))
            {
                await unitOfWork.SaveChangesAsync(ct);
            }

            return order.ToDto();
        }, cancellationToken);
}