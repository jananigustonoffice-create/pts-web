using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Drawing;
using PTS.Web.Data;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    public Task<List<FactoryOption>> GetFactoryOptionsAsync() =>
        _db.Factories.Include(f => f.Lines).OrderBy(f => f.FactoryName)
            .Select(f => new FactoryOption { FactoryId = f.FactoryId, FactoryCode = f.FactoryCode, FactoryName = f.FactoryName, WorkingHours = f.WorkingHours, Lines = f.Lines.Select(l => l.LineNo).ToList() })
            .ToListAsync();

    public async Task<List<PurchaseOrderOption>> GetPurchaseOrdersWithDataAsync(int factoryId, string lineNo, DateTime date) =>
        await _db.HourlyProductions
            .Where(h => h.FactoryId == factoryId && h.LineNo == lineNo && h.RecordedDate.Date == date.Date)
            .Include(h => h.PurchaseOrder).Include(h => h.Style)
            .Select(h => new PurchaseOrderOption { PurchaseOrderId = h.PurchaseOrderId, PONumber = h.PurchaseOrder.PONumber, StyleCode = h.Style.StyleCode, ColorCode = h.ColorCode })
            .Distinct()
            .ToListAsync();

    public async Task<ReportPageViewModel> GetReportAsync(int factoryId, string lineNo, int purchaseOrderId, DateTime date)
    {
        var rows = await _db.HourlyProductions
            .Where(h => h.FactoryId == factoryId && h.LineNo == lineNo && h.PurchaseOrderId == purchaseOrderId && h.RecordedDate.Date == date.Date)
            .Include(h => h.Factory).Include(h => h.Style).Include(h => h.PurchaseOrder)
            .OrderBy(h => h.Hour)
            .ToListAsync();

        var vm = new ReportPageViewModel
        {
            Date = date,
            FactoryId = factoryId,
            LineNo = lineNo,
            PurchaseOrderId = purchaseOrderId,
            Rows = rows.Select(h => new ReportRowViewModel
            {
                Hour = h.Hour,
                LineIn = h.LineIn,
                QCOut = h.QCOut,
                Reason = h.Reason ?? string.Empty,
                EnteredBy = h.EnteredBy,
                RecordedDate = h.RecordedDate
            }).ToList()
        };

        var first = rows.FirstOrDefault();
        if (first is not null)
        {
            vm.FactoryName = first.Factory.FactoryName;
            vm.StyleCode = first.Style.StyleCode;
            vm.ColorCode = first.ColorCode;
        }

        return vm;
    }

    public byte[] ExportReportToExcel(ReportPageViewModel report)
    {
        using var package = new ExcelPackage();
        var sheet = package.Workbook.Worksheets.Add("Production Report");

        sheet.Cells[1, 1].Value = "Production Report";
        sheet.Cells[1, 1, 1, 5].Merge = true;
        sheet.Cells[1, 1].Style.Font.Bold = true;
        sheet.Cells[1, 1].Style.Font.Size = 14;

        sheet.Cells[2, 1].Value = $"Date: {report.Date:yyyy-MM-dd}   Factory: {report.FactoryName}   Line: {report.LineNo}   Style: {report.StyleCode}   Color: {report.ColorCode}";
        sheet.Cells[2, 1, 2, 5].Merge = true;

        var headerRow = 4;
        string[] headers = { "Hour", "Line Out", "QC Out", "Reason", "Entered By" };
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = sheet.Cells[headerRow, c + 1];
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Font.Color.SetColor(Color.White);
            cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(0, 120, 212));
        }

        var row = headerRow + 1;
        foreach (var r in report.Rows)
        {
            sheet.Cells[row, 1].Value = r.Hour;
            sheet.Cells[row, 2].Value = r.LineIn;
            sheet.Cells[row, 3].Value = r.QCOut;
            sheet.Cells[row, 4].Value = r.Reason;
            sheet.Cells[row, 5].Value = r.EnteredBy;
            row++;
        }

        sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        return package.GetAsByteArray();
    }

    // Today's per-line efficiency KPI dashboard, tabbed by factory - a simplified, correctness-focused
    // rebuild of the legacy Excel.cs dashboard. The legacy version's TTL/CPU-TTL/Grand-TTL grouping and
    // per-hour pivot columns were dropped in favor of one clear row per line plus a single totals row;
    // flagged to the business as a deliberate simplification, not a 1:1 port.
    public async Task<List<KpiFactoryGroupViewModel>> GetKpiDashboardAsync()
    {
        var today = DateTime.Today;

        var hourly = await _db.HourlyProductions
            .Where(h => h.RecordedDate.Date == today)
            .Include(h => h.Factory).Include(h => h.Style)
            .ToListAsync();

        var mos = await _db.ManufacturingOrders
            .Where(m => m.Date.Date == today)
            .Include(m => m.Factory).Include(m => m.Style)
            .ToListAsync();

        var groups = new List<KpiFactoryGroupViewModel>();

        foreach (var factoryGroup in hourly.GroupBy(h => h.Factory))
        {
            var factory = factoryGroup.Key;
            var rows = new List<KpiLineRowViewModel>();

            foreach (var lineGroup in factoryGroup.GroupBy(h => h.LineNo))
            {
                var lineNo = lineGroup.Key;
                var style = lineGroup.First().Style;
                var mo = mos.FirstOrDefault(m => m.FactoryId == factory.FactoryId && m.LineNo == lineNo);

                var lineOut = lineGroup.Sum(h => h.LineIn);
                var qcOut = lineGroup.Sum(h => h.QCOut);
                var forecast = mo?.Forecast ?? 0;
                var smv = mo?.SMV ?? style.TotalQty;
                var moQty = mo?.MOQty ?? 0;
                var helperQty = mo?.HelperQty ?? 0;

                var available = (moQty + helperQty) * factory.WorkingHours;
                var required = factory.CycleTime > 0 ? smv * forecast / factory.CycleTime : 0;
                var efficiency = available > 0 ? Math.Round(required / available * 100, 1) : 0;
                var ptp = forecast > 0 ? Math.Round(lineOut / forecast * 100, 1) : 0;

                rows.Add(new KpiLineRowViewModel
                {
                    LineNo = lineNo,
                    StyleCode = style.StyleCode,
                    SMV = smv,
                    MOQty = moQty,
                    HelperQty = helperQty,
                    Forecast = forecast,
                    LineOut = lineOut,
                    QCOut = qcOut,
                    AvailableCapacity = Math.Round(available, 2),
                    RequiredCapacity = Math.Round(required, 2),
                    EfficiencyPercent = efficiency,
                    PtpPercent = ptp,
                    Variance = lineOut - (int)forecast,
                    IsSpecialLine = LineInRecordService.IsSpecialLine(lineNo)
                });
            }

            rows = rows.OrderBy(r => r.IsSpecialLine).ThenBy(r => r.LineNo, LineNoComparer.Instance).ToList();

            if (rows.Any())
            {
                rows.Add(new KpiLineRowViewModel
                {
                    LineNo = "TOTAL",
                    LineOut = rows.Sum(r => r.LineOut),
                    QCOut = rows.Sum(r => r.QCOut),
                    Forecast = rows.Sum(r => r.Forecast),
                    AvailableCapacity = rows.Sum(r => r.AvailableCapacity),
                    RequiredCapacity = rows.Sum(r => r.RequiredCapacity),
                    EfficiencyPercent = rows.Sum(r => r.AvailableCapacity) > 0
                        ? Math.Round(rows.Sum(r => r.RequiredCapacity) / rows.Sum(r => r.AvailableCapacity) * 100, 1) : 0,
                    PtpPercent = rows.Sum(r => r.Forecast) > 0
                        ? Math.Round(rows.Sum(r => r.LineOut) / rows.Sum(r => r.Forecast) * 100, 1) : 0,
                    Variance = rows.Sum(r => r.Variance),
                    IsTotalRow = true
                });
            }

            groups.Add(new KpiFactoryGroupViewModel { FactoryName = factory.FactoryName, Rows = rows });
        }

        return groups.OrderBy(g => g.FactoryName).ToList();
    }

    public byte[] ExportKpiDashboardToExcel(List<KpiFactoryGroupViewModel> groups)
    {
        using var package = new ExcelPackage();
        foreach (var group in groups)
        {
            var sheet = package.Workbook.Worksheets.Add(group.FactoryName.Length > 31 ? group.FactoryName[..31] : group.FactoryName);
            string[] headers = { "Line", "Style", "SMV", "MO", "Helper", "Forecast", "Line Out", "QC Out", "AV.Hr", "FOC.Hr", "EFF%", "PTP%", "+/-" };
            for (var c = 0; c < headers.Length; c++)
            {
                var cell = sheet.Cells[1, c + 1];
                cell.Value = headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Font.Color.SetColor(Color.White);
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(0, 120, 212));
            }

            var row = 2;
            foreach (var r in group.Rows)
            {
                sheet.Cells[row, 1].Value = r.LineNo;
                sheet.Cells[row, 2].Value = r.StyleCode;
                sheet.Cells[row, 3].Value = r.SMV;
                sheet.Cells[row, 4].Value = r.MOQty;
                sheet.Cells[row, 5].Value = r.HelperQty;
                sheet.Cells[row, 6].Value = r.Forecast;
                sheet.Cells[row, 7].Value = r.LineOut;
                sheet.Cells[row, 8].Value = r.QCOut;
                sheet.Cells[row, 9].Value = r.AvailableCapacity;
                sheet.Cells[row, 10].Value = r.RequiredCapacity;
                sheet.Cells[row, 11].Value = r.EfficiencyPercent;
                sheet.Cells[row, 12].Value = r.PtpPercent;
                sheet.Cells[row, 13].Value = r.Variance;

                if (r.IsTotalRow)
                {
                    sheet.Cells[row, 1, row, 13].Style.Font.Bold = true;
                    sheet.Cells[row, 1, row, 13].Style.Fill.PatternType = ExcelFillStyle.Solid;
                    sheet.Cells[row, 1, row, 13].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(255, 249, 196));
                }
                else if (r.IsSpecialLine)
                {
                    sheet.Cells[row, 1, row, 13].Style.Fill.PatternType = ExcelFillStyle.Solid;
                    sheet.Cells[row, 1, row, 13].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(209, 231, 255));
                }
                row++;
            }
            sheet.Cells[sheet.Dimension?.Address ?? "A1"].AutoFitColumns();
        }

        if (package.Workbook.Worksheets.Count == 0)
            package.Workbook.Worksheets.Add("No data");

        return package.GetAsByteArray();
    }
}
