using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class HourlyEntryViewModel
{
    public int HourlyProductionId { get; set; }

    // shown at the top of the popup on the Production screen
    public string? Heading { get; set; }
    public int HoursCount { get; set; } = 10;
    public int StyleId { get; set; }

    [Required]
    public int FactoryId { get; set; }

    [Required]
    public string LineNo { get; set; } = string.Empty;

    [Range(1, 24)]
    public int Hour { get; set; } = 1;

    [Required]
    public int PurchaseOrderId { get; set; }

    [Required, DataType(DataType.Date)]
    public DateTime RecordedDate { get; set; } = DateTime.Today;

    [Range(0, 1000000)]
    public int LineIn { get; set; }
    [Range(0, 1000000)]
    public int QCOut { get; set; }

    public decimal Forecast { get; set; }
    public decimal ExpectedQty { get; set; }

    public string? ReasonCode { get; set; }
    public string? CustomReason { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<PurchaseOrderOption> PurchaseOrderOptions { get; set; } = new();
    public List<DepartmentReasonOption> ReasonOptions { get; set; } = new();
}

public class DepartmentReasonOption
{
    public string ReasonCode { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
}

public class HourlyContextDto
{
    public bool Exists { get; set; }
    public int HourlyProductionId { get; set; }
    public decimal Forecast { get; set; }
    public decimal ExpectedQty { get; set; }
    public int LineIn { get; set; }
    public int QCOut { get; set; }
    public string? Reason { get; set; }
}

public class HourlyBalanceViewModel
{
    public int? FactoryId { get; set; }
    public int? Hour { get; set; }
    public decimal? WorkingHours { get; set; }
    public decimal? RemainingHours { get; set; }
    public List<FactoryOption> FactoryOptions { get; set; } = new();
}
