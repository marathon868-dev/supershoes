using System.ComponentModel.DataAnnotations;
using SuperShoes.Models;

namespace SuperShoes.ViewModels;

public class CatalogFilter
{
    public string? Query { get; set; }
    public string? Category { get; set; }
    public List<string> Brands { get; set; } = new();
    public string Sort { get; set; } = "popular";
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool SaleOnly { get; set; }

    public bool HasFilters => !string.IsNullOrWhiteSpace(Query)
        || !string.IsNullOrWhiteSpace(Category)
        || Brands.Count > 0
        || MinPrice.HasValue
        || MaxPrice.HasValue
        || SaleOnly;
}

public class HomeViewModel
{
    public required CatalogViewModel Catalog { get; init; }
    public required List<ProductCardViewModel> Featured { get; init; }
    public bool ShowFeatured { get; init; }
}

public class ProductCardViewModel
{
    public required Product Product { get; init; }
    public int DiscountPercent { get; init; }
    public int TotalStock { get; init; }

    public decimal FinalPrice => DiscountPercent > 0
        ? Math.Round(Product.Price * (100 - DiscountPercent) / 100m, 0, MidpointRounding.AwayFromZero)
        : Product.Price;

    public bool IsLowStock => TotalStock <= 3;
    public bool HasDiscount => DiscountPercent > 0;
    public bool IsNew => Product.CreatedAt >= DateTime.UtcNow.AddDays(-45);
    public string SizesLabel
    {
        get
        {
            var sizes = Product.Variants.Where(v => v.Stock > 0).Select(v => v.Size).OrderBy(s => s).ToList();
            if (sizes.Count == 0) return "Нет в наличии";
            return sizes.Count == 1 ? $"Размер {sizes[0]}" : $"Размеры {sizes.First()}–{sizes.Last()}";
        }
    }
}

public class CategoryFilterItem
{
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public int Count { get; init; }
}

public class BrandFilterItem
{
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public int Count { get; init; }
}

public class CatalogViewModel
{
    public required CatalogFilter Filter { get; init; }
    public required List<ProductCardViewModel> Products { get; init; }
    public required List<CategoryFilterItem> Categories { get; init; }
    public required List<BrandFilterItem> Brands { get; init; }
    public decimal? MinAvailablePrice { get; init; }
    public decimal? MaxAvailablePrice { get; init; }
    public int ResultCount => Products.Count;
    public bool HasAnyProducts => Products.Count > 0;
}

public class ProductDetailsViewModel
{
    public required Product Product { get; init; }
    public int DiscountPercent { get; init; }
    public int TotalStock { get; init; }
    public required List<ProductCardViewModel> SimilarProducts { get; init; }
    public required List<ProductVariant> AvailableVariants { get; init; }

    public decimal FinalPrice => DiscountPercent > 0
        ? Math.Round(Product.Price * (100 - DiscountPercent) / 100m, 0, MidpointRounding.AwayFromZero)
        : Product.Price;
    public bool IsLowStock => TotalStock <= 3;
    public bool HasDiscount => DiscountPercent > 0;
}

public class CartLine
{
    public int ProductId { get; set; }
    public int Size { get; set; }
    public int Quantity { get; set; }
}

public class CartLineViewModel
{
    public required Product Product { get; init; }
    public int Size { get; init; }
    public int Quantity { get; init; }
    public int Stock { get; init; }
    public int DiscountPercent { get; init; }

    public decimal UnitPrice => Product.Price;
    public decimal FinalPrice => DiscountPercent > 0
        ? Math.Round(Product.Price * (100 - DiscountPercent) / 100m, 0, MidpointRounding.AwayFromZero)
        : Product.Price;
    public decimal LineTotal => FinalPrice * Quantity;
}

public class CartViewModel
{
    public required List<CartLineViewModel> Lines { get; init; }
    public required List<string> Warnings { get; init; }
    public decimal Subtotal => Lines.Sum(l => l.UnitPrice * l.Quantity);
    public decimal DiscountTotal => Subtotal - Total;
    public decimal Total => Lines.Sum(l => l.LineTotal);
    public int ItemCount => Lines.Sum(l => l.Quantity);
    public bool IsEmpty => Lines.Count == 0;
}

