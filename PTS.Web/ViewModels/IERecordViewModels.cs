using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class IERecordEntryViewModel
{
    [Required]
    public int FactoryId { get; set; }

    [Required]
    public string LineNo { get; set; } = string.Empty;

    [Required]
    public int StyleId { get; set; }

    [Range(0, 1000)]
    public int Sewing { get; set; }
    [Range(0, 1000)]
    public int Helper { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<StyleCodeOption> StyleOptions { get; set; } = new();
}

public class SmvRecordRowViewModel
{
    public string FactoryName { get; set; } = string.Empty;
    public string LineNo { get; set; } = string.Empty;
    public string StyleCode { get; set; } = string.Empty;
    public int Helper { get; set; }
    public int Sewing { get; set; }
    public int Total { get; set; }
}
