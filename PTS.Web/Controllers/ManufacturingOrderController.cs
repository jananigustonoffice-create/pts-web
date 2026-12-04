using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Drawing;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class ManufacturingOrderController : Controller
{
    private readonly ManufacturingOrderService _service;
    private readonly HourlyProductionService _hourlyService;

    public ManufacturingOrderController(
        ManufacturingOrderService service,
        HourlyProductionService hourlyService)
    {
        _service = service;
        _hourlyService = hourlyService;
    }

    public Task<IActionResult> Index(DateTime? date, int? factoryId) =>
        Task.FromResult<IActionResult>(RedirectToAction("Index", "LineInRecord", new { date = date?.ToString("yyyy-MM-dd") }));

    [NonAction]
    public async Task<IActionResult> OldIndex(DateTime? date, int? factoryId)
    {
        ViewData["Date"] = (date ?? DateTime.Today).ToString("yyyy-MM-dd");
        ViewData["FactoryId"] = factoryId;
        var model = await _service.SearchAsync(date ?? DateTime.Today, factoryId);

        return View("~/Views/HourlyTrack/Index.cshtml", model);
    }

    public async Task<IActionResult> Entry()
    {
        var model = new ManufacturingOrderEntryViewModel
        {
            FactoryOptions = await _service.GetFactoryOptionsAsync(),
            StyleOptions = await _service.GetStyleOptionsAsync()
        };

        return View("~/Views/HourlyTrack/Entry.cshtml", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entry(ManufacturingOrderEntryViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.FactoryOptions = await _service.GetFactoryOptionsAsync();
            model.StyleOptions = await _service.GetStyleOptionsAsync();

            return View("~/Views/HourlyTrack/Entry.cshtml", model);
        }

        await _service.SaveAsync(model);
        TempData["Success"] = "Manufacturing order saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Context(int factoryId, string lineNo, int styleId, DateTime date)
    {
        return Json(await _service.GetContextAsync(factoryId, lineNo, styleId, date));
    }

    public async Task<IActionResult> Today()
    {
        var model = await _service.GetTodayGroupedByFactoryAsync();

        return View("~/Views/HourlyTrack/Today.cshtml", model);
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(DateTime? date, int? factoryId)
    {
        var selectedDate = date ?? DateTime.Today;

        var manufacturingData = await _service.SearchAsync(selectedDate, factoryId);
        var hourlyData = await _hourlyService.SearchAsync(selectedDate, factoryId);

        using (var package = new ExcelPackage())
        {
            var sheetName = selectedDate.ToString("dd.MM.yyyy");
            var worksheet = package.Workbook.Worksheets.Add(sheetName);

            worksheet.Cells["AD1"].Value = "Bal hr";
            worksheet.Cells["AF1"].Formula = "=9-AF2";

            worksheet.Cells["AD2"].Value = "Hr";
            worksheet.Cells["AF2"].Value = 9;

            worksheet.Cells["B3"].Value = "DATE:";
            worksheet.Cells["C3"].Value = selectedDate.ToString("yyyy.MM.dd");

            worksheet.Cells["A4"].Value = "PM";
            worksheet.Cells["C4"].Value = "Line";
            worksheet.Cells["D4"].Value = "STYLE";
            worksheet.Cells["E4"].Value = "smv";
            worksheet.Cells["F4"].Value = "Sewing smv";
            worksheet.Cells["H4"].Value = "Tack";
            worksheet.Cells["I4"].Value = "lay out carder";
            worksheet.Cells["K4"].Value = "prasent cader";
            worksheet.Cells["M4"].Value = "Tack";
            worksheet.Cells["N4"].Value = "FORCAST";
            worksheet.Cells["O4"].Value = "FOC.Hr";
            worksheet.Cells["P4"].Value = "AV.Hr";
            worksheet.Cells["Q4"].Value = "EFF.";
            worksheet.Cells["R4"].Value = "1 HRS";
            worksheet.Cells["S4"].Value = "2 HRS";
            worksheet.Cells["T4"].Value = "3 HRS";
            worksheet.Cells["U4"].Value = "4 HRS";
            worksheet.Cells["V4"].Value = "5 HRS";
            worksheet.Cells["W4"].Value = "6 HRS";
            worksheet.Cells["X4"].Value = "7HRS";
            worksheet.Cells["Y4"].Value = "8 HRS";
            worksheet.Cells["Z4"].Value = "9 HRS";
            worksheet.Cells["AA4"].Value = "LINE OUT";
            worksheet.Cells["AB4"].Value = "QC OUT";
            worksheet.Cells["AC4"].Value = "PTP";
            worksheet.Cells["AD4"].Value = "(+/-)";
            worksheet.Cells["AF4"].Value = "NEXT HR PLAN";
            worksheet.Cells["AG4"].Value = "ER min";
            worksheet.Cells["AH4"].Value = "ALL min";
            worksheet.Cells["AI4"].Value = "Eff%(LINE OUT)";
            worksheet.Cells["AJ4"].Value = "ER min";
            worksheet.Cells["AK4"].Value = "Eff%(QC OUT)";
            worksheet.Cells["AL4"].Value = "Remarks";

            worksheet.Cells["G5"].Value = "mo";
            worksheet.Cells["I5"].Value = "mo";
            worksheet.Cells["J5"].Value = "hel";
            worksheet.Cells["K5"].Value = "mo";
            worksheet.Cells["L5"].Value = "hel";

            using (var range = worksheet.Cells["A4:AL5"])
            {
                range.Style.Font.Bold = true;
                range.Style.Fill.PatternType = ExcelFillStyle.Solid;
                range.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(0, 120, 212));
                range.Style.Font.Color.SetColor(Color.White);
                range.Style.Border.BorderAround(ExcelBorderStyle.Thin);
            }

            int startRow = 6;
            int rowIndex = startRow;

            var availableLines = manufacturingData
                .Where(x => !string.IsNullOrEmpty(x.LineNo))
                .GroupBy(x => x.LineNo)
                .OrderBy(g => g.Key, LineNoComparer.Instance)
                .ToList();

            if (!availableLines.Any())
            {
                worksheet.Cells["A6"].Value = "No data available for selected date";
                using (var range = worksheet.Cells["A6:AL6"])
                {
                    range.Style.Font.Color.SetColor(Color.Red);
                    range.Style.Font.Bold = true;
                }

                return File(
                    package.GetAsByteArray(),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"HRS_REPORT_SEWING_{selectedDate:yyyy.MM.dd}.xlsx"
                );
            }

            foreach (var group in availableLines)
            {
                var order = group.First();
                int row = rowIndex;

                // ✅ SMV = SewingQty + HeatQty
                double totalSmv = Convert.ToDouble(order.SewingQty) + Convert.ToDouble(order.HeatQty);

                worksheet.Cells[row, 3].Value = order.LineNo;

                worksheet.Cells[row, 4].Value = order.Style?.StyleCode ?? order.StyleId.ToString();

                // E: smv = SewingSMV + HelperSMV
                worksheet.Cells[row, 5].Formula = $"={totalSmv}+0";

                // F: Sewing smv = SewingSMV 
                worksheet.Cells[row, 6].Value = Convert.ToDouble(order.SewingQty);

                worksheet.Cells[row, 7].Formula = $"=K{row}";

                worksheet.Cells[row, 8].Formula = $"=F{row}/G{row}";

                worksheet.Cells[row, 9].Value = Convert.ToDouble(order.LayMO);

                worksheet.Cells[row, 10].Formula = $"=L{row}";

                worksheet.Cells[row, 11].Value = Convert.ToDouble(order.MOQty);

                worksheet.Cells[row, 12].Value = Convert.ToDouble(order.HelperQty);

                worksheet.Cells[row, 13].Formula = $"=E{row}/(L{row}+K{row})";

                worksheet.Cells[row, 14].Value = Convert.ToDouble(order.Forecast);

                worksheet.Cells[row, 15].Formula = $"=(E{row}*N{row})/60";

                worksheet.Cells[row, 16].Formula = $"=SUM(K{row}+L{row})*9";

                worksheet.Cells[row, 17].Formula = $"=(O{row})/(P{row})";

                for (int hour = 1; hour <= 9; hour++)
                {
                    var hourRecord = hourlyData
                        .FirstOrDefault(x => x.LineNo == order.LineNo && x.Hour == hour);

                    int lineOutValue = hourRecord != null
                        ? hourRecord.QCOut
                        : 0;

                    worksheet.Cells[row, 17 + hour].Value = lineOutValue;
                }

                worksheet.Cells[row, 27].Formula = $"=SUM(R{row}:Z{row})";
                worksheet.Cells[row, 28].Formula = $"=AA{row}";
                worksheet.Cells[row, 29].Formula = $"=(AA{row})/(N{row})";
                worksheet.Cells[row, 30].Formula = $"=SUM(R{row}:Z{row})-N{row}";
                worksheet.Cells[row, 31].Formula = $"=AD{row}-(AD{row}*2)";
                worksheet.Cells[row, 32].Formula = $"=AE{row}/AF1";
                worksheet.Cells[row, 33].Formula = $"=E{row}*AA{row}";
                worksheet.Cells[row, 34].Formula = $"=(60*AF2*(K{row}+L{row}))";
                worksheet.Cells[row, 35].Formula = $"=(AG{row})/AH{row}";
                worksheet.Cells[row, 36].Formula = $"=E{row}*AB{row}";
                worksheet.Cells[row, 37].Formula = $"=(AJ{row})/AH{row}";

                rowIndex++;
            }

            int summaryRow = rowIndex;
            int totalRows = summaryRow - startRow;

            if (totalRows > 0)
            {
                worksheet.Cells[summaryRow, 3].Value = "TOTAL";

                worksheet.Cells[summaryRow, 7].Formula = $"=SUM(G{startRow}:G{summaryRow - 1})";
                worksheet.Cells[summaryRow, 9].Formula = $"=SUM(I{startRow}:I{summaryRow - 1})";
                worksheet.Cells[summaryRow, 10].Formula = $"=SUM(J{startRow}:J{summaryRow - 1})";
                worksheet.Cells[summaryRow, 11].Formula = $"=SUM(K{startRow}:K{summaryRow - 1})";
                worksheet.Cells[summaryRow, 12].Formula = $"=SUM(L{startRow}:L{summaryRow - 1})";
                worksheet.Cells[summaryRow, 14].Formula = $"=SUM(N{startRow}:N{summaryRow - 1})";
                worksheet.Cells[summaryRow, 15].Formula = $"=SUM(O{startRow}:O{summaryRow - 1})";
                worksheet.Cells[summaryRow, 16].Formula = $"=SUM(P{startRow}:P{summaryRow - 1})";
                worksheet.Cells[summaryRow, 17].Formula = $"=O{summaryRow}/P{summaryRow}";

                for (int c = 18; c <= 26; c++)
                {
                    string col = GetColumnLetter(c);
                    worksheet.Cells[summaryRow, c].Formula = $"=SUM({col}{startRow}:{col}{summaryRow - 1})";
                }

                worksheet.Cells[summaryRow, 27].Formula = $"=SUM(AA{startRow}:AA{summaryRow - 1})";
                worksheet.Cells[summaryRow, 28].Formula = $"=SUM(AB{startRow}:AB{summaryRow - 1})";
                worksheet.Cells[summaryRow, 29].Formula = $"=AA{summaryRow}/N{summaryRow}";
                worksheet.Cells[summaryRow, 30].Formula = $"=SUM(AD{startRow}:AD{summaryRow - 1})";
                worksheet.Cells[summaryRow, 33].Formula = $"=SUM(AG{startRow}:AG{summaryRow - 1})";
                worksheet.Cells[summaryRow, 34].Formula = $"=SUM(AH{startRow}:AH{summaryRow - 1})";
                worksheet.Cells[summaryRow, 35].Formula = $"=AG{summaryRow}/AH{summaryRow}";
                worksheet.Cells[summaryRow, 36].Formula = $"=SUM(AJ{startRow}:AJ{summaryRow - 1})";
                worksheet.Cells[summaryRow, 37].Formula = $"=AJ{summaryRow}/AH{summaryRow}";
            }

            var cpuLines = new[] { "POUCH", "PPD1", "PPD-02", "PPD-03" };
            var availableCpuLines = manufacturingData
                .Where(x => cpuLines.Contains(x.LineNo))
                .Select(x => x.LineNo)
                .Distinct()
                .ToList();

            if (availableCpuLines.Any())
            {
                int cpuStartRow = summaryRow + 2;
                int cpuRowIndex = cpuStartRow;

                foreach (var cpuLine in availableCpuLines)
                {
                    var cpuOrder = manufacturingData.FirstOrDefault(x => x.LineNo == cpuLine);
                    if (cpuOrder == null) continue;

                    int row = cpuRowIndex;

                    // ✅ SMV = SewingQty + HeatQty
                    double cpuTotalSmv = Convert.ToDouble(cpuOrder.SewingQty) + Convert.ToDouble(cpuOrder.HeatQty);

                    worksheet.Cells[row, 3].Value = cpuLine;
                    worksheet.Cells[row, 4].Value = cpuOrder.Style?.StyleCode ?? "CPU";

                    // E: smv = SewingSMV + HelperSMV
                    worksheet.Cells[row, 5].Formula = $"={cpuTotalSmv}+0";

                    // F: Sewing smv
                    worksheet.Cells[row, 6].Value = Convert.ToDouble(cpuOrder.SewingQty);

                    worksheet.Cells[row, 7].Value = Convert.ToDouble(cpuOrder.MOQty);
                    worksheet.Cells[row, 8].Formula = $"=F{row}/G{row}";
                    worksheet.Cells[row, 9].Value = Convert.ToDouble(cpuOrder.LayMO);
                    worksheet.Cells[row, 10].Value = Convert.ToDouble(cpuOrder.HelperQty);
                    worksheet.Cells[row, 11].Value = Convert.ToDouble(cpuOrder.MOQty);
                    worksheet.Cells[row, 12].Value = Convert.ToDouble(cpuOrder.HelperQty);
                    worksheet.Cells[row, 13].Formula = $"=E{row}/(L{row}+K{row})";
                    worksheet.Cells[row, 14].Value = Convert.ToDouble(cpuOrder.Forecast);
                    worksheet.Cells[row, 15].Formula = $"=(E{row}*N{row})/60";
                    worksheet.Cells[row, 16].Formula = $"=SUM(K{row}+L{row})*9";
                    worksheet.Cells[row, 17].Formula = $"=O{row}/P{row}";

                    for (int hour = 1; hour <= 9; hour++)
                    {
                        var hourRecord = hourlyData
                            .FirstOrDefault(x => x.LineNo == cpuLine && x.Hour == hour);

                        int lineOutValue = hourRecord != null
                            ? hourRecord.QCOut
                            : 0;

                        worksheet.Cells[row, 17 + hour].Value = lineOutValue;
                    }

                    worksheet.Cells[row, 27].Formula = $"=SUM(R{row}:Z{row})";
                    worksheet.Cells[row, 28].Formula = $"=AA{row}";
                    worksheet.Cells[row, 29].Formula = $"=AA{row}/N{row}";
                    worksheet.Cells[row, 30].Formula = $"=SUM(R{row}:Z{row})-N{row}";
                    worksheet.Cells[row, 31].Formula = $"=AD{row}-(AD{row}*2)";
                    worksheet.Cells[row, 32].Formula = $"=AE{row}/AF1";
                    worksheet.Cells[row, 33].Formula = $"=E{row}*AA{row}";
                    worksheet.Cells[row, 34].Formula = $"=(60*AF2*(K{row}+L{row}))";
                    worksheet.Cells[row, 35].Formula = $"=AG{row}/AH{row}";
                    worksheet.Cells[row, 36].Formula = $"=E{row}*AB{row}";
                    worksheet.Cells[row, 37].Formula = $"=AJ{row}/AH{row}";

                    cpuRowIndex++;
                }

                if (cpuRowIndex > cpuStartRow)
                {
                    int cpuSummaryRow = cpuRowIndex;
                    worksheet.Cells[cpuSummaryRow, 3].Value = "CPU TTL";

                    for (int c = 7; c <= 37; c++)
                    {
                        if (c != 8 && c != 14 && c != 17 && c != 29)
                        {
                            worksheet.Cells[cpuSummaryRow, c].Formula =
                                $"=SUM({GetColumnLetter(c)}{cpuStartRow}:{GetColumnLetter(c)}{cpuSummaryRow - 1})";
                        }
                    }
                }
            }

            var finishingLines = new[] { "BTN", "IRONING", "QC OUT", "HANG TAG", "KITTING TAG", "FOLDING", "POLY BAG", "CTN" };
            var availableFinishing = manufacturingData
                .Where(x => finishingLines.Contains(x.LineNo))
                .Select(x => x.LineNo)
                .Distinct()
                .ToList();

            if (availableFinishing.Any())
            {
                int finishStartRow = (availableCpuLines.Any() ? (summaryRow + 2 + availableCpuLines.Count + 2) : summaryRow + 2);

                worksheet.Cells[finishStartRow, 3].Value = "HOURS";
                worksheet.Cells[finishStartRow + 2, 12].Value = "FINISHING";

                int paintRow = finishStartRow + 4;

                worksheet.Cells[paintRow, 2].Value = "PAINTING";
                for (int i = 1; i <= 9; i++)
                {
                    worksheet.Cells[paintRow, 3 + i].Value = i.ToString();
                }
                worksheet.Cells[paintRow, 22].Value = "TTL";

                int finishRowIndex = paintRow + 1;
                foreach (var process in availableFinishing)
                {
                    var finishOrder = manufacturingData.FirstOrDefault(x => x.LineNo == process);
                    if (finishOrder == null) continue;

                    int row = finishRowIndex;
                    worksheet.Cells[row, 3].Value = process;
                    worksheet.Cells[row, 4].Value = finishOrder.Style?.StyleCode ?? "";

                    for (int hour = 1; hour <= 9; hour++)
                    {
                        var hourRecord = hourlyData
                            .FirstOrDefault(x => x.LineNo == process && x.Hour == hour);

                        int qcOutValue = hourRecord != null
                            ? hourRecord.QCOut
                            : 0;

                        worksheet.Cells[row, 3 + hour].Value = qcOutValue;
                    }

                    worksheet.Cells[row, 23].Formula = $"=SUM(D{row}:V{row})";
                    finishRowIndex++;
                }

                if (finishRowIndex > paintRow + 1)
                {
                    int totalRow = finishRowIndex;
                    worksheet.Cells[totalRow, 3].Value = "TOTAL";

                    for (int c = 4; c <= 12; c++)
                    {
                        worksheet.Cells[totalRow, c].Formula =
                            $"=SUM({GetColumnLetter(c)}{paintRow + 1}:{GetColumnLetter(c)}{totalRow - 1})";
                    }
                    worksheet.Cells[totalRow, 23].Formula = $"=SUM(W{paintRow + 1}:W{totalRow - 1})";
                }
            }

            int lastRow = worksheet.Dimension?.End.Row ?? 6;

            worksheet.Cells[worksheet.Dimension.Address].AutoFitColumns();

            using (var range = worksheet.Cells[$"Q{startRow}:Q{lastRow}"])
            {
                range.Style.Numberformat.Format = "0.00%";
            }

            using (var range = worksheet.Cells[$"AI{startRow}:AK{lastRow}"])
            {
                range.Style.Numberformat.Format = "0.00%";
            }

            using (var range = worksheet.Cells[$"A4:AL{lastRow}"])
            {
                range.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Right.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
            }

            return File(
                package.GetAsByteArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"HRS_REPORT_SEWING_{selectedDate:yyyy.MM.dd}.xlsx"
            );
        }
    }

    private string GetColumnLetter(int colIndex)
    {
        string column = "";
        while (colIndex > 0)
        {
            int remainder = (colIndex - 1) % 26;
            column = (char)('A' + remainder) + column;
            colIndex = (colIndex - 1) / 26;
        }
        return column;
    }
}