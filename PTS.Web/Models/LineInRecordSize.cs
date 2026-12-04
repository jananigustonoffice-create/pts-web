using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class LineInRecordSize
{
    public int LineInRecordSizeId { get; set; }

    public int LineInRecordId { get; set; }
    public LineInRecord LineInRecord { get; set; } = null!;

    [Required, StringLength(20)]
    public string SizeCode { get; set; } = string.Empty;

    public int Quantity { get; set; }
}
