using Microsoft.AspNetCore.Identity;

namespace PTS.Web.Models;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;

    // The factory this user works in. Empty = not tied to one factory (e.g. head office), so they choose each time.
    public int? FactoryId { get; set; }

    // The department this user belongs to (Department master).
    public int? DepartmentId { get; set; }
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Supervisor = "Supervisor";
    public const string Viewer = "Viewer";

    public static readonly string[] All = { Admin, Supervisor, Viewer };

    // What people see: Admin, Super user, User
    public static string Display(string role) => role switch
    {
        Supervisor => "Super user",
        Viewer => "User",
        _ => role
    };
}
