using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class FactoryLine
{
    public int FactoryLineId { get; set; }

    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;

    [Required, StringLength(50)]
    public string LineNo { get; set; } = string.Empty;

    public DateTime CreatedDate { get; set; } = DateTime.Now;
    public DateTime? ModifiedDate { get; set; }
}
