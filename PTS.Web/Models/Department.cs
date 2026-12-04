using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

// Department master. Users are placed in a department when they are created.
public class Department
{
    public int DepartmentId { get; set; }

    [Required, StringLength(10)]
    public string DepartmentCode { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string DepartmentName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedDate { get; set; } = DateTime.Now;
}
