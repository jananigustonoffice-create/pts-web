using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PTS.Web.Models;

public class Style
{
    public int StyleId { get; set; }

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    [Required, StringLength(50)]
    public string StyleCode { get; set; } = string.Empty;

    // Style-level standard quantities (SMV-derived), used as defaults when planning a Manufacturing Order.
    [Column(TypeName = "decimal(18,2)")]
    public decimal SewingQty { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal HelperQty { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal HeatQty { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalQty { get; set; }

    public SourceSystem SourceSystem { get; set; } = SourceSystem.Pts;

    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedDate { get; set; }

    public ICollection<StyleColor> Colors { get; set; } = new List<StyleColor>();
}
