using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Services;

public enum ScreenRight { View, Add, Edit, Delete, Download }

// Answers "may this user open / add / edit / delete on this screen?". Admin may do everything; a user who has no
// privilege rows follows the role defaults (Super user: view/add/edit, User: view); otherwise the ticked boxes decide,
// so a plain "User" (e.g. Cutting / IE) can be given add/edit rights per screen. Admin-only actions keep their [Authorize].
public class ScreenAccess
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;
    private List<UserScreenPermission>? _rows;

    public ScreenAccess(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    private async Task<List<UserScreenPermission>> RowsAsync(string userId) =>
        _rows ??= await _db.UserScreenPermissions.AsNoTracking().Where(p => p.UserId == userId).ToListAsync();

    public async Task<bool> CanAsync(System.Security.Claims.ClaimsPrincipal user, string screenKey, ScreenRight right)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole(Roles.Admin)) return true;
        var userId = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId is null) return false;

        var rows = await RowsAsync(userId);
        if (rows.Count == 0)                                    // no privileges set up: role decides
            return right switch
            {
                ScreenRight.View => true,
                ScreenRight.Download => true,
                ScreenRight.Delete => false,                    // delete stays Admin-only by default
                _ => user.IsInRole(Roles.Supervisor)            // add/edit: Super user yes, plain User no
            };

        var row = rows.FirstOrDefault(r => r.ScreenKey == screenKey);
        if (row is null) return false;
        return right switch
        {
            ScreenRight.View => row.CanView,
            ScreenRight.Add => row.CanAdd && row.CanView,
            ScreenRight.Edit => row.CanEdit && row.CanView,
            ScreenRight.Download => row.CanDownload && row.CanView,
            _ => row.CanDelete && row.CanView
        };
    }

    public Task<bool> CanViewAsync(string screenKey) =>
        _http.HttpContext is { } c ? CanAsync(c.User, screenKey, ScreenRight.View) : Task.FromResult(false);

    // Which of the screens the signed-in user may open (for the sidebar).
    public async Task<HashSet<string>> ViewableAsync()
    {
        var set = new HashSet<string>();
        if (_http.HttpContext is not { } c) return set;
        foreach (var s in Screens.All)
            if (await CanAsync(c.User, s.Key, ScreenRight.View)) set.Add(s.Key);
        return set;
    }
}
