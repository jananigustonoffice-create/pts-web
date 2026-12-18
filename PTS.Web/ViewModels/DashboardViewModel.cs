namespace PTS.Web.ViewModels;

public class DashboardViewModel
{
    public DateTime Date { get; set; } = DateTime.Today;

    // the period shown: day | range | month | year
    public string Mode { get; set; } = "day";
    public DateTime From { get; set; } = DateTime.Today;
    public DateTime To { get; set; } = DateTime.Today;
    public bool IsPeriod => Mode != "day";
    public string PeriodLabel { get; set; } = string.Empty;
    public int DaysWithData { get; set; }
    public string TrendTitle { get; set; } = "Last 7 days";
    public decimal ExpectedQty { get; set; }       // what the forecast expects by now (sum over the period)
    public decimal FocHr { get; set; }
    public decimal AvHr { get; set; }

    // master data
    public int FactoryCount { get; set; }
    public int CustomerCount { get; set; }
    public int StyleCount { get; set; }
    public int OpenPurchaseOrderCount { get; set; }

    // the day, all factories together
    public int TodayLineInQty { get; set; }
    public int TodayQcOutQty { get; set; }
    public int PlanQty { get; set; }
    public int Wip => Math.Max(0, PlanQty - TodayQcOutQty);
    public decimal ForecastQty { get; set; }
    public decimal Achievement { get; set; }      // line-in as % of the day's forecast (the old PTP)
    public decimal Pace { get; set; }             // line-in as % of what the forecast expects by now
    public decimal Efficiency { get; set; }       // old EFF of the Grand ttl row
    public decimal QcRate => TodayLineInQty > 0 ? Math.Round(TodayQcOutQty * 100m / TodayLineInQty, 1) : 0;
    public string Status { get; set; } = "idle";  // good | watch | bad | idle
    public string Verdict { get; set; } = string.Empty;

    public int? SelectedFactoryId { get; set; }
    public string SelectedFactoryName { get; set; } = string.Empty;
    public List<(int Id, string Name)> FactoryTabs { get; set; } = new();
    public List<DashLinePerf> LinePerf { get; set; } = new();
    public int MaxHours { get; set; }
    public decimal PotentialQty { get; set; }       // pieces short of the pace: what better productivity would give back

    // last 7 days
    public List<string> TrendLabels { get; set; } = new();
    public List<int> TrendLineIn { get; set; } = new();
    public List<int> TrendQcOut { get; set; } = new();
    public List<decimal> TrendForecast { get; set; } = new();
    public List<decimal> TrendEff { get; set; } = new();

    public List<DashFactoryCard> FactoryCards { get; set; } = new();
    public List<DashLine> StyleRows { get; set; } = new();     // lines that run two or more styles: one row per style
    public List<DashLine> TopLines { get; set; } = new();
    public List<DashLine> WatchLines { get; set; } = new();
    public List<DashReason> Reasons { get; set; } = new();
    public List<DashDecision> Decisions { get; set; } = new();

    // hourly chart (all factories)
    public List<string> HourLabels { get; set; } = new();
    public List<int> HourLineIn { get; set; } = new();
    public List<int> HourQcOut { get; set; } = new();
    public List<decimal> HourTarget { get; set; } = new();
}

public class DashLinePerf
{
    public string FactoryName { get; set; } = string.Empty;
    public string LineNo { get; set; } = string.Empty;
    public string Styles { get; set; } = string.Empty;
    public decimal Smv { get; set; }
    public decimal Mo { get; set; }
    public decimal Helper { get; set; }
    public decimal Forecast { get; set; }
    public int LineIn { get; set; }
    public int QcOut { get; set; }
    public int ActiveHours { get; set; }
    public decimal WorkingHours { get; set; }
    public decimal Ptp { get; set; }
    public decimal Pace { get; set; }
    public decimal Eff { get; set; }
    public decimal EffLineOut { get; set; }
    public decimal EffQc { get; set; }
    public decimal ExpectedQty { get; set; }
    public decimal AvHr { get; set; }              // (MO + helper) x working hours: the weight of this line's EFF
    public decimal OperatorHours { get; set; }     // (MO + helper) x active hours
    public decimal PcsPerOperatorHour { get; set; }
    public decimal TargetPerHour { get; set; }
    public decimal CatchUpPerHour { get; set; }     // what each remaining hour must give to still reach the forecast
    public int Short { get; set; }
    public List<int> Hours { get; set; } = new();
    public string Status { get; set; } = "idle";
}

public class DashFactoryCard
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public int LineCount { get; set; }
    public int ActiveHours { get; set; }
    public decimal WorkingHours { get; set; }
    public int PlanQty { get; set; }
    public int Wip => Math.Max(0, PlanQty - QcOut);
    public decimal ForecastQty { get; set; }
    public int LineIn { get; set; }
    public int QcOut { get; set; }
    public decimal Achievement { get; set; }
    public decimal Pace { get; set; }
    public decimal Efficiency { get; set; }
    public decimal QcEfficiency { get; set; }
    public decimal ExpectedQty { get; set; }
    public decimal FocHr { get; set; }
    public decimal AvHr { get; set; }
    public string Status { get; set; } = "idle";
}

public class DashLine
{
    public string FactoryName { get; set; } = string.Empty;
    public string LineNo { get; set; } = string.Empty;
    public string StyleCode { get; set; } = string.Empty;
    public decimal Forecast { get; set; }
    public int LineIn { get; set; }
    public int QcOut { get; set; }
    public int ActiveHours { get; set; }
    public decimal Pace { get; set; }
    public int Short { get; set; }                // pieces behind the pace (never below 0)
    public string Status { get; set; } = "idle";
}

public class DashReason
{
    public string Reason { get; set; } = string.Empty;
    public int Hours { get; set; }
    public int LostQty { get; set; }
}

public class DashDecision
{
    public string Level { get; set; } = "info";   // bad | warn | good | info
    public string Icon { get; set; } = "fa-circle-info";
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}
