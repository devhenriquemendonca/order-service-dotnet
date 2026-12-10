using FluentValidation;
using OrderService.Application.Abstractions;
using OrderService.Domain.Common;
using OrderService.Domain.Orders;
using OrderService.Domain.ValueObjects;

namespace OrderService.Application.Orders;

public sealed record PlaceOrderItem(Guid ProductId, int Quantity);

public sealed record PlaceOrderCommand(Guid CustomerId, string Currency, IReadOnlyList<PlaceOrderItem>? Items);

public sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public const int MaxItems = 100;

    public PlaceOrderCommandValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Currency).NotEmpty().Length(3).Matches("^[A-Za-z]{3}$");
        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("An order must have at least one item.")
            .Must(items => items!.Count <= MaxItems).WithMessage($"An order can have at most {MaxItems} items.")
            .When(x => x.Items is not null, ApplyConditionTo.CurrentValidator);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
        });
    }
}

public sealed class PlaceOrderHandler(
    IValidator<PlaceOrderCommand> validator,
    OrderAccessPolicy accessPolicy,
    IProductRepository products,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<OrderDto> HandleAsync(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        accessPolicy.EnsureCanActFor(command.CustomerId);

        var items = command.Items!;
        var productIds = items.Select(i => i.ProductId).Distinct().ToArray();
        var catalog = await products.GetByIdsAsync(productIds, cancellationToken);

        var missing = productIds.Where(id => !catalog.ContainsKey(id)).ToArray();
        if (missing.Length > 0)
        {
            throw new DomainException(DomainErrors.ProductNotFound, $"Products not found: {string.Join(", ", missing)}.");
        }

        var lines = items.Select(i => (catalog[i.ProductId], i.Quantity)).ToArray();
        var order = Order.Place(command.CustomerId, Currency.From(command.Currency), lines, clock.GetUtcNow());

        orders.Add(order);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return order.ToDto();
    }
}