using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class ForecastService
{
    private readonly AppDbContext _db;

    public ForecastService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<ForecastFactoryGroupViewModel>> GetByDateAsync(DateTime date)
    {
        var rows = await _db.ProductionForecasts
            .Include(f => f.Factory)
            .Include(f => f.Style)
            .Where(f => f.RecordedDate.Date == date.Date)
            .OrderBy(f => f.Factory.FactoryName).ThenBy(f => f.StyleId).ThenBy(f => f.LineNo)
            .ToListAsync();

        return rows.GroupBy(r => r.Factory.FactoryName)
            .Select(g => new ForecastFactoryGroupViewModel
            {
                FactoryName = g.Key,
                Rows = g.Select(r => new ForecastRowViewModel
                {
                    StyleCode = r.Style.StyleCode,
                    LineNo = r.LineNo,
                    ForecastQty = r.ForecastQty
                }).ToList()
            }).ToList();
    }

    // The day's forecast sheet, made from the Input Recorder plan: every factory / line / style that has a line-in record
    // on that day gets a row, so nobody picks the line and style again. A forecast already saved for a row (or added
    // by hand earlier) is shown too. The user only types the forecast quantity.
    public async Task<List<ForecastFactoryGroupViewModel>> GetPlanAsync(DateTime date)
    {
        var day = date.Date;

        var records = await _db.LineInRecords.Include(r => r.Sizes)
            .Where(r => r.RecordedDate.Date == day).ToListAsync();
        var forecasts = await _db.ProductionForecasts.Where(f => f.RecordedDate.Date == day).ToListAsync();

        var rows = new Dictionary<(int Factory, string Line, int Style), ForecastRowViewModel>();

        foreach (var r in records)
        {
            var key = (r.FactoryId, r.LineNo, r.StyleId);
            if (!rows.TryGetValue(key, out var row))
                rows[key] = row = new ForecastRowViewModel { FactoryId = r.FactoryId, StyleId = r.StyleId, LineNo = r.LineNo };
            row.PlanQty += r.Sizes.Sum(s => s.Quantity);
        }
        foreach (var f in forecasts)
        {
            var key = (f.FactoryId, f.LineNo, f.StyleId);
            if (!rows.TryGetValue(key, out var row))
                rows[key] = row = new ForecastRowViewModel { FactoryId = f.FactoryId, StyleId = f.StyleId, LineNo = f.LineNo };
            row.ForecastQty = f.ForecastQty;
            row.HasForecast = true;
        }

        var factories = await _db.Factories.ToDictionaryAsync(f => f.FactoryId, f => f.FactoryName);
        var styles = await _db.Styles.ToDictionaryAsync(s => s.StyleId, s => s.StyleCode);
        foreach (var row in rows.Values)
            row.StyleCode = styles.TryGetValue(row.StyleId, out var sc) ? sc : "";

        return rows.Values
            .GroupBy(r => r.FactoryId)
            .Select(g => new ForecastFactoryGroupViewModel
            {
                FactoryId = g.Key,
                FactoryName = factories.TryGetValue(g.Key, out var name) ? name : "Factory " + g.Key,
                Rows = g.OrderBy(r => r.LineNo, LineNoComparer.Instance).ThenBy(r => r.StyleCode).ToList()
            })
            .OrderBy(g => g.FactoryName)
            .ToList();
    }

    // Saves the quantities typed on the Forecast screen. A filled box is saved, an emptied box removes that forecast.
    // onlyFactoryId: a user who belongs to a factory can only change that factory's forecast.
    public async Task<(int Changed, List<string> Errors)> SaveDayAsync(DateTime date, List<ForecastSaveRow> rows, string createdBy, int? onlyFactoryId)
    {
        var day = date.Date;
        var existing = await _db.ProductionForecasts.Where(f => f.RecordedDate.Date == day).ToListAsync();
        var changed = 0;
        var errors = new List<string>();

        // the plan already recorded for each line and style that day: a forecast cannot be more than it
        var plan = (await _db.LineInRecords.Include(r => r.Sizes).Where(r => r.RecordedDate.Date == day).ToListAsync())
            .GroupBy(r => (r.FactoryId, r.LineNo, r.StyleId))
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Sizes.Sum(s => s.Quantity)));
        var styleCodes = await _db.Styles.ToDictionaryAsync(s => s.StyleId, s => s.StyleCode);

        foreach (var row in rows)
        {
            if (onlyFactoryId.HasValue && row.FactoryId != onlyFactoryId.Value) continue;

            var current = existing.FirstOrDefault(f => f.FactoryId == row.FactoryId && f.LineNo == row.LineNo && f.StyleId == row.StyleId);
            var qty = row.Qty ?? 0;

            plan.TryGetValue((row.FactoryId, row.LineNo, row.StyleId), out var planned);
            if (qty > planned)
            {
                errors.Add($"Line {row.LineNo}, style {(styleCodes.TryGetValue(row.StyleId, out var sc) ? sc : "")}: forecast {qty:N0} is more than the plan {planned:N0}, so it was not saved.");
                continue;
            }

            if (qty <= 0)
            {
                if (current is not null) { _db.ProductionForecasts.Remove(current); changed++; }
                continue;
            }

            if (current is null)
            {
                _db.ProductionForecasts.Add(new ProductionForecast
                {
                    FactoryId = row.FactoryId, LineNo = row.LineNo, StyleId = row.StyleId,
                    RecordedDate = day, ForecastQty = qty, CreatedBy = createdBy
                });
                changed++;
            }
            else if (current.ForecastQty != qty)
            {
                current.ForecastQty = qty;
                current.ModifiedDate = DateTime.UtcNow;
                changed++;
            }
        }

        await _db.SaveChangesAsync();
        return (changed, errors);
    }

    public Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption
            {
                FactoryId = f.FactoryId,
                FactoryCode = f.FactoryCode,
                FactoryName = f.FactoryName,
                Lines = f.Lines.Select(l => l.LineNo).ToList()
            }).ToListAsync();

    public Task<List<StyleCodeOption>> GetStyleOptionsAsync() =>
        _db.Styles.OrderBy(s => s.StyleCode)
            .Select(s => new StyleCodeOption { StyleId = s.StyleId, StyleCode = s.StyleCode })
            .ToListAsync();

    public async Task SaveAsync(ForecastEntryViewModel model, string createdBy)
    {
        var existing = await _db.ProductionForecasts.FirstOrDefaultAsync(f =>
            f.FactoryId == model.FactoryId && f.LineNo == model.LineNo && f.StyleId == model.StyleId
            && f.RecordedDate.Date == model.RecordedDate.Date);

        if (existing is null)
        {
            _db.ProductionForecasts.Add(new ProductionForecast
            {
                FactoryId = model.FactoryId,
                LineNo = model.LineNo,
                StyleId = model.StyleId,
                RecordedDate = model.RecordedDate.Date,
                ForecastQty = model.ForecastQty,
                CreatedBy = createdBy
            });
        }
        else
        {
            existing.ForecastQty = model.ForecastQty;
            existing.ModifiedDate = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();
    }
}
