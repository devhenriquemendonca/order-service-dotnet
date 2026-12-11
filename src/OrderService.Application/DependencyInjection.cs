using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using OrderService.Application.Auth;
using OrderService.Application.Orders;
using OrderService.Application.Products;

namespace OrderService.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<OrderAccessPolicy>();
        services.AddScoped<IssueTokenHandler>();
        services.AddScoped<PlaceOrderHandler>();
        services.AddScoped<ConfirmOrderHandler>();
        services.AddScoped<CancelOrderHandler>();
        services.AddScoped<GetOrderHandler>();
        services.AddScoped<ListOrdersHandler>();
        services.AddScoped<ListProductsHandler>();

        return services;
    }
}