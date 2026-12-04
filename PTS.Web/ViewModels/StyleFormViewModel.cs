using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class StyleColorRowViewModel
{
    [Required, StringLength(50)]
    public string ColorCode { get => _color; set => _color = (value ?? string.Empty).Trim().ToUpperInvariant(); }
    private string _color = string.Empty;

    // Comma-separated size list as typed by the user, e.g. "S, M, L, XL".
    [Required]
    public string SizesCsv { get => _sizes; set => _sizes = (value ?? string.Empty).ToUpperInvariant(); }
    private string _sizes = string.Empty;
}

public class StyleFormViewModel
{
    public int StyleId { get; set; }

    [Required]
    public int CustomerId { get; set; }

    [Required, StringLength(50)]
    public string StyleCode { get => _style; set => _style = (value ?? string.Empty).Trim().ToUpperInvariant(); }
    private string _style = string.Empty;

    [Range(0, 10000)]
    public decimal SewingQty { get; set; }
    [Range(0, 10000)]
    public decimal HelperQty { get; set; }
    [Range(0, 10000)]
    public decimal HeatQty { get; set; }

    // පින්තූරයේ ඇති පරිදි එක් එක් පේළිය සඳහා Color සහ Sizes
    public List<StyleColorRowViewModel> Colors { get; set; } = new() { new StyleColorRowViewModel() };

    // මෙය අපි JavaScript එකෙන් update කරනවා (Live Preview එක සඳහා)
    public List<StyleColorRowViewModel> SizesPreview { get; set; } = new();

    public List<CustomerOption> CustomerOptions { get; set; } = new();
}

public class CustomerOption
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
}