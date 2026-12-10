using OrderService.Application.Abstractions;
using OrderService.Application.Common;

namespace OrderService.Application.Orders;

/// <summary>
/// Resource-based authorization: admins can access every order, customers only their own.
/// Someone else's order is reported as "not found" so ids cannot be probed.
/// </summary>
public sealed class OrderAccessPolicy(ICurrentUser currentUser)
{
    public void EnsureCanActFor(Guid customerId)
    {
        if (!currentUser.IsAdmin && currentUser.CustomerId != customerId)
        {
            throw new ForbiddenException("You can only manage your own orders.");
        }
    }

    public void EnsureCanAccess(Guid orderId, Guid orderCustomerId)
    {
        if (!currentUser.IsAdmin && currentUser.CustomerId != orderCustomerId)
        {
            throw new NotFoundException("Order", orderId);
        }
    }

    /// <summary>Customer filter to apply to listings: customers are always scoped to themselves.</summary>
    public Guid? ScopeCustomerFilter(Guid? requestedCustomerId)
    {
        if (currentUser.IsAdmin)
        {
            return requestedCustomerId;
        }

        if (requestedCustomerId is not null && requestedCustomerId != currentUser.CustomerId)
        {
            throw new ForbiddenException("You can only list your own orders.");
        }

        return currentUser.CustomerId ?? throw new ForbiddenException("The caller is not bound to a customer.");
    }
}