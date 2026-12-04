using Microsoft.AspNetCore.Http;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Services;

// Writes the audit entries that are not plain data changes: login, logout, failed login, download, privilege changes.
public class AuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;

    public AuditService(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    public async Task LogAsync(string action, string entityName, string? description = null, string? changes = null, string? userName = null)
    {
        var ctx = _http.HttpContext;
        var name = userName ?? (ctx?.User?.Identity is { IsAuthenticated: true } id ? id.Name : null) ?? "Unknown";
        var ip = ctx?.Connection.RemoteIpAddress?.ToString();
        _db.AuditLogs.Add(new AuditLog
        {
            Timestamp = DateTime.Now,
            UserName = name,
            Action = action,
            EntityName = entityName,
            Description = description,
            Changes = string.IsNullOrEmpty(ip) ? changes : (changes is null ? $"IP: {ip}" : $"{changes}; IP: {ip}")
        });
        await _db.SaveChangesAsync();
    }
}
