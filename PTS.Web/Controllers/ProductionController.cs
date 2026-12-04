using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

// One screen for the whole day of a line: plan, forecast and hourly counts on one card.
[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class ProductionController : Controller
{
    private readonly ProductionBoardService _board;
    private readonly ForecastService _forecast;
    private readonly HourlyProductionService _hourly;
    private readonly ManufacturingOrderService _orders;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AppDbContext _db;

    public ProductionController(ProductionBoardService board, ForecastService forecast, HourlyProductionService hourly, ManufacturingOrderService orders,
        UserManager<ApplicationUser> users, AppDbContext db)
    {
        _board = board;
        _forecast = forecast;
        _hourly = hourly;
        _orders = orders;
        _users = users;
        _db = db;
    }

    private async Task<int?> MyFactoryIdAsync() => (await _users.GetUserAsync(User))?.FactoryId;
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    // The board itself lives on the Input Recorder screen now.
    public IActionResult Index(DateTime? date) => RedirectToAction("Index", "LineInRecord", new { date = date?.ToString("yyyy-MM-dd") });

    // ---- forecast typed on a card ----
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveForecast(DateTime date, int factoryId, string lineNo, int styleId, decimal? qty)
    {
        var rows = new List<ForecastSaveRow> { new() { FactoryId = factoryId, LineNo = lineNo, StyleId = styleId, Qty = qty } };
        var (_, errors) = await _forecast.SaveDayAsync(date, rows, User.Identity?.Name ?? "unknown", await MyFactoryIdAsync());
        if (errors.Any()) return Json(new { ok = false, message = "The forecast cannot be more than the plan quantity." });
        return Json(new { ok = true });
    }

    // ---- hourly count popup ----
    public async Task<IActionResult> Hour(DateTime date, int factoryId, string lineNo, int styleId, int? hour)
    {
        var card = (await _board.GetAsync(date)).Factories.SelectMany(f => f.Cards)
            .FirstOrDefault(c => c.FactoryId == factoryId && c.LineNo == lineNo && c.StyleId == styleId);
        if (card is null || card.Pos.Count == 0) return NotFound();

        var model = await BuildHourFormAsync(card, date);
        model.Hour = hour ?? Math.Min(card.NextHour, model.HoursCount);
        model.PurchaseOrderId = card.Pos.First().PurchaseOrderId;
        await FillExistingAsync(model);
        return IsAjax ? PartialView("_HourForm", model) : View("_HourForm", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Hour(HourlyEntryViewModel model)
    {
        var card = (await _board.GetAsync(model.RecordedDate)).Factories.SelectMany(f => f.Cards)
            .FirstOrDefault(c => c.FactoryId == model.FactoryId && c.LineNo == model.LineNo && c.StyleId == model.StyleId);

        async Task<IActionResult> Invalid()
        {
            if (card is not null)
            {
                var fresh = await BuildHourFormAsync(card, model.RecordedDate);
                model.Heading = fresh.Heading;
                model.HoursCount = fresh.HoursCount;
                model.PurchaseOrderOptions = fresh.PurchaseOrderOptions;
                model.ReasonOptions = fresh.ReasonOptions;
                model.ExpectedQty = fresh.ExpectedQty;
                model.Forecast = fresh.Forecast;
            }
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_HourForm", model);
        }

        if (card is null || !card.Pos.Any(p => p.PurchaseOrderId == model.PurchaseOrderId))
        {
            ModelState.AddModelError(string.Empty, "Choose one of the purchase orders planned for this line.");
            return await Invalid();
        }
        if (!ModelState.IsValid) return await Invalid();

        // saving the same hour and PO again updates it instead of adding a second row
        var existing = await _db.HourlyProductions.FirstOrDefaultAsync(h => h.FactoryId == model.FactoryId && h.LineNo == model.LineNo
            && h.Hour == model.Hour && h.PurchaseOrderId == model.PurchaseOrderId && h.RecordedDate.Date == model.RecordedDate.Date);
        model.HourlyProductionId = existing?.HourlyProductionId ?? 0;

        var result = await _hourly.SaveAsync(model, User.Identity?.Name ?? "unknown");
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Could not save.");
            return await Invalid();
        }

        TempData["Success"] = $"Hour {model.Hour} saved for line {model.LineNo}.";
        return Json(new { ok = true });
    }

    // ---- line details popup: SMVs, present and layout operators (the old Hourly Track entry) ----
    public async Task<IActionResult> LineDetails(DateTime date, int factoryId, string lineNo, int styleId)
    {
        var card = (await _board.GetAsync(date)).Factories.SelectMany(f => f.Cards)
            .FirstOrDefault(c => c.FactoryId == factoryId && c.LineNo == lineNo && c.StyleId == styleId);
        if (card is null) return NotFound();

        var ctx = await _orders.GetContextAsync(factoryId, lineNo, styleId, date);
        var model = new ManufacturingOrderEntryViewModel
        {
            ManufacturingOrderId = ctx.ManufacturingOrderId,
            FactoryId = factoryId,
            LineNo = lineNo,
            StyleId = styleId,
            Date = date.Date,
            Forecast = ctx.Forecast,
            SMV = ctx.SMV,
            SewingQty = ctx.SewingQty,
            HelperQty = ctx.HelperQty,
            HeatQty = ctx.HeatQty,
            MOQty = ctx.MOQty,
            PresentHelper = ctx.PresentHelper,
            LayMO = ctx.LayMO,
            LayHelper = ctx.LayHelper
        };
        ViewData["Heading"] = $"{card.FactoryName} . Line {card.LineNo} . Style {card.StyleCode}";
        return IsAjax ? PartialView("_LineDetailsForm", model) : View("_LineDetailsForm", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LineDetails(ManufacturingOrderEntryViewModel model)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Heading"] = $"Line {model.LineNo}";
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_LineDetailsForm", model);
        }

        // the forecast of the day stays whatever the Forecast box on the card says
        var forecast = await _db.ProductionForecasts
            .Where(f => f.FactoryId == model.FactoryId && f.LineNo == model.LineNo && f.StyleId == model.StyleId && f.RecordedDate.Date == model.Date.Date)
            .Select(f => (decimal?)f.ForecastQty).FirstOrDefaultAsync();
        if (forecast.HasValue) model.Forecast = forecast.Value;

        await _orders.SaveAsync(model);
        TempData["Success"] = $"Line details saved for line {model.LineNo}.";
        return Json(new { ok = true });
    }

    private async Task<HourlyEntryViewModel> BuildHourFormAsync(ProductionCardViewModel card, DateTime date)
    {
        var hours = (int)Math.Ceiling(card.WorkingHours);
        return new HourlyEntryViewModel
        {
            FactoryId = card.FactoryId,
            LineNo = card.LineNo,
            StyleId = card.StyleId,
            RecordedDate = date.Date,
            Heading = $"{card.FactoryName} . Line {card.LineNo} . Style {card.StyleCode}",
            HoursCount = hours < 1 ? 10 : hours,
            Forecast = card.ForecastQty ?? 0,
            ExpectedQty = card.ExpectedPerHour,
            PurchaseOrderOptions = card.Pos.Select(p => new PurchaseOrderOption { PurchaseOrderId = p.PurchaseOrderId, PONumber = p.PONumber, StyleCode = card.StyleCode }).ToList(),
            ReasonOptions = await _hourly.GetReasonOptionsAsync()
        };
    }

    private async Task FillExistingAsync(HourlyEntryViewModel model)
    {
        var existing = await _db.HourlyProductions.FirstOrDefaultAsync(h => h.FactoryId == model.FactoryId && h.LineNo == model.LineNo
            && h.Hour == model.Hour && h.PurchaseOrderId == model.PurchaseOrderId && h.RecordedDate.Date == model.RecordedDate.Date);
        if (existing is null) return;
        model.HourlyProductionId = existing.HourlyProductionId;
        model.LineIn = existing.LineIn;
        model.QCOut = existing.QCOut;
        // show the saved reason again: its master entry when it matches one
        model.ReasonCode = await _db.DepartmentReasons.Where(r => r.Reason == existing.Reason).Select(r => r.ReasonCode).FirstOrDefaultAsync();
        if (model.ReasonCode is null) model.CustomReason = existing.Reason;
    }
}
