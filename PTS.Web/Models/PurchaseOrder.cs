using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PTS.Web.Models;

public class PurchaseOrder
{
    public int PurchaseOrderId { get; set; }

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    public int? StyleColorId { get; set; }
    public StyleColor? StyleColor { get; set; }

    [Required, StringLength(50)]
    public string PONumber { get; set; } = string.Empty;

    public int Quantity { get; set; }

    // Percentage, e.g. 5 = 5%.
    [Column(TypeName = "decimal(5,2)")]
    public decimal Tolerance { get; set; }

    public SourceSystem SourceSystem { get; set; } = SourceSystem.Pts;

    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedDate { get; set; }

    public ICollection<PurchaseOrderSize> Sizes { get; set; } = new List<PurchaseOrderSize>();
}
