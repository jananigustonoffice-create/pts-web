using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class StyleController : Controller
{
    private readonly StyleService _service;

    public StyleController(StyleService service)
    {
        _service = service;
    }

    public async Task<IActionResult> Index(string? q, string? buyer, int page = 1, int pageSize = 10)
    {
        pageSize = new[] { 10, 25, 50, 100 }.Contains(pageSize) ? pageSize : 10;
        return View(await _service.GetPageAsync(q, buyer, page, pageSize));
    }

    // The Add / Edit form opens as a popup on the Styles page (see formmodal.js). Those requests carry this
    // header and get just the form back; a normal browser visit still gets the full page.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(StyleFormViewModel model) =>
        IsAjax ? PartialView("_Form", model) : View(model);

    private IActionResult InvalidForm(StyleFormViewModel model)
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
        var model = new StyleFormViewModel { CustomerOptions = await _service.GetCustomerOptionsAsync() };
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StyleFormViewModel model)
    {
        await ValidateAsync(model, excludeId: null);
        if (!ModelState.IsValid)
        {
            model.CustomerOptions = await _service.GetCustomerOptionsAsync();
            return InvalidForm(model);
        }

        await _service.SaveAsync(model);
        return Saved("Style created.");
    }

    public async Task<IActionResult> Edit(int id)
    {
        var style = await _service.GetAsync(id);
        if (style is null) return NotFound();

        var model = new StyleFormViewModel
        {
            StyleId = style.StyleId,
            CustomerId = style.CustomerId,
            StyleCode = style.StyleCode,
            SewingQty = style.SewingQty,
            HelperQty = style.HelperQty,
            HeatQty = style.HeatQty,
            Colors = style.Colors.Select(c => new StyleColorRowViewModel
            {
                ColorCode = c.ColorCode,
                SizesCsv = string.Join(", ", c.Sizes.OrderBy(s => s.SortOrder).Select(s => s.SizeCode))
            }).ToList(),
            CustomerOptions = await _service.GetCustomerOptionsAsync()
        };
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(StyleFormViewModel model)
    {
        await ValidateAsync(model, excludeId: model.StyleId);
        if (!ModelState.IsValid)
        {
            model.CustomerOptions = await _service.GetCustomerOptionsAsync();
            return InvalidForm(model);
        }

        await _service.SaveAsync(model);
        return Saved("Style updated.");
    }

    // ✅ අලුතින් එක් කළ Action එක: එක් Color එකක් පමණක් Delete කිරීමට
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteColor(int styleColorId)
    {
        var deleted = await _service.DeleteColorAsync(styleColorId);
        TempData[deleted ? "Success" : "Error"] = deleted
            ? "Color deleted successfully."
            : "Color not found.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _service.DeleteAsync(id);
        TempData[deleted ? "Success" : "Error"] = deleted
            ? "Style deleted."
            : "This style is used in purchase orders and can't be deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(StyleFormViewModel model, int? excludeId)
    {
        if (await _service.CodeExistsAsync(model.StyleCode, excludeId))
            ModelState.AddModelError(nameof(model.StyleCode), "A style with this code already exists.");

        model.Colors = model.Colors.Where(c => !string.IsNullOrWhiteSpace(c.ColorCode)).ToList();
        if (!model.Colors.Any())
            ModelState.AddModelError(nameof(model.Colors), "Add at least one color with sizes.");
        if (model.Colors.Select(c => c.ColorCode.ToUpperInvariant()).Distinct().Count() != model.Colors.Count)
            ModelState.AddModelError(nameof(model.Colors), "Color codes must be unique within a style.");
    }
}