using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using PTS.Web.Data;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

// The management dashboard. Every number comes from the same sources as the Hourly Tracking report
// (HourlyReportService = the old Excel formulas) and the Input Recorder board (plan).
public class DashboardService
{
    private readonly AppDbContext _db;
    private readonly HourlyReportService _report;
    private readonly ProductionBoardService _board;

    public DashboardService(AppDbContext db, HourlyReportService report, ProductionBoardService board)
    {
        _db = db;
        _report = report;
        _board = board;
    }

    private static string StatusOf(decimal pace, bool hasExpectation) =>
        !hasExpectation ? "idle" : pace >= 95 ? "good" : pace >= 80 ? "watch" : "bad";

    public Task<DashboardViewModel> GetAsync(DateTime date, int? factoryId = null) => GetDayAsync(date, factoryId, true, false);

    private async Task<DashboardViewModel> GetDayAsync(DateTime date, int? factoryId, bool withTrend, bool strict)
    {
        var day = date.Date;
        var vm = new DashboardViewModel
        {
            Date = day, From = day, To = day,
            FactoryCount = await _db.Factories.CountAsync(),
            CustomerCount = await _db.Customers.CountAsync(),
            StyleCount = await _db.Styles.CountAsync(),
            OpenPurchaseOrderCount = await _db.PurchaseOrders.CountAsync()
        };

        var tables = await _report.GetAsync(day);
        var board = await _board.GetAsync(day);

        vm.FactoryTabs = tables.Select(t => (t.FactoryId, t.FactoryName)).ToList();
        if (factoryId.HasValue && tables.Any(t => t.FactoryId == factoryId.Value))
        {
            vm.SelectedFactoryId = factoryId;
            vm.SelectedFactoryName = tables.First(t => t.FactoryId == factoryId.Value).FactoryName;
            tables = tables.Where(t => t.FactoryId == factoryId.Value).ToList();
            board.Factories = board.Factories.Where(f => f.FactoryId == factoryId.Value).ToList();
        }
        else if (strict && factoryId.HasValue)
        {
            tables = new();       // a period asks for one factory: a day without it counts as empty, never as "all"
            board.Factories = new();
        }
        else factoryId = null;
        vm.MaxHours = tables.Select(t => t.WorkingHours).DefaultIfEmpty(0).Max();

        var allLines = new List<DashLine>();
        decimal expectedAll = 0, effNumerator = 0, effDenominator = 0;
        var targetByKey = new Dictionary<(int, string, string), decimal>();   // (factory, line, style) -> target per hour

        foreach (var t in tables)
        {
            int C(string n) => t.Columns.IndexOf(n);
            decimal D(HourlyReportRow r, string n) => r.Cells[C(n)] is null ? 0m : Convert.ToDecimal(r.Cells[C(n)]);
            var wh = t.WorkingHours > 0 ? t.WorkingHours : 1;

            var dataRows = t.Rows.Where(r => r.Kind is "data" or "pouch").ToList();
            var grand = t.Rows.FirstOrDefault(r => r.Kind == "grand");
            var group = board.Factories.FirstOrDefault(f => f.FactoryId == t.FactoryId);

            decimal expected = 0;
            var lines = new List<DashLine>();
            foreach (var r in dataRows)
            {
                var forecast = D(r, "Forecast");
                var active = (int)D(r, "LineActiveHours");
                var lineIn = (int)D(r, "LineOut");
                var exp = forecast * Math.Min(active, wh) / wh;
                expected += exp;
                var pace = exp > 0 ? Math.Round(lineIn * 100m / exp, 1) : 0;
                var line = new DashLine
                {
                    FactoryName = t.FactoryName,
                    LineNo = (string)r.Cells[C("Line")]!,
                    StyleCode = (string)r.Cells[C("Style")]!,
                    Forecast = forecast,
                    LineIn = lineIn,
                    QcOut = (int)D(r, "QCOut"),
                    ActiveHours = active,
                    Pace = pace,
                    Short = exp > lineIn ? (int)Math.Round(exp - lineIn) : 0,
                    Status = StatusOf(pace, exp > 0)
                };
                lines.Add(line);
                targetByKey[(t.FactoryId, line.LineNo.ToUpperInvariant(), line.StyleCode)] = wh > 0 ? forecast / wh : 0;
            }

            // a line that runs two styles: show every style on its own, so both can be judged
            vm.StyleRows.AddRange(lines.GroupBy(l => l.LineNo, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g));

            // one row per line: productivity and efficiency, as the old sheet gives them on the first row of each line
            foreach (var lg in dataRows.GroupBy(r => (string)r.Cells[C("Line")]!))
            {
                var rowsOfLine = lg.ToList();
                decimal First(string n) => rowsOfLine.Select(r => r.Cells[C(n)]).FirstOrDefault(v => v is not null) is { } v ? Convert.ToDecimal(v) : 0m;
                var fc = rowsOfLine.Sum(r => D(r, "Forecast"));
                var li = (int)rowsOfLine.Sum(r => D(r, "LineOut"));
                var qc = (int)rowsOfLine.Sum(r => D(r, "QCOut"));
                var act = (int)First("LineActiveHours");
                var mo = First("Present MO");
                var hp = First("Present Helper");
                var exp = fc * Math.Min(act, wh) / wh;
                var pace = exp > 0 ? Math.Round(li * 100m / exp, 1) : 0;
                var left = wh - act;
                var perf = new DashLinePerf
                {
                    FactoryName = t.FactoryName,
                    LineNo = lg.Key,
                    Styles = string.Join(", ", rowsOfLine.Select(r => (string)r.Cells[C("Style")]!).Distinct()),
                    Smv = rowsOfLine.Select(r => D(r, "SMV")).DefaultIfEmpty(0).Max(),
                    Mo = mo, Helper = hp, Forecast = fc, LineIn = li, QcOut = qc, ActiveHours = act, WorkingHours = t.WorkingHours,
                    Ptp = fc > 0 ? Math.Round(li * 100m / fc, 1) : 0,
                    Pace = pace,
                    Eff = First("EFF"), EffLineOut = First("Eff%(LINE OUT)"), EffQc = First("Eff%(QC OUT)"),
                    PcsPerOperatorHour = (mo + hp) > 0 && act > 0 ? Math.Round(li / ((mo + hp) * act), 2) : 0,
                    TargetPerHour = Math.Round(fc / wh, 1),
                    ExpectedQty = exp, AvHr = (mo + hp) * wh, OperatorHours = (mo + hp) * act,
                    CatchUpPerHour = left > 0 && fc > li ? Math.Round((fc - li) / left, 1) : 0,
                    Short = exp > li ? (int)Math.Round(exp - li) : 0,
                    Status = StatusOf(pace, exp > 0)
                };
                for (var h = 1; h <= t.WorkingHours; h++) perf.Hours.Add((int)rowsOfLine.Sum(r => D(r, "Hour " + h)));
                vm.LinePerf.Add(perf);
            }

            var lineInTotal = lines.Sum(l => l.LineIn);
            var forecastTotal = lines.Sum(l => l.Forecast);
            var factoryPace = expected > 0 ? Math.Round(lineInTotal * 100m / expected, 1) : 0;
            var effValue = grand is null ? 0 : D(grand, "EFF");

            vm.FactoryCards.Add(new DashFactoryCard
            {
                FactoryId = t.FactoryId,
                FactoryName = t.FactoryName,
                LineCount = lines.Select(l => l.LineNo).Distinct().Count(),
                ActiveHours = lines.Select(l => l.ActiveHours).DefaultIfEmpty(0).Max(),
                WorkingHours = t.WorkingHours,
                PlanQty = group?.Cards.Where(c => !c.NoPlan).Sum(c => c.PlanQty) ?? 0,
                ForecastQty = forecastTotal,
                LineIn = lineInTotal,
                QcOut = lines.Sum(l => l.QcOut),
                Achievement = forecastTotal > 0 ? Math.Round(lineInTotal * 100m / forecastTotal, 1) : 0,
                Pace = factoryPace,
                Efficiency = effValue,
                QcEfficiency = grand is null ? 0 : D(grand, "Eff%(QC OUT)"),
                ExpectedQty = expected,
                FocHr = grand is null ? 0 : D(grand, "FOC.Hr"), AvHr = grand is null ? 0 : D(grand, "AV.Hr"),
                Status = StatusOf(factoryPace, expected > 0)
            });

            expectedAll += expected;
            if (grand is not null) { effNumerator += D(grand, "FOC.Hr"); effDenominator += D(grand, "AV.Hr"); }
            allLines.AddRange(lines);
        }

        // plan of the factories that have no production yet is part of the plan total too
        vm.PlanQty = board.Factories.Sum(f => f.Cards.Where(c => !c.NoPlan).Sum(c => c.PlanQty));
        vm.TodayLineInQty = allLines.Sum(l => l.LineIn);
        vm.TodayQcOutQty = allLines.Sum(l => l.QcOut);
        vm.ForecastQty = allLines.Sum(l => l.Forecast);
        vm.Achievement = vm.ForecastQty > 0 ? Math.Round(vm.TodayLineInQty * 100m / vm.ForecastQty, 1) : 0;
        vm.Pace = expectedAll > 0 ? Math.Round(vm.TodayLineInQty * 100m / expectedAll, 1) : 0;
        vm.ExpectedQty = expectedAll; vm.FocHr = effNumerator; vm.AvHr = effDenominator;
        vm.Efficiency = effDenominator > 0 ? Math.Round(effNumerator / effDenominator * 100, 2) : 0;
        vm.Status = StatusOf(vm.Pace, expectedAll > 0);
        vm.FactoryCards = vm.FactoryCards.OrderBy(f => f.FactoryName, StringComparer.OrdinalIgnoreCase).ToList();

        var ranked = allLines.Where(l => l.Status != "idle").ToList();
        vm.TopLines = ranked.OrderByDescending(l => l.Pace).Take(5).ToList();
        vm.WatchLines = ranked.Where(l => l.Status is "bad" or "watch").OrderBy(l => l.Pace).Take(6).ToList();

        // ---- hourly picture + the reasons behind the losses ----
        var hourly = await _db.HourlyProductions.Include(h => h.Style)
            .Where(h => h.RecordedDate.Date == day && (!factoryId.HasValue || h.FactoryId == factoryId.Value)).ToListAsync();
        var maxHour = Math.Max(hourly.Select(h => h.Hour).DefaultIfEmpty(0).Max(), 1);
        for (var h = 1; h <= maxHour; h++)
        {
            vm.HourLabels.Add("H" + h);
            vm.HourLineIn.Add(hourly.Where(x => x.Hour == h).Sum(x => x.LineIn));
            vm.HourQcOut.Add(hourly.Where(x => x.Hour == h).Sum(x => x.QCOut));
            vm.HourTarget.Add(Math.Round(tables.Sum(t => t.WorkingHours >= h
                ? allLines.Where(l => l.FactoryName == t.FactoryName).Sum(l => l.Forecast) / t.WorkingHours : 0), 0));
        }

        vm.Reasons = hourly.Where(h => !string.IsNullOrWhiteSpace(h.Reason))
            .Select(h =>
            {
                targetByKey.TryGetValue((h.FactoryId, h.LineNo.ToUpperInvariant(), h.Style.StyleCode), out var target);
                return (Reason: h.Reason!.Split(" - ")[0].Trim(), Lost: (int)Math.Max(0, Math.Round(target - h.QCOut)));
            })
            .GroupBy(x => x.Reason, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DashReason { Reason = g.Key, Hours = g.Count(), LostQty = g.Sum(x => x.Lost) })
            .OrderByDescending(r => r.LostQty).ThenByDescending(r => r.Hours).Take(6).ToList();

        vm.LinePerf = vm.LinePerf.OrderBy(l => l.FactoryName, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.LineNo, LineNoComparer.Instance).ToList();
        vm.PotentialQty = vm.LinePerf.Sum(l => l.Short);

        // ---- the last 7 days (for the selected factory, or all) ----
        for (var back = withTrend ? 6 : -1; back >= 0; back--)
        {
            var d = day.AddDays(-back);
            var tt = back == 0 ? tables : (await _report.GetAsync(d)).Where(t => !factoryId.HasValue || t.FactoryId == factoryId.Value).ToList();
            var rowsD = tt.SelectMany(t => t.Rows.Where(r => r.Kind is "data" or "pouch").Select(r => (t, r))).ToList();
            decimal Sum(string n) => rowsD.Sum(x => x.r.Cells[x.t.Columns.IndexOf(n)] is { } v ? Convert.ToDecimal(v) : 0m);
            var grands = tt.Select(t => (t, g: t.Rows.FirstOrDefault(r => r.Kind == "grand"))).Where(x => x.g is not null).ToList();
            decimal G(string n) => grands.Sum(x => x.g!.Cells[x.t.Columns.IndexOf(n)] is { } v ? Convert.ToDecimal(v) : 0m);
            vm.TrendLabels.Add(d.ToString("dd MMM"));
            vm.TrendLineIn.Add((int)Sum("LineOut"));
            vm.TrendQcOut.Add((int)Sum("QCOut"));
            vm.TrendForecast.Add(Sum("Forecast"));
            vm.TrendEff.Add(G("AV.Hr") > 0 ? Math.Round(G("FOC.Hr") / G("AV.Hr") * 100, 1) : 0);
        }

        if (withTrend) vm.Decisions = BuildDecisions(vm, board, day);
        vm.Verdict = vm.Status switch
        {
            "good" => "Production is on pace. Keep the momentum.",
            "watch" => "Slightly behind the pace. A few lines need attention.",
            "bad" => "Behind the pace. Management action is needed now.",
            _ => allLines.Count == 0 ? "No production has been entered for this day yet." : "Waiting for the first hours of output."
        };
        return vm;
    }

