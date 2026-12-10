using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrderService.Application.Auth;
using OrderService.Domain.Products;
using OrderService.Domain.ValueObjects;
using OrderService.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OrderService.IntegrationTests;

/// <summary>Runs the real API against a throw-away PostgreSQL container.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly Guid AliceId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid BobId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Orders", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
        builder.UseSetting("Auth:Users:0:Username", "admin");
        builder.UseSetting("Auth:Users:0:Password", "admin-pass");
        builder.UseSetting("Auth:Users:0:Role", Roles.Admin);
        builder.UseSetting("Auth:Users:1:Username", "alice");
        builder.UseSetting("Auth:Users:1:Password", "alice-pass");
        builder.UseSetting("Auth:Users:1:Role", Roles.Customer);
        builder.UseSetting("Auth:Users:1:CustomerId", AliceId.ToString());
        builder.UseSetting("Auth:Users:2:Username", "bob");
        builder.UseSetting("Auth:Users:2:Password", "bob-pass");
        builder.UseSetting("Auth:Users:2:Role", Roles.Customer);
        builder.UseSetting("Auth:Users:2:CustomerId", BobId.ToString());
    }

    public async Task<HttpClient> CreateClientForAsync(string username)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/auth/token", new { username, password = $"{username}-pass" });
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(Json.Options);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }

    /// <summary>Creates a product just for the calling test, so tests never share stock.</summary>
    public async Task<Guid> CreateProductAsync(decimal price = 10m, int stock = 10, string currency = "BRL")
    {
        var product = new Product(Guid.NewGuid(), "Test product", price, Currency.From(currency), stock);
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    public async Task<int> GetStockAsync(Guid productId)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        var product = await db.Products.FindAsync(productId);
        return product!.AvailableQuantity;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}