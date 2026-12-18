using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Models;

namespace PTS.Web.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    private readonly IHttpContextAccessor? _http;
    private bool _writingAudit;

    // The accessor is optional so tools that build the context by hand (e.g. PTS.Migration) keep working.
    public AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor? http = null) : base(options)
    {
        _http = http;
    }

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<UserScreenPermission> UserScreenPermissions => Set<UserScreenPermission>();

    // ---------- Audit log: every Add / Edit / Delete is recorded with who did it ----------
    // Child rows that are rewritten as part of their parent are left out to keep the log readable.
    private static readonly HashSet<Type> AuditSkip = new()
    {
        typeof(AuditLog), typeof(UserScreenPermission), typeof(FactoryLine), typeof(StyleColor), typeof(StyleColorSize),
        typeof(PurchaseOrderSize), typeof(LineInRecordSize)
    };
    private static readonly HashSet<string> AuditHiddenFields = new()
    {
        "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "NormalizedUserName", "NormalizedEmail"
    };

    private sealed record PendingAudit(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry, string EntityName, string Action, string? Changes, string Description, string? PreId);

    private List<PendingAudit> CollectAudit()
    {
        var list = new List<PendingAudit>();
        if (_writingAudit) return list;

        ChangeTracker.DetectChanges();
        foreach (var e in ChangeTracker.Entries().ToList())
        {
            var type = e.Entity.GetType();
            if (AuditSkip.Contains(type)) continue;
            if (e.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (type.Namespace != typeof(Factory).Namespace) continue;   // skip Identity internals (roles, tokens...)

            string action = e.State switch { EntityState.Added => "Added", EntityState.Deleted => "Deleted", _ => "Edited" };
            var lines = new List<string>();
            foreach (var p in e.Properties)
            {
                var name = p.Metadata.Name;
                if (AuditHiddenFields.Contains(name) || p.Metadata.IsPrimaryKey()) continue;
                if (name is "ModifiedDate" or "CreatedDate") continue;

                if (e.State == EntityState.Modified)
                {
                    if (!p.IsModified || Equals(p.OriginalValue, p.CurrentValue)) continue;
                    lines.Add($"{name}: {p.OriginalValue ?? "(empty)"} -> {p.CurrentValue ?? "(empty)"}");
                }
                else
                {
                    var v = e.State == EntityState.Deleted ? p.OriginalValue : p.CurrentValue;
                    if (v is null || (v is string s && s.Length == 0)) continue;
                    lines.Add($"{name}: {v}");
                }
            }
            if (e.State == EntityState.Modified && lines.Count == 0) continue;   // nothing really changed
            var preId = action == "Added" ? null : string.Join(",", e.Properties.Where(p => p.Metadata.IsPrimaryKey())
                .Select(p => (action == "Deleted" ? p.OriginalValue : p.CurrentValue)?.ToString()));
            list.Add(new PendingAudit(e, type.Name, action, lines.Count == 0 ? null : string.Join("; ", lines), Describe(e), preId));
        }
        return list;
    }

    private static string Describe(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry e)
    {
        foreach (var n in new[] { "FactoryCode", "StyleCode", "PONumber", "CustomerName", "ReasonCode", "UserName", "LineNo" })
        {
            var p = e.Properties.FirstOrDefault(x => x.Metadata.Name == n);
            var v = e.State == EntityState.Deleted ? p?.OriginalValue : p?.CurrentValue;
            if (v is not null) return v.ToString()!;
        }
        return string.Empty;
    }

    private List<AuditLog> BuildAuditLogs(List<PendingAudit> pending)
    {
        var user = _http?.HttpContext?.User?.Identity is { IsAuthenticated: true } id ? (id.Name ?? "Unknown") : "System";
        return pending.Select(a => new AuditLog
        {
            Timestamp = DateTime.Now,
            UserName = user,
            Action = a.Action,
            EntityName = a.EntityName,
            // an added row only has its real key after the save
            EntityId = a.PreId ?? string.Join(",", a.Entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue?.ToString())),
            Description = a.Description,
            Changes = a.Changes
        }).ToList();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var pending = CollectAudit();
        // descriptions/ids of added rows are only final after the save, so the log rows are built afterwards
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        if (pending.Count > 0)
        {
            _writingAudit = true;
            try { AuditLogs.AddRange(BuildAuditLogs(pending)); base.SaveChanges(acceptAllChangesOnSuccess); }
            finally { _writingAudit = false; }
        }
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var pending = CollectAudit();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (pending.Count > 0)
        {
            _writingAudit = true;
            try { AuditLogs.AddRange(BuildAuditLogs(pending)); await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
            finally { _writingAudit = false; }
        }
        return result;
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Factory> Factories => Set<Factory>();
    public DbSet<FactoryLine> FactoryLines => Set<FactoryLine>();
    public DbSet<Style> Styles => Set<Style>();
    public DbSet<StyleColor> StyleColors => Set<StyleColor>();
    public DbSet<StyleColorSize> StyleColorSizes => Set<StyleColorSize>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderSize> PurchaseOrderSizes => Set<PurchaseOrderSize>();
    public DbSet<ManufacturingOrder> ManufacturingOrders => Set<ManufacturingOrder>();
    public DbSet<ProductionForecast> ProductionForecasts => Set<ProductionForecast>();
    public DbSet<LineInRecord> LineInRecords => Set<LineInRecord>();
    public DbSet<LineInRecordSize> LineInRecordSizes => Set<LineInRecordSize>();
    public DbSet<HourlyProduction> HourlyProductions => Set<HourlyProduction>();
    public DbSet<QcScan> QcScans => Set<QcScan>();
    public DbSet<DepartmentReason> DepartmentReasons => Set<DepartmentReason>();
    public DbSet<IERecord> IERecords => Set<IERecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Customer>(e =>
        {
            e.HasIndex(x => x.CustomerName).IsUnique();
        });

        builder.Entity<Factory>(e =>
        {
            e.HasIndex(x => x.FactoryCode).IsUnique();
            e.HasIndex(x => x.FactoryName).IsUnique();
        });

        builder.Entity<FactoryLine>(e =>
        {
            e.HasOne(x => x.Factory).WithMany(f => f.Lines)
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.FactoryId, x.LineNo }).IsUnique();
        });

        builder.Entity<Style>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(c => c.Styles)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.StyleCode).IsUnique();
        });

        builder.Entity<StyleColor>(e =>
        {
            e.HasOne(x => x.Style).WithMany(s => s.Colors)
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.StyleId, x.ColorCode }).IsUnique();
        });

        builder.Entity<StyleColorSize>(e =>
        {
            e.HasOne(x => x.StyleColor).WithMany(c => c.Sizes)
                .HasForeignKey(x => x.StyleColorId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.StyleColorId, x.SizeCode }).IsUnique();
        });

        builder.Entity<PurchaseOrder>(e =>
        {
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.StyleColor).WithMany()
                .HasForeignKey(x => x.StyleColorId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PONumber, x.StyleId, x.StyleColorId }).IsUnique();
        });

        builder.Entity<PurchaseOrderSize>(e =>
        {
            e.HasOne(x => x.PurchaseOrder).WithMany(p => p.Sizes)
                .HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ManufacturingOrder>(e =>
        {
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.FactoryId, x.LineNo, x.StyleId, x.Date }).IsUnique();
        });

        builder.Entity<ProductionForecast>(e =>
        {
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.FactoryId, x.LineNo, x.StyleId, x.RecordedDate }).IsUnique();
        });

        builder.Entity<LineInRecord>(e =>
        {
            e.HasOne(x => x.PurchaseOrder).WithMany()
                .HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LineInRecordSize>(e =>
        {
            e.HasOne(x => x.LineInRecord).WithMany(r => r.Sizes)
                .HasForeignKey(x => x.LineInRecordId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<HourlyProduction>(e =>
        {
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PurchaseOrder).WithMany()
                .HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.FactoryId, x.LineNo, x.Hour, x.StyleId, x.PurchaseOrderId, x.ColorCode, x.RecordedDate });
        });

        builder.Entity<QcScan>(e =>
        {
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PurchaseOrder).WithMany()
                .HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.ScanCode).HasMaxLength(100);
            e.HasIndex(x => new { x.PurchaseOrderId, x.ScanCode }).IsUnique().HasFilter("[ScanCode] IS NOT NULL");
            e.HasIndex(x => new { x.FactoryId, x.LineNo, x.ScannedAt });
        });

        builder.Entity<IERecord>(e =>
        {
            e.HasOne(x => x.Factory).WithMany()
                .HasForeignKey(x => x.FactoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Style).WithMany()
                .HasForeignKey(x => x.StyleId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Department>(e =>
        {
            e.HasIndex(x => x.DepartmentCode).IsUnique();
            e.HasIndex(x => x.DepartmentName).IsUnique();
        });

        builder.Entity<UserScreenPermission>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ScreenKey }).IsUnique();
        });

        builder.Entity<ApplicationUser>(e =>
        {
            e.HasOne<Department>().WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DepartmentReason>(e =>
        {
            e.HasIndex(x => x.ReasonCode).IsUnique();
        });
    }
}