    // ------------------------------------------------------------------
    // A period (range / month / year): every day that has hourly counts is computed exactly like a single day
    // (same old-Excel formulas) and the days are added up. EFF is the sum of FOC.Hr over the sum of AV.Hr.
    // ------------------------------------------------------------------
    public async Task<DashboardViewModel> GetPeriodAsync(string mode, DateTime from, DateTime to, int? factoryId)
    {
        from = from.Date; to = to.Date;
        if (to < from) (from, to) = (to, from);
        if ((to - from).TotalDays > 365) from = to.AddDays(-365);

        var hourlyAll = _db.HourlyProductions.Where(h => h.RecordedDate.Date >= from && h.RecordedDate.Date <= to);
        if (factoryId.HasValue) hourlyAll = hourlyAll.Where(h => h.FactoryId == factoryId.Value);
        var dates = (await hourlyAll.Select(h => h.RecordedDate.Date).Distinct().ToListAsync()).OrderBy(d => d).ToList();

        var days = new List<DashboardViewModel>();
        foreach (var d in dates) days.Add(await GetDayAsync(d, factoryId, false, true));

        var vm = new DashboardViewModel
        {
            Mode = mode, Date = to, From = from, To = to, DaysWithData = days.Count,
            FactoryCount = await _db.Factories.CountAsync(),
            CustomerCount = await _db.Customers.CountAsync(),
            StyleCount = await _db.Styles.CountAsync(),
            OpenPurchaseOrderCount = await _db.PurchaseOrders.CountAsync(),
            PeriodLabel = mode == "month" ? from.ToString("MMMM yyyy") : mode == "year" ? from.ToString("yyyy") : from.ToString("dd MMM yyyy") + " - " + to.ToString("dd MMM yyyy")
        };
        vm.FactoryTabs = (await _db.Factories.OrderBy(f => f.FactoryName).Select(f => new { f.FactoryId, f.FactoryName }).ToListAsync())
            .Select(f => (f.FactoryId, f.FactoryName)).ToList();
        if (factoryId.HasValue && vm.FactoryTabs.Any(f => f.Id == factoryId.Value))
        {
            vm.SelectedFactoryId = factoryId;
            vm.SelectedFactoryName = vm.FactoryTabs.First(f => f.Id == factoryId.Value).Name;
        }

        // totals
        vm.TodayLineInQty = days.Sum(d => d.TodayLineInQty);
        vm.TodayQcOutQty = days.Sum(d => d.TodayQcOutQty);
        vm.ForecastQty = days.Sum(d => d.ForecastQty);
        vm.PlanQty = days.Sum(d => d.PlanQty);
        vm.ExpectedQty = days.Sum(d => d.ExpectedQty);
        vm.FocHr = days.Sum(d => d.FocHr); vm.AvHr = days.Sum(d => d.AvHr);
        vm.Achievement = vm.ForecastQty > 0 ? Math.Round(vm.TodayLineInQty * 100m / vm.ForecastQty, 1) : 0;
        vm.Pace = vm.ExpectedQty > 0 ? Math.Round(vm.TodayLineInQty * 100m / vm.ExpectedQty, 1) : 0;
        vm.Efficiency = vm.AvHr > 0 ? Math.Round(vm.FocHr / vm.AvHr * 100, 2) : 0;
        vm.Status = StatusOf(vm.Pace, vm.ExpectedQty > 0);

        // factories
        vm.FactoryCards = days.SelectMany(d => d.FactoryCards).GroupBy(c => c.FactoryId).Select(g =>
        {
            var li = g.Sum(c => c.LineIn); var fc = g.Sum(c => c.ForecastQty); var ex = g.Sum(c => c.ExpectedQty);
            var av = g.Sum(c => c.AvHr); var pace = ex > 0 ? Math.Round(li * 100m / ex, 1) : 0;
            return new DashFactoryCard
            {
                FactoryId = g.Key, FactoryName = g.First().FactoryName,
                LineCount = g.Max(c => c.LineCount), ActiveHours = g.Sum(c => c.ActiveHours), WorkingHours = g.Sum(c => c.WorkingHours),
                PlanQty = g.Sum(c => c.PlanQty), ForecastQty = fc, LineIn = li, QcOut = g.Sum(c => c.QcOut),
                Achievement = fc > 0 ? Math.Round(li * 100m / fc, 1) : 0, Pace = pace,
                ExpectedQty = ex, FocHr = g.Sum(c => c.FocHr), AvHr = av,
                Efficiency = av > 0 ? Math.Round(g.Sum(c => c.FocHr) / av * 100, 2) : 0,
                QcEfficiency = av > 0 ? Math.Round(g.Sum(c => c.QcEfficiency * c.AvHr) / av, 2) : 0,
                Status = StatusOf(pace, ex > 0)
            };
        }).OrderBy(c => c.FactoryName, StringComparer.OrdinalIgnoreCase).ToList();

        // lines: one row per factory + line over the whole period
        vm.LinePerf = days.SelectMany(d => d.LinePerf).GroupBy(l => (l.FactoryName, l.LineNo.ToUpperInvariant())).Select(g =>
        {
            var li = g.Sum(l => l.LineIn); var fc = g.Sum(l => l.Forecast); var ex = g.Sum(l => l.ExpectedQty);
            var av = g.Sum(l => l.AvHr); var ophr = g.Sum(l => l.OperatorHours);
            var pace = ex > 0 ? Math.Round(li * 100m / ex, 1) : 0;
            var mo = g.Average(l => l.Mo); var hp = g.Average(l => l.Helper);
            return new DashLinePerf
            {
                FactoryName = g.Key.FactoryName, LineNo = g.First().LineNo,
                Styles = string.Join(", ", g.SelectMany(l => l.Styles.Split(", ", StringSplitOptions.RemoveEmptyEntries)).Distinct().Take(4)),
                Smv = g.Max(l => l.Smv), Mo = Math.Round(mo, 1), Helper = Math.Round(hp, 1),
                Forecast = fc, LineIn = li, QcOut = g.Sum(l => l.QcOut), ActiveHours = g.Sum(l => l.ActiveHours), WorkingHours = g.Sum(l => l.WorkingHours),
                Ptp = fc > 0 ? Math.Round(li * 100m / fc, 1) : 0, Pace = pace,
                Eff = av > 0 ? Math.Round(g.Sum(l => l.Eff * l.AvHr) / av, 2) : 0,
                EffLineOut = av > 0 ? Math.Round(g.Sum(l => l.EffLineOut * l.AvHr) / av, 2) : 0,
                EffQc = av > 0 ? Math.Round(g.Sum(l => l.EffQc * l.AvHr) / av, 2) : 0,
                ExpectedQty = ex, AvHr = av, OperatorHours = ophr,
                PcsPerOperatorHour = ophr > 0 ? Math.Round(li / ophr, 2) : 0,
                TargetPerHour = Math.Round(g.Average(l => l.TargetPerHour), 1),
                Short = (int)g.Sum(l => l.Short),
                Status = StatusOf(pace, ex > 0)
            };
        }).OrderBy(l => l.FactoryName, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.LineNo, LineNoComparer.Instance).ToList();
        vm.PotentialQty = vm.LinePerf.Sum(l => l.Short);
        vm.MaxHours = 0;

        var ranked = vm.LinePerf.Where(l => l.Status != "idle").Select(l => new DashLine
        {
            FactoryName = l.FactoryName, LineNo = l.LineNo, StyleCode = l.Styles, Forecast = l.Forecast, LineIn = l.LineIn, QcOut = l.QcOut,
            ActiveHours = l.ActiveHours, Pace = l.Pace, Short = l.Short, Status = l.Status
        }).ToList();
        vm.TopLines = ranked.OrderByDescending(l => l.Pace).Take(5).ToList();
        vm.WatchLines = ranked.Where(l => l.Status is "bad" or "watch").OrderBy(l => l.Pace).Take(6).ToList();

        // reasons
        vm.Reasons = days.SelectMany(d => d.Reasons).GroupBy(r => r.Reason, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DashReason { Reason = g.First().Reason, Hours = g.Sum(r => r.Hours), LostQty = g.Sum(r => r.LostQty) })
            .OrderByDescending(r => r.LostQty).ThenByDescending(r => r.Hours).Take(6).ToList();

        // hour of the day, added over all days
        var maxH = days.Select(d => d.HourLabels.Count).DefaultIfEmpty(0).Max();
        for (var h = 0; h < maxH; h++)
        {
            vm.HourLabels.Add("H" + (h + 1));
            vm.HourLineIn.Add(days.Sum(d => h < d.HourLineIn.Count ? d.HourLineIn[h] : 0));
            vm.HourQcOut.Add(days.Sum(d => h < d.HourQcOut.Count ? d.HourQcOut[h] : 0));
            vm.HourTarget.Add(days.Sum(d => h < d.HourTarget.Count ? d.HourTarget[h] : 0));
        }

        // trend: a bar per day (up to 62 days), per month beyond that
        var perMonth = (to - from).TotalDays > 62;
        vm.TrendTitle = perMonth ? "Month by month" : "Day by day";
        var buckets = perMonth
            ? days.GroupBy(d => new DateTime(d.Date.Year, d.Date.Month, 1)).OrderBy(g => g.Key).Select(g => (Label: g.Key.ToString("MMM yy"), Items: g.ToList()))
            : days.OrderBy(d => d.Date).Select(d => (Label: d.Date.ToString("dd MMM"), Items: new List<DashboardViewModel> { d }));
        foreach (var b in buckets)
        {
            var av = b.Items.Sum(i => i.AvHr);
            vm.TrendLabels.Add(b.Label);
            vm.TrendLineIn.Add(b.Items.Sum(i => i.TodayLineInQty));
            vm.TrendQcOut.Add(b.Items.Sum(i => i.TodayQcOutQty));
            vm.TrendForecast.Add(b.Items.Sum(i => i.ForecastQty));
            vm.TrendEff.Add(av > 0 ? Math.Round(b.Items.Sum(i => i.FocHr) / av * 100, 1) : 0);
        }

        vm.Decisions = BuildPeriodDecisions(vm);
        vm.Verdict = vm.DaysWithData == 0 ? "No production has been entered in this period."
            : vm.Status switch
            {
                "good" => $"On pace over {vm.DaysWithData} working day(s). Keep the momentum.",
                "watch" => $"Slightly behind the pace over {vm.DaysWithData} working day(s).",
                "bad" => $"Behind the pace over {vm.DaysWithData} working day(s). Management action is needed.",
                _ => "No forecast to compare with in this period."
            };
        return vm;
    }

