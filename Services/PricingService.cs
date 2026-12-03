using Microsoft.EntityFrameworkCore;
using SuperShoes.Data;
using SuperShoes.Models;

namespace SuperShoes.Services;

/// <summary>
/// Правило ДЭ: скидка 25% на товары, которые не заказывали в прошлом календарном месяце.
/// </summary>
public class PricingService
{
    public const int PromoDiscountPercent = 25;

    private readonly AppDbContext _db;

    public PricingService(AppDbContext db)
    {
        _db = db;
    }

    public static (DateTime Start, DateTime End) PreviousMonthRange(DateTime utcNow)
    {
        var currentMonthStart = new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (currentMonthStart.AddMonths(-1), currentMonthStart);
    }

    public async Task<Dictionary<int, int>> GetDiscountMapAsync(CancellationToken cancellationToken = default)
    {
        var (start, end) = PreviousMonthRange(DateTime.UtcNow);

        var orderedProductIds = await _db.OrderItems
            .AsNoTracking()
            .Where(i => i.Order.CreatedAt >= start
                        && i.Order.CreatedAt < end
                        && i.Order.Status != OrderStatus.Cancelled)
            .Select(i => i.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var ordered = orderedProductIds.ToHashSet();

        var productIds = await _db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        return productIds
            .Where(id => !ordered.Contains(id))
            .ToDictionary(id => id, _ => PromoDiscountPercent);
    }

    public async Task<int> GetDiscountPercentAsync(int productId, CancellationToken cancellationToken = default)
    {
        var map = await GetDiscountMapAsync(cancellationToken);
        return map.TryGetValue(productId, out var percent) ? percent : 0;
    }
}