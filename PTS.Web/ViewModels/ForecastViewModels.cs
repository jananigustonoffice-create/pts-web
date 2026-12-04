using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class ForecastEntryViewModel
{
    // true when the logged-in user belongs to a factory: the factory is then fixed and not asked for
    public bool FactoryLocked { get; set; }

    [Required]
    public int FactoryId { get; set; }

    [Required]
    public string LineNo { get; set; } = string.Empty;

    [Required]
    public int StyleId { get; set; }

    [Required, DataType(DataType.Date)]
    public DateTime RecordedDate { get; set; } = DateTime.Today;

    [Range(0.01, 1000000, ErrorMessage = "Forecast quantity is required.")]
    public decimal ForecastQty { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<StyleCodeOption> StyleOptions { get; set; } = new();
}

public class ForecastFactoryGroupViewModel
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public List<ForecastRowViewModel> Rows { get; set; } = new();
}

public class ForecastRowViewModel
{
    public int FactoryId { get; set; }
    public int StyleId { get; set; }
    public int PlanQty { get; set; }          // what the Input Recorder plan sends to this line and style that day
    public bool HasForecast { get; set; }
    public string StyleCode { get; set; } = string.Empty;
    public string LineNo { get; set; } = string.Empty;
    public decimal ForecastQty { get; set; }
}

// One typed forecast value coming back from the Forecast screen.
public class ForecastSaveRow
{
    public int FactoryId { get; set; }
    public int StyleId { get; set; }
    public string LineNo { get; set; } = string.Empty;
    public decimal? Qty { get; set; }
}
