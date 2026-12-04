namespace PTS.Web.ViewModels;

public class ScreenPermissionRow
{
    public string ScreenKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool CanView { get; set; }
    public bool CanAdd { get; set; }
    public bool CanEdit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanDownload { get; set; }
}

public class UserPermissionsViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool FollowsRole { get; set; }
    public List<ScreenPermissionRow> Rows { get; set; } = new();
}
