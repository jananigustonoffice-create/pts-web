using System.ComponentModel.DataAnnotations;

namespace PTS.Web.Models;

// One row per Add / Edit / Delete of a record. Written automatically by AppDbContext.SaveChanges.
public class AuditLog
{
    public long AuditLogId { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.Now;

    [StringLength(256)]
    public string UserName { get; set; } = "System";

    // "Added" | "Edited" | "Deleted" | "Login" | "LoginFailed" | "Logout" | "Download"
    [Required, StringLength(20)]
    public string Action { get; set; } = string.Empty;

    // The record type, e.g. "Factory", "Style", "PurchaseOrder".
    [Required, StringLength(100)]
    public string EntityName { get; set; } = string.Empty;

    [StringLength(100)]
    public string? EntityId { get; set; }

    // A readable label for the record (code / name), so the log still makes sense after a delete.
    [StringLength(250)]
    public string? Description { get; set; }

    // Edited: "Field: old -> new" per changed field. Added / Deleted: the main field values.
    public string? Changes { get; set; }
}
