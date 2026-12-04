using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class EditUserViewModel
{
    public string Id { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string DisplayName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    public string SelectedRole { get; set; } = string.Empty;
    public List<string> AvailableRoles { get; set; } = new List<string>();

    public int? FactoryId { get; set; }

    public int? DepartmentId { get; set; }
    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> DepartmentItems { get; set; } = new();
    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> FactoryItems { get; set; } = new();

    // ✅ Optional Password Change
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8)]
    public string? NewPassword { get; set; }

    [DataType(DataType.Password)]
    [Compare("NewPassword", ErrorMessage = "Passwords don't match")]
    public string? ConfirmPassword { get; set; }
}