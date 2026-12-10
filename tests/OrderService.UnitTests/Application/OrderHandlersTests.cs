using FluentValidation;
using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Domain.Common;
using OrderService.Domain.Orders;
using static OrderService.UnitTests.TestData;

namespace OrderService.UnitTests.Application;

public class OrderHandlersTests
{
    private static readonly Guid Alice = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new(Now);

    private PlaceOrderHandler PlaceHandler(FakeCurrentUser user) =>
        new(new PlaceOrderCommandValidator(), new OrderAccessPolicy(user), _store, _store, _store, _clock);

    private ConfirmOrderHandler ConfirmHandler(FakeCurrentUser user) =>
        new(new OrderAccessPolicy(user), _store, _store, _store, _clock);

    private CancelOrderHandler CancelHandler(FakeCurrentUser user) =>
        new(new OrderAccessPolicy(user), _store, _store, _store, _clock);

    private Order ExistingOrder(Guid customer, int quantity = 2, int stock = 10)
    {
        var product = _store.AddProduct(Product(price: 10m, stock: stock));
        return _store.AddOrder(Order.Place(customer, Brl, [(product, quantity)], Now));
    }

    [Fact]
    public async Task Place_persists_the_order_and_returns_it()
    {
        var product = _store.AddProduct(Product(price: 25m));
        var command = new PlaceOrderCommand(Alice, "brl", [new PlaceOrderItem(product.Id, 2)]);

        var result = await PlaceHandler(FakeCurrentUser.Customer(Alice)).HandleAsync(command, default);

        Assert.Equal(OrderStatus.Placed, result.Status);
        Assert.Equal("BRL", result.Currency);
        Assert.Equal(50m, result.Total);
        Assert.Contains(result.Id, _store.Orders.Keys);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task Place_with_an_unknown_product_is_rejected()
    {
        var command = new PlaceOrderCommand(Alice, "BRL", [new PlaceOrderItem(Guid.NewGuid(), 1)]);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            PlaceHandler(FakeCurrentUser.Admin()).HandleAsync(command, default));

        Assert.Equal(DomainErrors.ProductNotFound, ex.Code);
        Assert.Empty(_store.Orders);
    }

    [Theory]
    [MemberData(nameof(InvalidPlaceCommands))]
    public async Task Place_with_an_invalid_payload_fails_validation(PlaceOrderCommand command)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            PlaceHandler(FakeCurrentUser.Admin()).HandleAsync(command, default));

        Assert.Empty(_store.Orders);
    }

    public static TheoryData<PlaceOrderCommand> InvalidPlaceCommands() => new()
    {
        new PlaceOrderCommand(Guid.NewGuid(), "BRL", []),
        new PlaceOrderCommand(Guid.NewGuid(), "BRL", null),
        new PlaceOrderCommand(Guid.NewGuid(), "BRL", [new PlaceOrderItem(Guid.NewGuid(), 0)]),
        new PlaceOrderCommand(Guid.NewGuid(), "BRL", [new PlaceOrderItem(Guid.Empty, 1)]),
        new PlaceOrderCommand(Guid.Empty, "BRL", [new PlaceOrderItem(Guid.NewGuid(), 1)]),
        new PlaceOrderCommand(Guid.NewGuid(), "R$", [new PlaceOrderItem(Guid.NewGuid(), 1)]),
    };

    [Fact]
    public async Task A_customer_cannot_place_an_order_for_someone_else()
    {
        var product = _store.AddProduct(Product());
        var command = new PlaceOrderCommand(Bob, "BRL", [new PlaceOrderItem(product.Id, 1)]);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            PlaceHandler(FakeCurrentUser.Customer(Alice)).HandleAsync(command, default));
    }

    [Fact]
    public async Task An_admin_can_place_an_order_for_any_customer()
    {
        var product = _store.AddProduct(Product());
        var command = new PlaceOrderCommand(Bob, "BRL", [new PlaceOrderItem(product.Id, 1)]);

        var result = await PlaceHandler(FakeCurrentUser.Admin()).HandleAsync(command, default);

        Assert.Equal(Bob, result.CustomerId);
    }

    [Fact]
    public async Task Confirm_runs_in_a_transaction_and_decrements_stock()
    {
        var order = ExistingOrder(Alice, quantity: 3, stock: 10);

        var result = await ConfirmHandler(FakeCurrentUser.Customer(Alice)).HandleAsync(order.Id, default);

        Assert.Equal(OrderStatus.Confirmed, result.Status);
        Assert.Equal(Now, result.ConfirmedAt);
        Assert.Equal(7, _store.Products.Values.Single().AvailableQuantity);
        Assert.Equal(1, _store.TransactionCount);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task Confirm_twice_returns_the_same_result_without_saving_again()
    {
        var order = ExistingOrder(Alice, quantity: 3, stock: 10);
        var handler = ConfirmHandler(FakeCurrentUser.Admin());

        var first = await handler.HandleAsync(order.Id, default);
        var second = await handler.HandleAsync(order.Id, default);

        Assert.Equivalent(first, second, strict: true);
        Assert.Equal(7, _store.Products.Values.Single().AvailableQuantity);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task Confirm_an_unknown_order_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            ConfirmHandler(FakeCurrentUser.Admin()).HandleAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task A_customer_cannot_confirm_someone_elses_order()
    {
        var order = ExistingOrder(Bob);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            ConfirmHandler(FakeCurrentUser.Customer(Alice)).HandleAsync(order.Id, default));

        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public async Task Cancel_twice_returns_the_same_result_and_restores_stock_once()
    {
        var order = ExistingOrder(Alice, quantity: 4, stock: 10);
        await ConfirmHandler(FakeCurrentUser.Admin()).HandleAsync(order.Id, default);
        var handler = CancelHandler(FakeCurrentUser.Customer(Alice));

        var first = await handler.HandleAsync(order.Id, default);
        var second = await handler.HandleAsync(order.Id, default);

        Assert.Equal(OrderStatus.Canceled, first.Status);
        Assert.Equivalent(first, second, strict: true);
        Assert.Equal(10, _store.Products.Values.Single().AvailableQuantity);
        Assert.Equal(2, _store.SaveCount); // confirm + first cancel
    }

    [Fact]
    public async Task Get_hides_orders_of_other_customers()
    {
        var order = ExistingOrder(Bob);
        var handler = new GetOrderHandler(_store, new OrderAccessPolicy(FakeCurrentUser.Customer(Alice)));

        await Assert.ThrowsAsync<NotFoundException>(() => handler.HandleAsync(order.Id, default));
    }

    [Fact]
    public async Task Get_returns_the_order_with_items()
    {
        var order = ExistingOrder(Alice, quantity: 2);
        var handler = new GetOrderHandler(_store, new OrderAccessPolicy(FakeCurrentUser.Customer(Alice)));

        var result = await handler.HandleAsync(order.Id, default);

        Assert.Equal(order.Id, result.Id);
        Assert.Equal(2, Assert.Single(result.Items).Quantity);
    }
}