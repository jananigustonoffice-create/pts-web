namespace PTS.Web.Models;

// One QC-Out count event (a bundle-ticket QR scan or a +N tap). HourlyProduction.QCOut is the running sum of these,
// so the reports and the dashboard keep working unchanged while the number is no longer typed by hand.
public class QcScan
{
    public int QcScanId { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;

    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public int StyleId { get; set; }
    public string ColorCode { get; set; } = string.Empty;

    public int Hour { get; set; }
    public int Quantity { get; set; }

    // bundle ticket QR payload; unique per PO so the same bundle cannot be counted twice. Null for manual taps.
    public string? ScanCode { get; set; }

    public DateTime ScannedAt { get; set; } = DateTime.Now;
    public string ScannedBy { get; set; } = string.Empty;
}
