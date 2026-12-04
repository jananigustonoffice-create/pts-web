namespace PTS.Migration;

// Raw row shapes read from the legacy PTS and INVENTRY databases (read-only source).

public record LegacyCustomer(int CustomerId, string CustomerName, string CustomerType);
public record LegacyFactory(int FactoryId, string FactoryCode, string FactoryName, decimal WorkingHours, int NoOfLines, DateTime CreatedDate, DateTime? ModifiedDate);
public record LegacyFactoryLine(int FactoryId, string LineNo, DateTime CreatedDate, DateTime? ModifiedDate);
public record LegacyDepartmentReason(string Department, string ReasonCode, string Reason);
public record LegacyStyleMaster(int StyleId, int CustomerId, string StyleCode, decimal SewingQty, decimal HelperQty, decimal TotalQty, decimal HeatQty);
public record LegacyPoMaster(int POId, string StyleId, string PONumber, int Quantity, string? Colour, decimal? Tolerance);
public record LegacyPoDetail(int POId, string Sizes, int Qty, int? Tolerance);
public record LegacyForecast(int FactoryId, DateTime RecordedDate, string StyleCode, string LineNo, string Forecast, string CreatedBy, DateTime CreatedDate, DateTime? ModifiedDate);
public record LegacyMo(int FactoryId, DateTime Date, string LineNo, string StyleCode, decimal Forecast, decimal SMV, decimal MOQty, decimal Helper, decimal LayMO, decimal LayHelper, DateTime CreatedDate, DateTime? ModifiedDate);
public record LegacyRecorderMaster(int RecorderId, int POId, string StyleCode, int FactoryId, string LineNo, string ColorCode, DateTime RecordedDate);
public record LegacyRecorderDetail(int RecorderId, string Size, int Quantity);
public record LegacyHourlyTracking(int FactoryId, string LineNo, int Hour, int LineIn, int QCOut, DateTime RecordedDate, string? EnterBy, string StyleCode, string? Reason, int? PONum, string? ColurCode);
public record LegacyIeRecord(int FactoryId, string LineId, string Style, int Sewing, int Helper, int Total, DateTime RecordDate);

public record InventoryBuyer(string BuyerCode, string BuyerName);
public record InventoryModelStyle(string Model, string BuyerCode, string Color, decimal SMV);
