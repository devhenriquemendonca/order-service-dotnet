using OrderService.Application.Abstractions;
using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Domain.Orders;
using OrderService.Domain.Products;

namespace OrderService.UnitTests.Application;

internal sealed class InMemoryStore : IOrderRepository, IProductRepository, IUnitOfWork, IOrderQueries
{
    public Dictionary<Guid, Order> Orders { get; } = [];
    public Dictionary<Guid, Product> Products { get; } = [];
    public int SaveCount { get; private set; }
    public int TransactionCount { get; private set; }

    public Product AddProduct(Product product)
    {
        Products[product.Id] = product;
        return product;
    }

    public Order AddOrder(Order order)
    {
        Orders[order.Id] = order;
        return order;
    }

    void IOrderRepository.Add(Order order) => Orders[order.Id] = order;

    public Task<Order?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.GetValueOrDefault(id));

    public Task<IReadOnlyDictionary<Guid, Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Product>>(Select(ids));

    Task<IReadOnlyDictionary<Guid, Product>> IProductRepository.GetForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Product>>(Select(ids));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        TransactionCount++;
        return operation(cancellationToken);
    }

    public Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.GetValueOrDefault(id)?.ToDto());

    public ListOrdersQuery? LastListQuery { get; private set; }

    public Task<PagedResult<OrderSummaryDto>> ListAsync(ListOrdersQuery query, CancellationToken cancellationToken)
    {
        LastListQuery = query;
        return Task.FromResult(new PagedResult<OrderSummaryDto>([], query.Page, query.PageSize, 0));
    }

    private Dictionary<Guid, Product> Select(IReadOnlyCollection<Guid> ids) =>
        ids.Where(Products.ContainsKey).Distinct().ToDictionary(id => id, id => Products[id]);
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAdmin { get; init; }
    public Guid? CustomerId { get; init; }

    public static FakeCurrentUser Admin() => new() { IsAdmin = true };
    public static FakeCurrentUser Customer(Guid id) => new() { CustomerId = id };
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}