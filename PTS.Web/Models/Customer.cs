using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class Customer
{
    public int CustomerId { get; set; }

    [Required, StringLength(100)]
    public string CustomerName { get; set; } = string.Empty;

    // "Internal" or "External" in the legacy app.
    [Required, StringLength(50)]
    public string CustomerType { get; set; } = string.Empty;

    public ICollection<Style> Styles { get; set; } = new List<Style>();
}
