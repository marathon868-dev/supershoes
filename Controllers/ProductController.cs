using System.Data.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SuperShoes.Data;
using SuperShoes.Services;
using SuperShoes.ViewModels;

namespace SuperShoes.Controllers;

public class ProductController : Controller
{
    private readonly AppDbContext _db;
    private readonly PricingService _pricing;
    private readonly CartService _cart;
    private readonly ILogger<ProductController> _logger;

    public ProductController(AppDbContext db, PricingService pricing, CartService cart, ILogger<ProductController> logger)
    {
        _db = db;
        _pricing = pricing;
        _cart = cart;
        _logger = logger;
    }

    [HttpGet("/product/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        try
        {
            var product = await _db.Products
                .AsNoTracking()
                .Include(p => p.Brand)
                .Include(p => p.Category)
                .Include(p => p.Variants)
                .FirstOrDefaultAsync(p => p.Id == id && p.IsActive, cancellationToken);

            if (product is null) return NotFound();

            var discount = await _pricing.GetDiscountPercentAsync(product.Id, cancellationToken);
            var similarProducts = await _db.Products
                .AsNoTracking()
                .Include(p => p.Brand)
                .Include(p => p.Category)
                .Include(p => p.Variants)
                .Where(p => p.IsActive && p.Id != product.Id && p.CategoryId == product.CategoryId)
                .OrderByDescending(p => p.Id)
                .Take(4)
                .ToListAsync(cancellationToken);

            var discountMap = await _pricing.GetDiscountMapAsync(cancellationToken);
            var similar = similarProducts.Select(p => new ProductCardViewModel
            {
                Product = p,
                DiscountPercent = discountMap.GetValueOrDefault(p.Id),
                TotalStock = p.Variants.Sum(v => v.Stock)
            }).ToList();

            var totalStock = product.Variants.Sum(v => v.Stock);
            var model = new ProductDetailsViewModel
            {
                Product = product,
                DiscountPercent = discount,
                TotalStock = totalStock,
                AvailableVariants = product.Variants.OrderBy(v => v.Size).ToList(),
                SimilarProducts = similar
            };

            ViewData["Title"] = product.Name;
            return View(model);
        }
        catch (Exception ex) when (ex is DbException or NpgsqlException)
        {
            _logger.LogError(ex, "Не удалось загрузить карточку товара {ProductId}", id);
            return View("~/Views/Home/DbError.cshtml");
        }
    }

    [HttpPost]
    public async Task<IActionResult> AddToCart(int productId, int size, int quantity, CancellationToken cancellationToken)
    {
        if (size is < 35 or > 48)
        {
            TempData["ToastError"] = "Выберите размер.";
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        var variant = await _db.ProductVariants
            .AsNoTracking()
            .Include(v => v.Product)
            .FirstOrDefaultAsync(v => v.ProductId == productId && v.Size == size, cancellationToken);

        if (variant is null || !variant.Product.IsActive)
        {
            TempData["ToastError"] = "Такой размер недоступен.";
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        var safeQuantity = Math.Clamp(quantity, 1, CartService.MaxQuantityPerLine);
        if (variant.Stock < safeQuantity)
        {
            TempData["ToastError"] = $"В наличии только {variant.Stock} шт.";
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        _cart.Add(productId, size, safeQuantity);
        TempData["ToastSuccess"] = $"«{variant.Product.Name}» добавлены в корзину.";
        return RedirectToAction("Index", "Cart");
    }
}