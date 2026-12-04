using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;

namespace PTS.Web.Controllers;

// The old program's "Hourly Production" Excel: one sheet per factory with the same columns and formulas.
[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class HourlyReportController : Controller
{
    private readonly HourlyReportService _service;

    public HourlyReportController(HourlyReportService service)
    {
        _service = service;
    }

    // helpers=false: only the MO are counted (the manual management report); the default is the old MO + helper
    public async Task<IActionResult> Index(DateTime? date, bool helpers = true)
    {
        var selected = (date ?? DateTime.Today).Date;
        ViewData["Date"] = selected.ToString("yyyy-MM-dd");
        ViewData["Helpers"] = helpers;
        return View(await _service.GetAsync(selected, helpers));
    }

    [HttpGet]
    public async Task<IActionResult> Excel(DateTime? date, int factoryId, bool helpers = true)
    {
        var selected = (date ?? DateTime.Today).Date;
        var table = (await _service.GetAsync(selected, helpers)).FirstOrDefault(t => t.FactoryId == factoryId);
        if (table is null) return NotFound();

        var fileName = $"{table.FactoryName.Replace(" ", "_")}_{selected:yyyyMMdd}{(helpers ? "" : "_MOonly")}.xlsx";
        return File(_service.ToExcel(table, selected, helpers),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
}
