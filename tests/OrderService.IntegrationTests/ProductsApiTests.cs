using System.Net;
using System.Net.Http.Json;
using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Application.Products;

namespace OrderService.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class ProductsApiTests(ApiFactory api)
{
    [Fact]
    public async Task Products_require_a_token()
    {
        var response = await api.CreateClient().GetAsync("/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Listing_shows_the_product_with_its_current_stock()
    {
        var admin = await api.CreateClientForAsync("admin");
        var productId = await api.CreateProductAsync(price: 59.90m, stock: 7);

        var listed = await FindAsync(admin, productId);
        Assert.Equal(59.90m, listed.UnitPrice);
        Assert.Equal("BRL", listed.Currency);
        Assert.Equal(7, listed.AvailableQuantity);

        // confirming an order is reflected in the catalog
        var order = await (await admin.PostAsJsonAsync("/orders", new
        {
            customerId = Guid.NewGuid(),
            currency = "BRL",
            items = new[] { new { productId, quantity = 3 } },
        })).ReadAsAsync<OrderDto>();
        await admin.PostAsync($"/orders/{order.Id}/confirm", null);

        Assert.Equal(4, (await FindAsync(admin, productId)).AvailableQuantity);
    }

    [Fact]
    public async Task Customers_can_browse_the_catalog()
    {
        var alice = await api.CreateClientForAsync("alice");

        var response = await alice.GetAsync("/products?page=1&pageSize=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.ReadAsAsync<PagedResult<ProductDto>>();
        Assert.InRange(page.Items.Count, 1, 5);
        Assert.Equal(5, page.PageSize);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task Invalid_paging_is_a_bad_request(string queryString)
    {
        var admin = await api.CreateClientForAsync("admin");

        var response = await admin.GetAsync($"/products?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Walks the pages until the product shows up, so the test does not depend on what other tests created.</summary>
    private static async Task<ProductDto> FindAsync(HttpClient client, Guid productId)
    {
        for (var page = 1; ; page++)
        {
            var result = await (await client.GetAsync($"/products?page={page}&pageSize=100"))
                .ReadAsAsync<PagedResult<ProductDto>>();

            var product = result.Items.FirstOrDefault(p => p.Id == productId);
            if (product is not null)
            {
                return product;
            }

            Assert.True(page < result.TotalPages, $"Product {productId} was not listed.");
        }
    }
}
