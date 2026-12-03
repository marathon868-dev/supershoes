using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SuperShoes.Data;
using SuperShoes.Models;
using SuperShoes.Services;
using SuperShoes.ViewModels;

namespace SuperShoes.Controllers;

[Authorize(Policy = "Staff")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly PricingService _pricing;
    private readonly OrderService _orders;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<AdminController> _logger;

    public AdminController(
        AppDbContext db,
        PricingService pricing,
        OrderService orders,
        IWebHostEnvironment env,
        ILogger<AdminController> logger)
    {
        _db = db;
        _pricing = pricing;
        _orders = orders;
        _env = env;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ToListAsync(cancellationToken);

        var discounts = await _pricing.GetDiscountMapAsync(cancellationToken);
        var lowStock = products
            .Where(p => p.IsActive && p.TotalStock <= 3)
            .OrderBy(p => p.TotalStock)
            .Select(p => new ProductCardViewModel
            {
                Product = p,
                DiscountPercent = discounts.GetValueOrDefault(p.Id),
                TotalStock = p.TotalStock
            })
            .ToList();

        var recentOrders = await _db.Orders
            .AsNoTracking()
            .Include(o => o.User)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .Take(6)
            .ToListAsync(cancellationToken);

        var revenue = await _db.Orders
            .Where(o => o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.Total, cancellationToken) ?? 0m;

        var model = new AdminDashboardViewModel
        {
            ProductCount = products.Count,
            ActiveProductCount = products.Count(p => p.IsActive),
            CategoryCount = await _db.Categories.CountAsync(cancellationToken),
            BrandCount = await _db.Brands.CountAsync(cancellationToken),
            UserCount = await _db.Users.CountAsync(cancellationToken),
            OrderCount = await _db.Orders.CountAsync(cancellationToken),
            NewOrderCount = await _db.Orders.CountAsync(o => o.Status == OrderStatus.New, cancellationToken),
            Revenue = revenue,
            LowStockProducts = lowStock,
            RecentOrders = recentOrders
        };

        ViewData["Title"] = "Панель управления";
        return View(model);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet]
    public async Task<IActionResult> Products(string? q, bool low = false, CancellationToken cancellationToken = default)
    {
        var query = _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.Sku, pattern));
        }

        var products = await query.OrderByDescending(p => p.Id).ToListAsync(cancellationToken);
        if (low) products = products.Where(p => p.TotalStock <= 3).ToList();

        ViewData["Title"] = "Товары";
        return View(new AdminProductsViewModel
        {
            Products = products,
            Query = q,
            LowOnly = low,
            TotalCount = products.Count
        });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet]
    public IActionResult ProductCreate()
    {
        LoadProductFormLists();
        ViewData["Title"] = "Новый товар";
        return View("ProductForm", new AdminProductFormViewModel
        {
            Variants = BuildVariantInputs(null),
            IsActive = true,
            ImagePath = GetProductImages().FirstOrDefault()?.Value ?? string.Empty
        });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost]
    public async Task<IActionResult> ProductCreate(AdminProductFormViewModel model, CancellationToken cancellationToken)
    {
        model.Sku = model.Sku.Trim().ToUpperInvariant();
        if (await _db.Products.AnyAsync(p => p.Sku == model.Sku, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Sku), "Товар с таким артикулом уже существует.");
        }

        if (!ModelState.IsValid)
        {
            LoadProductFormLists();
            ViewData["Title"] = "Новый товар";
            return View("ProductForm", model);
        }

        var product = new Product
        {
            Sku = model.Sku,
            Name = model.Name.Trim(),
            BrandId = model.BrandId,
            CategoryId = model.CategoryId,
            Price = model.Price,
            Color = model.Color.Trim(),
            ImagePath = model.ImagePath,
            Description = model.Description?.Trim() ?? string.Empty,
            IsActive = model.IsActive,
            CreatedAt = DateTime.UtcNow,
            Variants = model.Variants
                .Where(v => v.Stock > 0)
                .Select(v => new ProductVariant { Size = v.Size, Stock = v.Stock })
                .ToList()
        };

        try
        {
            _db.Products.Add(product);
            await _db.SaveChangesAsync(cancellationToken);
            TempData["ToastSuccess"] = $"Товар «{product.Name}» добавлен.";
            return RedirectToAction(nameof(Products));
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Ошибка добавления товара");
            ModelState.AddModelError(string.Empty, "Не удалось сохранить товар в PostgreSQL.");
            LoadProductFormLists();
            ViewData["Title"] = "Новый товар";
            return View("ProductForm", model);
        }
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet]
    public async Task<IActionResult> ProductEdit(int id, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (product is null) return NotFound();

        LoadProductFormLists();
        ViewData["Title"] = "Редактирование товара";
        return View("ProductForm", new AdminProductFormViewModel
        {
            Id = product.Id,
            Sku = product.Sku,
            Name = product.Name,
            BrandId = product.BrandId,
            CategoryId = product.CategoryId,
            Price = product.Price,
            Color = product.Color,
            ImagePath = product.ImagePath,
            Description = product.Description,
            IsActive = product.IsActive,
            Variants = BuildVariantInputs(product.Variants)
        });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost]
    public async Task<IActionResult> ProductEdit(AdminProductFormViewModel model, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == model.Id, cancellationToken);

        if (product is null) return NotFound();

        model.Sku = model.Sku.Trim().ToUpperInvariant();
        if (await _db.Products.AnyAsync(p => p.Sku == model.Sku && p.Id != model.Id, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Sku), "Товар с таким артикулом уже существует.");
        }

        if (!ModelState.IsValid)
        {
            LoadProductFormLists();
            ViewData["Title"] = "Редактирование товара";
            return View("ProductForm", model);
        }

        product.Sku = model.Sku;
        product.Name = model.Name.Trim();
        product.BrandId = model.BrandId;
        product.CategoryId = model.CategoryId;
        product.Price = model.Price;
        product.Color = model.Color.Trim();
        product.ImagePath = model.ImagePath;
        product.Description = model.Description?.Trim() ?? string.Empty;
        product.IsActive = model.IsActive;

        foreach (var input in model.Variants)
        {
            var variant = product.Variants.FirstOrDefault(v => v.Size == input.Size);
            if (input.Stock > 0)
            {
                if (variant is null)
                {
                    product.Variants.Add(new ProductVariant { Size = input.Size, Stock = input.Stock });
                }
                else
                {
                    variant.Stock = input.Stock;
                }
            }
            else if (variant is not null)
            {
                _db.ProductVariants.Remove(variant);
            }
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            TempData["ToastSuccess"] = $"Товар «{product.Name}» обновлён.";
            return RedirectToAction(nameof(Products));
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Ошибка редактирования товара {ProductId}", model.Id);
            ModelState.AddModelError(string.Empty, "Не удалось сохранить изменения в PostgreSQL.");
            LoadProductFormLists();
            ViewData["Title"] = "Редактирование товара";
            return View("ProductForm", model);
        }
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost]
    public async Task<IActionResult> ToggleProduct(int id, CancellationToken cancellationToken)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null) return NotFound();

        product.IsActive = !product.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
        TempData["ToastSuccess"] = product.IsActive
            ? $"Товар «{product.Name}» снова в продаже."
            : $"Товар «{product.Name}» скрыт из каталога.";
        return RedirectToAction(nameof(Products));
    }

    [HttpGet]
    public async Task<IActionResult> Orders(
        string? q,
        string? status,
        string? sort,
        CancellationToken cancellationToken)
    {
        var query = _db.Orders
            .AsNoTracking()
            .Include(o => o.User)
            .Include(o => o.Items)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = query.Where(o =>
                EF.Functions.ILike(o.OrderNumber, pattern)
                || EF.Functions.ILike(o.CustomerName, pattern)
                || EF.Functions.ILike(o.Phone, pattern));
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<OrderStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(o => o.Status == parsedStatus);
        }

        query = sort switch
        {
            "total_desc" => query.OrderByDescending(o => o.Total),
            "total_asc" => query.OrderBy(o => o.Total),
            "old" => query.OrderBy(o => o.CreatedAt),
            _ => query.OrderByDescending(o => o.CreatedAt)
        };

        var orders = await query.ToListAsync(cancellationToken);
        ViewData["Title"] = "Заказы";
        return View(new AdminOrdersViewModel
        {
            Orders = orders,
            Query = q,
            Status = status,
            Sort = sort,
            TotalCount = orders.Count
        });
    }

    [HttpGet]
    public async Task<IActionResult> OrderDetails(int id, CancellationToken cancellationToken)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.User)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .ThenInclude(p => p.Brand)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (order is null) return NotFound();

        ViewData["Title"] = $"Заказ {order.OrderNumber}";
        return View(order);
    }

    [HttpGet]
    public async Task<IActionResult> OrderEdit(int id, CancellationToken cancellationToken)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (order is null) return NotFound();

        ViewData["Title"] = $"Редактирование {order.OrderNumber}";
        ViewData["Order"] = order;
        return View(new AdminOrderEditViewModel
        {
            Id = order.Id,
            OrderNumber = order.OrderNumber,
            CustomerName = order.CustomerName,
            Phone = order.Phone,
            Email = order.Email,
            Address = order.Address,
            Comment = order.Comment,
            Status = order.Status
        });
    }

    [HttpPost]
    public async Task<IActionResult> OrderEdit(AdminOrderEditViewModel model, CancellationToken cancellationToken)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == model.Id, cancellationToken);

        if (order is null) return NotFound();

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = $"Редактирование {order.OrderNumber}";
            ViewData["Order"] = order;
            return View(model);
        }

        order.CustomerName = model.CustomerName.Trim();
        order.Phone = model.Phone.Trim();
        order.Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim();
        order.Address = model.Address.Trim();
        order.Comment = string.IsNullOrWhiteSpace(model.Comment) ? null : model.Comment.Trim();

        var (ok, error) = await _orders.ChangeStatusAsync(order.Id, model.Status, cancellationToken);
        if (!ok)
        {
            ModelState.AddModelError(string.Empty, error ?? "Не удалось изменить статус заказа.");
            ViewData["Title"] = $"Редактирование {order.OrderNumber}";
            ViewData["Order"] = order;
            return View(model);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Ошибка сохранения заказа {OrderId}", order.Id);
            ModelState.AddModelError(string.Empty, "Не удалось сохранить заказ в PostgreSQL.");
            ViewData["Title"] = $"Редактирование {order.OrderNumber}";
            ViewData["Order"] = order;
            return View(model);
        }

        TempData["ToastSuccess"] = $"Заказ {order.OrderNumber} обновлён.";
        return RedirectToAction(nameof(OrderDetails), new { id = order.Id });
    }

    [HttpGet]
    public async Task<IActionResult> OrderCreate(CancellationToken cancellationToken)
    {
        var model = new AdminOrderCreateViewModel();
        await LoadOrderCreateListsAsync(model, cancellationToken);
        ViewData["Title"] = "Новый заказ";
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> OrderCreate(AdminOrderCreateViewModel model, CancellationToken cancellationToken)
    {
        model.Items = model.Items?.Where(i => i.ProductId > 0).ToList() ?? new List<AdminOrderItemInput>();
        if (model.Items.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Добавьте хотя бы одну позицию в заказ.");
        }

        if (!ModelState.IsValid)
        {
            await LoadOrderCreateListsAsync(model, cancellationToken);
            ViewData["Title"] = "Новый заказ";
            return View(model);
        }

        var (order, error) = await _orders.CreateOrderAsync(
            model.UserId,
            model.CustomerName,
            model.Phone,
            model.Email,
            model.Address,
            model.Comment,
            model.Items.Select(i => new OrderLineRequest(i.ProductId, i.Size, i.Quantity)).ToList(),
            cancellationToken);

        if (order is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "Не удалось создать заказ.");
            await LoadOrderCreateListsAsync(model, cancellationToken);
            ViewData["Title"] = "Новый заказ";
            return View(model);
        }

        TempData["ToastSuccess"] = $"Заказ {order.OrderNumber} создан.";
        return RedirectToAction(nameof(OrderDetails), new { id = order.Id });
    }

    [HttpPost]
    public async Task<IActionResult> ChangeStatus(int id, OrderStatus status, string? returnUrl, CancellationToken cancellationToken)
    {
        var (ok, error) = await _orders.ChangeStatusAsync(id, status, cancellationToken);
        TempData[ok ? "ToastSuccess" : "ToastError"] = ok
            ? $"Статус заказа изменён на «{status.ToRussian()}»."
            : error ?? "Не удалось изменить статус.";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Stock(string? q, bool low = false, CancellationToken cancellationToken = default)
    {
        var query = _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Variants)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.Sku, pattern));
        }

        var products = await query.OrderBy(p => p.Name).ToListAsync(cancellationToken);
        if (low) products = products.Where(p => p.TotalStock <= 3).ToList();

        ViewData["Title"] = "Остатки";
        return View(new AdminStockViewModel { Products = products, Query = q, LowOnly = low });
    }

    [HttpGet]
    public async Task<IActionResult> StockEdit(int id, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (product is null) return NotFound();

        ViewData["Title"] = $"Остатки: {product.Name}";
        return View(new StockEditViewModel
        {
            Product = product,
            Variants = BuildVariantInputs(product.Variants)
        });
    }

    [HttpPost]
    public async Task<IActionResult> StockEdit(int productId, List<VariantInput> variants, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);

        if (product is null) return NotFound();

        var invalid = variants.Any(v => v.Size is < 35 or > 48 || v.Stock is < 0 or > 100000);
        if (invalid)
        {
            ModelState.AddModelError(string.Empty, "Размер должен быть 35–48, остаток — от 0 до 100 000.");
        }

        if (!ModelState.IsValid)
        {
            var loaded = await _db.Products
                .AsNoTracking()
                .Include(p => p.Brand)
                .Include(p => p.Variants)
                .FirstAsync(p => p.Id == productId, cancellationToken);
            ViewData["Title"] = $"Остатки: {product.Name}";
            return View(new StockEditViewModel
            {
                Product = loaded,
                Variants = variants
            });
        }

        foreach (var input in variants)
        {
            var variant = product.Variants.FirstOrDefault(v => v.Size == input.Size);
            if (input.Stock > 0)
            {
                if (variant is null) product.Variants.Add(new ProductVariant { Size = input.Size, Stock = input.Stock });
                else variant.Stock = input.Stock;
            }
            else if (variant is not null)
            {
                _db.ProductVariants.Remove(variant);
            }
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            TempData["ToastSuccess"] = $"Остатки «{product.Name}» пересчитаны.";
            return RedirectToAction(nameof(Stock));
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Ошибка обновления остатков {ProductId}", productId);
            ModelState.AddModelError(string.Empty, "Не удалось сохранить остатки в PostgreSQL.");
            var loaded = await _db.Products
                .AsNoTracking()
                .Include(p => p.Brand)
                .Include(p => p.Variants)
                .FirstAsync(p => p.Id == productId, cancellationToken);
            ViewData["Title"] = $"Остатки: {product.Name}";
            return View(new StockEditViewModel { Product = loaded, Variants = variants });
        }
    }

    private void LoadProductFormLists()
    {
        ViewBag.Brands = new SelectList(_db.Brands.OrderBy(b => b.Name).ToList(), "Id", "Name");
        ViewBag.Categories = new SelectList(_db.Categories.OrderBy(c => c.SortOrder).ToList(), "Id", "Name");
        ViewBag.Images = GetProductImages();
    }

    private List<SelectListItem> GetProductImages()
    {
        var folder = Path.Combine(_env.WebRootPath, "images", "products");
        if (!Directory.Exists(folder)) return new List<SelectListItem>();

        return Directory.GetFiles(folder, "*.png")
            .OrderBy(f => f)
            .Select(f =>
            {
                var name = Path.GetFileName(f);
                return new SelectListItem
                {
                    Value = $"/images/products/{name}",
                    Text = Path.GetFileNameWithoutExtension(name).Replace("-", " ")
                };
            })
            .ToList();
    }

    private static List<VariantInput> BuildVariantInputs(IEnumerable<ProductVariant>? variants)
    {
        var map = variants?.ToDictionary(v => v.Size, v => v.Stock) ?? new Dictionary<int, int>();
        return Enumerable.Range(35, 14)
            .Select(size => new VariantInput { Size = size, Stock = map.GetValueOrDefault(size) })
            .ToList();
    }

    private async Task LoadOrderCreateListsAsync(AdminOrderCreateViewModel model, CancellationToken cancellationToken)
    {
        model.Users = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .OrderBy(u => u.FullName)
            .ToListAsync(cancellationToken);

        model.Products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Variants)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);
    }
}