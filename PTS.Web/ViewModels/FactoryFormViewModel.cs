using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class FactoryFormViewModel
{
    public int FactoryId { get; set; }

    [Required, StringLength(10)]
    [RegularExpression(@"^[a-zA-Z]+$", ErrorMessage = "Factory code may only contain letters.")]
    public string FactoryCode { get => _code; set => _code = (value ?? string.Empty).Trim().ToUpperInvariant(); }
    private string _code = string.Empty;

    [Required, StringLength(100)]
    [RegularExpression(@"^[a-zA-Z\s]+$", ErrorMessage = "Factory name may only contain letters and spaces.")]
    public string FactoryName { get => _name; set => _name = (value ?? string.Empty).Trim().ToUpperInvariant(); }
    private string _name = string.Empty;

    [Range(0.01, 9999.99, ErrorMessage = "Please enter a valid Working Hours (greater than 0).")]
    public decimal WorkingHours { get; set; }

    [Range(0.01, 9999.99, ErrorMessage = "Please enter a valid Cycle Time (greater than 0).")]
    public decimal CycleTime { get; set; }

    [StringLength(250, ErrorMessage = "The note can be up to 250 characters.")]
    public string? Note { get; set; }

    [Required(ErrorMessage = "Please choose where this factory is.")]
    [RegularExpression("^(Sri Lanka|International)$", ErrorMessage = "Please choose Sri Lanka or International.")]
    public string Region { get; set; } = "Sri Lanka";

    [Range(1, 1000, ErrorMessage = "Please enter a valid number of lines (greater than 0).")]
    public int NoOfLines { get; set; }

    public List<string> LineNumbers { get; set; } = new();
}