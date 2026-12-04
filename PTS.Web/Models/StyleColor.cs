using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class StyleColor
{
    public int StyleColorId { get; set; }

    public int StyleId { get; set; }
    public Style Style { get; set; } = null!;

    [Required, StringLength(50)]
    public string ColorCode { get; set; } = string.Empty;

    public DateTime? ModifiedDate { get; set; }

    public ICollection<StyleColorSize> Sizes { get; set; } = new List<StyleColorSize>();
}
