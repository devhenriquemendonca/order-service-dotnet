using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderService.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> tooling to create migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OrderDbContext>
{
    public OrderDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Orders")
                ?? "Host=localhost;Port=5432;Database=orders;Username=orders_app;Password=pg7Rk2Qv9xLm4Tn8")
            .Options;

        return new OrderDbContext(options);
    }
}