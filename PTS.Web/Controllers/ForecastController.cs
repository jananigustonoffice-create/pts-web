using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualBasic;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;
using System.Drawing.Text;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class ForecastController : Controller
{
    private readonly ForecastService _service;
    private readonly Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> _users;

    public ForecastController(ForecastService service, Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> users)
    {
        _service = service;
        _users = users;
    }

    // The factory the logged-in user was registered with (null = not tied to one factory).
    private async Task<int?> MyFactoryIdAsync() => (await _users.GetUserAsync(User))?.FactoryId;

    // Fixes the factory for a user who has one: the form shows only that factory and does not ask for it.
    private async Task ApplyUserFactoryAsync(ForecastEntryViewModel model)
    {
        var mine = await MyFactoryIdAsync();
        if (mine is null) return;
        model.FactoryId = mine.Value;
        model.FactoryLocked = true;
        model.FactoryOptions = model.FactoryOptions.Where(f => f.FactoryId == mine.Value).ToList();
    }

    // Add opens as a popup on the list (see formmodal.js); those requests carry this header and get just the form.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(ForecastEntryViewModel model) =>
        IsAjax ? PartialView("_EntryForm", model) : View("Entry", model);


    private IActionResult InvalidForm(ForecastEntryViewModel model)
    {
        if (!IsAjax) return View("Entry", model);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return PartialView("_EntryForm", model);
    }

    public Task<IActionResult> Index(DateTime? date) =>
        Task.FromResult<IActionResult>(RedirectToAction("Index", "LineInRecord", new { date = date?.ToString("yyyy-MM-dd") }));

    [NonAction]
    public async Task<IActionResult> OldIndex(DateTime? date)
    {
        var selected = date ?? DateTime.Today;
        ViewData["Date"] = selected.ToString("yyyy-MM-dd");
        if (await MyFactoryIdAsync() is int mine)
            ViewData["MyFactory"] = (await _service.GetFactoryOptionsAsync()).FirstOrDefault(f => f.FactoryId == mine)?.FactoryName;
        return View(await _service.GetPlanAsync(selected));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDay(DateTime date, List<ForecastSaveRow> rows)
    {
        var (changed, errors) = await _service.SaveDayAsync(date, rows ?? new(), User.Identity?.Name ?? "unknown", await MyFactoryIdAsync());
        if (errors.Any())
            TempData["Error"] = "Forecast cannot be more than the plan quantity. " + string.Join(" ", errors);
        if (changed > 0)
            TempData["Success"] = "Forecast saved.";
        else if (!errors.Any())
            TempData["Success"] = "Nothing was changed.";
        return RedirectToAction(nameof(Index), new { date = date.ToString("yyyy-MM-dd") });
    }

    public async Task<IActionResult> Entry()
    {
        var model = new ForecastEntryViewModel
        {
            FactoryOptions = await _service.GetFactoryOptionsAsync(),
            StyleOptions = await _service.GetStyleOptionsAsync()
        };
        await ApplyUserFactoryAsync(model);
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entry(ForecastEntryViewModel model)
    {
        // a user with a registered factory always forecasts for that factory, whatever the form sent
        if (await MyFactoryIdAsync() is int mine)
        {
            model.FactoryId = mine;
            ModelState.Remove(nameof(model.FactoryId));
        }

        if (!ModelState.IsValid)
        {
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.StyleOptions = await _service.GetStyleOptionsAsync();
            await ApplyUserFactoryAsync(model);
            return InvalidForm(model);
        }

        await _service.SaveAsync(model, User.Identity?.Name ?? "unknown");
        TempData["Success"] = "Forecast saved.";
        if (IsAjax) return Json(new { ok = true });
        return RedirectToAction(nameof(Index), new { date = model.RecordedDate.ToString("yyyy-MM-dd") });
    }
}
