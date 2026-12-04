using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class FactoryController : Controller
{
    private readonly FactoryService _service;

    public FactoryController(FactoryService service)
    {
        _service = service;
    }

    public async Task<IActionResult> Index(string? q)
    {
        ViewData["Query"] = q;
        return View(await _service.SearchAsync(q));
    }

    // The Add / Edit form opens as a popup on the Factories page. Those requests come in via fetch()
    // with this header and get just the form back; a normal browser visit still gets the full page.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(FactoryFormViewModel model)
    {
        if (IsAjax) return PartialView("_Form", model);
        return View(model);
    }

    private IActionResult InvalidForm(FactoryFormViewModel model)
    {
        if (IsAjax)
        {
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_Form", model);
        }
        return View(model);
    }

    private IActionResult Saved(string message)
    {
        TempData["Success"] = message;
        if (IsAjax) return Json(new { ok = true });
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Create() =>
        FormView(new FactoryFormViewModel { NoOfLines = 1 });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(FactoryFormViewModel model)
    {
        await ValidateAsync(model, excludeId: null);
        if (!ModelState.IsValid)
            return InvalidForm(model);

        var factory = new Factory
        {
            FactoryCode = model.FactoryCode.ToUpperInvariant(),
            FactoryName = model.FactoryName,
            WorkingHours = model.WorkingHours,
            CycleTime = model.CycleTime,
            NoOfLines = model.NoOfLines,
            Region = model.Region,
            Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim()
        };
        await _service.CreateAsync(factory, model.LineNumbers);
        return Saved("Factory created.");
    }

    public async Task<IActionResult> Edit(int id)
    {
        var factory = await _service.GetAsync(id);
        if (factory is null) return NotFound();

        return FormView(new FactoryFormViewModel
        {
            FactoryId = factory.FactoryId,
            FactoryCode = factory.FactoryCode,
            FactoryName = factory.FactoryName,
            WorkingHours = factory.WorkingHours,
            CycleTime = factory.CycleTime,
            NoOfLines = factory.NoOfLines,
            Region = factory.Region,
            Note = factory.Note,
            LineNumbers = SortByLeadingNumber(factory.Lines.Select(l => l.LineNo))
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(FactoryFormViewModel model)
    {
        await ValidateAsync(model, excludeId: model.FactoryId);
        if (!ModelState.IsValid)
            return InvalidForm(model);

        var factory = new Factory
        {
            FactoryId = model.FactoryId,
            FactoryCode = model.FactoryCode.ToUpperInvariant(),
            FactoryName = model.FactoryName,
            WorkingHours = model.WorkingHours,
            CycleTime = model.CycleTime,
            NoOfLines = model.NoOfLines,
            Region = model.Region,
            Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim()
        };
        await _service.UpdateAsync(factory, model.LineNumbers);
        return Saved("Factory updated.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _service.DeleteAsync(id);
        TempData[deleted ? "Success" : "Error"] = deleted
            ? "Factory deleted."
            : "This factory has production records linked to it and can't be deleted.";
        return RedirectToAction(nameof(Index));
    }

    // Same ordering as the desktop app: lines starting with a number first (numerically), the rest keep their order.
    private static List<string> SortByLeadingNumber(IEnumerable<string> lines) =>
        lines.OrderBy(l =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(l, @"^(\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : int.MaxValue;
        }).ToList();

    private async Task ValidateAsync(FactoryFormViewModel model, int? excludeId)
    {
        if (await _service.CodeExistsAsync(model.FactoryCode.ToUpperInvariant(), excludeId))
            ModelState.AddModelError(nameof(model.FactoryCode), "A factory with this code already exists.");
        if (await _service.NameExistsAsync(model.FactoryName, excludeId))
            ModelState.AddModelError(nameof(model.FactoryName), "A factory with this name already exists.");

        model.LineNumbers = SortByLeadingNumber(
            model.LineNumbers.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim().ToUpperInvariant()));
        if (model.LineNumbers.Count != model.NoOfLines)
            ModelState.AddModelError(nameof(model.LineNumbers), $"Please provide exactly {model.NoOfLines} line number(s).");
        if (model.LineNumbers.Select(l => l.ToUpperInvariant()).Distinct().Count() != model.LineNumbers.Count)
            ModelState.AddModelError(nameof(model.LineNumbers), "Line numbers must be unique.");
    }
}
