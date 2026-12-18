using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor)]
public class QcScanController : Controller
{
    private readonly QcScanService _service;
    private readonly HourlyProductionService _hourly;

    public QcScanController(QcScanService service, HourlyProductionService hourly)
    {
        _service = service;
        _hourly = hourly;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Factories = await _hourly.GetFactoryOptionsAsync();
        return View();
    }

    public class ScanRequest
    {
        public int FactoryId { get; set; }
        public string LineNo { get; set; } = string.Empty;
        public int PurchaseOrderId { get; set; }
        public int? Hour { get; set; }
        public int Quantity { get; set; } = 1;
        public string? ScanCode { get; set; }
    }

    [HttpPost]
    public async Task<IActionResult> Scan([FromBody] ScanRequest r) =>
        Json(await _service.ScanAsync(r.FactoryId, r.LineNo, r.PurchaseOrderId, r.Hour, r.Quantity, r.ScanCode, User.Identity?.Name ?? "unknown"));

    [HttpPost]
    public async Task<IActionResult> Undo([FromBody] ScanRequest r) =>
        Json(await _service.UndoLastAsync(r.FactoryId, r.LineNo, r.PurchaseOrderId, User.Identity?.Name ?? "unknown"));
}
