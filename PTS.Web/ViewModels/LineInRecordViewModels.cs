using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class LineInRecordEntryViewModel
{
    // true when the logged-in user belongs to a factory: the factory is then fixed and not asked for
    public bool FactoryLocked { get; set; }

    // set when the form was opened with "Add again" from an earlier record (text shown at the top of the form)
    public string? ContinuingFrom { get; set; }

    // set with "Move to next day": the record whose quantities are moved (taken off it when this one is saved)
    public int? MoveFromRecordId { get; set; }

    public int LineInRecordId { get; set; }

    [Required]
    public int PurchaseOrderId { get; set; }

    [Required]
    public int FactoryId { get; set; }

    [Required]
    public string LineNo { get; set; } = string.Empty;

    [Required, DataType(DataType.Date)]
    public DateTime RecordedDate { get; set; } = DateTime.Today;

    // the plan is one total quantity, not split by size (when editing: the new total of the record)
    [Range(0, 1000000)]
    public int Qty { get; set; }

    public List<FactoryOption> FactoryOptions { get; set; } = new();
    public List<PurchaseOrderOption> PurchaseOrderOptions { get; set; } = new();
}

public class PurchaseOrderOption
{
    public int PurchaseOrderId { get; set; }
    public string PONumber { get; set; } = string.Empty;
    public string StyleCode { get; set; } = string.Empty;
    public string ColorCode { get; set; } = string.Empty;
}

public class LineInContextDto
{
    public bool IsSpecialLine { get; set; }
    public int PoQty { get; set; }
    public int UsedQty { get; set; }      // actual usage (QC out)
    public int PlannedQty { get; set; }   // everything planned for the PO
    public int LineWip { get; set; }      // same number as the line card: this line, this day, plan - QC out
    // what the record being edited already holds (0 when adding a new record)
    public int OwnQty { get; set; }
}

public class LineInFactoryGroupViewModel
{
    public string FactoryName { get; set; } = string.Empty;
    public List<LineInCardViewModel> Cards { get; set; } = new();
}

public class LineInCardViewModel
{
    public int LineInRecordId { get; set; }
    public DateTime RecordedDate { get; set; }
    public string LineNo { get; set; } = string.Empty;
    public string PONumber { get; set; } = string.Empty;
    public string StyleCode { get; set; } = string.Empty;
    public string ColorCode { get; set; } = string.Empty;
    public List<(string SizeCode, int Qty)> Sizes { get; set; } = new();
    public int Total { get; set; }
    public int PurchaseOrderId { get; set; }
    public int FactoryId { get; set; }
    public int StyleId { get; set; }
    public decimal? ForecastQty { get; set; }   // forecast saved for this line and style on this day
    public int PlanForLine { get; set; }        // everything planned for this line and style that day
    public bool OverForecast => ForecastQty.HasValue && ForecastQty.Value > PlanForLine;   // forecast is more than the plan
    public int PoTotal { get; set; }   // everything the PO needs (with tolerance)
    public int PoSent { get; set; }    // everything sent to lines so far, on all days
    public int PoPercent => PoTotal <= 0 ? 0 : (int)Math.Min(100, Math.Round(PoSent * 100.0 / PoTotal));
}
