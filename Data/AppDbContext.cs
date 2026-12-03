using Microsoft.EntityFrameworkCore;
using SuperShoes.Models;

namespace SuperShoes.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Role>(entity =>
        {
            entity.ToTable("roles");
            entity.HasIndex(r => r.Code).IsUnique();
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasIndex(u => u.Login).IsUnique();
            entity.Property(u => u.CreatedAt).HasDefaultValueSql("now() at time zone 'utc'");
            entity.HasOne(u => u.Role)
                .WithMany(r => r.Users)
                .HasForeignKey(u => u.RoleId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasIndex(c => c.Slug).IsUnique();
        });

        modelBuilder.Entity<Brand>(entity =>
        {
            entity.ToTable("brands");
            entity.HasIndex(b => b.Slug).IsUnique();
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("products", t =>
            {
                t.HasCheckConstraint("ck_products_price_positive", "\"Price\" > 0");
                t.HasCheckConstraint("ck_products_description_len", "char_length(\"Description\") <= 1200");
            });
            entity.HasIndex(p => p.Sku).IsUnique();
            entity.HasIndex(p => p.CategoryId);
            entity.HasIndex(p => p.BrandId);
            entity.Property(p => p.Price).HasPrecision(10, 2);
            entity.HasOne(p => p.Brand)
                .WithMany(b => b.Products)
                .HasForeignKey(p => p.BrandId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProductVariant>(entity =>
        {
            entity.ToTable("product_variants", t =>
            {
                t.HasCheckConstraint("ck_variants_stock_non_negative", "\"Stock\" >= 0");
                t.HasCheckConstraint("ck_variants_size_range", "\"Size\" between 35 and 48");
            });
            entity.HasIndex(v => new { v.ProductId, v.Size }).IsUnique();
            entity.HasOne(v => v.Product)
                .WithMany(p => p.Variants)
                .HasForeignKey(v => v.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders", t =>
            {
                t.HasCheckConstraint("ck_orders_total_non_negative", "\"Total\" >= 0");
                t.HasCheckConstraint("ck_orders_subtotal_non_negative", "\"Subtotal\" >= 0");
            });
            entity.HasIndex(o => o.OrderNumber).IsUnique();
            entity.HasIndex(o => o.CreatedAt);
            entity.Property(o => o.Subtotal).HasPrecision(12, 2);
            entity.Property(o => o.DiscountTotal).HasPrecision(12, 2);
            entity.Property(o => o.Total).HasPrecision(12, 2);
            entity.Property(o => o.Status).HasConversion<int>();
            entity.HasOne(o => o.User)
                .WithMany(u => u.Orders)
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("order_items", t =>
            {
                t.HasCheckConstraint("ck_order_items_quantity_positive", "\"Quantity\" > 0");
                t.HasCheckConstraint("ck_order_items_size_range", "\"Size\" between 35 and 48");
                t.HasCheckConstraint("ck_order_items_discount_range", "\"DiscountPercent\" between 0 and 100");
            });
            entity.HasIndex(i => i.OrderId);
            entity.HasIndex(i => i.ProductId);
            entity.Property(i => i.UnitPrice).HasPrecision(10, 2);
            entity.HasOne(i => i.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(i => i.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(i => i.Product)
                .WithMany(p => p.OrderItems)
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}