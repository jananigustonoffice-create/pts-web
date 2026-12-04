namespace PTS.Web.Models;

// Replaces legacy RecorderMaster: a "Line-In" entry - finished goods handed from a line to QC,
// by PO/Style/Color/Line/Date. Lines whose LineNo contains "POUCH" or "COMPONENT" are exempt from
// the PO-quantity ceiling check (their output doesn't consume PO stock) - preserved from the legacy app.
public class LineInRecord
{
    public int LineInRecordId { get; set; }

    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;
    public string ColorCode { get; set; } = string.Empty;

    public DateTime RecordedDate { get; set; }
    public string CreatedBy { get; set; } = string.Empty;

    public ICollection<LineInRecordSize> Sizes { get; set; } = new List<LineInRecordSize>();
}
