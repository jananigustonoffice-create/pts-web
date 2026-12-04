using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class HourlyProductionController : Controller
{
    private readonly HourlyProductionService _service;

    public HourlyProductionController(HourlyProductionService service)
    {
        _service = service;
    }

    public Task<IActionResult> Index(DateTime? date, int? factoryId) =>
        Task.FromResult<IActionResult>(RedirectToAction("Index", "LineInRecord", new { date = date?.ToString("yyyy-MM-dd") }));

    [NonAction]
    public async Task<IActionResult> OldIndex(DateTime? date, int? factoryId)
    {
        var selected = date ?? DateTime.Today;
        ViewData["Date"] = selected.ToString("yyyy-MM-dd");
        return View(await _service.SearchAsync(selected, factoryId));
    }

    public IActionResult Entry() => RedirectToAction("Index", "LineInRecord");

    [NonAction]
    public async Task<IActionResult> OldEntry()
    {
        var model = new HourlyEntryViewModel
        {
            FactoryOptions = await _service.GetFactoryOptionsAsync(),
            ReasonOptions = await _service.GetReasonOptionsAsync()
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entry(HourlyEntryViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.ReasonOptions = await _service.GetReasonOptionsAsync();
            return View(model);
        }

        var result = await _service.SaveAsync(model, User.Identity?.Name ?? "unknown");
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Could not save.");
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.ReasonOptions = await _service.GetReasonOptionsAsync();
            return View(model);
        }

        TempData["Success"] = "Hourly production saved.";
        return RedirectToAction(nameof(Index), new { date = model.RecordedDate.ToString("yyyy-MM-dd") });
    }

    [HttpGet]
    public async Task<IActionResult> PurchaseOrders(int factoryId, string lineNo, DateTime date) =>
        Json(await _service.GetPurchaseOrdersForLineAsync(factoryId, lineNo, date));


    [HttpGet]
    public async Task<IActionResult> Context(int factoryId, string lineNo, int hour, int purchaseOrderId, DateTime date)
    {
       
        var contextData = await _service.GetContextAsync(factoryId, lineNo, hour, purchaseOrderId, date);

        
        var factory = await _service.GetFactoryAsync(factoryId);

        
        var result = new
        {
            exists = contextData.Exists,               // DTO 
            hourlyProductionId = contextData.HourlyProductionId, // DTO: HourlyProductionId
            forecast = contextData.Forecast,           // DTO: Forecast
            lineIn = contextData.LineIn,               // DTO: LineIn
            qcOut = contextData.QCOut,                 // DTO: QCOut
            WorkingHours = factory?.WorkingHours ?? 1  
        };

        return Json(result);
    }

    public async Task<IActionResult> Balance(int? factoryId, int? hour) =>
        View(await _service.GetBalanceAsync(factoryId, hour));
}