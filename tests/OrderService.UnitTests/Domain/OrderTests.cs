using OrderService.Domain.Common;
using OrderService.Domain.Orders;
using OrderService.Domain.Products;
using static OrderService.UnitTests.TestData;

namespace OrderService.UnitTests.Domain;

public class OrderTests
{
    private static readonly Guid Customer = Guid.NewGuid();

    private static Order PlaceOrder(params (Product Product, int Quantity)[] lines) =>
        Order.Place(Customer, Brl, lines, Now);

    [Fact]
    public void Place_creates_a_placed_order_with_the_sum_of_its_items_as_total()
    {
        var keyboard = Product(price: 349.90m);
        var mouse = Product(price: 129.90m);

        var order = PlaceOrder((keyboard, 2), (mouse, 3));

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(Customer, order.CustomerId);
        Assert.Equal(Brl, order.Currency);
        Assert.Equal(Now, order.CreatedAt);
        Assert.Equal(2 * 349.90m + 3 * 129.90m, order.Total);
        Assert.Equal(2, order.Items.Count);
        Assert.NotEqual(Guid.Empty, order.Id);
    }

    [Fact]
    public void Timestamps_are_truncated_to_microseconds_as_stored_by_the_database()
    {
        var keyboard = Product(stock: 10);
        var preciseNow = Now.AddTicks(1_234_567); // 123.4567 ms

        var order = Order.Place(Customer, Brl, [(keyboard, 1)], preciseNow);
        order.Confirm(ById(keyboard), preciseNow);

        var expected = Now.AddTicks(1_234_560);
        Assert.Equal(expected, order.CreatedAt);
        Assert.Equal(expected, order.ConfirmedAt);
    }

    [Fact]
    public void Place_snapshots_the_unit_price_of_each_product()
    {
        var product = Product(price: 50m);

        var order = PlaceOrder((product, 1));

        var item = Assert.Single(order.Items);
        Assert.Equal(product.Id, item.ProductId);
        Assert.Equal(50m, item.UnitPrice);
        Assert.Equal(50m, item.Subtotal);
    }

    [Fact]
    public void Place_without_items_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => PlaceOrder());
        Assert.Equal(DomainErrors.OrderWithoutItems, ex.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Place_with_non_positive_quantity_is_rejected(int quantity)
    {
        var ex = Assert.Throws<DomainException>(() => PlaceOrder((Product(), quantity)));
        Assert.Equal(DomainErrors.InvalidQuantity, ex.Code);
    }

    [Fact]
    public void Place_with_an_empty_customer_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => Order.Place(Guid.Empty, Brl, [(Product(), 1)], Now));
        Assert.Equal(DomainErrors.InvalidCustomer, ex.Code);
    }

    [Fact]
    public void Place_exceeding_available_stock_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => PlaceOrder((Product(stock: 2), 3)));
        Assert.Equal(DomainErrors.InsufficientStock, ex.Code);
    }

    [Fact]
    public void Place_accepts_exactly_the_available_stock()
    {
        var order = PlaceOrder((Product(stock: 3), 3));
        Assert.Equal(3, Assert.Single(order.Items).Quantity);
    }

    [Fact]
    public void Place_merges_repeated_products_into_a_single_line()
    {
        var product = Product(price: 10m);

        var order = PlaceOrder((product, 2), (product, 3));

        var item = Assert.Single(order.Items);
        Assert.Equal(5, item.Quantity);
        Assert.Equal(50m, order.Total);
    }

    [Fact]
    public void Place_checks_stock_against_the_merged_quantity()
    {
        var product = Product(stock: 4);

        var ex = Assert.Throws<DomainException>(() => PlaceOrder((product, 2), (product, 3)));
        Assert.Equal(DomainErrors.InsufficientStock, ex.Code);
    }

    [Fact]
    public void Place_with_a_product_priced_in_another_currency_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => PlaceOrder((Product(currency: Usd), 1)));
        Assert.Equal(DomainErrors.CurrencyMismatch, ex.Code);
    }

    [Fact]
    public void Place_does_not_change_stock()
    {
        var product = Product(stock: 10);

        PlaceOrder((product, 4));

        Assert.Equal(10, product.AvailableQuantity);
    }

    [Fact]
    public void Confirm_takes_items_out_of_stock()
    {
        var a = Product(stock: 10);
        var b = Product(stock: 5);
        var order = PlaceOrder((a, 4), (b, 5));

        var changed = order.Confirm(ById(a, b), Now.AddMinutes(1));

        Assert.True(changed);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Equal(Now.AddMinutes(1), order.ConfirmedAt);
        Assert.Equal(6, a.AvailableQuantity);
        Assert.Equal(0, b.AvailableQuantity);
    }

    [Fact]
    public void Confirm_is_idempotent()
    {
        var product = Product(stock: 10);
        var order = PlaceOrder((product, 4));
        order.Confirm(ById(product), Now);

        var changed = order.Confirm(ById(product), Now.AddHours(1));

        Assert.False(changed);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Equal(Now, order.ConfirmedAt);
        Assert.Equal(6, product.AvailableQuantity);
    }

    [Fact]
    public void Confirm_without_enough_stock_fails_without_touching_any_stock()
    {
        var a = Product(stock: 10);
        var b = Product(stock: 5);
        var order = PlaceOrder((a, 4), (b, 5));
        b.DecreaseStock(1); // someone else consumed stock after the order was placed

        var ex = Assert.Throws<DomainException>(() => order.Confirm(ById(a, b), Now));

        Assert.Equal(DomainErrors.InsufficientStock, ex.Code);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(10, a.AvailableQuantity);
        Assert.Equal(4, b.AvailableQuantity);
    }

    [Fact]
    public void Confirm_a_canceled_order_is_rejected()
    {
        var product = Product();
        var order = PlaceOrder((product, 1));
        order.Cancel(ById(), Now);

        var ex = Assert.Throws<DomainException>(() => order.Confirm(ById(product), Now));

        Assert.Equal(DomainErrors.InvalidStatusTransition, ex.Code);
        Assert.Equal(OrderStatus.Canceled, order.Status);
    }

    [Fact]
    public void Cancel_a_placed_order_does_not_touch_stock()
    {
        var product = Product(stock: 10);
        var order = PlaceOrder((product, 4));

        Assert.False(order.RequiresStockToCancel);
        var changed = order.Cancel(ById(), Now);

        Assert.True(changed);
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Equal(Now, order.CanceledAt);
        Assert.Equal(10, product.AvailableQuantity);
    }

    [Fact]
    public void Cancel_a_confirmed_order_gives_stock_back()
    {
        var product = Product(stock: 10);
        var order = PlaceOrder((product, 4));
        order.Confirm(ById(product), Now);

        Assert.True(order.RequiresStockToCancel);
        order.Cancel(ById(product), Now);

        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Equal(10, product.AvailableQuantity);
    }

    [Fact]
    public void Cancel_is_idempotent_and_gives_stock_back_only_once()
    {
        var product = Product(stock: 10);
        var order = PlaceOrder((product, 4));
        order.Confirm(ById(product), Now);
        order.Cancel(ById(product), Now);

        var changed = order.Cancel(ById(product), Now.AddHours(1));

        Assert.False(changed);
        Assert.Equal(Now, order.CanceledAt);
        Assert.Equal(10, product.AvailableQuantity);
    }
}