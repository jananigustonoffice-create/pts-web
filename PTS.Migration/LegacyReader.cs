using Microsoft.Data.SqlClient;

namespace PTS.Migration;

// Read-only access to the legacy PTS and INVENTRY databases. Never issues INSERT/UPDATE/DELETE.
public class LegacyReader
{
    private readonly string _ptsConnStr;
    private readonly string _inventryConnStr;

    public LegacyReader(string ptsConnStr, string inventryConnStr)
    {
        _ptsConnStr = ptsConnStr;
        _inventryConnStr = inventryConnStr;
    }

    private static async Task<List<T>> QueryAsync<T>(string connStr, string sql, Func<SqlDataReader, T> map)
    {
        var results = new List<T>();
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 120 };
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add(map(reader));
        return results;
    }

    private static string S(SqlDataReader r, string col) => r[col] is DBNull ? string.Empty : Convert.ToString(r[col]) ?? string.Empty;
    private static string? SN(SqlDataReader r, string col) => r[col] is DBNull ? null : Convert.ToString(r[col]);
    private static decimal D(SqlDataReader r, string col) => r[col] is DBNull ? 0 : Convert.ToDecimal(r[col]);
    private static int I(SqlDataReader r, string col) => r[col] is DBNull ? 0 : Convert.ToInt32(r[col]);
    private static int? IN(SqlDataReader r, string col) => r[col] is DBNull ? null : Convert.ToInt32(r[col]);
    private static DateTime Dt(SqlDataReader r, string col) => r[col] is DBNull ? DateTime.MinValue : Convert.ToDateTime(r[col]);
    private static DateTime? DtN(SqlDataReader r, string col) => r[col] is DBNull ? null : Convert.ToDateTime(r[col]);

    public Task<List<LegacyCustomer>> GetCustomersAsync() =>
        QueryAsync(_ptsConnStr, "SELECT CustomerID, CustomerName, CustomerType FROM Customers",
            r => new LegacyCustomer(I(r, "CustomerID"), S(r, "CustomerName"), S(r, "CustomerType")));

    public Task<List<LegacyFactory>> GetFactoriesAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, FactoryCode, FactoryName, WorkingHours, NoOfLines, CreatedDate, ModifiedDate FROM Factory",
            r => new LegacyFactory(I(r, "FactoryID"), S(r, "FactoryCode"), S(r, "FactoryName"), D(r, "WorkingHours"), I(r, "NoOfLines"), Dt(r, "CreatedDate"), DtN(r, "ModifiedDate")));

    public Task<List<LegacyFactoryLine>> GetFactoryLinesAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, [LineNo], CreatedDate, ModifiedDate FROM FactoryLine",
            r => new LegacyFactoryLine(I(r, "FactoryID"), S(r, "LineNo"), Dt(r, "CreatedDate"), DtN(r, "ModifiedDate")));

    public Task<List<LegacyDepartmentReason>> GetDepartmentReasonsAsync() =>
        QueryAsync(_ptsConnStr, "SELECT Department, ReasonCode, Reason FROM DepartmentReasons",
            r => new LegacyDepartmentReason(S(r, "Department"), S(r, "ReasonCode"), S(r, "Reason")));

    public Task<List<LegacyStyleMaster>> GetStyleMasterAsync() =>
        QueryAsync(_ptsConnStr, "SELECT StyleID, CustomerID, StyleCode, SewingQty, HelperQty, TotalQty, HeatQty FROM StyleMaster",
            r => new LegacyStyleMaster(I(r, "StyleID"), I(r, "CustomerID"), S(r, "StyleCode"), D(r, "SewingQty"), D(r, "HelperQty"), D(r, "TotalQty"), D(r, "HeatQty")));

    public Task<List<LegacyPoMaster>> GetPoMasterAsync() =>
        QueryAsync(_ptsConnStr, "SELECT POID, StyleID, PONumber, Quantity, Colour, Tolerance FROM POMaster",
            r => new LegacyPoMaster(I(r, "POID"), S(r, "StyleID"), S(r, "PONumber"), I(r, "Quantity"), SN(r, "Colour"), r["Tolerance"] is DBNull ? null : D(r, "Tolerance")));

    public Task<List<LegacyPoDetail>> GetPoDetailAsync(int poId) =>
        QueryAsync(_ptsConnStr, $"SELECT POID, Sizes, Qty, Tolerance FROM PODetail WHERE POID = {poId}",
            r => new LegacyPoDetail(I(r, "POID"), S(r, "Sizes"), I(r, "Qty"), r["Tolerance"] is DBNull ? null : I(r, "Tolerance")));

    public Task<List<LegacyForecast>> GetForecastsAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, RecordedDate, StyleCode, [LineNo], Forecast, CreatedBy, CreatedDate, ModifiedDate FROM LineRecorderMaster",
            r => new LegacyForecast(I(r, "FactoryID"), Dt(r, "RecordedDate"), S(r, "StyleCode"), S(r, "LineNo"), S(r, "Forecast"), S(r, "CreatedBy"), Dt(r, "CreatedDate"), DtN(r, "ModifiedDate")));

    public Task<List<LegacyMo>> GetManufacturingOrdersAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, [Date], [LineNo], StyleCode, Forecast, SMV, MO, Helper, LayMO, LayHelper, CreatedDate, ModifiedDate FROM MOMaster",
            r => new LegacyMo(I(r, "FactoryID"), Dt(r, "Date"), S(r, "LineNo"), S(r, "StyleCode"), D(r, "Forecast"), D(r, "SMV"), D(r, "MO"), D(r, "Helper"), D(r, "LayMO"), D(r, "LayHelper"), Dt(r, "CreatedDate"), DtN(r, "ModifiedDate")));

    public Task<List<LegacyRecorderMaster>> GetRecorderMasterAsync() =>
        QueryAsync(_ptsConnStr, "SELECT RecorderID, POID, StyleCode, FactoryID, [LineNo], ColorCode, RecordedDate FROM RecorderMaster",
            r => new LegacyRecorderMaster(I(r, "RecorderID"), I(r, "POID"), S(r, "StyleCode"), I(r, "FactoryID"), S(r, "LineNo"), S(r, "ColorCode"), Dt(r, "RecordedDate")));

    public Task<List<LegacyRecorderDetail>> GetRecorderDetailsAsync() =>
        QueryAsync(_ptsConnStr, "SELECT RecorderID, [Size], Quantity FROM RecorderDetails",
            r => new LegacyRecorderDetail(I(r, "RecorderID"), S(r, "Size"), I(r, "Quantity")));

    public Task<List<LegacyHourlyTracking>> GetHourlyTrackingAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, [LineNo], [Hour], LineIn, QCOut, RecordedDate, EnterBy, StyleCode, Reason, PONum, ColurCode FROM HourlyTracking",
            r => new LegacyHourlyTracking(I(r, "FactoryID"), S(r, "LineNo"), I(r, "Hour"), I(r, "LineIn"), I(r, "QCOut"), Dt(r, "RecordedDate"), SN(r, "EnterBy"), S(r, "StyleCode"), SN(r, "Reason"), IN(r, "PONum"), SN(r, "ColurCode")));

    public Task<List<LegacyIeRecord>> GetIeRecordsAsync() =>
        QueryAsync(_ptsConnStr, "SELECT FactoryID, LineID, Style, Sewing, Helper, Total, RecordDate FROM IERecords",
            r => new LegacyIeRecord(I(r, "FactoryID"), S(r, "LineID"), S(r, "Style"), I(r, "Sewing"), I(r, "Helper"), I(r, "Total"), Dt(r, "RecordDate")));

    public Task<List<InventoryBuyer>> GetInventoryBuyersAsync() =>
        QueryAsync(_inventryConnStr, "SELECT BUYER_CODE, BUYER_NAME FROM BUYER",
            r => new InventoryBuyer(S(r, "BUYER_CODE"), S(r, "BUYER_NAME")));

    public Task<List<InventoryModelStyle>> GetInventoryModelStylesAsync() =>
        QueryAsync(_inventryConnStr, "SELECT MODEL, BUYER_CODE, COLOR, SMV FROM MODEL_STYLE",
            r => new InventoryModelStyle(S(r, "MODEL"), S(r, "BUYER_CODE"), S(r, "COLOR"), D(r, "SMV")));
}
