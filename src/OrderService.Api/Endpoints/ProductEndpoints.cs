using OrderService.Application.Products;

namespace OrderService.Api.Endpoints;

internal static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var products = app.MapGroup("/products")
            .WithTags("Products")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        products.MapGet("/", async (int? page, int? pageSize, ListProductsHandler handler, CancellationToken ct) =>
                TypedResults.Ok(await handler.HandleAsync(
                    new ListProductsQuery(page ?? 1, pageSize ?? ListProductsQuery.DefaultPageSize), ct)))
            .WithName("ListProducts")
            .WithSummary("Lists the product catalog with current stock (paginated, by name)")
            .ProducesValidationProblem();

        return app;
    }
}
