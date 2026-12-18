namespace PTS.Web.ViewModels;

// One hour of one line: what went in and what passed QC.
public record ProductionHourCell(int Hour, int LineIn, int QCOut, bool Recorded, bool Low);

public record ProductionPo(int PurchaseOrderId, string PONumber);

// One Input Recorder record (one PO of the line) shown inside the card, with its edit / delete / move buttons.
public class ProductionRecordViewModel
{
    public int LineInRecordId { get; set; }
    public string PONumber { get; set; } = string.Empty;
    public string ColorCode { get; set; } = string.Empty;
    public List<(string SizeCode, int Qty)> Sizes { get; set; } = new();
    public int Total { get; set; }
    public int PoTotal { get; set; }
    public int PoSent { get; set; }
    public int PoPercent => PoTotal <= 0 ? 0 : (int)Math.Min(100, Math.Round(PoSent * 100.0 / PoTotal));
}

// One card = one line + one style on one day: the plan, the forecast and the hourly counts together.
public class ProductionCardViewModel
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public string LineNo { get; set; } = string.Empty;
    public int StyleId { get; set; }
    public string StyleCode { get; set; } = string.Empty;
    public List<string> Colours { get; set; } = new();
    public List<ProductionPo> Pos { get; set; } = new();
    public List<ProductionRecordViewModel> Records { get; set; } = new();

    public int PlanQty { get; set; }

    // line details (the old Hourly Track entry)
    public bool HasLineDetails { get; set; }
    public decimal SewingSmv { get; set; }
    public decimal HelperSmv { get; set; }
    public decimal OtherSmv { get; set; }
    public decimal PresentMo { get; set; }
    public decimal PresentHelper { get; set; }
    public decimal LayoutMo { get; set; }
    public decimal LayoutHelper { get; set; }
    // true when hourly counts or a forecast exist for this line and style but no plan was recorded in the Input Recorder
    public bool NoPlan { get; set; }
    public decimal? ForecastQty { get; set; }
    public decimal WorkingHours { get; set; }
    public int ExpectedPerHour { get; set; }

    public List<ProductionHourCell> Hours { get; set; } = new();
    public int TotalLineIn { get; set; }
    public int TotalQCOut { get; set; }

    // WIP: planned but not yet QC-out (e.g. plan 200, QC out 100 -> WIP 100)
    public int Wip => Math.Max(0, PlanQty - TotalQCOut);
    public int DonePercent => PlanQty <= 0 ? 0 : (int)Math.Min(100, Math.Round(TotalQCOut * 100.0 / PlanQty));
    public bool ForecastOverPlan => !NoPlan && ForecastQty.HasValue && ForecastQty.Value > PlanQty;
    public bool HasLowHour => Hours.Any(h => h.Low);
    // only a forecast bigger than the plan turns the whole card red; a missed hourly target is shown on that hour box only
    public bool NeedsAttention => ForecastOverPlan;
    public int NextHour => Hours.Where(h => h.Recorded).Select(h => h.Hour).DefaultIfEmpty(0).Max() + 1;
}

public class ProductionFactoryGroup
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public List<ProductionCardViewModel> Cards { get; set; } = new();
}

public class ProductionBoardViewModel
{
    public DateTime Date { get; set; }
    public List<ProductionFactoryGroup> Factories { get; set; } = new();
}
