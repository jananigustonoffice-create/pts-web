using System.ComponentModel.DataAnnotations.Schema;

namespace PTS.Web.Models;

// One row per Factory+Line+Style+Day - the daily production plan target.
// Sewing/Helper/Heat qty are stored here per-line (not cross-written into Style, unlike the legacy app's
// buggy StyleMaster-by-Line lookup that didn't match the documented schema).
public class ManufacturingOrder
{
    public int ManufacturingOrderId { get; set; }

    public DateTime Date { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Forecast { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal SMV { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal MOQty { get; set; }
    // Helper SMV (old StyleMaster.HelperQty). The helpers who are present today are in PresentHelper below.
    [Column(TypeName = "decimal(18,2)")]
    public decimal HelperQty { get; set; }
    // Present helpers (old MOMaster.Helper)
    [Column(TypeName = "decimal(18,2)")]
    public decimal PresentHelper { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal LayMO { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal LayHelper { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SewingQty { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal HeatQty { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalQty { get; set; }

    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedDate { get; set; }
}
