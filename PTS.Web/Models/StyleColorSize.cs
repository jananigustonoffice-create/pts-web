using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class StyleColorSize
{
    public int StyleColorSizeId { get; set; }

    public int StyleColorId { get; set; }
    public StyleColor StyleColor { get; set; } = null!;

    [Required, StringLength(20)]
    public string SizeCode { get; set; } = string.Empty;

    // Display order (numeric sizes first, then XS..6XL, then alphabetic) - mirrors the legacy SortSizes() logic.
    public int SortOrder { get; set; }
}
