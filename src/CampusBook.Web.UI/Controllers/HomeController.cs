using System.Diagnostics;
using CampusBook.Facade.Interface;
using CampusBook.Web.UI.Models;
using Microsoft.AspNetCore.Mvc;

namespace CampusBook.Web.UI.Controllers;

public class HomeController : Controller
{
    private readonly IBookFacade _bookFacade;

    public HomeController(IBookFacade bookFacade)
    {
        _bookFacade = bookFacade;
    }

    public async Task<IActionResult> Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Dashboard");
        }

        var exclusiveBooks = await _bookFacade.GetActiveExclusiveBooksAsync(6);
        ViewBag.ExclusiveBooks = exclusiveBooks;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult PageNotFound()
    {
        return View("NotFound");
    }
}
