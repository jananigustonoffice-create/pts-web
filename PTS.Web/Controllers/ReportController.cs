using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class ReportController : Controller
{
    private readonly ReportService _service;

    public ReportController(ReportService service)
    {
        _service = service;
    }

    public async Task<IActionResult> Index(DateTime? date, int? factoryId, string? lineNo, int? purchaseOrderId)
    {
        var selected = date ?? DateTime.Today;
        var vm = await _service.GetReportAsync(factoryId ?? 0, lineNo ?? string.Empty, purchaseOrderId ?? 0, selected);
        vm.FactoryOptions = await _service.GetFactoryOptionsAsync();
        if (factoryId.HasValue && !string.IsNullOrEmpty(lineNo))
            vm.PurchaseOrderOptions = await _service.GetPurchaseOrdersWithDataAsync(factoryId.Value, lineNo, selected);
        return View(vm);
    }

    public async Task<IActionResult> Export(DateTime date, int factoryId, string lineNo, int purchaseOrderId)
    {
        var report = await _service.GetReportAsync(factoryId, lineNo, purchaseOrderId, date);
        var bytes = _service.ExportReportToExcel(report);
        var fileName = $"ProductionReport_{date:yyyyMMdd}_{report.FactoryName}_{lineNo}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    public async Task<IActionResult> KpiDashboard() => View(await _service.GetKpiDashboardAsync());

    public async Task<IActionResult> KpiDashboardExport()
    {
        var groups = await _service.GetKpiDashboardAsync();
        var bytes = _service.ExportKpiDashboardToExcel(groups);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"KPI_Dashboard_{DateTime.Today:yyyyMMdd}.xlsx");
    }
}
