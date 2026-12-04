using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class PurchaseOrderSize
{
    public int PurchaseOrderSizeId { get; set; }

    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    [Required, StringLength(20)]
    public string SizeCode { get; set; } = string.Empty;

    // Base ordered quantity for this size.
    public int Qty { get; set; }

    // Final quantity after tolerance is applied: Qty + round(Qty * TolerancePercent / 100).
    public int FinalQty { get; set; }
}
