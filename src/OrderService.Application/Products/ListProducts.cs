using FluentValidation;
using OrderService.Application.Abstractions;
using OrderService.Application.Common;

namespace OrderService.Application.Products;

public sealed record ProductDto(Guid Id, string Name, decimal UnitPrice, string Currency, int AvailableQuantity);

public sealed record ListProductsQuery(int Page = 1, int PageSize = ListProductsQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public sealed class ListProductsQueryValidator : AbstractValidator<ListProductsQuery>
{
    public ListProductsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, ListProductsQuery.MaxPageSize);
    }
}

/// <summary>Read-only catalog listing, so clients can find product ids and current stock.</summary>
public sealed class ListProductsHandler(IValidator<ListProductsQuery> validator, IProductQueries queries)
{
    public async Task<PagedResult<ProductDto>> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        return await queries.ListAsync(query, cancellationToken);
    }
}
