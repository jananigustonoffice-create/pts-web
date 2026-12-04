namespace PTS.Web.Models;

// Replaces legacy HourlyTracking: the core real-time entry point - a supervisor logs Line-In and QC-Out
// quantities every working hour. Expected qty = Forecast / Factory.WorkingHours; a Reason is mandatory
// whenever QCOut falls below 90% of the expected hourly quantity - preserved from HourlyTrackingMaster.cs.
public class HourlyProduction
{
    public int HourlyProductionId { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;
    public int Hour { get; set; }

    public int LineIn { get; set; }
    public int QCOut { get; set; }

    public DateTime RecordedDate { get; set; } = DateTime.UtcNow;

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public string ColorCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string EnteredBy { get; set; } = string.Empty;
}
