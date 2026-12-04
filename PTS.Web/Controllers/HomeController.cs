using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

public class HomeController : Controller
{
    private readonly DashboardService _dashboard;
    private readonly Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> _users;

    public HomeController(DashboardService dashboard, Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> users)
    {
        _dashboard = dashboard;
        _users = users;
    }

    // factoryId: one factory; all=true: every factory. A user who belongs to a factory sees that factory first.
    // mode: day (date) | range (from, to) | month (month = yyyy-MM) | year (year)
    public async Task<IActionResult> Index(DateTime? date, int? factoryId, bool all = false,
        string? mode = null, DateTime? from = null, DateTime? to = null, string? month = null, int? year = null)
        => View(await Load(date, factoryId, all, mode, from, to, month, year));

    // the dashboard as an Excel file (the same period and factory as on the screen)
    public async Task<IActionResult> Export(DateTime? date, int? factoryId, bool all = false,
        string? mode = null, DateTime? from = null, DateTime? to = null, string? month = null, int? year = null)
    {
        var vm = await Load(date, factoryId, all, mode, from, to, month, year);
        var name = "Dashboard_" + (vm.SelectedFactoryId.HasValue ? vm.SelectedFactoryName.Replace(" ", "_") : "All") + "_"
            + (vm.IsPeriod ? vm.From.ToString("yyyyMMdd") + "-" + vm.To.ToString("yyyyMMdd") : vm.Date.ToString("yyyyMMdd")) + ".xlsx";
        return File(_dashboard.ToExcel(vm), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }

    private async Task<DashboardViewModel> Load(DateTime? date, int? factoryId, bool all, string? mode, DateTime? from, DateTime? to, string? month, int? year)
    {
        if (!factoryId.HasValue && !all)
            factoryId = (await _users.GetUserAsync(User))?.FactoryId;

        var today = DateTime.Today;
        switch ((mode ?? "day").ToLowerInvariant())
        {
            case "range":
                var f = (from ?? today.AddDays(-6)).Date; var t = (to ?? today).Date;
                return await _dashboard.GetPeriodAsync("range", f, t, factoryId);
            case "month":
                var m = DateTime.TryParseExact(month, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var md)
                    ? md : new DateTime(today.Year, today.Month, 1);
                return await _dashboard.GetPeriodAsync("month", m, m.AddMonths(1).AddDays(-1), factoryId);
            case "year":
                var y = Math.Clamp(year ?? today.Year, 2000, 2100);
                return await _dashboard.GetPeriodAsync("year", new DateTime(y, 1, 1), new DateTime(y, 12, 31), factoryId);
            default:
                return await _dashboard.GetAsync(date ?? today, factoryId);
        }
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
