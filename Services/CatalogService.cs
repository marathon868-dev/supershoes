using Microsoft.EntityFrameworkCore;
using SuperShoes.Data;
using SuperShoes.Models;
using SuperShoes.ViewModels;

namespace SuperShoes.Services;

public class CatalogService
{
    private readonly AppDbContext _db;
    private readonly PricingService _pricing;

    public CatalogService(AppDbContext db, PricingService pricing)
    {
        _db = db;
        _pricing = pricing;
    }

    public async Task<CatalogViewModel> BuildAsync(CatalogFilter filter, CancellationToken cancellationToken = default)
    {
        var query = _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var pattern = $"%{filter.Query.Trim()}%";
            query = query.Where(p =>
                EF.Functions.ILike(p.Name, pattern)
                || EF.Functions.ILike(p.Brand.Name, pattern)
                || EF.Functions.ILike(p.Sku, pattern));
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            query = query.Where(p => p.Category.Slug == filter.Category);
        }

        if (filter.Brands.Count > 0)
        {
            query = query.Where(p => filter.Brands.Contains(p.Brand.Slug));
        }

        if (filter.MinPrice.HasValue)
        {
            query = query.Where(p => p.Price >= filter.MinPrice.Value);
        }

        if (filter.MaxPrice.HasValue)
        {
            query = query.Where(p => p.Price <= filter.MaxPrice.Value);
        }

        query = filter.Sort switch
        {
            "price_asc" => query.OrderBy(p => p.Price).ThenBy(p => p.Name),
            "price_desc" => query.OrderByDescending(p => p.Price).ThenBy(p => p.Name),
            "new" => query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Name),
            "name" => query.OrderBy(p => p.Name),
            _ => query.OrderByDescending(p => p.Id)
        };

        var products = await query.ToListAsync(cancellationToken);
        var discounts = await _pricing.GetDiscountMapAsync(cancellationToken);

        var cards = products.Select(p => new ProductCardViewModel
        {
            Product = p,
            DiscountPercent = discounts.GetValueOrDefault(p.Id),
            TotalStock = p.Variants.Sum(v => v.Stock)
        }).ToList();

        if (filter.SaleOnly)
        {
            cards = cards.Where(c => c.HasDiscount).ToList();
        }

        var categories = await _db.Categories
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .Select(c => new CategoryFilterItem
            {
                Name = c.Name,
                Slug = c.Slug,
                Count = c.Products.Count(p => p.IsActive)
            })
            .ToListAsync(cancellationToken);

        var brands = await _db.Brands
            .AsNoTracking()
            .OrderBy(b => b.Name)
            .Select(b => new BrandFilterItem
            {
                Name = b.Name,
                Slug = b.Slug,
                Count = b.Products.Count(p => p.IsActive)
            })
            .ToListAsync(cancellationToken);

        var activePrices = _db.Products.AsNoTracking().Where(p => p.IsActive);
        var minPrice = await activePrices.MinAsync(p => (decimal?)p.Price, cancellationToken);
        var maxPrice = await activePrices.MaxAsync(p => (decimal?)p.Price, cancellationToken);

        return new CatalogViewModel
        {
            Filter = filter,
            Products = cards,
            Categories = categories,
            Brands = brands,
            MinAvailablePrice = minPrice,
            MaxAvailablePrice = maxPrice
        };
    }
}