public class CheckoutViewModel
{
    [Required(ErrorMessage = "Укажите имя и фамилию")]
    [StringLength(160, MinimumLength = 2, ErrorMessage = "Имя должно содержать от 2 до 160 символов")]
    [RegularExpression(@"^[А-Яа-яЁёA-Za-z\s\-]+$", ErrorMessage = "Имя может содержать только буквы, пробел и дефис")]
    [Display(Name = "Имя и фамилия")]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите телефон")]
    [RegularExpression(@"^[0-9\+\-\s\(\)]{10,20}$", ErrorMessage = "Телефон должен содержать 10–20 цифр и символов + - ( )")]
    [Display(Name = "Телефон")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Проверьте адрес электронной почты")]
    [StringLength(160)]
    [Display(Name = "E-mail")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Укажите адрес доставки")]
    [StringLength(300, MinimumLength = 5, ErrorMessage = "Адрес должен содержать от 5 до 300 символов")]
    [Display(Name = "Адрес доставки")]
    public string Address { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Комментарий не длиннее 500 символов")]
    [Display(Name = "Комментарий")]
    public string? Comment { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Подтвердите согласие с условиями")]
    public bool Agree { get; set; }

    public CartViewModel? Cart { get; set; }
}

public class LoginViewModel
{
    [Required(ErrorMessage = "Введите логин")]
    [RegularExpression(@"^[A-Za-z0-9_.\-]{3,32}$", ErrorMessage = "Логин: 3–32 символа, латиница, цифры, точка, дефис или _")]
    [Display(Name = "Логин")]
    public string Login { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class AdminDashboardViewModel
{
    public int ProductCount { get; init; }
    public int ActiveProductCount { get; init; }
    public int CategoryCount { get; init; }
    public int BrandCount { get; init; }
    public int UserCount { get; init; }
    public int OrderCount { get; init; }
    public int NewOrderCount { get; init; }
    public decimal Revenue { get; init; }
    public required List<ProductCardViewModel> LowStockProducts { get; init; }
    public required List<Order> RecentOrders { get; init; }
}

public class VariantInput
{
    [Range(35, 48)]
    public int Size { get; set; }

    [Range(0, 100000, ErrorMessage = "Остаток должен быть от 0 до 100 000")]
    public int Stock { get; set; }
}

public class AdminProductFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Укажите артикул")]
    [RegularExpression(@"^[A-Z0-9\-]{3,40}$", ErrorMessage = "Артикул: заглавные латинские буквы, цифры и дефис")]
    [Display(Name = "Артикул")]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите название")]
    [StringLength(160, MinimumLength = 2, ErrorMessage = "Название должно содержать от 2 до 160 символов")]
    [Display(Name = "Название")]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Выберите бренд")]
    [Display(Name = "Бренд")]
    public int BrandId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Выберите категорию")]
    [Display(Name = "Категория")]
    public int CategoryId { get; set; }

    [Range(0.01, 1000000, ErrorMessage = "Цена должна быть от 0,01 до 1 000 000 ₽")]
    [Display(Name = "Цена, ₽")]
    public decimal Price { get; set; }

    [Required(ErrorMessage = "Укажите цвет")]
    [StringLength(64, MinimumLength = 2, ErrorMessage = "Цвет: от 2 до 64 символов")]
    [Display(Name = "Цвет")]
    public string Color { get; set; } = string.Empty;

    [Required(ErrorMessage = "Выберите изображение")]
    [Display(Name = "Изображение")]
    public string ImagePath { get; set; } = string.Empty;

    [StringLength(1200, ErrorMessage = "Описание не длиннее 1200 символов")]
    [Display(Name = "Описание")]
    public string Description { get; set; } = string.Empty;

    [Display(Name = "Активен")]
    public bool IsActive { get; set; } = true;

    public List<VariantInput> Variants { get; set; } = new();
}

public class AdminOrderItemInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Выберите товар")]
    public int ProductId { get; set; }

    [Range(35, 48, ErrorMessage = "Выберите размер")]
    public int Size { get; set; }

    [Range(1, 999, ErrorMessage = "Количество от 1 до 999")]
    public int Quantity { get; set; } = 1;
}

public class AdminOrderCreateViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Выберите покупателя")]
    public int UserId { get; set; }

    [Required(ErrorMessage = "Укажите имя и фамилию")]
    [StringLength(160, MinimumLength = 2)]
    [RegularExpression(@"^[А-Яа-яЁёA-Za-z\s\-]+$", ErrorMessage = "Имя может содержать только буквы, пробел и дефис")]
    [Display(Name = "Имя и фамилия")]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите телефон")]
    [RegularExpression(@"^[0-9\+\-\s\(\)]{10,20}$", ErrorMessage = "Телефон должен содержать 10–20 цифр и символов + - ( )")]
    [Display(Name = "Телефон")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Проверьте адрес электронной почты")]
    [Display(Name = "E-mail")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Укажите адрес доставки")]
    [StringLength(300, MinimumLength = 5)]
    [Display(Name = "Адрес доставки")]
    public string Address { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Комментарий")]
    public string? Comment { get; set; }

    public List<AdminOrderItemInput> Items { get; set; } = new() { new AdminOrderItemInput() };
    public List<User>? Users { get; set; }
    public List<Product>? Products { get; set; }
}

public class AdminOrderEditViewModel
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите имя и фамилию")]
    [StringLength(160, MinimumLength = 2)]
    [RegularExpression(@"^[А-Яа-яЁёA-Za-z\s\-]+$", ErrorMessage = "Имя может содержать только буквы, пробел и дефис")]
    [Display(Name = "Имя и фамилия")]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите телефон")]
    [RegularExpression(@"^[0-9\+\-\s\(\)]{10,20}$", ErrorMessage = "Телефон должен содержать 10–20 цифр и символов + - ( )")]
    [Display(Name = "Телефон")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Проверьте адрес электронной почты")]
    [Display(Name = "E-mail")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Укажите адрес доставки")]
    [StringLength(300, MinimumLength = 5)]
    [Display(Name = "Адрес доставки")]
    public string Address { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Комментарий")]
    public string? Comment { get; set; }

    [Display(Name = "Статус заказа")]
    public OrderStatus Status { get; set; }
}

public class AdminOrdersViewModel
{
    public required List<Order> Orders { get; init; }
    public string? Query { get; init; }
    public string? Status { get; init; }
    public string? Sort { get; init; }
    public int TotalCount { get; init; }
}

public class AdminStockViewModel
{
    public required List<Product> Products { get; init; }
    public string? Query { get; init; }
    public bool LowOnly { get; init; }
}

public class StockEditViewModel
{
    public required Product Product { get; init; }
    public List<VariantInput> Variants { get; set; } = new();
}

public class AdminProductsViewModel
{
    public required List<Product> Products { get; init; }
    public string? Query { get; init; }
    public bool LowOnly { get; init; }
    public int TotalCount { get; init; }
}

public class AccountOrdersViewModel
{
    public required List<Order> Orders { get; init; }
}

public class ErrorViewModel
{
    public string? RequestId { get; set; }
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    public int StatusCode { get; set; } = 500;
}