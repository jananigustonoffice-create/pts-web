using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class ManufacturingOrderService
{
    private readonly AppDbContext _db;

    public ManufacturingOrderService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<ManufacturingOrder>> SearchAsync(DateTime? date, int? factoryId)
    {
        var query = _db.ManufacturingOrders.Include(m => m.Factory).Include(m => m.Style).AsQueryable();
        if (date.HasValue) query = query.Where(m => m.Date.Date == date.Value.Date);
        if (factoryId.HasValue) query = query.Where(m => m.FactoryId == factoryId.Value);
        return await query.OrderByDescending(m => m.Date).ThenBy(m => m.LineNo).Take(200).ToListAsync();
    }

    // Read-only "today's plan" dashboard, tabbed by factory - replaces the legacy HourlyView.cs screen.
    public async Task<List<ForecastFactoryGroupViewModel>> GetTodayGroupedByFactoryAsync()
    {
        var today = DateTime.Today;
        var rows = await _db.ManufacturingOrders.Include(m => m.Factory).Include(m => m.Style)
            .Where(m => m.Date.Date == today)
            .OrderBy(m => m.Factory.FactoryName).ThenBy(m => m.LineNo)
            .ToListAsync();

        return rows.GroupBy(r => r.Factory.FactoryName)
            .Select(g => new ForecastFactoryGroupViewModel
            {
                FactoryName = g.Key,
                Rows = g.Select(r => new ForecastRowViewModel { StyleCode = r.Style.StyleCode, LineNo = r.LineNo, ForecastQty = r.Forecast }).ToList()
            }).ToList();
    }

    public async Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        await _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption
            {
                FactoryId = f.FactoryId,
                FactoryCode = f.FactoryCode,
                FactoryName = f.FactoryName,
                WorkingHours = f.WorkingHours,
                Lines = f.Lines.Select(l => l.LineNo).ToList()
            }).ToListAsync();

    public Task<List<StyleCodeOption>> GetStyleOptionsAsync() =>
        _db.Styles.OrderBy(s => s.StyleCode)
            .Select(s => new StyleCodeOption { StyleId = s.StyleId, StyleCode = s.StyleCode })
            .ToListAsync();

    public async Task<ManufacturingOrderContextDto> GetContextAsync(int factoryId, string lineNo, int styleId, DateTime date)
    {
        var existing = await _db.ManufacturingOrders.FirstOrDefaultAsync(m =>
            m.FactoryId == factoryId && m.LineNo == lineNo && m.StyleId == styleId && m.Date.Date == date.Date);

        if (existing is not null)
        {
            return new ManufacturingOrderContextDto
            {
                Exists = true,
                ManufacturingOrderId = existing.ManufacturingOrderId,
                Forecast = existing.Forecast,
                SMV = existing.SMV,
                MOQty = existing.MOQty,
                HelperQty = existing.HelperQty,
                PresentHelper = existing.PresentHelper,
                LayMO = existing.LayMO,
                LayHelper = existing.LayHelper,
                SewingQty = existing.SewingQty,
                HeatQty = existing.HeatQty
            };
        }

        var style = await _db.Styles.FirstOrDefaultAsync(s => s.StyleId == styleId);
        var forecast = await _db.ProductionForecasts.FirstOrDefaultAsync(f =>
            f.FactoryId == factoryId && f.LineNo == lineNo && f.StyleId == styleId && f.RecordedDate.Date == date.Date);

        return new ManufacturingOrderContextDto
        {
            Exists = false,
            Forecast = forecast?.ForecastQty ?? 0,
            SMV = style?.SewingQty ?? 0,
            SewingQty = style?.SewingQty ?? 0,
            HeatQty = style?.HeatQty ?? 0,
            MOQty = 0,
            HelperQty = style?.HelperQty ?? 0,
            PresentHelper = 0,
            LayMO = 0,
            LayHelper = 0
        };
    }

    public async Task SaveAsync(ManufacturingOrderEntryViewModel model)
    {
        var existing = await _db.ManufacturingOrders.FirstOrDefaultAsync(m =>
            m.FactoryId == model.FactoryId && m.LineNo == model.LineNo && m.StyleId == model.StyleId && m.Date.Date == model.Date.Date);

        if (existing is null)
        {
            existing = new ManufacturingOrder
            {
                FactoryId = model.FactoryId,
                LineNo = model.LineNo,
                StyleId = model.StyleId,
                Date = model.Date.Date
            };
            _db.ManufacturingOrders.Add(existing);
        }
        else
        {
            existing.ModifiedDate = DateTime.UtcNow;
        }

        existing.Forecast = model.Forecast;
        existing.SMV = model.SewingQty;                 // the old MOMaster stored the Sewing SMV in its SMV column
        existing.MOQty = model.MOQty;
        existing.HelperQty = model.HelperQty;
        existing.PresentHelper = model.PresentHelper;
        existing.LayMO = model.LayMO;
        existing.LayHelper = model.LayHelper;
        existing.SewingQty = model.SewingQty;
        existing.HeatQty = model.HeatQty;
        existing.TotalQty = model.SewingQty + model.HelperQty + model.HeatQty;   // Total SMV = Sewing + Helper + Other

        // like the old screen, the SMVs also become the style's standard (the defaults the next time)
        var style = await _db.Styles.FirstOrDefaultAsync(s => s.StyleId == model.StyleId);
        if (style is not null)
        {
            style.SewingQty = model.SewingQty;
            style.HelperQty = model.HelperQty;
            style.HeatQty = model.HeatQty;
            style.TotalQty = existing.TotalQty;
            style.ModifiedDate = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();
    }
}
