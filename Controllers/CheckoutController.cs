using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SuperShoes.Data;
using SuperShoes.Services;
using SuperShoes.ViewModels;

namespace SuperShoes.Controllers;

[Authorize]
public class CheckoutController : Controller
{
    private readonly AppDbContext _db;
    private readonly CartService _cart;
    private readonly OrderService _orders;
    private readonly ILogger<CheckoutController> _logger;

    public CheckoutController(AppDbContext db, CartService cart, OrderService orders, ILogger<CheckoutController> logger)
    {
        _db = db;
        _cart = cart;
        _orders = orders;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var cart = await _cart.BuildViewModelAsync(cancellationToken);
        if (cart.IsEmpty)
        {
            TempData["ToastError"] = "Корзина пуста — добавьте товар перед оформлением.";
            return RedirectToAction("Index", "Cart");
        }

        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == User.GetUserId(), cancellationToken);

        var model = new CheckoutViewModel
        {
            CustomerName = user?.FullName ?? User.GetFullName(),
            Phone = user?.Phone ?? string.Empty,
            Email = user?.Email,
            Cart = cart
        };

        ViewData["Title"] = "Оформление заказа";
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> PlaceOrder(CheckoutViewModel model, CancellationToken cancellationToken)
    {
        var cart = await _cart.BuildViewModelAsync(cancellationToken);
        model.Cart = cart;

        if (cart.IsEmpty)
        {
            TempData["ToastError"] = "Корзина пуста.";
            return RedirectToAction("Index", "Cart");
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Оформление заказа";
            return View("Index", model);
        }

        var lines = cart.Lines
            .Select(l => new OrderLineRequest(l.Product.Id, l.Size, l.Quantity))
            .ToList();

        var (order, error) = await _orders.CreateOrderAsync(
            User.GetUserId(),
            model.CustomerName,
            model.Phone,
            model.Email,
            model.Address,
            model.Comment,
            lines,
            cancellationToken);

        if (order is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "Не удалось оформить заказ.");
            ViewData["Title"] = "Оформление заказа";
            return View("Index", model);
        }

        _cart.Clear();
        return RedirectToAction(nameof(Success), new { number = order.OrderNumber });
    }

    [HttpGet]
    public async Task<IActionResult> Success(string number, CancellationToken cancellationToken)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.OrderNumber == number && o.UserId == User.GetUserId(), cancellationToken);

        if (order is null) return NotFound();

        ViewData["Title"] = "Заказ оформлен";
        return View(order);
    }
}