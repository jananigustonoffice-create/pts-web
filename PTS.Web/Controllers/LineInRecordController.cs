using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class LineInRecordController : Controller
{
    private readonly LineInRecordService _service;
    private readonly ProductionBoardService _board;
    private readonly Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> _users;

    public LineInRecordController(LineInRecordService service, ProductionBoardService board, Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> users)
    {
        _service = service;
        _board = board;
        _users = users;
    }

    // The factory the logged-in user was registered with (null = not tied to one factory).
    private async Task<int?> MyFactoryIdAsync() => (await _users.GetUserAsync(User))?.FactoryId;

    // Fixes the factory for a user who has one: the form shows only that factory and does not ask for it.
    private async Task ApplyUserFactoryAsync(LineInRecordEntryViewModel model)
    {
        var mine = await MyFactoryIdAsync();
        if (mine is null) return;
        model.FactoryId = mine.Value;
        model.FactoryLocked = true;
        model.FactoryOptions = model.FactoryOptions.Where(f => f.FactoryId == mine.Value).ToList();
    }

    // Add / Edit open as a popup on the list (see formmodal.js); those requests carry this header and get just the form.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(LineInRecordEntryViewModel model) =>
        IsAjax ? PartialView("~/Views/InputRecord/_EntryForm.cshtml", model) : View("~/Views/InputRecord/Entry.cshtml", model);

    private IActionResult InvalidForm(LineInRecordEntryViewModel model)
    {
        if (!IsAjax) return View("~/Views/InputRecord/Entry.cshtml", model);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return PartialView("~/Views/InputRecord/_EntryForm.cshtml", model);
    }

    // The Input Recorder is the one screen for a production day: plan, forecast and hourly counts on one card per line.
    public async Task<IActionResult> Index(DateTime? date)
    {
        var selected = (date ?? DateTime.Today).Date;
        ViewData["Date"] = selected.ToString("yyyy-MM-dd");
        var board = await _board.GetAsync(selected);

        // the tab that opens first: the logged-in user's own factory
        if (await MyFactoryIdAsync() is int mine)
            ViewData["MyFactory"] = (await _service.GetFactoryOptionsAsync()).FirstOrDefault(f => f.FactoryId == mine)?.FactoryName;

        return View("~/Views/InputRecord/Index.cshtml", board);
    }

    public async Task<IActionResult> Entry(int? id, int? copyFrom)
    {
        var model = new LineInRecordEntryViewModel
        {
            FactoryOptions = await _service.GetFactoryOptionsAsync(),
            PurchaseOrderOptions = await _service.GetPurchaseOrderOptionsAsync()
        };

        if (id.HasValue)
        {
            var record = await _service.GetForEditAsync(id.Value);
            if (record == null) return NotFound();

            model.LineInRecordId = record.LineInRecordId;
            model.PurchaseOrderId = record.PurchaseOrderId;
            model.FactoryId = record.FactoryId;
            model.LineNo = record.LineNo;
            model.RecordedDate = record.RecordedDate;
            model.Qty = record.Sizes.Sum(s => s.Quantity);
        }

        // "Add again": a new record for today that starts from an earlier one (same PO, factory and line)
        if (!id.HasValue && copyFrom.HasValue)
        {
            var earlier = await _service.GetForEditAsync(copyFrom.Value);
            if (earlier != null)
            {
                model.PurchaseOrderId = earlier.PurchaseOrderId;
                model.FactoryId = earlier.FactoryId;
                model.LineNo = earlier.LineNo;
                // the next production day (never earlier than today, which is the earliest date the form allows)
                model.RecordedDate = earlier.RecordedDate.Date.AddDays(1) > DateTime.Today ? earlier.RecordedDate.Date.AddDays(1) : DateTime.Today;
                model.ContinuingFrom = earlier.RecordedDate.ToString("dd MMM yyyy");
                // only what is not finished yet moves; it is taken off the earlier record on save
                model.Qty = await _service.GetRemainingQtyAsync(earlier);
                model.MoveFromRecordId = earlier.LineInRecordId;
            }
        }

        await ApplyUserFactoryAsync(model);

        
        return FormView(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entry(LineInRecordEntryViewModel model)
    {
        // a user with a registered factory always records for that factory, whatever the form sent
        if (await MyFactoryIdAsync() is int mine)
        {
            model.FactoryId = mine;
            ModelState.Remove(nameof(model.FactoryId));
        }
        if (model.Qty <= 0)
            ModelState.AddModelError(string.Empty, "Enter the plan quantity.");

        if (!ModelState.IsValid)
        {
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.PurchaseOrderOptions = await _service.GetPurchaseOrderOptionsAsync();
            await ApplyUserFactoryAsync(model);
            await RestoreMoveSourceAsync(model);
            return InvalidForm(model);
        }

        var result = await _service.SaveAsync(model, User.Identity?.Name ?? "unknown");
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Could not save.");
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.PurchaseOrderOptions = await _service.GetPurchaseOrderOptionsAsync();
            await ApplyUserFactoryAsync(model);
            await RestoreMoveSourceAsync(model);
            return InvalidForm(model);
        }

        TempData["Success"] = "Line-out record saved.";
        if (IsAjax) return Json(new { ok = true });
        return RedirectToAction(nameof(Index), new { date = model.RecordedDate.ToString("yyyy-MM-dd") });
    }

    // When a "Move to next day" form is shown again after an error, bring back the record being moved so the form can pre-fill from it
    private async Task RestoreMoveSourceAsync(LineInRecordEntryViewModel model)
    {
        if (model.LineInRecordId != 0 || model.MoveFromRecordId is not int id) return;
        var source = await _service.GetForEditAsync(id);
        if (source == null) { model.MoveFromRecordId = null; return; }
        model.ContinuingFrom = source.RecordedDate.ToString("dd MMM yyyy");
    }

    [HttpGet]
    public async Task<IActionResult> Context(int purchaseOrderId, string lineNo, int? recordId, int? factoryId, DateTime? date)
    {
        return Json(await _service.GetContextAsync(purchaseOrderId, lineNo, recordId > 0 ? recordId : null, factoryId, date));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await _service.DeleteAsync(id);
        if (result.Success)
        {
            TempData["Success"] = "Record deleted successfully.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Error"] = result.Error ?? "Could not delete record.";
        return RedirectToAction(nameof(Index));
    }

    // One click: the unfinished part (WIP) of every line of this day moves to the next production day.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoveAllWip(DateTime date)
    {
        var (lines, pieces, target) = await _service.MoveWipToNextDayAsync(date, await MyFactoryIdAsync());
        if (pieces > 0) TempData["Success"] = $"WIP moved to {target:dd MMM yyyy}: {pieces:N0} pieces on {lines} line(s).";
        else TempData["Error"] = "There is no WIP to move for this day.";
        return RedirectToAction(nameof(Index), new { date = date.ToString("yyyy-MM-dd") });
    }

    // Deletes the whole plan of one line card (all its plan records) for the day. Hourly counts already entered are kept.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLinePlan(DateTime date, int[] ids)
    {
        var deleted = 0; string? error = null;
        foreach (var id in ids.Distinct())
        {
            var result = await _service.DeleteAsync(id);
            if (result.Success) deleted++; else error ??= result.Error;
        }
        if (deleted > 0) TempData["Success"] = deleted == 1 ? "Plan deleted." : $"Plan deleted ({deleted} records).";
        if (error != null && deleted == 0) TempData["Error"] = error;
        return RedirectToAction(nameof(Index), new { date = date.ToString("yyyy-MM-dd") });
    }
}