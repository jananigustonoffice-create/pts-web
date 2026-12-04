using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class PurchaseOrderController : Controller
{
    private readonly PurchaseOrderService _service;
    private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;

    public PurchaseOrderController(PurchaseOrderService service, Microsoft.Extensions.Caching.Memory.IMemoryCache cache)
    {
        _service = service;
        _cache = cache;
    }

    public async Task<IActionResult> Index(string? q, string? buyer, int page = 1, int pageSize = 10)
    {
        pageSize = new[] { 10, 25, 50, 100 }.Contains(pageSize) ? pageSize : 10;
        return View(await _service.GetPageAsync(q, buyer, page, pageSize));
    }

    // Add / Edit / Upload open as popups on the list (see formmodal.js). Those requests carry this header and get
    // just the form back; a normal browser visit still gets the full page.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(PurchaseOrderFormViewModel model) =>
        IsAjax ? PartialView("_Form", model) : View(model);

    private IActionResult InvalidForm(PurchaseOrderFormViewModel model)
    {
        if (!IsAjax) return View(model);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return PartialView("_Form", model);
    }

    private IActionResult Saved(string message)
    {
        TempData["Success"] = message;
        return IsAjax ? Json(new { ok = true }) : RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Create()
    {
        var model = new PurchaseOrderFormViewModel { StyleOptions = await _service.GetStyleOptionsAsync() };
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PurchaseOrderFormViewModel model)
    {
        await ValidateAsync(model, excludeId: null);
        if (!ModelState.IsValid)
        {
            model.StyleOptions = await _service.GetStyleOptionsAsync();
            return InvalidForm(model);
        }

        await _service.SaveAsync(model);
        return Saved("Purchase order created.");
    }

    public async Task<IActionResult> Edit(int id)
    {
        var po = await _service.GetAsync(id);
        if (po is null) return NotFound();

        var model = new PurchaseOrderFormViewModel
        {
            PurchaseOrderId = po.PurchaseOrderId,
            StyleId = po.StyleId,
            StyleColorId = po.StyleColorId,
            PONumber = po.PONumber,
            Tolerance = po.Tolerance,
            Sizes = po.Sizes.Select(s => new PurchaseOrderSizeRowViewModel { SizeCode = s.SizeCode, Qty = s.Qty }).ToList(),
            StyleOptions = await _service.GetStyleOptionsAsync()
        };
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(PurchaseOrderFormViewModel model)
    {
        await ValidateAsync(model, excludeId: model.PurchaseOrderId);
        if (!ModelState.IsValid)
        {
            model.StyleOptions = await _service.GetStyleOptionsAsync();
            return InvalidForm(model);
        }

        await _service.SaveAsync(model);
        return Saved("Purchase order updated.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _service.DeleteAsync(id);
        TempData[deleted ? "Success" : "Error"] = deleted
            ? "Purchase order deleted."
            : "This purchase order has production records linked to it and can't be deleted.";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Import() => IsAjax ? PartialView() : View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(IFormFile file)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Please choose an Excel file.");
            if (!IsAjax) return View();
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView();
        }

        PurchaseOrderImportResult result;
        try
        {
            await using var stream = file.OpenReadStream();
            result = await _service.ImportExcelAsync(stream);
        }
        catch (Exception ex)
        {
            result = new PurchaseOrderImportResult();
            result.Errors.Add("The file could not be read or saved: " + (ex.InnerException?.Message ?? ex.Message));
        }
        // the list screen shows this as a status panel (inserted / already there / errors)
        // (kept in memory, not in TempData: a long list would be too big for the TempData cookie and the panel would vanish)
        var key = Guid.NewGuid().ToString("N");
        Microsoft.Extensions.Caching.Memory.CacheExtensions.Set(_cache, "po-import-" + key, result, TimeSpan.FromMinutes(30));
        TempData["ImportResult"] = key;
        // the popup must not follow a redirect: that would load the list in the background and use up the TempData
        return IsAjax ? Json(new { ok = true }) : RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(PurchaseOrderFormViewModel model, int? excludeId)
    {
        if (await _service.DuplicateExistsAsync(model.PONumber, model.StyleId, model.StyleColorId, excludeId))
            ModelState.AddModelError(nameof(model.PONumber), "A purchase order with this number, style, and color already exists.");

        model.Sizes = model.Sizes.Where(s => !string.IsNullOrWhiteSpace(s.SizeCode)).ToList();
        if (!model.Sizes.Any())
            ModelState.AddModelError(nameof(model.Sizes), "Add at least one size with a quantity.");
    }
}
