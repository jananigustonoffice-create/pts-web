using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

// Builds the Production screen: for each factory / line / style on a day, one card that holds the plan
// (Input Recorder), the forecast (Forecast) and the hourly counts (Line Recorder / Hourly Track).
public class ProductionBoardService
{
    private readonly AppDbContext _db;

    public ProductionBoardService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ProductionBoardViewModel> GetAsync(DateTime date)
    {
        var day = date.Date;

        var plans = await _db.LineInRecords
            .Include(r => r.Sizes).Include(r => r.PurchaseOrder).Include(r => r.Style).Include(r => r.Factory)
            .Where(r => r.RecordedDate.Date == day).ToListAsync();
        var forecasts = await _db.ProductionForecasts.Where(f => f.RecordedDate.Date == day).ToListAsync();
        var hourly = await _db.HourlyProductions.Where(h => h.RecordedDate.Date == day).ToListAsync();
        var orders = await _db.ManufacturingOrders.Where(m => m.Date.Date == day).ToListAsync();

        // how much of each PO has been planned so far (all days), for the progress line of each record
        var poIds = plans.Select(r => r.PurchaseOrderId).Distinct().ToList();
        var poTotals = await _db.PurchaseOrders.Where(p => poIds.Contains(p.PurchaseOrderId))
            .ToDictionaryAsync(p => p.PurchaseOrderId, p => p.Quantity);
        var poSent = await _db.LineInRecordSizes
            .Where(s => poIds.Contains(s.LineInRecord.PurchaseOrderId)
                && !s.LineInRecord.LineNo.Contains("POUCH") && !s.LineInRecord.LineNo.Contains("COMPONENT"))
            .GroupBy(s => s.LineInRecord.PurchaseOrderId)
            .Select(x => new { Id = x.Key, Total = x.Sum(s => s.Quantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Total);

        // forecast, target and hourly counts of a card (the same whether or not the line has a plan)
        void Fill(ProductionCardViewModel card)
        {
            var mo = orders.FirstOrDefault(m => m.FactoryId == card.FactoryId && m.LineNo == card.LineNo && m.StyleId == card.StyleId);
            if (mo is not null)
            {
                card.HasLineDetails = true;
                card.SewingSmv = mo.SewingQty;
                card.HelperSmv = mo.HelperQty;
                card.OtherSmv = mo.HeatQty;
                card.PresentMo = mo.MOQty;
                card.PresentHelper = mo.PresentHelper;
                card.LayoutMo = mo.LayMO;
                card.LayoutHelper = mo.LayHelper;
            }

            var fc = forecasts.Where(f => f.FactoryId == card.FactoryId && f.LineNo == card.LineNo && f.StyleId == card.StyleId).ToList();
            if (fc.Count > 0) card.ForecastQty = fc.Sum(f => f.ForecastQty);

            card.ExpectedPerHour = (int)HourlyProductionService.CalculateExpectedQty(card.ForecastQty ?? 0, card.WorkingHours);

            var mine = hourly.Where(h => h.FactoryId == card.FactoryId && h.LineNo == card.LineNo && h.StyleId == card.StyleId).ToList();
            var byHour = mine.GroupBy(h => h.Hour).ToDictionary(x => x.Key, x => (LineIn: x.Sum(h => h.LineIn), QC: x.Sum(h => h.QCOut)));
            var hoursCount = (int)Math.Ceiling(card.WorkingHours);
            if (hoursCount < 1) hoursCount = 10;
            hoursCount = Math.Max(hoursCount, byHour.Keys.DefaultIfEmpty(0).Max());

            for (var h = 1; h <= hoursCount; h++)
            {
                if (byHour.TryGetValue(h, out var v))
                {
                    var low = card.ExpectedPerHour > 0 && v.QC < card.ExpectedPerHour * 0.9;
                    card.Hours.Add(new ProductionHourCell(h, v.LineIn, v.QC, true, low));
                }
                else
                {
                    card.Hours.Add(new ProductionHourCell(h, 0, 0, false, false));
                }
            }
            card.TotalLineIn = byHour.Values.Sum(v => v.LineIn);
            card.TotalQCOut = byHour.Values.Sum(v => v.QC);
        }

        var cards = new List<ProductionCardViewModel>();
        foreach (var g in plans.GroupBy(r => (r.FactoryId, r.LineNo, r.StyleId)))
        {
            var first = g.First();
            var card = new ProductionCardViewModel
            {
                FactoryId = first.FactoryId,
                FactoryName = first.Factory.FactoryName,
                LineNo = first.LineNo,
                StyleId = first.StyleId,
                StyleCode = first.Style.StyleCode,
                WorkingHours = first.Factory.WorkingHours,
                PlanQty = g.Sum(r => r.Sizes.Sum(s => s.Quantity)),
                Colours = g.Select(r => r.ColorCode).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList(),
                Pos = g.Select(r => new ProductionPo(r.PurchaseOrderId, r.PurchaseOrder.PONumber)).Distinct().ToList()
            };

            card.Records = g.OrderBy(r => r.LineInRecordId).Select(r => new ProductionRecordViewModel
            {
                LineInRecordId = r.LineInRecordId,
                PONumber = r.PurchaseOrder.PONumber,
                ColorCode = r.ColorCode,
                Sizes = r.Sizes.OrderBy(s => SizeSorter.SortOrderFor(s.SizeCode)).Select(s => (s.SizeCode, s.Quantity)).ToList(),
                Total = r.Sizes.Sum(s => s.Quantity),
                PoTotal = poTotals.TryGetValue(r.PurchaseOrderId, out var pt) ? pt : 0,
                PoSent = poSent.TryGetValue(r.PurchaseOrderId, out var ps) ? ps : 0
            }).ToList();

            Fill(card);
            cards.Add(card);
        }

        // Hourly counts or a forecast saved for a line and style that has no plan record: they still get a card,
        // so nothing that was entered is hidden. The card asks for the plan to be added.
        var planKeys = cards.Select(c => (c.FactoryId, c.LineNo, c.StyleId)).ToHashSet();
        var extraKeys = hourly.Select(h => (h.FactoryId, h.LineNo, h.StyleId))
            .Concat(forecasts.Select(f => (f.FactoryId, f.LineNo, f.StyleId)))
            .Distinct().Where(k => !planKeys.Contains(k)).ToList();
        if (extraKeys.Count > 0)
        {
            var factories = await _db.Factories.ToDictionaryAsync(f => f.FactoryId);
            var styles = await _db.Styles.ToDictionaryAsync(s => s.StyleId, s => s.StyleCode);
            var hourlyPoIds = hourly.Select(h => h.PurchaseOrderId).Distinct().ToList();
            var poNumbers = await _db.PurchaseOrders.Where(p => hourlyPoIds.Contains(p.PurchaseOrderId))
                .ToDictionaryAsync(p => p.PurchaseOrderId, p => p.PONumber);

            foreach (var (factoryId, lineNo, styleId) in extraKeys)
            {
                if (!factories.TryGetValue(factoryId, out var factory)) continue;
                var rows = hourly.Where(h => h.FactoryId == factoryId && h.LineNo == lineNo && h.StyleId == styleId).ToList();
                var card = new ProductionCardViewModel
                {
                    FactoryId = factoryId,
                    FactoryName = factory.FactoryName,
                    LineNo = lineNo,
                    StyleId = styleId,
                    StyleCode = styles.TryGetValue(styleId, out var sc) ? sc : "",
                    WorkingHours = factory.WorkingHours,
                    NoPlan = true,
                    Colours = rows.Select(h => h.ColorCode).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList(),
                    Pos = rows.Select(h => h.PurchaseOrderId).Distinct()
                        .Select(id => new ProductionPo(id, poNumbers.TryGetValue(id, out var no) ? no : "")).ToList()
                };
                Fill(card);
                cards.Add(card);
            }
        }

        return new ProductionBoardViewModel
        {
            Date = day,
            Factories = cards.GroupBy(c => (c.FactoryId, c.FactoryName))
                .OrderBy(g => g.Key.FactoryName)
                .Select(g => new ProductionFactoryGroup
                {
                    FactoryId = g.Key.FactoryId,
                    FactoryName = g.Key.FactoryName,
                    Cards = g.OrderBy(c => c.LineNo, LineNoComparer.Instance).ThenBy(c => c.StyleCode).ToList()
                }).ToList()
        };
    }
}
