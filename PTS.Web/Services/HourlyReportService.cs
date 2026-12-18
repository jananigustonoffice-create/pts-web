using System.Drawing;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using PTS.Web.Data;

namespace PTS.Web.Services;

// One row of the hourly production sheet. Cells line up with HourlyReportTable.Columns; null = blank cell.
public class HourlyReportRow
{
    public string Kind { get; set; } = "data";          // data | ttl | pouch | grand  (ttl = "Line TTL", "CPU TTL"; grand = "Grand ttl")
    public object?[] Cells { get; set; } = Array.Empty<object?>();
}

public class HourlyReportTable
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public int WorkingHours { get; set; }
    public int CycleTime { get; set; } = 60;
    public List<string> Columns { get; set; } = new();
    public List<HourlyReportRow> Rows { get; set; } = new();
}

// The "Hourly Production" Excel of the old PTS program (Excel.cs), with the same columns, the same formulas and the
// same order, built from the web data:
//   old HourlyTracking -> HourlyProduction      old MOMaster -> ManufacturingOrder      old StyleMaster SMVs -> ManufacturingOrder (Style as fallback)
//   old Factory.CTime  -> Factory.CycleTime     old Forecast (MOMaster) -> the forecast typed on the card (ManufacturingOrder as fallback)
public class HourlyReportService
{
    private readonly AppDbContext _db;

    public HourlyReportService(AppDbContext db)
    {
        _db = db;
    }

    private sealed record Entry((string Line, string Style) Key, int StyleId, List<Models.HourlyProduction> Items);

    private sealed class LineAggregate
    {
        public decimal TotalFocHr, TotalErMin, TotalErMin1, TotalLineOut, TotalForecast;
        public decimal PresentMo, PresentHelper, AvHr, AllMin;
    }

