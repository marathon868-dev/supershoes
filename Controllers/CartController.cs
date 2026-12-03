using System.Data.Common;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using SuperShoes.Services;

namespace SuperShoes.Controllers;

public class CartController : Controller
{
    private readonly CartService _cart;
    private readonly ILogger<CartController> _logger;

    public CartController(CartService cart, ILogger<CartController> logger)
    {
        _cart = cart;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            var model = await _cart.BuildViewModelAsync(cancellationToken);
            ViewData["Title"] = "Корзина";
            return View(model);
        }
        catch (Exception ex) when (ex is DbException or NpgsqlException)
        {
            _logger.LogError(ex, "Не удалось загрузить корзину");
            return View("~/Views/Home/DbError.cshtml");
        }
    }

    [HttpPost]
    public IActionResult Update(int productId, int size, int quantity)
    {
        if (productId <= 0 || size is < 35 or > 48)
        {
            TempData["ToastError"] = "Некорректные данные товара.";
            return RedirectToAction(nameof(Index));
        }

        _cart.Update(productId, size, Math.Clamp(quantity, 0, CartService.MaxQuantityPerLine));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Remove(int productId, int size)
    {
        _cart.Remove(productId, size);
        TempData["ToastSuccess"] = "Товар удалён из корзины.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Clear()
    {
        _cart.Clear();
        TempData["ToastSuccess"] = "Корзина очищена.";
        return RedirectToAction(nameof(Index));
    }
}