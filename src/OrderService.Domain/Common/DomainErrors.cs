namespace OrderService.Domain.Common;

/// <summary>Catalog of business error codes.</summary>
public static class DomainErrors
{
    public const string OrderWithoutItems = "order.no_items";
    public const string InvalidQuantity = "order.invalid_quantity";
    public const string CurrencyMismatch = "order.currency_mismatch";
    public const string InvalidStatusTransition = "order.invalid_status_transition";
    public const string InsufficientStock = "stock.insufficient";
    public const string InvalidCurrency = "currency.invalid";
    public const string InvalidPrice = "product.invalid_price";
    public const string ProductNotFound = "product.not_found";
    public const string InvalidCustomer = "order.invalid_customer";
}