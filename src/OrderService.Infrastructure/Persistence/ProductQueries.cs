using Microsoft.EntityFrameworkCore;
using OrderService.Application.Abstractions;
using OrderService.Application.Common;
using OrderService.Application.Products;

namespace OrderService.Infrastructure.Persistence;

internal sealed class ProductQueries(OrderDbContext db) : IProductQueries
{
    public async Task<PagedResult<ProductDto>> ListAsync(ListProductsQuery query, CancellationToken cancellationToken)
    {
        var products = db.Products.AsNoTracking();

        var totalCount = await products.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return new PagedResult<ProductDto>([], query.Page, query.PageSize, 0);
        }

        var rows = await products
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new { p.Id, p.Name, p.UnitPrice, p.Currency, p.AvailableQuantity })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new ProductDto(r.Id, r.Name, r.UnitPrice, r.Currency.Code, r.AvailableQuantity))
            .ToList();

        return new PagedResult<ProductDto>(items, query.Page, query.PageSize, totalCount);
    }
}
