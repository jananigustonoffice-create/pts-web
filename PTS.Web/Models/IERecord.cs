namespace PTS.Web.Models;

// Industrial Engineering headcount entry: Sewing + Helper operator counts per Factory/Line/Style/date.
public class IERecord
{
    public int IERecordId { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    public string LineNo { get; set; } = string.Empty;

    public int? StyleId { get; set; }
    public Style? Style { get; set; }

    public int Sewing { get; set; }
    public int Helper { get; set; }
    public int Total { get; set; }

    public DateTime RecordDate { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}
