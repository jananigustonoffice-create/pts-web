using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Controllers;

// Admin sees every user's activity; everyone else sees only their own.
[Authorize]
public class AuditLogController : Controller
{
    private readonly AppDbContext _db;

    public AuditLogController(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(string? q, string? user, string? action, string? entity, DateTime? from, DateTime? to, int page = 1)
    {
        const int pageSize = 50;
        var isAdmin = User.IsInRole(Roles.Admin);
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (!isAdmin)
        {
            var me = User.Identity?.Name ?? "";
            query = query.Where(a => a.UserName == me);
            user = null;
        }
        else if (!string.IsNullOrWhiteSpace(user)) query = query.Where(a => a.UserName == user);

        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(a => a.UserName.Contains(q) || (a.Description != null && a.Description.Contains(q)) || (a.Changes != null && a.Changes.Contains(q)));
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (!string.IsNullOrWhiteSpace(entity)) query = query.Where(a => a.EntityName == entity);
        if (from.HasValue) query = query.Where(a => a.Timestamp >= from.Value.Date);
        if (to.HasValue) query = query.Where(a => a.Timestamp < to.Value.Date.AddDays(1));

        var total = await query.CountAsync();
        page = Math.Max(1, page);
        var rows = await query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.AuditLogId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        ViewData["Entities"] = await _db.AuditLogs.Select(a => a.EntityName).Distinct().OrderBy(n => n).ToListAsync();
        ViewData["Total"] = total;
        ViewData["Page"] = page;
        ViewData["Pages"] = (int)Math.Ceiling(total / (double)pageSize);
        ViewData["IsAdmin"] = isAdmin;
        ViewData["Users"] = isAdmin ? await _db.AuditLogs.Select(a => a.UserName).Distinct().OrderBy(n => n).ToListAsync() : new List<string>();
        ViewData["User"] = user;
        ViewData["Q"] = q; ViewData["Action"] = action; ViewData["Entity"] = entity;
        ViewData["From"] = from?.ToString("yyyy-MM-dd"); ViewData["To"] = to?.ToString("yyyy-MM-dd");
        return View(rows);
    }
}
