using System.Net;
using System.Net.Http.Json;
using OrderService.Application.Common;
using OrderService.Application.Orders;
using OrderService.Domain.Orders;

namespace OrderService.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class OrdersApiTests(ApiFactory api)
{
    private static object NewOrder(Guid customerId, params (Guid ProductId, int Quantity)[] items) => new
    {
        customerId,
        currency = "BRL",
        items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }),
    };

    private static async Task<OrderDto> PlaceAsync(HttpClient client, Guid customerId, params (Guid, int)[] items)
    {
        var response = await client.PostAsJsonAsync("/orders", NewOrder(customerId, items));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<OrderDto>();
    }

    [Fact]
    public async Task Full_lifecycle_place_confirm_cancel()
    {
        var client = await api.CreateClientForAsync("alice");
        var keyboard = await api.CreateProductAsync(price: 349.90m, stock: 10);
        var mouse = await api.CreateProductAsync(price: 129.90m, stock: 10);

        // place
        var response = await client.PostAsJsonAsync("/orders", NewOrder(ApiFactory.AliceId, (keyboard, 2), (mouse, 1)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var placed = await response.ReadAsAsync<OrderDto>();
        Assert.Equal($"/orders/{placed.Id}", response.Headers.Location!.OriginalString);
        Assert.Equal(OrderStatus.Placed, placed.Status);
        Assert.Equal(2 * 349.90m + 129.90m, placed.Total);
        Assert.Equal(10, await api.GetStockAsync(keyboard)); // placing does not reserve stock

        // get
        var fetched = await (await client.GetAsync($"/orders/{placed.Id}")).ReadAsAsync<OrderDto>();
        Assert.Equal(placed.Total, fetched.Total);
        Assert.Equal(2, fetched.Items.Count);

        // confirm (twice: idempotent)
        var confirm1 = await client.PostAsync($"/orders/{placed.Id}/confirm", null);
        var confirm2 = await client.PostAsync($"/orders/{placed.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirm2.StatusCode);
        var confirmed1 = await confirm1.ReadAsAsync<OrderDto>();
        var confirmed2 = await confirm2.ReadAsAsync<OrderDto>();
        Assert.Equal(OrderStatus.Confirmed, confirmed1.Status);
        Assert.Equal(confirmed1.ConfirmedAt, confirmed2.ConfirmedAt);
        Assert.Equal(8, await api.GetStockAsync(keyboard));
        Assert.Equal(9, await api.GetStockAsync(mouse));

        // cancel (twice: idempotent, stock given back once)
        var cancel1 = await client.PostAsync($"/orders/{placed.Id}/cancel", null);
        var cancel2 = await client.PostAsync($"/orders/{placed.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cancel2.StatusCode);
        Assert.Equal(OrderStatus.Canceled, (await cancel2.ReadAsAsync<OrderDto>()).Status);
        Assert.Equal(10, await api.GetStockAsync(keyboard));
        Assert.Equal(10, await api.GetStockAsync(mouse));

        // a canceled order cannot be confirmed
        var confirmCanceled = await client.PostAsync($"/orders/{placed.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirmCanceled.StatusCode);
    }

    [Fact]
    public async Task Placing_more_than_the_available_stock_is_a_conflict()
    {
        var client = await api.CreateClientForAsync("admin");
        var product = await api.CreateProductAsync(stock: 2);

        var response = await client.PostAsJsonAsync("/orders", NewOrder(Guid.NewGuid(), (product, 3)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("stock.insufficient", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Placing_with_an_unknown_product_is_unprocessable()
    {
        var client = await api.CreateClientForAsync("admin");

        var response = await client.PostAsJsonAsync("/orders", NewOrder(Guid.NewGuid(), (Guid.NewGuid(), 1)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("product.not_found", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Placing_without_items_is_a_bad_request()
    {
        var client = await api.CreateClientForAsync("admin");

        var response = await client.PostAsJsonAsync("/orders", NewOrder(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_confirmations_never_oversell()
    {
        var admin = await api.CreateClientForAsync("admin");
        var product = await api.CreateProductAsync(stock: 5);
        var first = await PlaceAsync(admin, Guid.NewGuid(), (product, 3));
        var second = await PlaceAsync(admin, Guid.NewGuid(), (product, 3));

        var responses = await Task.WhenAll(
            admin.PostAsync($"/orders/{first.Id}/confirm", null),
            admin.PostAsync($"/orders/{second.Id}/confirm", null));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(2, await api.GetStockAsync(product));
    }

    [Fact]
    public async Task Concurrent_confirmations_of_the_same_order_decrement_stock_once()
    {
        var admin = await api.CreateClientForAsync("admin");
        var product = await api.CreateProductAsync(stock: 10);
        var order = await PlaceAsync(admin, Guid.NewGuid(), (product, 4));

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => admin.PostAsync($"/orders/{order.Id}/confirm", null)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(6, await api.GetStockAsync(product));
    }

    [Fact]
    public async Task Customers_cannot_see_or_change_orders_of_other_customers()
    {
        var bob = await api.CreateClientForAsync("bob");
        var alice = await api.CreateClientForAsync("alice");
        var product = await api.CreateProductAsync();
        var bobsOrder = await PlaceAsync(bob, ApiFactory.BobId, (product, 1));

        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/orders/{bobsOrder.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostAsync($"/orders/{bobsOrder.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await alice.PostAsJsonAsync("/orders", NewOrder(ApiFactory.BobId, (product, 1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync($"/orders?customerId={ApiFactory.BobId}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_order_is_not_found()
    {
        var admin = await api.CreateClientForAsync("admin");

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/orders/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/orders/{Guid.NewGuid()}/confirm", null)).StatusCode);
    }

    [Fact]
    public async Task Listing_is_paginated_filtered_and_newest_first()
    {
        var admin = await api.CreateClientForAsync("admin");
        var customer = Guid.NewGuid();
        var product = await api.CreateProductAsync(stock: 100);
        var o1 = await PlaceAsync(admin, customer, (product, 1));
        var o2 = await PlaceAsync(admin, customer, (product, 1));
        var o3 = await PlaceAsync(admin, customer, (product, 1));
        await admin.PostAsync($"/orders/{o2.Id}/confirm", null);

        var page1 = await (await admin.GetAsync($"/orders?customerId={customer}&page=1&pageSize=2"))
            .ReadAsAsync<PagedResult<OrderSummaryDto>>();
        var page2 = await (await admin.GetAsync($"/orders?customerId={customer}&page=2&pageSize=2"))
            .ReadAsAsync<PagedResult<OrderSummaryDto>>();

        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal([o3.Id, o2.Id], page1.Items.Select(o => o.Id));
        Assert.Equal([o1.Id], page2.Items.Select(o => o.Id));

        var confirmed = await (await admin.GetAsync($"/orders?customerId={customer}&status=confirmed"))
            .ReadAsAsync<PagedResult<OrderSummaryDto>>();
        Assert.Equal([o2.Id], confirmed.Items.Select(o => o.Id));

        var from = Uri.EscapeDataString(o1.CreatedAt.AddDays(1).ToString("O"));
        var future = await (await admin.GetAsync($"/orders?customerId={customer}&from={from}"))
            .ReadAsAsync<PagedResult<OrderSummaryDto>>();
        Assert.Empty(future.Items);
    }

    [Fact]
    public async Task Customers_list_only_their_own_orders()
    {
        var alice = await api.CreateClientForAsync("alice");
        var bob = await api.CreateClientForAsync("bob");
        var product = await api.CreateProductAsync(stock: 100);
        await PlaceAsync(bob, ApiFactory.BobId, (product, 1));
        await PlaceAsync(alice, ApiFactory.AliceId, (product, 1));

        var result = await (await alice.GetAsync("/orders?pageSize=100")).ReadAsAsync<PagedResult<OrderSummaryDto>>();

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, o => Assert.Equal(ApiFactory.AliceId, o.CustomerId));
    }

    [Theory]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=1000")]
    [InlineData("page=0")]
    [InlineData("status=shipped")]
    public async Task Invalid_listing_parameters_are_a_bad_request(string queryString)
    {
        var admin = await api.CreateClientForAsync("admin");

        var response = await admin.GetAsync($"/orders?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}