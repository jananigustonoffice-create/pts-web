using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PTS.Web.Models;

namespace PTS.Web.Services;

// Runs on every request: 1) blocks a screen / action the user has not been granted, 2) records every file download.
public class PermissionAndAuditFilter : IAsyncActionFilter
{
    private readonly ScreenAccess _access;
    private readonly AuditService _audit;

    public PermissionAndAuditFilter(ScreenAccess access, AuditService audit)
    {
        _access = access;
        _audit = audit;
    }

    private static ScreenRight RightFor(string action, string method)
    {
        var a = action.ToLowerInvariant();
        if (a.Contains("export") || a.Contains("download")) return ScreenRight.Download;
        if (a.Contains("delete") || a.Contains("remove")) return ScreenRight.Delete;
        if (a.Contains("edit") || a.Contains("update")) return ScreenRight.Edit;
        if (a.Contains("create") || a.Contains("entry") || a.Contains("add") || a.Contains("import") || a.Contains("new")) return ScreenRight.Add;
        return HttpMethods.IsPost(method) ? ScreenRight.Edit : ScreenRight.View;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var route = context.RouteData.Values;
        var controller = route["controller"]?.ToString();
        var action = route["action"]?.ToString() ?? "";
        var user = context.HttpContext.User;

        var screen = Screens.ForController(controller);
        if (screen is not null && user.Identity?.IsAuthenticated == true)
        {
            var right = RightFor(action, context.HttpContext.Request.Method);
            if (!await _access.CanAsync(user, screen.Key, right))
            {
                context.Result = new ForbidResult();
                return;
            }
        }

        var executed = await next();

        if (executed.Result is FileResult && user.Identity?.IsAuthenticated == true)
        {
            // safety net: any action that returns a file needs the Download right, whatever it is called
            if (screen is not null && !await _access.CanAsync(user, screen.Key, ScreenRight.Download))
            {
                executed.Result = new ForbidResult();
                return;
            }
            var query = context.HttpContext.Request.QueryString.Value;
            await _audit.LogAsync("Download", screen?.Title ?? controller ?? "File", $"{controller}/{action}", string.IsNullOrEmpty(query) ? null : query.TrimStart('?'));
        }
    }
}
