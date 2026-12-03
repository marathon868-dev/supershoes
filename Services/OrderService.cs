using Microsoft.EntityFrameworkCore;
using SuperShoes.Data;
using SuperShoes.Models;

namespace SuperShoes.Services;

public record OrderLineRequest(int ProductId, int Size, int Quantity);

public class OrderService
{
    private readonly AppDbContext _db;
    private readonly PricingService _pricing;
    private readonly ILogger<OrderService> _logger;

    public OrderService(AppDbContext db, PricingService pricing, ILogger<OrderService> logger)
    {
        _db = db;
        _pricing = pricing;
        _logger = logger;
    }

    public async Task<(Order? Order, string? Error)> CreateOrderAsync(
        int userId,
        string customerName,
        string phone,
        string? email,
        string address,
        string? comment,
        IReadOnlyList<OrderLineRequest> requestedLines,
        CancellationToken cancellationToken = default)
    {
        var lines = requestedLines
            .Where(l => l.Quantity > 0)
            .GroupBy(l => new { l.ProductId, l.Size })
            .Select(g => new OrderLineRequest(g.Key.ProductId, g.Key.Size, g.Sum(x => x.Quantity)))
            .ToList();

        if (lines.Count == 0)
        {
            return (null, "Добавьте хотя бы один товар в заказ.");
        }

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return (null, "Покупатель не найден.");
        }

        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Include(p => p.Variants)
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        var discounts = await _pricing.GetDiscountMapAsync(cancellationToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var order = new Order
            {
                OrderNumber = await GenerateOrderNumberAsync(cancellationToken),
                UserId = userId,
                CustomerName = customerName.Trim(),
                Phone = phone.Trim(),
                Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
                Address = address.Trim(),
                Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
                Status = OrderStatus.New,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var line in lines)
            {
                var product = products.FirstOrDefault(p => p.Id == line.ProductId);
                if (product is null || !product.IsActive)
                {
                    return (null, "Один из товаров недоступен. Обновите корзину и попробуйте снова.");
                }

                var variant = product.Variants.FirstOrDefault(v => v.Size == line.Size);
                if (variant is null)
                {
                    return (null, $"{product.Name}: размер {line.Size} недоступен.");
                }

                if (variant.Stock < line.Quantity)
                {
                    return (null, $"{product.Name}, размер {line.Size}: в наличии только {variant.Stock} шт.");
                }

                var discount = discounts.GetValueOrDefault(product.Id);
                order.Items.Add(new OrderItem
                {
                    ProductId = product.Id,
                    Size = line.Size,
                    Quantity = line.Quantity,
                    UnitPrice = product.Price,
                    DiscountPercent = discount
                });

                variant.Stock -= line.Quantity;
            }

            order.Subtotal = order.Items.Sum(i => i.UnitPrice * i.Quantity);
            order.Total = order.Items.Sum(i => Math.Round(i.UnitPrice * i.Quantity * (100 - i.DiscountPercent) / 100m, 2));
            order.DiscountTotal = order.Subtotal - order.Total;

            _db.Orders.Add(order);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Создан заказ {OrderNumber} на сумму {Total}", order.OrderNumber, order.Total);
            return (order, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Не удалось создать заказ для пользователя {UserId}", userId);
            return (null, "Не удалось сохранить заказ в базе данных. Попробуйте ещё раз.");
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Ошибка при создании заказа");
            return (null, "Произошла ошибка при оформлении заказа. Попробуйте ещё раз.");
        }
    }

    public async Task<(bool Ok, string? Error)> ChangeStatusAsync(
        int orderId,
        OrderStatus newStatus,
        CancellationToken cancellationToken = default)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null) return (false, "Заказ не найден.");
        if (order.Status == newStatus) return (true, null);

        var variants = await _db.ProductVariants
            .Where(v => order.Items.Select(i => i.ProductId).Contains(v.ProductId))
            .ToListAsync(cancellationToken);

        try
        {
            if (order.Status != OrderStatus.Cancelled && newStatus == OrderStatus.Cancelled)
            {
                foreach (var item in order.Items)
                {
                    var variant = variants.FirstOrDefault(v => v.ProductId == item.ProductId && v.Size == item.Size);
                    if (variant is not null) variant.Stock += item.Quantity;
                }
            }
            else if (order.Status == OrderStatus.Cancelled && newStatus != OrderStatus.Cancelled)
            {
                foreach (var item in order.Items)
                {
                    var variant = variants.FirstOrDefault(v => v.ProductId == item.ProductId && v.Size == item.Size);
                    if (variant is null || variant.Stock < item.Quantity)
                    {
                        return (false, $"Недостаточно остатка для возврата заказа в работу: {item.ProductId}, размер {item.Size}.");
                    }
                }

                foreach (var item in order.Items)
                {
                    var variant = variants.FirstOrDefault(v => v.ProductId == item.ProductId && v.Size == item.Size);
                    if (variant is not null) variant.Stock -= item.Quantity;
                }
            }

            order.Status = newStatus;
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Заказ {OrderNumber}: статус изменён на {Status}", order.OrderNumber, newStatus);
            return (true, null);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Не удалось изменить статус заказа {OrderId}", orderId);
            return (false, "Не удалось изменить статус заказа. Попробуйте ещё раз.");
        }
    }

    private async Task<string> GenerateOrderNumberAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var number = $"SS-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}";
            var exists = await _db.Orders.AnyAsync(o => o.OrderNumber == number, cancellationToken);
            if (!exists) return number;
        }

        return $"SS-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(10, 99)}";
    }
}