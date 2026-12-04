using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class IERecordService
{
    private readonly AppDbContext _db;

    public IERecordService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<IERecord>> SearchAsync(DateTime? date, int? factoryId)
    {
        var query = _db.IERecords.Include(r => r.Factory).Include(r => r.Style).AsQueryable();
        if (date.HasValue) query = query.Where(r => r.RecordDate.Date == date.Value.Date);
        if (factoryId.HasValue) query = query.Where(r => r.FactoryId == factoryId.Value);
        return await query.OrderByDescending(r => r.RecordDate).Take(200).ToListAsync();
    }

    public Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption { FactoryId = f.FactoryId, FactoryCode = f.FactoryCode, FactoryName = f.FactoryName, Lines = f.Lines.Select(l => l.LineNo).ToList() })
            .ToListAsync();

    public Task<List<StyleCodeOption>> GetStyleOptionsAsync() =>
        _db.Styles.OrderBy(s => s.StyleCode).Select(s => new StyleCodeOption { StyleId = s.StyleId, StyleCode = s.StyleCode }).ToListAsync();

    public async Task SaveAsync(IERecordEntryViewModel model, string createdBy)
    {
        _db.IERecords.Add(new IERecord
        {
            FactoryId = model.FactoryId,
            LineNo = model.LineNo,
            StyleId = model.StyleId,
            Sewing = model.Sewing,
            Helper = model.Helper,
            Total = model.Sewing + model.Helper,
            CreatedBy = createdBy
        });
        await _db.SaveChangesAsync();
    }

    // Replaces the legacy SMVRecords.cs read-only report of recorded SMV/headcount values.
    public async Task<List<SmvRecordRowViewModel>> GetSmvRecordsAsync() =>
        await _db.IERecords.Include(r => r.Factory).Include(r => r.Style)
            .OrderByDescending(r => r.RecordDate)
            .Select(r => new SmvRecordRowViewModel
            {
                FactoryName = r.Factory.FactoryName,
                LineNo = r.LineNo,
                StyleCode = r.Style != null ? r.Style.StyleCode : string.Empty,
                Helper = r.Helper,
                Sewing = r.Sewing,
                Total = r.Total
            }).Take(500).ToListAsync();
}
