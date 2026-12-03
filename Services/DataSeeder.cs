using System.Globalization;
using System.Text;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using SuperShoes.Data;
using SuperShoes.Models;

namespace SuperShoes.Services;

public class DataSeeder
{
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<DataSeeder> _logger;

    public DataSeeder(AppDbContext db, IWebHostEnvironment env, ILogger<DataSeeder> logger)
    {
        _db = db;
        _env = env;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await _db.Database.EnsureCreatedAsync(cancellationToken);

        if (!await _db.Roles.AnyAsync(cancellationToken))
        {
            _db.Roles.AddRange(
                new Role { Code = "admin", Name = "Администратор" },
                new Role { Code = "manager", Name = "Менеджер" },
                new Role { Code = "customer", Name = "Покупатель" });
            await _db.SaveChangesAsync(cancellationToken);
        }

        var importDir = Path.Combine(_env.ContentRootPath, "import");
        if (!Directory.Exists(importDir))
        {
            _logger.LogWarning("Папка import не найдена: {Path}", importDir);
            return;
        }

        if (!await _db.Brands.AnyAsync(cancellationToken))
        {
            await ImportBrandsAsync(Path.Combine(importDir, "brands.csv"), cancellationToken);
        }

        if (!await _db.Categories.AnyAsync(cancellationToken))
        {
            await ImportCategoriesAsync(Path.Combine(importDir, "categories.csv"), cancellationToken);
        }

        if (!await _db.Users.AnyAsync(cancellationToken))
        {
            await ImportUsersAsync(Path.Combine(importDir, "users.csv"), cancellationToken);
        }

        if (!await _db.Products.AnyAsync(cancellationToken))
        {
            await ImportProductsAsync(Path.Combine(importDir, "products.csv"), cancellationToken);
            await ImportVariantsAsync(Path.Combine(importDir, "variants.csv"), cancellationToken);
        }
        else if (!await _db.ProductVariants.AnyAsync(cancellationToken))
        {
            await ImportVariantsAsync(Path.Combine(importDir, "variants.csv"), cancellationToken);
        }

        if (!await _db.Orders.AnyAsync(cancellationToken))
        {
            await ImportOrdersAsync(
                Path.Combine(importDir, "orders.csv"),
                Path.Combine(importDir, "order_items.csv"),
                cancellationToken);
        }

        _logger.LogInformation(
            "Импорт завершён: {Products} товаров, {Users} пользователей, {Orders} заказов",
            await _db.Products.CountAsync(cancellationToken),
            await _db.Users.CountAsync(cancellationToken),
            await _db.Orders.CountAsync(cancellationToken));
    }

    private static CsvReader CreateReader(StreamReader reader) =>
        new(reader, CultureInfo.InvariantCulture);

