using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class LineInSaveResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}

public class LineInRecordService
{
    private readonly AppDbContext _db;

    public LineInRecordService(AppDbContext db)
    {
        _db = db;
    }

    // Lines whose name contains POUCH or COMPONENT are exempt from the PO-quantity ceiling check
    // (their output doesn't consume PO stock) - preserved from the legacy RecorderMaster.cs.
    public static bool IsSpecialLine(string lineNo) =>
        lineNo.Contains("POUCH", StringComparison.OrdinalIgnoreCase) || lineNo.Contains("COMPONENT", StringComparison.OrdinalIgnoreCase);

    // ==========================================
    // පවතින ක්‍රමය: දිනය අනුව පෙරීම
    // ==========================================
    public async Task<List<LineInFactoryGroupViewModel>> GetByDateAsync(DateTime date, int? factoryId)
    {
        var query = _db.LineInRecords
            .Include(r => r.Factory).Include(r => r.Style).Include(r => r.PurchaseOrder).Include(r => r.Sizes)
            .Where(r => r.RecordedDate.Date == date.Date);
        if (factoryId.HasValue) query = query.Where(r => r.FactoryId == factoryId.Value);

        var records = await query.OrderByDescending(r => r.RecordedDate).ThenBy(r => r.LineNo).ToListAsync();

        return records.GroupBy(r => r.Factory.FactoryName)
            .Select(g => new LineInFactoryGroupViewModel
            {
                FactoryName = g.Key,
                Cards = g.Select(r => new LineInCardViewModel
                {
                    LineInRecordId = r.LineInRecordId,
                    RecordedDate = r.RecordedDate,
                    LineNo = r.LineNo,
                    PurchaseOrderId = r.PurchaseOrderId,
                    FactoryId = r.FactoryId,
                    StyleId = r.StyleId,
                    PONumber = r.PurchaseOrder.PONumber,
                    StyleCode = r.Style.StyleCode,
                    ColorCode = r.ColorCode,
                    Sizes = r.Sizes.Select(s => (s.SizeCode, s.Quantity)).ToList(),
                    Total = r.Sizes.Sum(s => s.Quantity)
                }).ToList()
            }).ToList();
    }

    
    public async Task<List<LineInFactoryGroupViewModel>> GetAllAsync(int? factoryId = null)
    {
        var query = _db.LineInRecords
            .Include(r => r.Factory).Include(r => r.Style).Include(r => r.PurchaseOrder).Include(r => r.Sizes)
            .AsQueryable();

        if (factoryId.HasValue) query = query.Where(r => r.FactoryId == factoryId.Value);

        var records = await query.OrderByDescending(r => r.RecordedDate).ThenBy(r => r.LineNo).ToListAsync();

        return records.GroupBy(r => r.Factory.FactoryName)
            .Select(g => new LineInFactoryGroupViewModel
            {
                FactoryName = g.Key,
                Cards = g.Select(r => new LineInCardViewModel
                {
                    LineInRecordId = r.LineInRecordId,
                    RecordedDate = r.RecordedDate,
                    LineNo = r.LineNo,
                    PurchaseOrderId = r.PurchaseOrderId,
                    FactoryId = r.FactoryId,
                    StyleId = r.StyleId,
                    PONumber = r.PurchaseOrder.PONumber,
                    StyleCode = r.Style.StyleCode,
                    ColorCode = r.ColorCode,
                    Sizes = r.Sizes.Select(s => (s.SizeCode, s.Quantity)).ToList(),
                    Total = r.Sizes.Sum(s => s.Quantity)
                }).ToList()
            }).ToList();
    }

    
    public Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption { FactoryId = f.FactoryId, FactoryCode = f.FactoryCode, FactoryName = f.FactoryName, Lines = f.Lines.Select(l => l.LineNo).ToList() })
            .ToListAsync();

    public async Task<List<PurchaseOrderOption>> GetPurchaseOrderOptionsAsync() =>
        await _db.PurchaseOrders.Include(p => p.Style).Include(p => p.StyleColor)
            .OrderByDescending(p => p.PurchaseOrderId)
            .Select(p => new PurchaseOrderOption
            {
                PurchaseOrderId = p.PurchaseOrderId,
                PONumber = p.PONumber,
                StyleCode = p.Style.StyleCode,
                ColorCode = p.StyleColor != null ? p.StyleColor.ColorCode : string.Empty
            }).ToListAsync();

    // Adds "how much of this PO has been sent so far" to every card, so a card shows the progress and not just the day's number.
    public async Task FillProgressAsync(List<LineInFactoryGroupViewModel> groups)
    {
        var ids = groups.SelectMany(g => g.Cards).Select(c => c.PurchaseOrderId).Distinct().ToList();
        if (ids.Count == 0) return;

        var totals = await _db.PurchaseOrders.Where(p => ids.Contains(p.PurchaseOrderId))
            .ToDictionaryAsync(p => p.PurchaseOrderId, p => p.Quantity);
        var sent = await _db.LineInRecordSizes
            .Where(s => ids.Contains(s.LineInRecord.PurchaseOrderId)
                && !s.LineInRecord.LineNo.Contains("POUCH") && !s.LineInRecord.LineNo.Contains("COMPONENT"))
            .GroupBy(s => s.LineInRecord.PurchaseOrderId)
            .Select(g => new { Id = g.Key, Total = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Total);

        // the forecast saved for the same factory / line / style / day, and the plan the cards on screen add up to
        var cards = groups.SelectMany(g => g.Cards).ToList();
        var minDay = cards.Min(c => c.RecordedDate.Date);
        var maxDay = cards.Max(c => c.RecordedDate.Date).AddDays(1);
        var forecasts = (await _db.ProductionForecasts.Where(f => f.RecordedDate >= minDay && f.RecordedDate < maxDay).ToListAsync())
            .GroupBy(f => (f.FactoryId, f.LineNo, f.StyleId, Day: f.RecordedDate.Date))
            .ToDictionary(g => g.Key, g => g.Sum(f => f.ForecastQty));
        var planByKey = cards.GroupBy(c => (c.FactoryId, c.LineNo, c.StyleId, Day: c.RecordedDate.Date))
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Total));

        foreach (var card in cards)
        {
            var key = (card.FactoryId, card.LineNo, card.StyleId, Day: card.RecordedDate.Date);
            if (forecasts.TryGetValue(key, out var fc) && fc > 0)
            {
                card.ForecastQty = fc;
                card.PlanForLine = planByKey[key];
            }
        }

        foreach (var card in groups.SelectMany(g => g.Cards))
        {
            card.PoTotal = totals.TryGetValue(card.PurchaseOrderId, out var t) ? t : 0;
            card.PoSent = sent.TryGetValue(card.PurchaseOrderId, out var s) ? s : 0;
        }
    }

    // A plan has no size split: its quantity is kept as a single row with this code.
    public const string TotalSizeCode = "ALL";

    public async Task<LineInContextDto> GetContextAsync(int purchaseOrderId, string lineNo, int? excludeRecordId, int? factoryId = null, DateTime? date = null)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Sizes).FirstOrDefaultAsync(p => p.PurchaseOrderId == purchaseOrderId);
        if (po is null) return new LineInContextDto();

        // Balance is based on ACTUAL usage (QC out), not on what was planned: a plan that never ran does not use up the PO.
        // A POUCH/COMPONENT line is counted on its own (like its card); a normal line leaves those out.
        var special = IsSpecialLine(lineNo);
        var actualUsed = await _db.HourlyProductions
            .Where(h => h.PurchaseOrderId == purchaseOrderId
                && (h.LineNo.Contains("POUCH") || h.LineNo.Contains("COMPONENT")) == special)
            .SumAsync(h => h.QCOut);

        var own = 0;
        if (excludeRecordId.HasValue)
            own = await _db.LineInRecordSizes
                .Where(s => s.LineInRecordId == excludeRecordId.Value && s.LineInRecord.PurchaseOrderId == purchaseOrderId)
                .SumAsync(s => s.Quantity);

        // WIP is the same as on the line's card: this factory / line / style on this day, plan minus QC out (all POs of the line)
        var wip = 0;
        if (factoryId.HasValue && date.HasValue)
        {
            var day = date.Value.Date;
            var planned = await _db.LineInRecordSizes
                .Where(s => s.LineInRecord.FactoryId == factoryId.Value && s.LineInRecord.LineNo == lineNo
                    && s.LineInRecord.StyleId == po.StyleId && s.LineInRecord.RecordedDate.Date == day)
                .SumAsync(s => s.Quantity);
            var done = await _db.HourlyProductions
                .Where(h => h.FactoryId == factoryId.Value && h.LineNo == lineNo && h.StyleId == po.StyleId && h.RecordedDate.Date == day)
                .SumAsync(h => h.QCOut);
            wip = Math.Max(0, planned - done);
        }

        return new LineInContextDto
        {
            LineWip = wip,
            IsSpecialLine = IsSpecialLine(lineNo),
            PoQty = po.Sizes.Count > 0 ? po.Sizes.Sum(s => s.FinalQty) : po.Quantity,
            UsedQty = actualUsed,
            PlannedQty = await _db.LineInRecordSizes
                .Where(s => s.LineInRecord.PurchaseOrderId == purchaseOrderId
                    && (s.LineInRecord.LineNo.Contains("POUCH") || s.LineInRecord.LineNo.Contains("COMPONENT")) == special)
                .SumAsync(s => s.Quantity),
            OwnQty = own
        };
    }

    // What is still not finished of a plan record: the day's plan for that factory / line / PO minus its QC-out,
    // never more than the record itself holds.
    public async Task<int> GetRemainingQtyAsync(LineInRecord record)
    {
        var day = record.RecordedDate.Date;
        var planned = await _db.LineInRecordSizes
            .Where(s => s.LineInRecord.FactoryId == record.FactoryId && s.LineInRecord.LineNo == record.LineNo
                && s.LineInRecord.PurchaseOrderId == record.PurchaseOrderId && s.LineInRecord.RecordedDate.Date == day)
            .SumAsync(s => s.Quantity);
        var done = await _db.HourlyProductions
            .Where(h => h.FactoryId == record.FactoryId && h.LineNo == record.LineNo
                && h.PurchaseOrderId == record.PurchaseOrderId && h.RecordedDate.Date == day)
            .SumAsync(h => h.QCOut);
        return Math.Max(0, Math.Min(record.Sizes.Sum(s => s.Quantity), planned - done));
    }

    public async Task<LineInSaveResult> SaveAsync(LineInRecordEntryViewModel model, string createdBy)
    {
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.PurchaseOrderId == model.PurchaseOrderId);
        if (po is null) return new LineInSaveResult { Success = false, Error = "Purchase order not found." };

        // "Move to next day": what is moved comes off the earlier record, so on the same PO it frees up that much balance
        LineInRecord? source = null;
        if (model.LineInRecordId == 0 && model.MoveFromRecordId is int srcId)
        {
            source = await _db.LineInRecords.Include(r => r.Sizes).FirstOrDefaultAsync(r => r.LineInRecordId == srcId);
            if (source is not null && source.PurchaseOrderId != model.PurchaseOrderId) source = null;
        }
        var freed = source is null || IsSpecialLine(source.LineNo) ? 0 : source.Sizes.Sum(s => s.Quantity);

        if (!IsSpecialLine(model.LineNo))
        {
            var context = await GetContextAsync(model.PurchaseOrderId, model.LineNo, model.LineInRecordId == 0 ? null : model.LineInRecordId);
            var available = context.PoQty - context.UsedQty;
            if (model.Qty > available)
                return new LineInSaveResult { Success = false, Error = $"Quantity {model.Qty} exceeds available PO balance of {available}." };
        }

        LineInRecord record;
        if (model.LineInRecordId == 0)
        {
            record = new LineInRecord();
            _db.LineInRecords.Add(record);
        }
        else
        {
            record = await _db.LineInRecords.Include(r => r.Sizes).FirstAsync(r => r.LineInRecordId == model.LineInRecordId);
            _db.LineInRecordSizes.RemoveRange(record.Sizes);
            record.Sizes.Clear();
        }

        record.PurchaseOrderId = model.PurchaseOrderId;
        record.StyleId = po.StyleId;
        record.FactoryId = model.FactoryId;
        record.LineNo = model.LineNo;
        record.ColorCode = (await _db.StyleColors.FindAsync(po.StyleColorId))?.ColorCode ?? string.Empty;
        record.RecordedDate = model.RecordedDate.Date;
        if (model.LineInRecordId == 0)
            record.CreatedBy = createdBy;

        record.Sizes.Add(new LineInRecordSize { SizeCode = TotalSizeCode, Quantity = model.Qty });

        // take the moved quantity off the earlier record; if nothing is left on it, the record goes
        if (source is not null)
        {
            var toTake = model.Qty;
            foreach (var old in source.Sizes.ToList())
            {
                var take = Math.Min(toTake, old.Quantity);
                old.Quantity -= take;
                toTake -= take;
            }
            var empty = source.Sizes.Where(s => s.Quantity <= 0).ToList();
            var allMoved = empty.Count == source.Sizes.Count;
            _db.LineInRecordSizes.RemoveRange(empty);
            if (allMoved) _db.LineInRecords.Remove(source);
        }

        await _db.SaveChangesAsync();
        return new LineInSaveResult { Success = true };
    }

    // Moves everything not finished (WIP = plan - QC out) of one day to the next production day, for every line at once.
    // Same rule as "Move to next day" on a single record: only the unfinished quantity moves, the finished part stays.
    public async Task<(int Lines, int Pieces, DateTime Target)> MoveWipToNextDayAsync(DateTime day, int? factoryId)
    {
        day = day.Date;
        var target = day.AddDays(1) > DateTime.Today ? day.AddDays(1) : DateTime.Today;

        var records = await _db.LineInRecords.Include(r => r.Sizes)
            .Where(r => r.RecordedDate.Date == day && (factoryId == null || r.FactoryId == factoryId))
            .ToListAsync();
        var done = (await _db.HourlyProductions.Where(h => h.RecordedDate.Date == day).ToListAsync())
            .GroupBy(h => (h.FactoryId, h.LineNo, h.PurchaseOrderId))
            .ToDictionary(g => g.Key, g => g.Sum(h => h.QCOut));

        int lines = 0, pieces = 0;
        foreach (var grp in records.GroupBy(r => (r.FactoryId, r.LineNo, r.PurchaseOrderId)))
        {
            var planned = grp.Sum(r => r.Sizes.Sum(s => s.Quantity));
            var wip = Math.Max(0, planned - (done.TryGetValue(grp.Key, out var d) ? d : 0));
            if (wip <= 0) continue;

            var first = grp.First();
            var moved = wip;
            // take it off the latest records first
            foreach (var rec in grp.OrderByDescending(r => r.LineInRecordId))
            {
                if (wip <= 0) break;
                foreach (var size in rec.Sizes.ToList())
                {
                    var take = Math.Min(wip, size.Quantity);
                    size.Quantity -= take;
                    wip -= take;
                }
                var empty = rec.Sizes.Where(s => s.Quantity <= 0).ToList();
                _db.LineInRecordSizes.RemoveRange(empty);
                if (empty.Count == rec.Sizes.Count) _db.LineInRecords.Remove(rec);
            }

            // add to the same line / PO on the next day if it is already planned there, otherwise start a new record
            var existing = await _db.LineInRecords.Include(r => r.Sizes).FirstOrDefaultAsync(r =>
                r.FactoryId == first.FactoryId && r.LineNo == first.LineNo && r.PurchaseOrderId == first.PurchaseOrderId && r.RecordedDate.Date == target);
            if (existing is not null)
            {
                var row = existing.Sizes.FirstOrDefault(s => s.SizeCode == TotalSizeCode);
                if (row is not null) row.Quantity += moved;
                else existing.Sizes.Add(new LineInRecordSize { SizeCode = TotalSizeCode, Quantity = moved });
            }
            else
            {
                _db.LineInRecords.Add(new LineInRecord
                {
                    PurchaseOrderId = first.PurchaseOrderId,
                    StyleId = first.StyleId,
                    FactoryId = first.FactoryId,
                    LineNo = first.LineNo,
                    ColorCode = first.ColorCode,
                    RecordedDate = target,
                    CreatedBy = first.CreatedBy,
                    Sizes = { new LineInRecordSize { SizeCode = TotalSizeCode, Quantity = moved } }
                });
            }
            lines++; pieces += moved;
        }

        if (pieces > 0) await _db.SaveChangesAsync();
        return (lines, pieces, target);
    }

    public async Task<LineInRecord?> GetForEditAsync(int id)
    {
        return await _db.LineInRecords
            .Include(r => r.Sizes)
            .FirstOrDefaultAsync(r => r.LineInRecordId == id);
    }

    public async Task<LineInSaveResult> DeleteAsync(int id)
    {
        var record = await _db.LineInRecords
            .Include(r => r.Sizes)
            .FirstOrDefaultAsync(r => r.LineInRecordId == id);

        if (record == null)
            return new LineInSaveResult { Success = false, Error = "Record not found." };

        _db.LineInRecordSizes.RemoveRange(record.Sizes);
        _db.LineInRecords.Remove(record);

        await _db.SaveChangesAsync();
        return new LineInSaveResult { Success = true };
    }
}