    // ---- the management summary as an Excel file ----
    public byte[] ToExcel(DashboardViewModel vm)
    {
        using var package = new ExcelPackage();
        var navy = System.Drawing.Color.FromArgb(30, 41, 99);
        void Head(ExcelWorksheet ws, int row, params string[] names)
        {
            for (var i = 0; i < names.Length; i++)
            {
                var c = ws.Cells[row, i + 1];
                c.Value = names[i]; c.Style.Font.Bold = true; c.Style.Font.Color.SetColor(System.Drawing.Color.White);
                c.Style.Fill.PatternType = ExcelFillStyle.Solid; c.Style.Fill.BackgroundColor.SetColor(navy);
            }
        }
        var scope = vm.SelectedFactoryId.HasValue ? vm.SelectedFactoryName : "All factories";
        var period = vm.IsPeriod ? vm.PeriodLabel : vm.Date.ToString("dd MMM yyyy");

        var s = package.Workbook.Worksheets.Add("Summary");
        s.Cells[1, 1].Value = "Management summary - " + scope; s.Cells[1, 1].Style.Font.Size = 16; s.Cells[1, 1].Style.Font.Bold = true;
        s.Cells[2, 1].Value = "Period"; s.Cells[2, 2].Value = period;
        s.Cells[3, 1].Value = "Verdict"; s.Cells[3, 2].Value = vm.Verdict;
        Head(s, 5, "Measure", "Value");
        var kv = new (string, object)[]
        {
            ("Working days with output", vm.IsPeriod ? vm.DaysWithData : 1), ("Forecast", vm.ForecastQty), ("Line out", vm.TodayLineInQty),
            ("QC out", vm.TodayQcOutQty), ("Achieved % of forecast", vm.Achievement), ("Pace %", vm.Pace), ("Efficiency %", vm.Efficiency),
            ("QC rate %", vm.QcRate), ("Pieces behind the pace", vm.PotentialQty)
        };
        for (var i = 0; i < kv.Length; i++) { s.Cells[6 + i, 1].Value = kv[i].Item1; s.Cells[6 + i, 2].Value = kv[i].Item2 is decimal d ? (double)d : kv[i].Item2; }
        var r = 6 + kv.Length + 1;
        Head(s, r, "Decisions needed", "Detail");
        foreach (var d in vm.Decisions) { r++; s.Cells[r, 1].Value = d.Title; s.Cells[r, 2].Value = d.Text; }
        s.Cells[s.Dimension.Address].AutoFitColumns();

        var f = package.Workbook.Worksheets.Add("Factories");
        Head(f, 1, "Factory", "Lines", "Forecast", "Line out", "QC out", "Achieved %", "Pace %", "EFF %", "QC EFF %", "Status");
        var fr = 2;
        foreach (var c in vm.FactoryCards)
        {
            object[] v = { c.FactoryName, c.LineCount, (double)c.ForecastQty, c.LineIn, c.QcOut, (double)c.Achievement, (double)c.Pace, (double)c.Efficiency, (double)c.QcEfficiency, c.Status };
            for (var i = 0; i < v.Length; i++) f.Cells[fr, i + 1].Value = v[i];
            fr++;
        }
        f.Cells[f.Dimension?.Address ?? "A1"].AutoFitColumns();

        var l = package.Workbook.Worksheets.Add("Lines");
        Head(l, 1, "Factory", "Line", "Styles", "SMV", "MO", "Helper", "Forecast", "Line out", "QC out", "Achieved %", "Pace %", "EFF %", "QC EFF %", "Pcs / operator / hour", "Behind (pcs)", "Status");
        var lr = 2;
        foreach (var p in vm.LinePerf)
        {
            object[] v = { p.FactoryName, p.LineNo, p.Styles, (double)p.Smv, (double)p.Mo, (double)p.Helper, (double)p.Forecast, p.LineIn, p.QcOut, (double)p.Ptp, (double)p.Pace, (double)p.Eff, (double)p.EffQc, (double)p.PcsPerOperatorHour, p.Short, p.Status };
            for (var i = 0; i < v.Length; i++) l.Cells[lr, i + 1].Value = v[i];
            lr++;
        }
        if (lr > 2) l.Cells[l.Dimension.Address].AutoFitColumns();

        if (vm.StyleRows.Count > 0)
        {
            var st = package.Workbook.Worksheets.Add("Styles on same line");
            Head(st, 1, "Factory", "Line", "Style", "Forecast", "Line out", "QC out", "Pace %", "Behind (pcs)");
            var sr = 2;
            foreach (var x in vm.StyleRows)
            {
                object[] v = { x.FactoryName, x.LineNo, x.StyleCode, (double)x.Forecast, x.LineIn, x.QcOut, (double)x.Pace, x.Short };
                for (var i = 0; i < v.Length; i++) st.Cells[sr, i + 1].Value = v[i];
                sr++;
            }
            st.Cells[st.Dimension.Address].AutoFitColumns();
        }

        var rs = package.Workbook.Worksheets.Add("Reasons");
        Head(rs, 1, "Reason", "Hours", "Pieces lost");
        var rr = 2;
        foreach (var x in vm.Reasons) { rs.Cells[rr, 1].Value = x.Reason; rs.Cells[rr, 2].Value = x.Hours; rs.Cells[rr, 3].Value = x.LostQty; rr++; }
        if (rr > 2) rs.Cells[rs.Dimension.Address].AutoFitColumns();

        var tr = package.Workbook.Worksheets.Add("Trend");
        Head(tr, 1, vm.TrendTitle, "Forecast", "Line out", "QC out", "EFF %");
        for (var i = 0; i < vm.TrendLabels.Count; i++)
        {
            tr.Cells[i + 2, 1].Value = vm.TrendLabels[i]; tr.Cells[i + 2, 2].Value = (double)vm.TrendForecast[i];
            tr.Cells[i + 2, 3].Value = vm.TrendLineIn[i]; tr.Cells[i + 2, 4].Value = vm.TrendQcOut[i]; tr.Cells[i + 2, 5].Value = (double)vm.TrendEff[i];
        }
        if (vm.TrendLabels.Count > 0) tr.Cells[tr.Dimension.Address].AutoFitColumns();
        return package.GetAsByteArray();
    }

