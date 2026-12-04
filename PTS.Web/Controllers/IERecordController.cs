using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class IERecordController : Controller
{
    private readonly IERecordService _service;

    public IERecordController(IERecordService service)
    {
        _service = service;
    }

    public async Task<IActionResult> Index(DateTime? date, int? factoryId)
    {
        var selected = date ?? DateTime.Today;
        ViewData["Date"] = selected.ToString("yyyy-MM-dd");
        return View(await _service.SearchAsync(selected, factoryId));
    }

    public async Task<IActionResult> Create()
    {
        var model = new IERecordEntryViewModel
        {
            FactoryOptions = await _service.GetFactoryOptionsAsync(),
            StyleOptions = await _service.GetStyleOptionsAsync()
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(IERecordEntryViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.StyleOptions = await _service.GetStyleOptionsAsync();
            return View(model);
        }

        await _service.SaveAsync(model, User.Identity?.Name ?? "unknown");
        TempData["Success"] = "IE record saved.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> SmvRecords() => View(await _service.GetSmvRecordsAsync());
}
