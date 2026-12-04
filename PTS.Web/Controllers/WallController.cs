using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;

namespace PTS.Web.Controllers;

// The wall / TV dashboard: full-screen slides that switch by themselves and refresh their own numbers.
[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class WallController : Controller
{
    private readonly DashboardService _dashboard;
    private readonly UserManager<ApplicationUser> _users;
    private readonly PTS.Web.Data.AppDbContext _db;

    public WallController(DashboardService dashboard, UserManager<ApplicationUser> users, PTS.Web.Data.AppDbContext db)
    {
        _dashboard = dashboard;
        _users = users;
        _db = db;
    }

    public async Task<IActionResult> Index(int? factoryId, bool all = false, int seconds = 12, DateTime? date = null, DateTime? from = null, DateTime? to = null)
    {
        ViewData["Date"] = date?.ToString("yyyy-MM-dd");
        ViewData["From"] = from?.ToString("yyyy-MM-dd");
        ViewData["To"] = to?.ToString("yyyy-MM-dd");
        if (!factoryId.HasValue && !all)
            factoryId = (await _users.GetUserAsync(User))?.FactoryId;
        ViewData["FactoryId"] = factoryId;
        ViewData["Seconds"] = Math.Clamp(seconds, 5, 120);
        return View();
    }

    // The numbers of one factory (or all), as light JSON for the slides. The page asks again every minute.
    [HttpGet]
    public async Task<IActionResult> Data(int? factoryId, DateTime? date, DateTime? from, DateTime? to)
    {
        // a from-to range gives the whole period; otherwise one day (today unless a date is picked)
        var isRange = from.HasValue && to.HasValue && to.Value.Date > from.Value.Date;
        var vm = isRange
            ? await _dashboard.GetPeriodAsync("range", from!.Value.Date, to!.Value.Date, factoryId)
            : await _dashboard.GetAsync(date ?? from ?? DateTime.Today, factoryId);

        // the buyers that ran in the period (from the counts and the manufacturing orders)
        var d1 = isRange ? from!.Value.Date : vm.Date.Date;
        var d2 = isRange ? to!.Value.Date : vm.Date.Date;
        var fid = vm.SelectedFactoryId;
        var buyers = (await _db.HourlyProductions.Where(h => h.RecordedDate.Date >= d1 && h.RecordedDate.Date <= d2 && (fid == null || h.FactoryId == fid))
                .Select(h => h.Style.Customer.CustomerName).Distinct().ToListAsync())
            .Concat(await _db.ManufacturingOrders.Where(m => m.Date.Date >= d1 && m.Date.Date <= d2 && m.MOQty > 0 && (fid == null || m.FactoryId == fid))
                .Select(m => m.Style.Customer.CustomerName).Distinct().ToListAsync())
            .Distinct().OrderBy(n => n).ToList();

        // defects = what was counted out of the line but did not pass QC (line out - QC out), with the reasons given
        var hp = await _db.HourlyProductions
            .Where(h => h.RecordedDate.Date >= d1 && h.RecordedDate.Date <= d2 && (fid == null || h.FactoryId == fid))
            .Select(h => new { h.LineNo, h.Hour, h.LineIn, h.QCOut, h.Reason, h.PurchaseOrderId, Style = h.Style.StyleCode, Buyer = h.Style.Customer.CustomerName }).ToListAsync();
        static string ReasonKey(string? r) => string.IsNullOrWhiteSpace(r) ? "No reason given" : r.Split(" - ")[0].Trim();
        var defects = new
        {
            total = hp.Sum(h => Math.Max(0, h.LineIn - h.QCOut)),
            lineOut = hp.Sum(h => h.LineIn),
            byLine = hp.GroupBy(h => h.LineNo, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { line = g.Key, lineOut = g.Sum(x => x.LineIn), qcOut = g.Sum(x => x.QCOut), defects = g.Sum(x => Math.Max(0, x.LineIn - x.QCOut)) })
                .Where(x => x.defects > 0).OrderByDescending(x => x.defects).Take(14).ToList(),
            byReason = hp.Where(h => h.LineIn > h.QCOut).GroupBy(h => ReasonKey(h.Reason), StringComparer.OrdinalIgnoreCase)
                .Select(g => new { reason = g.Key, defects = g.Sum(x => x.LineIn - x.QCOut), hours = g.Count() })
                .OrderByDescending(x => x.defects).Take(8).ToList(),
            byHour = hp.GroupBy(h => h.Hour).OrderBy(g => g.Key)
                .Select(g => new { hour = g.Key, defects = g.Sum(x => Math.Max(0, x.LineIn - x.QCOut)) }).ToList()
        };

        // which buyers and styles the output came from
        var mix = new
        {
            buyers = hp.GroupBy(h => h.Buyer).Select(g => new { buyer = g.Key, lineOut = g.Sum(x => x.LineIn), qcOut = g.Sum(x => x.QCOut) })
                .Where(x => x.lineOut > 0).OrderByDescending(x => x.lineOut).Take(8).ToList(),
            styles = hp.GroupBy(h => h.Style).Select(g => new
            {
                style = g.Key, lineOut = g.Sum(x => x.LineIn), qcOut = g.Sum(x => x.QCOut),
                defects = g.Sum(x => Math.Max(0, x.LineIn - x.QCOut))
            }).Where(x => x.lineOut > 0).OrderByDescending(x => x.lineOut).Take(8).ToList()
        };

        // purchase order progress: what was ordered against what has passed QC so far (all days), for the POs running in this period
        var poIds = hp.Select(h => h.PurchaseOrderId).Distinct().ToList();
        var poDone = (await _db.HourlyProductions.Where(h => poIds.Contains(h.PurchaseOrderId) && (fid == null || h.FactoryId == fid))
            .GroupBy(h => h.PurchaseOrderId).Select(g => new { g.Key, Done = g.Sum(x => x.QCOut) }).ToListAsync()).ToDictionary(x => x.Key, x => x.Done);
        var pos = (await _db.PurchaseOrders.Where(p => poIds.Contains(p.PurchaseOrderId))
                .Select(p => new { p.PurchaseOrderId, p.PONumber, Style = p.Style.StyleCode, p.Quantity }).ToListAsync())
            .Select(p => new { po = p.PONumber, style = p.Style, plan = p.Quantity, done = poDone.TryGetValue(p.PurchaseOrderId, out var dn) ? dn : 0 })
            .Where(p => p.plan > 0).OrderByDescending(p => p.plan - p.done).Take(8).ToList();

        return Json(new
        {
            mix, pos,
            defects,
            buyers,
            isPeriod = isRange,
            date = isRange ? d1.ToString("yyyy-MM-dd") + "  to  " + d2.ToString("yyyy-MM-dd") : vm.Date.ToString("yyyy-MM-dd"),
            factoryId = vm.SelectedFactoryId,
            factoryName = vm.SelectedFactoryId.HasValue ? vm.SelectedFactoryName : "All factories",
            factories = vm.FactoryTabs.Select(f => new { id = f.Id, name = f.Name }),
            status = vm.Status,
            verdict = vm.Verdict,
            kpi = new
            {
                forecast = vm.ForecastQty, lineOut = vm.TodayLineInQty, qcOut = vm.TodayQcOutQty, plan = vm.PlanQty,
                achievement = vm.Achievement, pace = vm.Pace, eff = vm.Efficiency, qcRate = vm.QcRate,
                expected = vm.ExpectedQty, potential = vm.PotentialQty, lines = vm.LinePerf.Count
            },
            factoryCards = vm.FactoryCards.Select(f => new
            {
                f.FactoryName, f.LineCount, f.ActiveHours, f.WorkingHours, f.ForecastQty, lineOut = f.LineIn, f.QcOut,
                f.Achievement, f.Pace, f.Efficiency, f.QcEfficiency, f.Status
            }),
            top = vm.TopLines.Select(l => new { l.FactoryName, l.LineNo, l.StyleCode, l.Forecast, lineOut = l.LineIn, l.QcOut, l.Pace, l.Short, l.Status }),
            watch = vm.WatchLines.Select(l => new { l.FactoryName, l.LineNo, l.StyleCode, l.Forecast, lineOut = l.LineIn, l.QcOut, l.Pace, l.Short, l.Status }),
            lines = vm.LinePerf.Select(l => new
            {
                l.FactoryName, l.LineNo, l.Styles, l.Forecast, lineOut = l.LineIn, l.QcOut, l.Pace, l.Eff, l.Short,
                l.CatchUpPerHour, l.TargetPerHour, l.PcsPerOperatorHour, l.Mo, l.Helper, l.Status, l.Hours, l.Smv, l.AvHr, l.EffQc, l.EffLineOut
            }),
            reasons = vm.Reasons.Select(r => new { r.Reason, r.Hours, lost = r.LostQty }),
            decisions = vm.Decisions.Select(d => new { d.Level, d.Icon, d.Title, d.Text }),
            hours = new { labels = vm.HourLabels, lineOut = vm.HourLineIn, qcOut = vm.HourQcOut, target = vm.HourTarget },
            trend = new { labels = vm.TrendLabels, lineOut = vm.TrendLineIn, qcOut = vm.TrendQcOut, forecast = vm.TrendForecast, eff = vm.TrendEff },
            generated = DateTime.Now.ToString("HH:mm:ss")
        });
    }
}
