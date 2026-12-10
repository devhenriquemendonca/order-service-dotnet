using OrderService.Domain.Common;
using static OrderService.UnitTests.TestData;

namespace OrderService.UnitTests.Domain;

public class ProductTests
{
    [Fact]
    public void Stock_cannot_go_below_zero()
    {
        var product = Product(stock: 2);

        var ex = Assert.Throws<DomainException>(() => product.DecreaseStock(3));

        Assert.Equal(DomainErrors.InsufficientStock, ex.Code);
        Assert.Equal(2, product.AvailableQuantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Stock_movements_must_be_positive(int quantity)
    {
        var product = Product();

        Assert.Throws<DomainException>(() => product.DecreaseStock(quantity));
        Assert.Throws<DomainException>(() => product.IncreaseStock(quantity));
    }

    [Fact]
    public void Negative_price_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => Product(price: -1m));
        Assert.Equal(DomainErrors.InvalidPrice, ex.Code);
    }

    [Fact]
    public void Negative_initial_stock_is_rejected()
    {
        Assert.Throws<DomainException>(() => Product(stock: -1));
    }
}