    private static List<DashDecision> BuildPeriodDecisions(DashboardViewModel vm)
    {
        var list = new List<DashDecision>();
        foreach (var f in vm.FactoryCards.Where(f => f.Status == "bad").OrderBy(f => f.Pace))
            list.Add(new DashDecision
            {
                Level = "bad", Icon = "fa-triangle-exclamation", Title = f.FactoryName + " is behind the pace",
                Text = $"At {f.Pace:0}% of the forecast pace over this period, about {Math.Max(f.ExpectedQty - f.LineIn, 0):N0} pcs short."
            });
        foreach (var l in vm.WatchLines.Where(l => l.Status == "bad").Take(3))
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-person-running", Title = $"{l.LineNo} ({l.FactoryName})",
                Text = $"{l.Pace:0}% of pace, {l.Short:N0} pcs short over this period. Check the machines, operators and material for this line."
            });
        var top = vm.Reasons.FirstOrDefault(r => r.LostQty > 0);
        if (top is not null)
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-bullseye", Title = "Biggest cause of lost output: " + top.Reason,
                Text = $"About {top.LostQty:N0} pcs lost over {top.Hours} hour(s). Ask the department that owns this reason to fix it first."
            });
        foreach (var f in vm.FactoryCards.Where(f => f.LineIn > 0 && f.QcOut * 100.0 / f.LineIn < 90))
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-clipboard-check", Title = f.FactoryName + ": QC is holding output",
                Text = $"Only {f.QcOut * 100.0 / f.LineIn:0}% of the line-out has passed QC ({f.LineIn - f.QcOut:N0} pcs waiting)."
            });
        if (list.Count == 0 && vm.Status == "good")
            list.Add(new DashDecision { Level = "good", Icon = "fa-circle-check", Title = "No action needed", Text = "Every factory is on or above its forecast pace." });
        if (list.Count == 0)
            list.Add(new DashDecision { Level = "info", Icon = "fa-circle-info", Title = "Nothing to decide", Text = "No production or pace problem in this period." });
        return list;
    }

    private static List<DashDecision> BuildDecisions(DashboardViewModel vm, ProductionBoardViewModel board, DateTime day)
    {
        var list = new List<DashDecision>();

        foreach (var f in vm.FactoryCards.Where(f => f.Status == "bad").OrderBy(f => f.Pace))
        {
            var behind = (int)Math.Round(f.ForecastQty * Math.Min(f.ActiveHours, f.WorkingHours) / (f.WorkingHours > 0 ? f.WorkingHours : 1) - f.LineIn);
            list.Add(new DashDecision
            {
                Level = "bad", Icon = "fa-triangle-exclamation", Title = f.FactoryName + " is behind the pace",
                Text = $"At {f.Pace:0}% of the forecast pace after {f.ActiveHours} hour(s), about {Math.Max(behind, 0):N0} pcs short. Review its lines below and add support."
            });
        }

        foreach (var l in vm.WatchLines.Where(l => l.Status == "bad").Take(3))
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-person-running", Title = $"{l.LineNo} - style {l.StyleCode} ({l.FactoryName})",
                Text = $"{l.Pace:0}% of pace, {l.Short:N0} pcs short after {l.ActiveHours} hour(s). Check the machines, operators and material for this line."
            });

        var top = vm.Reasons.FirstOrDefault(r => r.LostQty > 0);
        if (top is not null)
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-bullseye", Title = "Biggest cause of lost output: " + top.Reason,
                Text = $"About {top.LostQty:N0} pcs lost over {top.Hours} hour(s). Ask the department that owns this reason to fix it first."
            });

        foreach (var f in vm.FactoryCards.Where(f => f.LineIn > 0 && f.QcOut * 100.0 / f.LineIn < 90))
            list.Add(new DashDecision
            {
                Level = "warn", Icon = "fa-clipboard-check", Title = f.FactoryName + ": QC is holding output",
                Text = $"Only {f.QcOut * 100.0 / f.LineIn:0}% of the line-out has passed QC ({f.LineIn - f.QcOut:N0} pcs waiting). Check the QC capacity."
            });

        var overPlan = board.Factories.SelectMany(g => g.Cards).Count(c => c.ForecastOverPlan);
        if (overPlan > 0)
            list.Add(new DashDecision
            {
                Level = "info", Icon = "fa-pen-to-square", Title = $"{overPlan} line(s) have a forecast above the plan",
                Text = "A forecast can never be more than the plan. Open the Input Recorder and correct them."
            });

        var notStarted = board.Factories.SelectMany(g => g.Cards).Count(c => !c.NoPlan && c.PlanQty > 0 && c.TotalLineIn == 0 && vm.FactoryCards.Any(f => f.FactoryId == c.FactoryId));
        if (notStarted > 0)
            list.Add(new DashDecision
            {
                Level = "info", Icon = "fa-hourglass-half", Title = $"{notStarted} planned line(s) have no output yet",
                Text = "These lines have a plan but no hourly count in factories that already started. Ask the supervisors to enter their counts."
            });

        if (list.Count == 0 && vm.Status is "good")
            list.Add(new DashDecision { Level = "good", Icon = "fa-circle-check", Title = "No action needed", Text = "Every factory is on or above its forecast pace." });
        if (list.Count == 0 && vm.Status == "idle")
            list.Add(new DashDecision { Level = "info", Icon = "fa-circle-info", Title = "Nothing to decide yet", Text = "Decisions appear here as soon as the hourly counts come in." });
        return list;
    }
}
