namespace PTS.Web.ViewModels;

public class ReportRowViewModel
{
    public int Hour { get; set; }
    public int LineIn { get; set; }
    public int QCOut { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string EnteredBy { get; set; } = string.Empty;
    public DateTime RecordedDate { get; set; }
}

public class ReportPageViewModel
{
    public DateTime Date { get; set; } = DateTime.Today;
    public int? FactoryId { get; set; }
    public string? LineNo { get; set; }
    public int? PurchaseOrderId { get; set; }

    public string? FactoryName { get; set; }
    public string? StyleCode { get; set; }
    public string? ColorCode { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<PurchaseOrderOption> PurchaseOrderOptions { get; set; } = new();
    public List<ReportRowViewModel> Rows { get; set; } = new();
}

public class KpiLineRowViewModel
{
    public string LineNo { get; set; } = string.Empty;
    public string StyleCode { get; set; } = string.Empty;
    public decimal SMV { get; set; }
    public decimal MOQty { get; set; }
    public decimal HelperQty { get; set; }
    public decimal Forecast { get; set; }
    public int LineOut { get; set; }
    public int QCOut { get; set; }
    public decimal AvailableCapacity { get; set; }
    public decimal RequiredCapacity { get; set; }
    public decimal EfficiencyPercent { get; set; }
    public decimal PtpPercent { get; set; }
    public int Variance { get; set; }
    public bool IsSpecialLine { get; set; }
    public bool IsTotalRow { get; set; }
}

public class KpiFactoryGroupViewModel
{
    public string FactoryName { get; set; } = string.Empty;
    public List<KpiLineRowViewModel> Rows { get; set; } = new();
}
