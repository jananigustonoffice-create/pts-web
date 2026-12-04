using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

public class DepartmentReason
{
    public int DepartmentReasonId { get; set; }

    [Required, StringLength(50)]
    public string Department { get; set; } = string.Empty;

    [Required, StringLength(10)]
    public string ReasonCode { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string Reason { get; set; } = string.Empty;
}
