using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Application.Products;
using OrderService.Domain.Orders;
using OrderService.Domain.Products;

namespace OrderService.Application.Abstractions;

public interface IOrderRepository
{
    void Add(Order order);

    /// <summary>Loads the order (tracked) and locks its row until the current transaction ends.</summary>
    Task<Order?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);
}

public interface IProductRepository
{
    Task<IReadOnlyDictionary<Guid, Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Loads the products (tracked) and locks their rows until the current transaction ends.</summary>
    Task<IReadOnlyDictionary<Guid, Product>> GetForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}

/// <summary>Read side: projections straight to DTOs, without change tracking.</summary>
public interface IOrderQueries
{
    Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<OrderSummaryDto>> ListAsync(ListOrdersQuery query, CancellationToken cancellationToken);
}

/// <summary>Read side of the product catalog.</summary>
public interface IProductQueries
{
    Task<PagedResult<ProductDto>> ListAsync(ListProductsQuery query, CancellationToken cancellationToken);
}