using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using SuperShoes.Services;
using SuperShoes.ViewModels;

namespace SuperShoes.Controllers;

public class HomeController : Controller
{
    private readonly CatalogService _catalog;
    private readonly ILogger<HomeController> _logger;

    public HomeController(CatalogService catalog, ILogger<HomeController> logger)
    {
        _catalog = catalog;
        _logger = logger;
    }

    [HttpGet]
    public Task<IActionResult> Index(
        string? q,
        string? category,
        string[]? brand,
        string? sort,
        decimal? minPrice,
        decimal? maxPrice,
        CancellationToken cancellationToken)
    {
        var filter = new CatalogFilter
        {
            Query = q,
            Category = category,
            Brands = brand?.Where(b => !string.IsNullOrWhiteSpace(b)).ToList() ?? new List<string>(),
            Sort = string.IsNullOrWhiteSpace(sort) ? "popular" : sort,
            MinPrice = minPrice is >= 0 ? minPrice : null,
            MaxPrice = maxPrice is >= 0 ? maxPrice : null
        };

        return BuildCatalogViewAsync(filter, cancellationToken);
    }

    [HttpGet]
    public Task<IActionResult> Sale(
        string? q,
        string[]? brand,
        string? sort,
        decimal? minPrice,
        decimal? maxPrice,
        CancellationToken cancellationToken)
    {
        var filter = new CatalogFilter
        {
            Query = q,
            Brands = brand?.ToList() ?? new List<string>(),
            Sort = string.IsNullOrWhiteSpace(sort) ? "popular" : sort,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            SaleOnly = true
        };

        ViewData["Title"] = "Скидки";
        ViewData["SaleMode"] = true;
        return BuildCatalogViewAsync(filter, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Filter(
        string? q,
        string? category,
        string[]? brand,
        string? sort,
        decimal? minPrice,
        decimal? maxPrice,
        bool sale,
        CancellationToken cancellationToken)
    {
        var filter = new CatalogFilter
        {
            Query = q,
            Category = category,
            Brands = brand?.Where(b => !string.IsNullOrWhiteSpace(b)).ToList() ?? new List<string>(),
            Sort = string.IsNullOrWhiteSpace(sort) ? "popular" : sort,
            MinPrice = minPrice is >= 0 ? minPrice : null,
            MaxPrice = maxPrice is >= 0 ? maxPrice : null,
            SaleOnly = sale
        };

        try
        {
            var model = await _catalog.BuildAsync(filter, cancellationToken);
            return PartialView("_ProductGrid", model);
        }
        catch (Exception ex) when (ex is DbException or NpgsqlException)
        {
            _logger.LogError(ex, "Ошибка фильтрации каталога");
            return StatusCode(StatusCodes.Status500InternalServerError, "Не удалось загрузить товары. Попробуйте ещё раз.");
        }
    }

    private async Task<IActionResult> BuildCatalogViewAsync(CatalogFilter filter, CancellationToken cancellationToken)
    {
        try
        {
            var catalog = await _catalog.BuildAsync(filter, cancellationToken);
            var featured = catalog.Products
                .OrderByDescending(p => p.HasDiscount)
                .ThenByDescending(p => p.Product.CreatedAt)
                .Take(4)
                .ToList();

            var model = new HomeViewModel
            {
                Catalog = catalog,
                Featured = featured,
                ShowFeatured = !filter.HasFilters
            };

            return View("Index", model);
        }
        catch (Exception ex) when (ex is DbException or NpgsqlException)
        {
            _logger.LogError(ex, "Не удалось загрузить каталог из PostgreSQL");
            return View("DbError");
        }
    }

    [HttpGet]
    public IActionResult Error()
    {
        var feature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        if (feature?.Error is not null)
        {
            _logger.LogError(feature.Error, "Необработанная ошибка на {Path}", feature.Path);
        }

        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
            StatusCode = StatusCodes.Status500InternalServerError
        });
    }

    [HttpGet]
    public IActionResult Status(int code)
    {
        var model = new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
            StatusCode = code
        };

        return View("Status", model);
    }
}