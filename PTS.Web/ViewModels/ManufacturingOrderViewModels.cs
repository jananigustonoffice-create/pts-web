using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class ManufacturingOrderEntryViewModel
{
    public int ManufacturingOrderId { get; set; }

    [Required]
    public int FactoryId { get; set; }

    [Required]
    public string LineNo { get; set; } = string.Empty;

    [Required]
    public int StyleId { get; set; }

    [Required, DataType(DataType.Date)]
    public DateTime Date { get; set; } = DateTime.Today;

    [Range(0, 1000000)]
    public decimal Forecast { get; set; }
    [Range(0, 10000)]
    public decimal SMV { get; set; }
    [Range(0, 10000)]
    public decimal MOQty { get; set; }
    [Range(0, 10000)]
    public decimal HelperQty { get; set; }          // Helper SMV
    [Range(0, 10000)]
    public decimal PresentHelper { get; set; }
    [Range(0, 10000)]
    public decimal LayMO { get; set; }
    [Range(0, 10000)]
    public decimal LayHelper { get; set; }
    [Range(0, 10000)]
    public decimal SewingQty { get; set; }
    [Range(0, 10000)]
    public decimal HeatQty { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<StyleCodeOption> StyleOptions { get; set; } = new();
}

public class FactoryOption
{
    public int FactoryId { get; set; }
    public string FactoryCode { get; set; } = string.Empty;
    public string FactoryName { get; set; } = string.Empty;
    public decimal WorkingHours { get; set; }
    // always kept in number order (1, 2, 3 ... 10), never alphabetical
    private List<string> _lines = new();
    public List<string> Lines
    {
        get => _lines;
        set => _lines = (value ?? new()).OrderBy(l => l, PTS.Web.Services.LineNoComparer.Instance).ToList();
    }
}

public class StyleCodeOption
{
    public int StyleId { get; set; }
    public string StyleCode { get; set; } = string.Empty;
}

public class ManufacturingOrderContextDto
{
    public bool Exists { get; set; }
    public int ManufacturingOrderId { get; set; }
    public decimal Forecast { get; set; }
    public decimal SMV { get; set; }
    public decimal MOQty { get; set; }
    public decimal HelperQty { get; set; }
    public decimal PresentHelper { get; set; }
    public decimal LayMO { get; set; }
    public decimal LayHelper { get; set; }
    public decimal SewingQty { get; set; }
    public decimal HeatQty { get; set; }
}
