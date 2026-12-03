using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SuperShoes.Data;
using SuperShoes.ViewModels;

namespace SuperShoes.Services;

public class CartService
{
    private const string SessionKey = "supershoes.cart.v1";
    public const int MaxQuantityPerLine = 10;

    private readonly ISession _session;
    private readonly AppDbContext _db;
    private readonly PricingService _pricing;

    public CartService(IHttpContextAccessor accessor, AppDbContext db, PricingService pricing)
    {
        _session = accessor.HttpContext?.Session
            ?? throw new InvalidOperationException("Session is not available.");
        _db = db;
        _pricing = pricing;
    }

    public List<CartLine> GetLines()
    {
        var json = _session.GetString(SessionKey);
        if (string.IsNullOrWhiteSpace(json)) return new List<CartLine>();

        try
        {
            return JsonSerializer.Deserialize<List<CartLine>>(json) ?? new List<CartLine>();
        }
        catch (JsonException)
        {
            _session.Remove(SessionKey);
            return new List<CartLine>();
        }
    }

    public int Count => GetLines().Sum(l => l.Quantity);

    public void Add(int productId, int size, int quantity)
    {
        var lines = GetLines();
        var existing = lines.FirstOrDefault(l => l.ProductId == productId && l.Size == size);
        if (existing is null)
        {
            lines.Add(new CartLine
            {
                ProductId = productId,
                Size = size,
                Quantity = Math.Clamp(quantity, 1, MaxQuantityPerLine)
            });
        }
        else
        {
            existing.Quantity = Math.Clamp(existing.Quantity + quantity, 1, MaxQuantityPerLine);
        }

        Save(lines);
    }

    public void Update(int productId, int size, int quantity)
    {
        var lines = GetLines();
        var existing = lines.FirstOrDefault(l => l.ProductId == productId && l.Size == size);
        if (existing is null) return;

        if (quantity <= 0) lines.Remove(existing);
        else existing.Quantity = Math.Clamp(quantity, 1, MaxQuantityPerLine);

        Save(lines);
    }

    public void Remove(int productId, int size)
    {
        var lines = GetLines();
        var existing = lines.FirstOrDefault(l => l.ProductId == productId && l.Size == size);
        if (existing is not null)
        {
            lines.Remove(existing);
            Save(lines);
        }
    }

    public void Clear() => _session.Remove(SessionKey);

    private void Save(List<CartLine> lines) =>
        _session.SetString(SessionKey, JsonSerializer.Serialize(lines));

    public async Task<CartViewModel> BuildViewModelAsync(CancellationToken cancellationToken = default)
    {
        var lines = GetLines();
        var warnings = new List<string>();

        if (lines.Count == 0)
        {
            return new CartViewModel { Lines = new List<CartLineViewModel>(), Warnings = warnings };
        }

        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Brand)
            .Include(p => p.Variants)
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        var discounts = await _pricing.GetDiscountMapAsync(cancellationToken);
        var result = new List<CartLineViewModel>();

        foreach (var line in lines)
        {
            var product = products.FirstOrDefault(p => p.Id == line.ProductId);
            if (product is null || !product.IsActive)
            {
                warnings.Add("Одна из моделей больше недоступна и была исключена из оформления.");
                continue;
            }

            var variant = product.Variants.FirstOrDefault(v => v.Size == line.Size);
            if (variant is null || variant.Stock <= 0)
            {
                warnings.Add($"{product.Name}, размер {line.Size}: товара нет в наличии.");
                continue;
            }

            if (line.Quantity > variant.Stock)
            {
                warnings.Add($"{product.Name}, размер {line.Size}: доступно только {variant.Stock} шт.");
            }

            result.Add(new CartLineViewModel
            {
                Product = product,
                Size = line.Size,
                Quantity = line.Quantity,
                Stock = variant.Stock,
                DiscountPercent = discounts.GetValueOrDefault(product.Id)
            });
        }

        return new CartViewModel { Lines = result, Warnings = warnings };
    }
}