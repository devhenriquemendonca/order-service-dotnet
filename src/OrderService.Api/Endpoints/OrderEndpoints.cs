using Microsoft.AspNetCore.Http.HttpResults;
using OrderService.Api.Security;
using OrderService.Application.Orders;
using OrderService.Domain.Orders;

namespace OrderService.Api.Endpoints;

internal static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/orders")
            .WithTags("Orders")
            .RequireAuthorization(AuthenticationSetup.OrdersPolicy)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        orders.MapPost("/", PlaceAsync)
            .WithName("PlaceOrder")
            .WithSummary("Places a new order (status Placed)")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/confirm", async (Guid id, ConfirmOrderHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.HandleAsync(id, ct)))
            .WithName("ConfirmOrder")
            .WithSummary("Confirms a placed order and takes its items out of stock (idempotent)")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        orders.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.HandleAsync(id, ct)))
            .WithName("CancelOrder")
            .WithSummary("Cancels a placed or confirmed order, restoring stock if needed (idempotent)")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        orders.MapGet("/{id:guid}", async (Guid id, GetOrderHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.HandleAsync(id, ct)))
            .WithName("GetOrder")
            .WithSummary("Gets an order with its items")
            .ProducesProblem(StatusCodes.Status404NotFound);

        orders.MapGet("/", ListAsync)
            .WithName("ListOrders")
            .WithSummary("Lists orders with pagination and filters (newest first)")
            .ProducesValidationProblem();

        return app;
    }

    private static async Task<Created<OrderDto>> PlaceAsync(
        PlaceOrderCommand request, PlaceOrderHandler handler, CancellationToken ct)
    {
        var order = await handler.HandleAsync(request, ct);
        return TypedResults.Created($"/orders/{order.Id}", order);
    }

    private static async Task<Results<Ok<Application.Common.PagedResult<OrderSummaryDto>>, ValidationProblem>> ListAsync(
        [AsParameters] ListOrdersRequest request, ListOrdersHandler handler, CancellationToken ct)
    {
        OrderStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<OrderStatus>(request.Status, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = [$"Valid values: {string.Join(", ", Enum.GetNames<OrderStatus>())}."],
                });
            }

            status = parsed;
        }

        var query = new ListOrdersQuery(
            request.CustomerId,
            status,
            request.From,
            request.To,
            request.Page ?? 1,
            request.PageSize ?? ListOrdersQuery.DefaultPageSize);

        return TypedResults.Ok(await handler.HandleAsync(query, ct));
    }

    internal sealed record ListOrdersRequest(
        Guid? CustomerId,
        string? Status,
        DateTimeOffset? From,
        DateTimeOffset? To,
        int? Page,
        int? PageSize);
}