    private async Task ImportBrandsAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return;
        using var reader = new StreamReader(path, Encoding.UTF8);
        using var csv = CreateReader(reader);
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            _db.Brands.Add(new Brand
            {
                Name = csv.GetField("Name")?.Trim() ?? string.Empty,
                Slug = csv.GetField("Slug")?.Trim().ToLowerInvariant() ?? string.Empty,
                Country = csv.GetField("Country")?.Trim()
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ImportCategoriesAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return;
        using var reader = new StreamReader(path, Encoding.UTF8);
        using var csv = CreateReader(reader);
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            _db.Categories.Add(new Category
            {
                Name = csv.GetField("Name")?.Trim() ?? string.Empty,
                Slug = csv.GetField("Slug")?.Trim().ToLowerInvariant() ?? string.Empty,
                SortOrder = csv.GetField<int>("SortOrder")
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ImportUsersAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return;
        var roles = await _db.Roles.ToDictionaryAsync(r => r.Code, ct);
        using var reader = new StreamReader(path, Encoding.UTF8);
        using var csv = CreateReader(reader);
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            var roleCode = csv.GetField("RoleCode")?.Trim().ToLowerInvariant() ?? "customer";
            if (!roles.TryGetValue(roleCode, out var role)) role = roles["customer"];

            _db.Users.Add(new User
            {
                Login = csv.GetField("Login")?.Trim().ToLowerInvariant() ?? string.Empty,
                FullName = csv.GetField("FullName")?.Trim() ?? string.Empty,
                Email = csv.GetField("Email")?.Trim(),
                Phone = csv.GetField("Phone")?.Trim(),
                RoleId = role.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-120)
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ImportProductsAsync(string path, CancellationToken ct)
    {
        var brands = await _db.Brands.ToDictionaryAsync(b => b.Slug, ct);
        var categories = await _db.Categories.ToDictionaryAsync(c => c.Slug, ct);
        var now = DateTime.UtcNow;
        using var reader = new StreamReader(path, Encoding.UTF8);
        using var csv = CreateReader(reader);
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            var brandSlug = csv.GetField("BrandSlug")?.Trim().ToLowerInvariant() ?? string.Empty;
            var categorySlug = csv.GetField("CategorySlug")?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!brands.TryGetValue(brandSlug, out var brand) || !categories.TryGetValue(categorySlug, out var category))
            {
                _logger.LogWarning("Пропущен товар {Sku}: неизвестный бренд или категория", csv.GetField("Sku"));
                continue;
            }

            _db.Products.Add(new Product
            {
                Sku = csv.GetField("Sku")?.Trim() ?? string.Empty,
                Name = csv.GetField("Name")?.Trim() ?? string.Empty,
                BrandId = brand.Id,
                CategoryId = category.Id,
                Price = csv.GetField<decimal>("Price"),
                Color = csv.GetField("Color")?.Trim() ?? string.Empty,
                ImagePath = csv.GetField("ImagePath")?.Trim() ?? string.Empty,
                Description = csv.GetField("Description")?.Trim() ?? string.Empty,
                IsActive = !string.Equals(csv.GetField("IsActive"), "false", StringComparison.OrdinalIgnoreCase),
                CreatedAt = now.AddDays(-csv.GetField<int>("CreatedDaysAgo"))
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ImportVariantsAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return;
        var products = await _db.Products.ToDictionaryAsync(p => p.Sku, ct);
        using var reader = new StreamReader(path, Encoding.UTF8);
        using var csv = CreateReader(reader);
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            var sku = csv.GetField("Sku")?.Trim() ?? string.Empty;
            if (!products.TryGetValue(sku, out var product))
            {
                _logger.LogWarning("Пропущен вариант: товар {Sku} не найден", sku);
                continue;
            }

            _db.ProductVariants.Add(new ProductVariant
            {
                ProductId = product.Id,
                Size = csv.GetField<int>("Size"),
                Stock = csv.GetField<int>("Stock")
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ImportOrdersAsync(string ordersPath, string itemsPath, CancellationToken ct)
    {
        if (!File.Exists(ordersPath) || !File.Exists(itemsPath)) return;

        var users = await _db.Users.ToDictionaryAsync(u => u.Login, ct);
        var products = await _db.Products.Include(p => p.Variants).ToDictionaryAsync(p => p.Sku, ct);
        var now = DateTime.UtcNow;

        var orders = new Dictionary<string, Order>();
        using (var reader = new StreamReader(ordersPath, Encoding.UTF8))
        using (var csv = CreateReader(reader))
        {
            csv.Read();
            csv.ReadHeader();
            while (csv.Read())
            {
                var login = csv.GetField("UserLogin")?.Trim().ToLowerInvariant() ?? string.Empty;
                if (!users.TryGetValue(login, out var user))
                {
                    _logger.LogWarning("Пропущен заказ: пользователь {Login} не найден", login);
                    continue;
                }

                var statusRaw = csv.GetField("Status")?.Trim() ?? "New";
                var status = Enum.TryParse<OrderStatus>(statusRaw, true, out var parsed)
                    ? parsed
                    : OrderStatus.Completed;

                var order = new Order
                {
                    OrderNumber = csv.GetField("OrderNumber")?.Trim() ?? string.Empty,
                    UserId = user.Id,
                    CustomerName = csv.GetField("CustomerName")?.Trim() ?? user.FullName,
                    Phone = csv.GetField("Phone")?.Trim() ?? string.Empty,
                    Email = csv.GetField("Email")?.Trim(),
                    Address = csv.GetField("Address")?.Trim() ?? string.Empty,
                    Comment = csv.GetField("Comment")?.Trim(),
                    Status = status,
                    CreatedAt = ResolveDate(csv.GetField("CreatedAt")?.Trim(), now)
                };

                orders[order.OrderNumber] = order;
                _db.Orders.Add(order);
            }
        }

        using (var reader = new StreamReader(itemsPath, Encoding.UTF8))
        using (var csv = CreateReader(reader))
        {
            csv.Read();
            csv.ReadHeader();
            while (csv.Read())
            {
                var orderNumber = csv.GetField("OrderNumber")?.Trim() ?? string.Empty;
                var sku = csv.GetField("Sku")?.Trim() ?? string.Empty;
                if (!orders.TryGetValue(orderNumber, out var order) || !products.TryGetValue(sku, out var product))
                {
                    _logger.LogWarning("Пропущена позиция заказа {OrderNumber} / {Sku}", orderNumber, sku);
                    continue;
                }

                var size = csv.GetField<int>("Size");
                var quantity = csv.GetField<int>("Quantity");
                order.Items.Add(new OrderItem
                {
                    ProductId = product.Id,
                    Size = size,
                    Quantity = quantity,
                    UnitPrice = product.Price,
                    DiscountPercent = 0
                });

                if (order.Status != OrderStatus.Cancelled)
                {
                    var variant = product.Variants.FirstOrDefault(v => v.Size == size);
                    if (variant is not null)
                    {
                        variant.Stock = Math.Max(0, variant.Stock - quantity);
                    }
                }
            }
        }

        foreach (var order in orders.Values)
        {
            order.Subtotal = order.Items.Sum(i => i.UnitPrice * i.Quantity);
            order.Total = order.Items.Sum(i => Math.Round(i.UnitPrice * i.Quantity * (100 - i.DiscountPercent) / 100m, 2));
            order.DiscountTotal = order.Subtotal - order.Total;
        }

        await _db.SaveChangesAsync(ct);
    }

    private static DateTime ResolveDate(string? raw, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(raw)) return now.AddDays(-30);

        if (raw.StartsWith("prev:", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(raw[5..], out var day))
        {
            var previous = now.AddMonths(-1);
            var safeDay = Math.Clamp(day, 1, DateTime.DaysInMonth(previous.Year, previous.Month));
            return new DateTime(previous.Year, previous.Month, safeDay, 12, 0, 0, DateTimeKind.Utc);
        }

        if (raw.StartsWith("cur:", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(raw[4..], out var currentDay))
        {
            var safeDay = Math.Clamp(currentDay, 1, DateTime.DaysInMonth(now.Year, now.Month));
            return new DateTime(now.Year, now.Month, safeDay, 12, 0, 0, DateTimeKind.Utc);
        }

        return int.TryParse(raw, out var daysAgo)
            ? DateTime.SpecifyKind(now.AddDays(-daysAgo), DateTimeKind.Utc)
            : now.AddDays(-30);
    }
}