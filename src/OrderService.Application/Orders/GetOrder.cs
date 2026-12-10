using OrderService.Application.Abstractions;
using OrderService.Application.Common;

namespace OrderService.Application.Orders;

public sealed class GetOrderHandler(IOrderQueries queries, OrderAccessPolicy accessPolicy)
{
    public async Task<OrderDto> HandleAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await queries.GetByIdAsync(orderId, cancellationToken) ?? throw new NotFoundException("Order", orderId);
        accessPolicy.EnsureCanAccess(order.Id, order.CustomerId);
        return order;
    }
}