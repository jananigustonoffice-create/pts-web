using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

// What one user may do on one screen. A user with no rows at all simply follows the role.
public class UserScreenPermission
{
    public int UserScreenPermissionId { get; set; }

    [Required, StringLength(450)]
    public string UserId { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string ScreenKey { get; set; } = string.Empty;

    public bool CanView { get; set; }
    public bool CanAdd { get; set; }
    public bool CanEdit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanDownload { get; set; }
}

// The screens that privileges are granted on, and which controllers belong to each.
public static class Screens
{
    public sealed record Screen(string Key, string Title, string[] Controllers);

    public static readonly Screen[] All =
    {
        new("Dashboard", "Dashboard and Wall dashboard", new[] { "Home", "Wall" }),
        new("Factory", "Factories", new[] { "Factory" }),
        new("Customer", "Customers", new[] { "Customer" }),
        new("Style", "Styles", new[] { "Style" }),
        new("PurchaseOrder", "Purchase Orders", new[] { "PurchaseOrder" }),
        new("Reason", "Reasons", new[] { "Reason" }),
        new("InputRecorder", "Input Recorder", new[] { "LineInRecord", "Production", "HourlyProduction", "QcScan", "Forecast", "ManufacturingOrder" }),
        new("HourlyReport", "Hourly Tracking report", new[] { "HourlyReport" }),
        new("Report", "Defect Report", new[] { "Report" }),
        new("IERecord", "IE Records", new[] { "IERecord" }),
        new("LineBalance", "Line Balancing", new[] { "LineBalance" }),
    };

    public static Screen? ForController(string? controller) =>
        All.FirstOrDefault(s => s.Controllers.Contains(controller ?? "", StringComparer.OrdinalIgnoreCase));
}
