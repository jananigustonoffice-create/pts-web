namespace PTS.Web.ViewModels;

public class UserListItemViewModel
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public IList<string> Roles { get; set; } = new List<string>();
    public bool LockedOut { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
}