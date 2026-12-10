using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderService.Domain.Orders;
using OrderService.Domain.Products;

namespace OrderService.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");

        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.CustomerId).HasColumnName("customer_id");
        builder.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Currency).HasColumnName("currency").HasConversion<CurrencyConverter>().HasMaxLength(3).IsFixedLength();
        builder.Property(o => o.Total).HasColumnName("total").HasPrecision(18, 2);
        builder.Property(o => o.CreatedAt).HasColumnName("created_at");
        builder.Property(o => o.ConfirmedAt).HasColumnName("confirmed_at");
        builder.Property(o => o.CanceledAt).HasColumnName("canceled_at");

        builder.Ignore(o => o.RequiresStockToCancel);
        builder.Ignore(o => o.ProductIds);

        // Supports the listing: filter by customer/status, newest first.
        builder.HasIndex(o => new { o.CustomerId, o.CreatedAt }).HasDatabaseName("ix_orders_customer_id_created_at").IsDescending(false, true);
        builder.HasIndex(o => new { o.Status, o.CreatedAt }).HasDatabaseName("ix_orders_status_created_at").IsDescending(false, true);
        builder.HasIndex(o => o.CreatedAt).HasDatabaseName("ix_orders_created_at").IsDescending();

        builder.OwnsMany(o => o.Items, items =>
        {
            items.ToTable("order_items", t =>
                t.HasCheckConstraint("ck_order_items_quantity_positive", "quantity > 0"));

            items.WithOwner().HasForeignKey("OrderId");
            items.Property<Guid>("OrderId").HasColumnName("order_id");
            items.Property(i => i.ProductId).HasColumnName("product_id");
            items.Property(i => i.UnitPrice).HasColumnName("unit_price").HasPrecision(18, 2);
            items.Property(i => i.Quantity).HasColumnName("quantity");
            items.Ignore(i => i.Subtotal);

            // The aggregate merges repeated products, so (order, product) identifies a line.
            items.HasKey("OrderId", nameof(OrderItem.ProductId));

            items.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
            items.HasIndex(i => i.ProductId).HasDatabaseName("ix_order_items_product_id");
        });

        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}