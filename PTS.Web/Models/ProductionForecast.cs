using System.ComponentModel.DataAnnotations.Schema;

namespace PTS.Web.Models;

// Replaces legacy LineRecorderMaster: the per-line daily forecast/target quantity entered by a supervisor.
public class ProductionForecast
{
    public int ProductionForecastId { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public DateTime RecordedDate { get; set; }

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal ForecastQty { get; set; }

    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedDate { get; set; }
}
