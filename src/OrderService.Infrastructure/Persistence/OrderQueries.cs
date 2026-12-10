using Microsoft.EntityFrameworkCore;
using OrderService.Application.Abstractions;
using OrderService.Application.Common;
using OrderService.Application.Orders;

namespace OrderService.Infrastructure.Persistence;

internal sealed class OrderQueries(OrderDbContext db) : IOrderQueries
{
    public async Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        return order?.ToDto();
    }

    public async Task<PagedResult<OrderSummaryDto>> ListAsync(ListOrdersQuery query, CancellationToken cancellationToken)
    {
        var orders = db.Orders.AsNoTracking();

        if (query.CustomerId is { } customerId)
        {
            orders = orders.Where(o => o.CustomerId == customerId);
        }

        if (query.Status is { } status)
        {
            orders = orders.Where(o => o.Status == status);
        }

        if (query.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            orders = orders.Where(o => o.CreatedAt >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            orders = orders.Where(o => o.CreatedAt <= toUtc);
        }

        var totalCount = await orders.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return new PagedResult<OrderSummaryDto>([], query.Page, query.PageSize, 0);
        }

        var rows = await orders
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(o => new
            {
                o.Id,
                o.CustomerId,
                o.Status,
                o.Currency,
                o.Total,
                ItemCount = o.Items.Count,
                o.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new OrderSummaryDto(r.Id, r.CustomerId, r.Status, r.Currency.Code, r.Total, r.ItemCount, r.CreatedAt))
            .ToList();

        return new PagedResult<OrderSummaryDto>(items, query.Page, query.PageSize, totalCount);
    }
}