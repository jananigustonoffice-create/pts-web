using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class CustomerFormViewModel
{
    public int CustomerId { get; set; }

    [Required, StringLength(100)]
    [RegularExpression(@"^[a-zA-Z\s]+$", ErrorMessage = "Customer name may only contain letters and spaces.")]
    public string CustomerName { get => _name; set => _name = (value ?? string.Empty).Trim().ToUpperInvariant(); }
    private string _name = string.Empty;

    [Required]
    public string CustomerType { get; set; } = string.Empty;

    public static readonly string[] Types = { "Internal", "External" };
}
