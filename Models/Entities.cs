using System.ComponentModel.DataAnnotations;

namespace SuperShoes.Models;

public class Role
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string Name { get; set; } = string.Empty;

    public ICollection<User> Users { get; set; } = new List<User>();
}

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string Login { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(160)]
    public string? Email { get; set; }

    [MaxLength(32)]
    public string? Phone { get; set; }

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

public class Category
{
    public int Id { get; set; }

    [Required, MaxLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Slug { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Brand
{
    public int Id { get; set; }

    [Required, MaxLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? Country { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Product
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string Sku { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1200)]
    public string Description { get; set; } = string.Empty;

    public int BrandId { get; set; }
    public Brand Brand { get; set; } = null!;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    [Range(0.01, 1_000_000)]
    public decimal Price { get; set; }

    [Required, MaxLength(64)]
    public string Color { get; set; } = string.Empty;

    [Required, MaxLength(260)]
    public string ImagePath { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();

    public int TotalStock => Variants.Sum(v => v.Stock);
}

public class ProductVariant
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    [Range(35, 48)]
    public int Size { get; set; }

    [Range(0, 100_000)]
    public int Stock { get; set; }
}

public enum OrderStatus
{
    New = 0,
    Processing = 1,
    Shipped = 2,
    Completed = 3,
    Cancelled = 4
}

public static class OrderStatusExtensions
{
    public static string ToRussian(this OrderStatus status) => status switch
    {
        OrderStatus.New => "Новый",
        OrderStatus.Processing => "В обработке",
        OrderStatus.Shipped => "Отправлен",
        OrderStatus.Completed => "Выполнен",
        OrderStatus.Cancelled => "Отменён",
        _ => status.ToString()
    };

    public static string ToCssClass(this OrderStatus status) => status switch
    {
        OrderStatus.New => "status-new",
        OrderStatus.Processing => "status-processing",
        OrderStatus.Shipped => "status-shipped",
        OrderStatus.Completed => "status-completed",
        OrderStatus.Cancelled => "status-cancelled",
        _ => "status-new"
    };
}

public class Order
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string OrderNumber { get; set; } = string.Empty;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    [Required, MaxLength(160)]
    public string CustomerName { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string Phone { get; set; } = string.Empty;

    [MaxLength(160)]
    public string? Email { get; set; }

    [Required, MaxLength(300)]
    public string Address { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Comment { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.New;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal Total { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    [Range(35, 48)]
    public int Size { get; set; }

    [Range(1, 999)]
    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }
    public int DiscountPercent { get; set; }

    public decimal LineTotal => Math.Round(UnitPrice * Quantity * (100 - DiscountPercent) / 100m, 2);
}