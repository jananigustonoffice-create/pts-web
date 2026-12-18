using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Services;

public class QcScanResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public int Hour { get; set; }
    public int HourTotal { get; set; }     // QC-Out of this hour after the scan
    public int DayTotal { get; set; }      // QC-Out of the day (this PO + line) after the scan
    public int LineInTotal { get; set; }   // what the line handed to QC today
}

// Counts QC-Out through the system: every scan / tap is stored as a QcScan row and added to the
// HourlyProduction.QCOut of the current hour, so no one types the out count any more.
public class QcScanService
{
    // Factories do not store a shift start yet; the first working hour is assumed to begin at 08:00 (user can pick another hour on screen).
    public const int ShiftStartHour = 8;

    private readonly AppDbContext _db;

    public QcScanService(AppDbContext db) => _db = db;

    public static int CurrentHour(decimal workingHours, DateTime now)
    {
        var h = now.Hour - ShiftStartHour + 1;
        var max = Math.Max(1, (int)workingHours);
        return Math.Clamp(h, 1, max);
    }

    public async Task<QcScanResult> ScanAsync(int factoryId, string lineNo, int purchaseOrderId, int? hour,
        int quantity, string? scanCode, string scannedBy)
    {
        if (quantity <= 0) return Fail("Quantity must be at least 1.");
        scanCode = string.IsNullOrWhiteSpace(scanCode) ? null : scanCode.Trim();

        var now = DateTime.Now;
        var today = now.Date;

        var factory = await _db.Factories.FirstOrDefaultAsync(f => f.FactoryId == factoryId);
        if (factory is null) return Fail("Factory not found.");
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.PurchaseOrderId == purchaseOrderId);
        if (po is null) return Fail("Purchase order not found.");

        var lineIn = await _db.LineInRecords
            .Where(r => r.FactoryId == factoryId && r.LineNo == lineNo && r.PurchaseOrderId == purchaseOrderId && r.RecordedDate.Date == today)
            .SelectMany(r => r.Sizes).SumAsync(s => (int?)s.Quantity) ?? 0;
        if (lineIn == 0) return Fail("No Line-In record for this line / PO today - add Line-In first.");

        if (scanCode is not null && await _db.QcScans.AnyAsync(s => s.PurchaseOrderId == purchaseOrderId && s.ScanCode == scanCode))
            return Fail($"Ticket {scanCode} is already counted.");

        var colorCode = po.StyleColorId.HasValue
            ? (await _db.StyleColors.FindAsync(po.StyleColorId.Value))?.ColorCode ?? string.Empty
            : string.Empty;

        var h = hour is >= 1 ? hour.Value : CurrentHour(factory.WorkingHours, now);

        var daySoFar = await _db.HourlyProductions
            .Where(x => x.FactoryId == factoryId && x.LineNo == lineNo && x.PurchaseOrderId == purchaseOrderId && x.RecordedDate.Date == today)
            .SumAsync(x => (int?)x.QCOut) ?? 0;
        if (daySoFar + quantity > lineIn)
            return Fail($"QC-Out would be {daySoFar + quantity}, more than Line-In ({lineIn}).");

        var hp = await _db.HourlyProductions.FirstOrDefaultAsync(x =>
            x.FactoryId == factoryId && x.LineNo == lineNo && x.PurchaseOrderId == purchaseOrderId
            && x.Hour == h && x.RecordedDate.Date == today);
        if (hp is null)
        {
            hp = new HourlyProduction
            {
                FactoryId = factoryId, LineNo = lineNo, Hour = h, PurchaseOrderId = purchaseOrderId,
                StyleId = po.StyleId, ColorCode = colorCode, RecordedDate = today
            };
            _db.HourlyProductions.Add(hp);
        }
        hp.QCOut += quantity;
        hp.EnteredBy = scannedBy;

        _db.QcScans.Add(new QcScan
        {
            FactoryId = factoryId, LineNo = lineNo, PurchaseOrderId = purchaseOrderId, StyleId = po.StyleId,
            ColorCode = colorCode, Hour = h, Quantity = quantity, ScanCode = scanCode, ScannedAt = now, ScannedBy = scannedBy
        });

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) when (scanCode is not null)   // two phones scanned the same ticket at once
        {
            return Fail($"Ticket {scanCode} is already counted.");
        }

        return new QcScanResult { Success = true, Hour = h, HourTotal = hp.QCOut, DayTotal = daySoFar + quantity, LineInTotal = lineIn };
    }

    // Undo the last scan of this user on this line today (fixes a wrong tap).
    public async Task<QcScanResult> UndoLastAsync(int factoryId, string lineNo, int purchaseOrderId, string scannedBy)
    {
        var today = DateTime.Today;
        var last = await _db.QcScans
            .Where(s => s.FactoryId == factoryId && s.LineNo == lineNo && s.PurchaseOrderId == purchaseOrderId
                        && s.ScannedBy == scannedBy && s.ScannedAt >= today)
            .OrderByDescending(s => s.ScannedAt).FirstOrDefaultAsync();
        if (last is null) return Fail("Nothing to undo.");

        var hp = await _db.HourlyProductions.FirstOrDefaultAsync(x =>
            x.FactoryId == factoryId && x.LineNo == lineNo && x.PurchaseOrderId == purchaseOrderId
            && x.Hour == last.Hour && x.RecordedDate.Date == today);
        if (hp is not null) hp.QCOut = Math.Max(0, hp.QCOut - last.Quantity);
        _db.QcScans.Remove(last);
        await _db.SaveChangesAsync();
        return new QcScanResult { Success = true, Hour = last.Hour, HourTotal = hp?.QCOut ?? 0 };
    }

    private static QcScanResult Fail(string error) => new() { Success = false, Error = error };
}
