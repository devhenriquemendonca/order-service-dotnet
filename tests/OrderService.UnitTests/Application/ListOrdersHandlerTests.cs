using FluentValidation;
using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Domain.Orders;

namespace OrderService.UnitTests.Application;

public class ListOrdersHandlerTests
{
    private static readonly Guid Alice = Guid.NewGuid();
    private readonly InMemoryStore _store = new();

    private ListOrdersHandler Handler(FakeCurrentUser user) =>
        new(new ListOrdersQueryValidator(), _store, new OrderAccessPolicy(user));

    [Fact]
    public async Task Customers_are_always_scoped_to_their_own_orders()
    {
        await Handler(FakeCurrentUser.Customer(Alice)).HandleAsync(new ListOrdersQuery(), default);

        Assert.Equal(Alice, _store.LastListQuery!.CustomerId);
    }

    [Fact]
    public async Task Customers_cannot_list_orders_of_someone_else()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            Handler(FakeCurrentUser.Customer(Alice)).HandleAsync(new ListOrdersQuery(CustomerId: Guid.NewGuid()), default));
    }

    [Fact]
    public async Task Admins_list_with_the_requested_filters()
    {
        var query = new ListOrdersQuery(Alice, OrderStatus.Confirmed, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow, 2, 50);

        await Handler(FakeCurrentUser.Admin()).HandleAsync(query, default);

        Assert.Equal(query, _store.LastListQuery);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, ListOrdersQuery.MaxPageSize + 1)]
    public async Task Invalid_pagination_is_rejected(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            Handler(FakeCurrentUser.Admin()).HandleAsync(new ListOrdersQuery(Page: page, PageSize: pageSize), default));
    }

    [Fact]
    public async Task An_inverted_date_range_is_rejected()
    {
        var now = DateTimeOffset.UtcNow;

        await Assert.ThrowsAsync<ValidationException>(() =>
            Handler(FakeCurrentUser.Admin()).HandleAsync(new ListOrdersQuery(From: now, To: now.AddDays(-1)), default));
    }

    [Fact]
    public void Total_pages_rounds_up()
    {
        Assert.Equal(3, new PagedResult<int>([], 1, 2, 5).TotalPages);
        Assert.Equal(0, new PagedResult<int>([], 1, 2, 0).TotalPages);
    }
}