    // SQL ROUND(x, 2) rounds halves away from zero; C# Math.Round(decimal, 2) (used in the old post-processing) rounds to even.
    private static decimal SqlRound(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    // SQL ROUND on a float rounds the exact binary value (7.56/8 = 0.94499999... -> 0.94); Math.Round(double) would give 0.95
    private static double SqlRound(double v) =>
        (double)Math.Round(decimal.Parse(v.ToString("G17", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), 2, MidpointRounding.AwayFromZero);

    // includeHelper = false: only the MO (machine operators) are counted, helpers are left out (the manual management report).
    public async Task<List<HourlyReportTable>> GetAsync(DateTime date, bool includeHelper = true)
    {
        var day = date.Date;
        var tables = new List<HourlyReportTable>();

        var hourly = await _db.HourlyProductions.Include(h => h.Style).Include(h => h.Factory)
            .Where(h => h.RecordedDate.Date == day).ToListAsync();
        var orders = await _db.ManufacturingOrders.Where(m => m.Date.Date == day).ToListAsync();
        var forecasts = await _db.ProductionForecasts.Where(f => f.RecordedDate.Date == day).ToListAsync();
        var styles = await _db.Styles.ToDictionaryAsync(s => s.StyleId);

        // a factory whose lines are planned (MO or forecast) but has no count yet is part of the report too:
        // its MO hours still count in the efficiency (a line that made nothing because of line feeding is not forgotten)
        var plannedIds = orders.Where(o => o.MOQty > 0).Select(o => o.FactoryId).Concat(forecasts.Where(f => f.ForecastQty > 0).Select(f => f.FactoryId)).Distinct()
            .Except(hourly.Select(h => h.FactoryId)).ToList();
        var plannedFactories = plannedIds.Count == 0 ? new List<Models.Factory>() : await _db.Factories.Where(f => plannedIds.Contains(f.FactoryId)).ToListAsync();

        var factoryGroups = hourly.GroupBy(h => h.Factory).Select(g => (Factory: g.Key, Rows: g.ToList()))
            .Concat(plannedFactories.Select(f => (Factory: f, Rows: new List<Models.HourlyProduction>())))
            .OrderBy(g => g.Factory.FactoryName, StringComparer.OrdinalIgnoreCase);

        foreach (var factoryGroup in factoryGroups)
        {
            var factory = factoryGroup.Factory;
            var workingHours = (int)factory.WorkingHours;                       // old: Convert.ToInt32(WorkingHours)
            var cTime = (int)factory.CycleTime;
            if (cTime <= 0) cTime = 60;                                         // old: default 60 when empty

            tables.Add(Build(factory.FactoryId, factory.FactoryName, workingHours, cTime, factoryGroup.Rows, orders, forecasts, styles, includeHelper));
        }
        return tables;
    }

    private HourlyReportTable Build(int factoryId, string factoryName, int workingHours, int cTime,
        List<Models.HourlyProduction> rowsOfFactory, List<Models.ManufacturingOrder> orders,
        List<Models.ProductionForecast> forecasts, Dictionary<int, Models.Style> styles, bool includeHelper)
    {
        // ---- the column list, in the order of the old query ----
        var cols = new List<string>
        {
            "Line", "Style", "SMV", "Sewing SMV", "Helper SMV", "MO", "S.Tack", "Layout MO", "Layout Helper", "Present MO", "Present Helper",
            "Tack", "Forecast", "FOC.Hr", "AV.Hr", "EFF", "LineActiveHours"
        };
        for (var h = 1; h <= workingHours; h++) cols.Add("Hour " + h);
        cols.AddRange(new[] { "LineOut", "QCOut", "PTP", "(+/-)", "Unknown", "NEXT HR PLAN", "ER min", "ALL min", "Eff%(LINE OUT)", "ER min1", "Eff%(QC OUT)", "Remarks" });
        int C(string name) => cols.IndexOf(name);
        int Hc(int h) => C("Hour " + h);

        // ---- one row per Line + Style (old: GROUP BY LineNo, StyleCode ... ORDER BY Line, Style) ----
        var rows = new List<object?[]>();
        var entries = rowsOfFactory
            .GroupBy(r => (Line: r.LineNo, Style: r.Style.StyleCode))
            .Select(g => new Entry(g.Key, g.First().StyleId, g.ToList())).ToList();

        // lines that are planned today (MO or forecast) but have no hourly count at all: line-feeding problem.
        // They get a row with zero output so their MO hours are part of the efficiency.
        var planned = orders.Where(o => o.FactoryId == factoryId && o.MOQty > 0).Select(o => (o.LineNo, o.StyleId))
            .Concat(forecasts.Where(f => f.FactoryId == factoryId && f.ForecastQty > 0).Select(f => (f.LineNo, f.StyleId)));
        foreach (var (pLine, pStyleId) in planned)
        {
            if (!styles.TryGetValue(pStyleId, out var pStyle) || string.IsNullOrWhiteSpace(pLine)) continue;
            if (entries.Any(e => string.Equals(e.Key.Line, pLine, StringComparison.OrdinalIgnoreCase) && e.StyleId == pStyleId)) continue;
            entries.Add(new Entry((pLine, pStyle.StyleCode), pStyleId, new List<Models.HourlyProduction>()));
        }

        var factoryActive = rowsOfFactory.Where(x => x.LineIn > 0 || x.QCOut > 0).Select(x => x.Hour).DefaultIfEmpty(0).Max();

        foreach (var g in entries.OrderBy(e => e.Key.Line, LineNoComparer.Instance).ThenBy(e => e.Key.Style, StringComparer.OrdinalIgnoreCase))
        {
            var order = orders.FirstOrDefault(o => o.FactoryId == factoryId && o.LineNo == g.Key.Line && o.StyleId == g.StyleId);
            styles.TryGetValue(g.StyleId, out var style);

            // StyleMaster values: the SMVs entered for this line today, else the style's standard
            var sewingQty = order is not null ? order.SewingQty : style?.SewingQty ?? 0;
            var heatQty = order is not null ? order.HeatQty : style?.HeatQty ?? 0;
            var helperSmv = order is not null ? order.HelperQty : style?.HelperQty ?? 0;
            var totalQty = order is not null
                ? (order.TotalQty != 0 ? order.TotalQty : order.SewingQty + order.HelperQty + order.HeatQty)
                : style?.TotalQty ?? 0;

            var mo = order?.MOQty ?? 0;
            var helper = includeHelper ? order?.PresentHelper ?? 0 : 0;
            var layMo = order?.LayMO ?? 0;
            var layHelper = order?.LayHelper ?? 0;
            var forecast = forecasts.Where(f => f.FactoryId == factoryId && f.LineNo == g.Key.Line && f.StyleId == g.StyleId)
                               .Select(f => (decimal?)f.ForecastQty).FirstOrDefault()
                           ?? order?.Forecast ?? 0;

            var lineIn = g.Items.Sum(x => (decimal)x.LineIn);
            var qcOut = g.Items.Sum(x => (decimal)x.QCOut);

            var cells = new object?[cols.Count];
            cells[C("Line")] = g.Key.Line;
            cells[C("Style")] = g.Key.Style;
            cells[C("SMV")] = totalQty;
            cells[C("Sewing SMV")] = sewingQty + heatQty;
            cells[C("Helper SMV")] = helperSmv;
            cells[C("MO")] = mo;
            cells[C("S.Tack")] = mo > 0 ? (decimal)SqlRound((double)(sewingQty + heatQty) / (double)mo) : 0m;
            cells[C("Layout MO")] = layMo;
            cells[C("Layout Helper")] = layHelper;
            cells[C("Present MO")] = mo;
            cells[C("Present Helper")] = helper;
            cells[C("Tack")] = mo + helper > 0 ? (decimal)SqlRound((double)totalQty / (double)(mo + helper)) : 0m;
            cells[C("Forecast")] = forecast;
            cells[C("FOC.Hr")] = forecast > 0 && totalQty > 0 ? SqlRound(totalQty * forecast / cTime) : 0m;
            cells[C("AV.Hr")] = SqlRound((mo + helper) * workingHours);
            cells[C("EFF")] = mo + helper > 0 && workingHours > 0
                ? SqlRound(totalQty * forecast / cTime / ((mo + helper) * workingHours) * 100) : 0m;

            // the hours this line has worked: the last hour with anything entered, over every style of the line
            var lineActive = rowsOfFactory.Where(x => x.LineNo == g.Key.Line && (x.LineIn > 0 || x.QCOut > 0))
                .Select(x => x.Hour).DefaultIfEmpty(0).Max();
            // a planned line with no output at all has been "open" as long as the factory: its MO hours are counted
            if (lineActive == 0 && mo + helper > 0) lineActive = factoryActive;
            cells[C("LineActiveHours")] = lineActive;

            for (var h = 1; h <= workingHours; h++)
                cells[Hc(h)] = g.Items.Where(x => x.Hour == h).Sum(x => (decimal)x.LineIn);

            cells[C("LineOut")] = lineIn;                                  // (the old report calls the summed line-in "LineOut")
            cells[C("QCOut")] = qcOut;
            cells[C("PTP")] = forecast > 0 ? lineIn * 100m / forecast : 0m;
            cells[C("(+/-)")] = lineIn - forecast;
            cells[C("Unknown")] = (lineIn - forecast) - ((lineIn - forecast) * 2);
            cells[C("NEXT HR PLAN")] = 0m;
            cells[C("ER min")] = totalQty * qcOut;
            cells[C("ALL min")] = 0m;
            cells[C("Eff%(LINE OUT)")] = 0m;
            cells[C("ER min1")] = totalQty * qcOut;
            cells[C("Eff%(QC OUT)")] = 0m;
            cells[C("Remarks")] = "";
            rows.Add(cells);
        }

        decimal D(object? v) => v is null ? 0m : Convert.ToDecimal(v);

        // ---- the line totals, counted once per line ----
        var lineSums = new Dictionary<string, LineAggregate>();
        foreach (var r in rows)
        {
            var lineNo = (string)r[C("Line")]!;
            if (!lineSums.TryGetValue(lineNo, out var agg))
            {
                var presentMo = D(r[C("Present MO")]);
                var presentHelper = D(r[C("Present Helper")]);
                var activeHours = Convert.ToInt32(r[C("LineActiveHours")]);
                lineSums[lineNo] = agg = new LineAggregate
                {
                    PresentMo = presentMo,
                    PresentHelper = presentHelper,
                    AvHr = D(r[C("AV.Hr")]),
                    AllMin = (presentMo + presentHelper) * activeHours * cTime
                };
            }
            agg.TotalFocHr += D(r[C("FOC.Hr")]);
            agg.TotalErMin += D(r[C("ER min")]);
            agg.TotalErMin1 += D(r[C("ER min1")]);
            agg.TotalLineOut += D(r[C("LineOut")]);
            agg.TotalForecast += D(r[C("Forecast")]);
        }

        // ---- apply the formulas to the rows ----
        var processed = new HashSet<string>();
        foreach (var r in rows)
        {
            var lineNo = (string)r[C("Line")]!;
            var agg = lineSums[lineNo];

            var balanceHours = 0;
            for (var h = 1; h <= workingHours; h++)
                if (D(r[Hc(h)]) == 0) balanceHours++;
            if (balanceHours > 0 && D(r[C("Unknown")]) != 0)
                r[C("NEXT HR PLAN")] = Math.Round(D(r[C("Unknown")]) / balanceHours, 2);

            if (processed.Add(lineNo))
            {
                r[C("ALL min")] = agg.AllMin;
                r[C("EFF")] = agg.AvHr > 0 ? Math.Round(agg.TotalFocHr / agg.AvHr * 100, 2) : 0m;
                if (agg.AllMin > 0)
                {
                    r[C("Eff%(LINE OUT)")] = Math.Round(agg.TotalErMin / agg.AllMin * 100, 2);
                    r[C("Eff%(QC OUT)")] = Math.Round(agg.TotalErMin1 / agg.AllMin * 100, 2);
                }
            }
            else
            {
                // the line's own numbers are shown on its first row only
                foreach (var name in new[] { "MO", "Present MO", "Present Helper", "Layout MO", "Layout Helper", "AV.Hr", "ALL min", "EFF", "Eff%(LINE OUT)", "Eff%(QC OUT)" })
                    r[C(name)] = null;
            }
        }

        // ---- TTL rows ----
        object?[] TotalRow(string label, IEnumerable<object?[]> source, bool pouchGroup)
        {
            var cells = new object?[cols.Count];
            cells[C("Line")] = label;
            decimal erMin = 0, erMin1 = 0, focHr = 0, allMin = 0, avHr = 0, lineOut = 0, forecast = 0, mo = 0, helper = 0;
            var counted = new HashSet<string>();
            var hourSums = new decimal[workingHours + 1];
            var any = false;

            foreach (var r in source)
            {
                any = true;
                erMin += D(r[C("ER min")]);
                erMin1 += D(r[C("ER min1")]);
                focHr += D(r[C("FOC.Hr")]);
                lineOut += D(r[C("LineOut")]);
                forecast += D(r[C("Forecast")]);

                var ln = (string)r[C("Line")]!;
                if (counted.Add(ln) && lineSums.TryGetValue(ln, out var agg))
                {
                    allMin += agg.AllMin;
                    avHr += agg.AvHr;
                    mo += agg.PresentMo;
                    helper += agg.PresentHelper;
                }
                for (var h = 1; h <= workingHours; h++) hourSums[h] += D(r[Hc(h)]);
            }

            if (any) for (var h = 1; h <= workingHours; h++) cells[Hc(h)] = hourSums[h];   // like the old sheet: no rows, no hour numbers
            cells[C("ER min")] = erMin;
            cells[C("ER min1")] = erMin1;
            cells[C("FOC.Hr")] = focHr;
            cells[C("ALL min")] = allMin;
            cells[C("AV.Hr")] = avHr;
            cells[C("LineOut")] = lineOut;
            cells[C("Forecast")] = forecast;
            cells[C("Present MO")] = mo;
            cells[C("Present Helper")] = helper;
            if (allMin > 0)
            {
                cells[C("Eff%(LINE OUT)")] = Math.Round(erMin / allMin * 100, 2);
                cells[C("Eff%(QC OUT)")] = Math.Round(erMin1 / allMin * 100, 2);
            }
            if (avHr > 0) cells[C("EFF")] = Math.Round(focHr / avHr * 100, 2);
            if (forecast > 0) cells[C("PTP")] = Math.Round(lineOut / forecast * 100, 2);
            cells[C("(+/-)")] = lineOut - forecast;
            return cells;
        }

        bool IsPouch(object?[] r) => ((string)r[C("Line")]!).StartsWith("POUCH", StringComparison.Ordinal);

        var linesTotal = TotalRow("Line TTL", rows.Where(r => !IsPouch(r)), false);
        var pouchTotal = TotalRow("CPU TTL", rows.Where(IsPouch), true);

        // grand total = lines + pouch
        var grand = new object?[cols.Count];
        grand[C("Line")] = "Grand ttl";
        decimal LT(string c) => D(linesTotal[C(c)]);
        decimal PT(string c) => D(pouchTotal[C(c)]);
        var gAllMin = LT("ALL min") + PT("ALL min");
        var gAvHr = LT("AV.Hr") + PT("AV.Hr");
        var gLineOut = LT("LineOut") + PT("LineOut");
        var gForecast = LT("Forecast") + PT("Forecast");
        grand[C("ER min")] = LT("ER min") + PT("ER min");
        grand[C("ER min1")] = LT("ER min1") + PT("ER min1");
        grand[C("FOC.Hr")] = LT("FOC.Hr") + PT("FOC.Hr");
        grand[C("ALL min")] = gAllMin;
        grand[C("AV.Hr")] = gAvHr;
        grand[C("LineOut")] = gLineOut;
        grand[C("Forecast")] = gForecast;
        grand[C("Present MO")] = LT("Present MO") + PT("Present MO");
        grand[C("Present Helper")] = LT("Present Helper") + PT("Present Helper");
        if (gAllMin > 0)
        {
            grand[C("Eff%(LINE OUT)")] = Math.Round((LT("ER min") + PT("ER min")) / gAllMin * 100, 2);
            grand[C("Eff%(QC OUT)")] = Math.Round((LT("ER min1") + PT("ER min1")) / gAllMin * 100, 2);
        }
        if (gAvHr > 0) grand[C("EFF")] = Math.Round((LT("FOC.Hr") + PT("FOC.Hr")) / gAvHr * 100, 2);
        if (gForecast > 0) grand[C("PTP")] = Math.Round(gLineOut / gForecast * 100, 2);
        grand[C("(+/-)")] = gLineOut - gForecast;
        for (var h = 1; h <= workingHours; h++) grand[Hc(h)] = D(linesTotal[Hc(h)]) + D(pouchTotal[Hc(h)]);

        // ---- the order of the sheet ----
        // regular lines grouped by the number after the "-" of the line name, then Line TTL, the POUCH lines, CPU TTL, Grand ttl
        static int ExtractNumber(string line)
        {
            if (string.IsNullOrEmpty(line)) return -1;
            var idx = line.IndexOf('-');
            if (idx >= 0 && idx < line.Length - 1)
            {
                var digits = new string(line[(idx + 1)..].Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out var n)) return n;
            }
            return -1;
        }

        var result = new HourlyReportTable { FactoryId = factoryId, FactoryName = factoryName, WorkingHours = workingHours, CycleTime = cTime, Columns = cols };
        foreach (var grp in rows.GroupBy(r => ExtractNumber((string)r[C("Line")]!)).OrderBy(g => g.Key))
            foreach (var r in grp.Where(r => !IsPouch(r)).OrderBy(r => (string)r[C("Line")]!, LineNoComparer.Instance))
                result.Rows.Add(new HourlyReportRow { Kind = "data", Cells = r });

        result.Rows.Add(new HourlyReportRow { Kind = "ttl", Cells = linesTotal });
        foreach (var r in rows.Where(IsPouch))
            result.Rows.Add(new HourlyReportRow { Kind = "pouch", Cells = r });
        result.Rows.Add(new HourlyReportRow { Kind = "ttl", Cells = pouchTotal });
        result.Rows.Add(new HourlyReportRow { Kind = "grand", Cells = grand });
        return result;
    }

    // ---- Excel: the same layout as the old "Download Excel" button ----
    public byte[] ToExcel(HourlyReportTable table, DateTime? date = null, bool includeHelper = true)
    {
        using var package = new ExcelPackage();
        var ws = package.Workbook.Worksheets.Add("Production Report");

        for (var c = 0; c < table.Columns.Count; c++)
        {
            var cell = ws.Cells[1, c + 1];
            cell.Value = table.Columns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
            cell.Style.Fill.BackgroundColor.SetColor(Color.DarkBlue);
            cell.Style.Font.Color.SetColor(Color.White);
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            for (var c = 0; c < table.Columns.Count; c++)
            {
                var v = row.Cells[c];
                if (v is null) continue;
                ws.Cells[r + 2, c + 1].Value = v is decimal d ? (double)d : v;
            }

            var line = row.Cells[0]?.ToString() ?? "";
            using var range = ws.Cells[r + 2, 1, r + 2, table.Columns.Count];
            if (line.Contains("TTL", StringComparison.Ordinal))              // "Line TTL", "CPU TTL"  ("Grand ttl" is not coloured, as in the old file)
            {
                range.Style.Fill.PatternType = ExcelFillStyle.Solid;
                range.Style.Fill.BackgroundColor.SetColor(Color.Yellow);
                range.Style.Font.Bold = true;
            }
            else if (line.StartsWith("POUCH", StringComparison.Ordinal))
            {
                range.Style.Fill.PatternType = ExcelFillStyle.Solid;
                range.Style.Fill.BackgroundColor.SetColor(Color.LightBlue);
            }
        }

        WriteFormulas(ws, table);
        ws.Cells[ws.Dimension.Address].AutoFitColumns();
        AddSummarySheet(package, table, date, includeHelper);
        package.Workbook.CalcMode = ExcelCalcMode.Automatic;
        try { package.Workbook.Calculate(); } catch { /* Excel works the formulas out when the file is opened */ }
        return package.GetAsByteArray();
    }

    // The calculated columns are real Excel formulas, so a number typed into the sheet (forecast, an hour, MO...) updates the rest.
    // Values written above stay for the typed-in inputs (SMV, MO, helper, forecast, hours); only what the old sheet calculated is a formula.
    private static void WriteFormulas(ExcelWorksheet ws, HourlyReportTable table)
    {
        var cols = table.Columns;
        string L(string name) => OfficeOpenXml.ExcelCellBase.GetAddressCol(cols.IndexOf(name) + 1);
        var hasHours = table.WorkingHours > 0;
        var firstHour = hasHours ? L("Hour 1") : null;
        var lastHour = hasHours ? L("Hour " + table.WorkingHours) : null;
        var ct = table.CycleTime.ToString(System.Globalization.CultureInfo.InvariantCulture);

        void Set(int row, string col, string formula) => ws.Cells[L(col) + row].Formula = formula;
        bool Has(HourlyReportRow rw, string col) => rw.Cells[cols.IndexOf(col)] is not null;

        // sheet rows: header is row 1, table.Rows[i] is row i + 2
        int lineTtlIdx = table.Rows.FindIndex(x => x.Kind == "ttl");
        int cpuTtlIdx = table.Rows.FindLastIndex(x => x.Kind == "ttl");
        int grandIdx = table.Rows.FindIndex(x => x.Kind == "grand");
        int dataFirst = 2, dataLast = lineTtlIdx + 1;                         // rows above the Line TTL row
        int pouchFirst = lineTtlIdx + 3, pouchLast = cpuTtlIdx + 1;           // rows between Line TTL and CPU TTL

        for (var i = 0; i < table.Rows.Count; i++)
        {
            var rw = table.Rows[i];
            var R = i + 2;
            if (rw.Kind is "data" or "pouch")
            {
                if (hasHours) Set(R, "LineOut", $"SUM({firstHour}{R}:{lastHour}{R})");
                Set(R, "PTP", $"IF({L("Forecast")}{R}>0,{L("LineOut")}{R}*100/{L("Forecast")}{R},0)");
                Set(R, "(+/-)", $"{L("LineOut")}{R}-{L("Forecast")}{R}");
                Set(R, "Unknown", $"-({L("(+/-)")}{R})");
                if (hasHours)
                    Set(R, "NEXT HR PLAN", $"IF(AND(COUNTIF({firstHour}{R}:{lastHour}{R},0)>0,{L("Unknown")}{R}<>0),ROUND({L("Unknown")}{R}/COUNTIF({firstHour}{R}:{lastHour}{R},0),2),0)");
                Set(R, "FOC.Hr", $"IF(AND({L("Forecast")}{R}>0,{L("SMV")}{R}>0),ROUND({L("SMV")}{R}*{L("Forecast")}{R}/{ct},2),0)");
                Set(R, "ER min", $"{L("SMV")}{R}*{L("QCOut")}{R}");
                Set(R, "ER min1", $"{L("SMV")}{R}*{L("QCOut")}{R}");

                // a line's own numbers are on its first row: they add up every style of the line (same Line name)
                var lineRange = $"${L("Line")}$2:${L("Line")}${table.Rows.Count + 1}";
                // MO / helper sit on a line's first row only: the other rows of the line take them from the line's rows
                string First(string col) => $"SUMPRODUCT(MAX(({lineRange}={L("Line")}{R})*${L(col)}$2:${L(col)}${table.Rows.Count + 1}))";
                // (when the sheet cannot show where a style row's own MO came from, the number stays a value instead)
                decimal Num(string col, HourlyReportRow x) => x.Cells[cols.IndexOf(col)] is null ? 0m : Convert.ToDecimal(x.Cells[cols.IndexOf(col)]);
                var sameLine = table.Rows.Where(x => x.Kind is "data" or "pouch" && Equals(x.Cells[0], rw.Cells[0])).ToList();
                var lineMo = sameLine.Max(x => Num("MO", x));
                var lineOps = sameLine.Max(x => Num("Present MO", x)) + sameLine.Max(x => Num("Present Helper", x));
                var predS = lineMo > 0 ? Math.Round(Num("Sewing SMV", rw) / lineMo, 2) : 0m;
                var predT = lineOps > 0 ? Math.Round(Num("SMV", rw) / lineOps, 2) : 0m;
                if (Math.Abs(predS - Num("S.Tack", rw)) <= 0.011m)
                    Set(R, "S.Tack", $"IF({First("MO")}>0,ROUND({L("Sewing SMV")}{R}/{First("MO")},2),0)");
                if (Math.Abs(predT - Num("Tack", rw)) <= 0.011m)
                    Set(R, "Tack", $"IF({First("Present MO")}+{First("Present Helper")}>0,ROUND({L("SMV")}{R}/({First("Present MO")}+{First("Present Helper")}),2),0)");
                if (Has(rw, "Present MO")) Set(R, "Present MO", $"{L("MO")}{R}");
                if (Has(rw, "AV.Hr")) Set(R, "AV.Hr", $"ROUND(({L("Present MO")}{R}+{L("Present Helper")}{R})*{table.WorkingHours},2)");
                if (Has(rw, "ALL min")) Set(R, "ALL min", $"({L("Present MO")}{R}+{L("Present Helper")}{R})*{L("LineActiveHours")}{R}*{ct}");
                if (Has(rw, "EFF"))
                    Set(R, "EFF", $"IF({L("AV.Hr")}{R}>0,ROUND(SUMIF({lineRange},{L("Line")}{R},${L("FOC.Hr")}$2:${L("FOC.Hr")}${table.Rows.Count + 1})/{L("AV.Hr")}{R}*100,2),0)");
                if (Has(rw, "Eff%(LINE OUT)"))
                    Set(R, "Eff%(LINE OUT)", $"IF({L("ALL min")}{R}>0,ROUND(SUMIF({lineRange},{L("Line")}{R},${L("ER min")}$2:${L("ER min")}${table.Rows.Count + 1})/{L("ALL min")}{R}*100,2),0)");
                if (Has(rw, "Eff%(QC OUT)"))
                    Set(R, "Eff%(QC OUT)", $"IF({L("ALL min")}{R}>0,ROUND(SUMIF({lineRange},{L("Line")}{R},${L("ER min1")}$2:${L("ER min1")}${table.Rows.Count + 1})/{L("ALL min")}{R}*100,2),0)");
            }
            else if (rw.Kind is "ttl" or "grand")
            {
                string[] sumCols = { "ER min", "ER min1", "FOC.Hr", "ALL min", "AV.Hr", "LineOut", "Forecast", "Present MO", "Present Helper" };
                var allCols = sumCols.Concat(Enumerable.Range(1, table.WorkingHours).Select(h => "Hour " + h)).ToList();
                if (rw.Kind == "grand")
                {
                    foreach (var c in allCols)
                        if (rw.Cells[cols.IndexOf(c)] is not null)
                            Set(R, c, $"{L(c)}{lineTtlIdx + 2}+{L(c)}{cpuTtlIdx + 2}");
                }
                else
                {
                    var (a, b) = i == lineTtlIdx ? (dataFirst, dataLast) : (pouchFirst, pouchLast);
                    if (b >= a)
                        foreach (var c in allCols)
                            if (rw.Cells[cols.IndexOf(c)] is not null) Set(R, c, $"SUM({L(c)}{a}:{L(c)}{b})");
                }
                if (Has(rw, "Eff%(LINE OUT)")) Set(R, "Eff%(LINE OUT)", $"IF({L("ALL min")}{R}>0,ROUND({L("ER min")}{R}/{L("ALL min")}{R}*100,2),0)");
                if (Has(rw, "Eff%(QC OUT)")) Set(R, "Eff%(QC OUT)", $"IF({L("ALL min")}{R}>0,ROUND({L("ER min1")}{R}/{L("ALL min")}{R}*100,2),0)");
                if (Has(rw, "EFF")) Set(R, "EFF", $"IF({L("AV.Hr")}{R}>0,ROUND({L("FOC.Hr")}{R}/{L("AV.Hr")}{R}*100,2),0)");
                if (Has(rw, "PTP")) Set(R, "PTP", $"IF({L("Forecast")}{R}>0,ROUND({L("LineOut")}{R}/{L("Forecast")}{R}*100,2),0)");
                Set(R, "(+/-)", $"{L("LineOut")}{R}-{L("Forecast")}{R}");
            }
        }
    }

    // Sheet 2: a management summary of the same numbers (nothing is calculated again: it reads the rows above).
    private static void AddSummarySheet(ExcelPackage package, HourlyReportTable table, DateTime? date, bool includeHelper)
    {
        var ws = package.Workbook.Worksheets.Add("Summary");
        int C(string n) => table.Columns.IndexOf(n);
        decimal D(HourlyReportRow r, string n) => r.Cells[C(n)] is null ? 0m : Convert.ToDecimal(r.Cells[C(n)]);

        void Head(int row, int col, string text, Color back)
        {
            var c = ws.Cells[row, col];
            c.Value = text; c.Style.Font.Bold = true; c.Style.Font.Color.SetColor(Color.White);
            c.Style.Fill.PatternType = ExcelFillStyle.Solid; c.Style.Fill.BackgroundColor.SetColor(back);
        }

        ws.Cells[1, 1].Value = "Production summary - " + table.FactoryName;
        ws.Cells[1, 1].Style.Font.Size = 16; ws.Cells[1, 1].Style.Font.Bold = true;
        ws.Cells[2, 1].Value = "Date"; ws.Cells[2, 2].Value = (date ?? DateTime.Today).ToString("yyyy-MM-dd");
        ws.Cells[3, 1].Value = "Working hours"; ws.Cells[3, 2].Value = table.WorkingHours;
        ws.Cells[4, 1].Value = "Operators counted"; ws.Cells[4, 2].Value = includeHelper ? "MO + helper" : "MO only (helpers left out)";

        var grand = table.Rows.FirstOrDefault(r => r.Kind == "grand");
        var dataRows = table.Rows.Where(r => r.Kind is "data" or "pouch").ToList();
        var r0 = 6;
        Head(r0, 1, "Factory totals", Color.DarkBlue); Head(r0, 2, "Value", Color.DarkBlue);
        if (grand is not null)
        {
            var qcTotal = dataRows.Sum(r => D(r, "QCOut"));
            var kv = new (string, double)[]
            {
                ("Forecast", (double)D(grand, "Forecast")), ("Line out", (double)D(grand, "LineOut")), ("QC out", (double)qcTotal),
                ("Achieved (PTP) %", (double)D(grand, "PTP")), ("Difference (+/-)", (double)D(grand, "(+/-)")),
                ("FOC.Hr", (double)D(grand, "FOC.Hr")), ("AV.Hr", (double)D(grand, "AV.Hr")), ("EFF %", (double)D(grand, "EFF")),
                ("Eff% (line out)", (double)D(grand, "Eff%(LINE OUT)")), ("Eff% (QC out)", (double)D(grand, "Eff%(QC OUT)")),
                ("Present MO", (double)D(grand, "Present MO")), ("Present helper", (double)D(grand, "Present Helper"))
            };
            for (var i = 0; i < kv.Length; i++) { ws.Cells[r0 + 1 + i, 1].Value = kv[i].Item1; ws.Cells[r0 + 1 + i, 2].Value = kv[i].Item2; }
            r0 += kv.Length + 2;
        }

        var cols = new[] { "Line", "Style", "Forecast", "Line out", "QC out", "PTP %", "(+/-)", "MO", "Helper", "EFF %", "Eff% (line out)", "Eff% (QC out)", "Active hours" };
        for (var i = 0; i < cols.Length; i++) Head(r0, i + 1, cols[i], Color.DarkBlue);
        var rr = r0 + 1;
        foreach (var r in dataRows)
        {
            var first = r.Cells[C("Present MO")] is not null;      // a line's own numbers sit on its first row
            object?[] vals =
            {
                r.Cells[C("Line")], r.Cells[C("Style")], (double)D(r, "Forecast"), (double)D(r, "LineOut"), (double)D(r, "QCOut"),
                Math.Round((double)D(r, "PTP"), 2), (double)D(r, "(+/-)"),
                first ? (double)D(r, "Present MO") : null, first ? (double)D(r, "Present Helper") : null,
                first ? (double)D(r, "EFF") : null, first ? (double)D(r, "Eff%(LINE OUT)") : null, first ? (double)D(r, "Eff%(QC OUT)") : null,
                first ? (double)D(r, "LineActiveHours") : null
            };
            for (var i = 0; i < vals.Length; i++) if (vals[i] is not null) ws.Cells[rr, i + 1].Value = vals[i];
            rr++;
        }

        // hour by hour (all lines)
        if (grand is not null && table.WorkingHours > 0)
        {
            rr += 1;
            Head(rr, 1, "Hour", Color.DarkGreen); Head(rr, 2, "Line out", Color.DarkGreen);
            for (var h = 1; h <= table.WorkingHours; h++) { ws.Cells[rr + h, 1].Value = "Hour " + h; ws.Cells[rr + h, 2].Value = (double)D(grand, "Hour " + h); }
        }
        ws.Cells[ws.Dimension.Address].AutoFitColumns();
    }
}
