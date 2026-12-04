using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class HourlySaveResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}

public class HourlyProductionService
{
    private readonly AppDbContext _db;

    public HourlyProductionService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<HourlyProduction>> SearchAsync(DateTime? date, int? factoryId)
    {
        var query = _db.HourlyProductions.Include(h => h.Factory).Include(h => h.Style).Include(h => h.PurchaseOrder).AsQueryable();
        if (date.HasValue) query = query.Where(h => h.RecordedDate.Date == date.Value.Date);
        if (factoryId.HasValue) query = query.Where(h => h.FactoryId == factoryId.Value);
        return await query.OrderByDescending(h => h.RecordedDate).ThenBy(h => h.LineNo).ThenBy(h => h.Hour).Take(200).ToListAsync();
    }

    // ==========================================
    //  Input Recorder Lines Only
    // ==========================================
    public Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption
            {
                FactoryId = f.FactoryId,
                FactoryCode = f.FactoryCode,
                FactoryName = f.FactoryName,
                WorkingHours = f.WorkingHours,
                // 👇 LineInRecords (Distinct)
                Lines = _db.LineInRecords
                            .Where(r => r.FactoryId == f.FactoryId)
                            .Select(r => r.LineNo)
                            .Distinct()
                            .ToList()
            })
            .ToListAsync();
    // ==========================================

    public Task<List<DepartmentReasonOption>> GetReasonOptionsAsync() =>
        _db.DepartmentReasons.OrderBy(r => r.ReasonCode)
            .Select(r => new DepartmentReasonOption { ReasonCode = r.ReasonCode, Reason = r.Reason, Department = r.Department })
            .ToListAsync();

    public async Task<List<PurchaseOrderOption>> GetPurchaseOrdersForLineAsync(int factoryId, string lineNo, DateTime date) =>
        await _db.LineInRecords
            .Where(r => r.FactoryId == factoryId && r.LineNo == lineNo && r.RecordedDate.Date == date.Date)
            .Include(r => r.PurchaseOrder).Include(r => r.Style)
            .Select(r => new PurchaseOrderOption { PurchaseOrderId = r.PurchaseOrderId, PONumber = r.PurchaseOrder.PONumber, StyleCode = r.Style.StyleCode, ColorCode = r.ColorCode })
            .Distinct()
            .ToListAsync();

    // Expected hourly production = Forecast / Factory.WorkingHours, rounded
    public static decimal CalculateExpectedQty(decimal forecast, decimal workingHours) =>
        workingHours <= 0 ? 0 : Math.Round(forecast / workingHours, 0, MidpointRounding.ToEven);   // same as the old (int)Math.Round(forecast / workingHours)

    public async Task<HourlyContextDto> GetContextAsync(int factoryId, string lineNo, int hour, int purchaseOrderId, DateTime date)
    {
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.PurchaseOrderId == purchaseOrderId);
        var factory = await _db.Factories.FirstOrDefaultAsync(f => f.FactoryId == factoryId);

        var lineIn = await _db.LineInRecords.FirstOrDefaultAsync(r => r.FactoryId == factoryId && r.LineNo == lineNo
            && r.PurchaseOrderId == purchaseOrderId && r.RecordedDate.Date == date.Date);

        var forecast = po is null ? 0 : await _db.ProductionForecasts
            .Where(f => f.FactoryId == factoryId && f.LineNo == lineNo && f.StyleId == po.StyleId && f.RecordedDate.Date == date.Date)
            .Select(f => f.ForecastQty).FirstOrDefaultAsync();

        var existing = await _db.HourlyProductions.FirstOrDefaultAsync(h =>
            h.FactoryId == factoryId && h.LineNo == lineNo && h.Hour == hour && h.PurchaseOrderId == purchaseOrderId
            && h.RecordedDate.Date == date.Date);

        var expected = CalculateExpectedQty(forecast, factory?.WorkingHours ?? 0);

        return new HourlyContextDto
        {
            Exists = existing is not null,
            HourlyProductionId = existing?.HourlyProductionId ?? 0,
            Forecast = forecast,
            ExpectedQty = expected,
            LineIn = existing?.LineIn ?? 0,
            QCOut = existing?.QCOut ?? 0,
            Reason = existing?.Reason
        };
    }

    // Factory 
    public async Task<Factory?> GetFactoryAsync(int factoryId)
    {
        return await _db.Factories.FirstOrDefaultAsync(f => f.FactoryId == factoryId);
    }

    public async Task<HourlySaveResult> SaveAsync(HourlyEntryViewModel model, string enteredBy)
    {
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.PurchaseOrderId == model.PurchaseOrderId);
        if (po is null) return new HourlySaveResult { Success = false, Error = "Purchase order not found." };

        var factory = await _db.Factories.FirstOrDefaultAsync(f => f.FactoryId == model.FactoryId);
        var forecast = await _db.ProductionForecasts
            .Where(f => f.FactoryId == model.FactoryId && f.LineNo == model.LineNo && f.StyleId == po.StyleId && f.RecordedDate.Date == model.RecordedDate.Date)
            .Select(f => f.ForecastQty).FirstOrDefaultAsync();
        var expected = CalculateExpectedQty(forecast, factory?.WorkingHours ?? 0);

        // the reason is chosen from the Reasons master; a note can be added to it
        var masterReason = string.IsNullOrWhiteSpace(model.ReasonCode)
            ? null
            : _db.DepartmentReasons.FirstOrDefault(r => r.ReasonCode == model.ReasonCode)?.Reason;
        var note = model.CustomReason?.Trim();
        var reason = masterReason is null ? note : string.IsNullOrEmpty(note) ? masterReason : masterReason + " - " + note;

        var below = expected > 0 && model.QCOut < expected * 0.9m;
        var masterHasReasons = _db.DepartmentReasons.Any();
        if (below && (masterHasReasons ? masterReason is null : string.IsNullOrWhiteSpace(reason)))
            return new HourlySaveResult { Success = false, Error = $"QC-out ({model.QCOut}) is below the hourly target ({expected}). Please choose a reason." };

        var colorCode = po.StyleColorId.HasValue
            ? (await _db.StyleColors.FindAsync(po.StyleColorId.Value))?.ColorCode ?? string.Empty
            : string.Empty;

        HourlyProduction record;
        if (model.HourlyProductionId == 0)
        {
            record = new HourlyProduction
            {
                FactoryId = model.FactoryId,
                LineNo = model.LineNo,
                Hour = model.Hour,
                PurchaseOrderId = model.PurchaseOrderId,
                StyleId = po.StyleId,
                ColorCode = colorCode,
                RecordedDate = model.RecordedDate.Date
            };
            _db.HourlyProductions.Add(record);
        }
        else
        {
            record = await _db.HourlyProductions.FirstAsync(h => h.HourlyProductionId == model.HourlyProductionId);
        }

        record.LineIn = model.LineIn;
        record.QCOut = model.QCOut;
        record.Reason = reason;
        record.EnteredBy = enteredBy;

        await _db.SaveChangesAsync();
        return new HourlySaveResult { Success = true };
    }

    public async Task<HourlyBalanceViewModel> GetBalanceAsync(int? factoryId, int? hour)
    {
        var vm = new HourlyBalanceViewModel
        {
            FactoryId = factoryId,
            Hour = hour,
            FactoryOptions = await GetFactoryOptionsAsync()
        };

        if (factoryId.HasValue)
        {
            var factory = await _db.Factories.FirstOrDefaultAsync(f => f.FactoryId == factoryId.Value);
            if (factory is not null)
            {
                vm.WorkingHours = factory.WorkingHours;
                if (hour.HasValue)
                    vm.RemainingHours = factory.WorkingHours - hour.Value;
            }
        }
        return vm;
    }
}