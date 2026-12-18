using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class PurchaseOrderImportResult
{
    public int NewOrders { get; set; }
    public int NewStyles { get; set; }
    public int NewColors { get; set; }
    public int Skipped { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> InsertedItems { get; set; } = new();
    public List<string> SkippedItems { get; set; } = new();
}

public class PurchaseOrderService
{
    private readonly AppDbContext _db;
    private readonly BuyerNameService _buyers;

    public PurchaseOrderService(AppDbContext db, BuyerNameService buyers)
    {
        _db = db;
        _buyers = buyers;
    }

    public async Task<List<PurchaseOrder>> SearchAsync(string? term)
    {
        var query = _db.PurchaseOrders.Include(p => p.Style).Include(p => p.StyleColor).Include(p => p.Sizes).AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            query = query.Where(p => p.PONumber.Contains(term) || p.Style.StyleCode.Contains(term));
            return await query.OrderByDescending(p => p.PurchaseOrderId).ToListAsync();
        }
        return await query.OrderByDescending(p => p.PurchaseOrderId).Take(10).ToListAsync();
    }

    // One page of purchase orders for the list screen: searched, split into buyer tabs and paged.
    public async Task<PurchaseOrderListViewModel> GetPageAsync(string? term, string? buyer, int page, int pageSize)
    {
        var query = _db.PurchaseOrders.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            term = term.Trim();
            query = query.Where(p => p.PONumber.Contains(term) || p.Style.StyleCode.Contains(term)
                || (p.StyleColor != null && p.StyleColor.ColorCode.Contains(term)));
        }

        var rows = (await query
                .OrderByDescending(p => p.PurchaseOrderId)
                .Select(p => new
                {
                    p.PurchaseOrderId,
                    p.PONumber,
                    p.Style.StyleCode,
                    Customer = p.Style.Customer.CustomerName,
                    Colour = p.StyleColor != null ? p.StyleColor.ColorCode : "",
                    p.Quantity,
                    p.Tolerance
                })
                .ToListAsync())
            .Select(p => new PurchaseOrderRow(p.PurchaseOrderId, p.PONumber, p.StyleCode, _buyers.Resolve(p.Customer), p.Colour, p.Quantity, p.Tolerance))
            .ToList();

        var tabs = rows.GroupBy(r => r.BuyerName)
            .OrderBy(g => g.Key)
            .Select(g => new StyleBuyerTab(g.Key, g.Count()))
            .ToList();

        var shown = string.IsNullOrWhiteSpace(buyer)
            ? rows
            : rows.Where(r => string.Equals(r.BuyerName, buyer, StringComparison.OrdinalIgnoreCase)).ToList();

        var model = new PurchaseOrderListViewModel
        {
            Query = term,
            Buyer = buyer,
            PageSize = pageSize,
            Tabs = tabs,
            AllCount = rows.Count,
            TotalCount = shown.Count,
            TotalQuantity = shown.Sum(r => r.Quantity),
            StyleCount = shown.Select(r => r.StyleCode).Distinct().Count()
        };
        model.Page = Math.Min(Math.Max(1, page), model.TotalPages);
        model.Items = shown.Skip((model.Page - 1) * pageSize).Take(pageSize).ToList();
        return model;
    }

    public Task<PurchaseOrder?> GetAsync(int id) =>
        _db.PurchaseOrders.Include(p => p.Sizes).FirstOrDefaultAsync(p => p.PurchaseOrderId == id);

    public Task<bool> DuplicateExistsAsync(string poNumber, int styleId, int? styleColorId, int? excludeId = null) =>
        _db.PurchaseOrders.AnyAsync(p => p.PONumber == poNumber && p.StyleId == styleId && p.StyleColorId == styleColorId
            && (excludeId == null || p.PurchaseOrderId != excludeId));

    public async Task<List<StyleOption>> GetStyleOptionsAsync()
    {
        var styles = await _db.Styles.Include(s => s.Colors).ThenInclude(c => c.Sizes).OrderBy(s => s.StyleCode).ToListAsync();
        return styles.Select(s => new StyleOption
        {
            StyleId = s.StyleId,
            StyleCode = s.StyleCode,
            Colors = s.Colors.Select(c => new StyleColorOption
            {
                StyleColorId = c.StyleColorId,
                ColorCode = c.ColorCode,
                Sizes = c.Sizes.OrderBy(sz => sz.SortOrder).Select(sz => sz.SizeCode).ToList()
            }).ToList()
        }).ToList();
    }

    public static int CalculateFinalQty(int qty, decimal tolerancePercent) =>
        qty + (int)Math.Round(qty * tolerancePercent / 100m, MidpointRounding.AwayFromZero);

    public async Task<PurchaseOrder> SaveAsync(PurchaseOrderFormViewModel model)
    {
        PurchaseOrder po;
        if (model.PurchaseOrderId == 0)
        {
            po = new PurchaseOrder();
            _db.PurchaseOrders.Add(po);
        }
        else
        {
            po = await _db.PurchaseOrders.Include(p => p.Sizes).FirstAsync(p => p.PurchaseOrderId == model.PurchaseOrderId);
            _db.PurchaseOrderSizes.RemoveRange(po.Sizes);
            po.Sizes.Clear();
            po.ModifiedDate = DateTime.UtcNow;
        }

        po.StyleId = model.StyleId;
        po.StyleColorId = model.StyleColorId;
        po.PONumber = model.PONumber;
        po.Tolerance = model.Tolerance;

        foreach (var row in model.Sizes.Where(s => !string.IsNullOrWhiteSpace(s.SizeCode)))
        {
            po.Sizes.Add(new PurchaseOrderSize
            {
                SizeCode = row.SizeCode,
                Qty = row.Qty,
                FinalQty = CalculateFinalQty(row.Qty, model.Tolerance)
            });
        }
        po.Quantity = po.Sizes.Sum(s => s.FinalQty);

        await _db.SaveChangesAsync();
        return po;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var po = await GetAsync(id);
        if (po is null) return false;

        var inUse = await _db.LineInRecords.AnyAsync(r => r.PurchaseOrderId == id)
            || await _db.HourlyProductions.AnyAsync(h => h.PurchaseOrderId == id);
        if (inUse) return false;

        _db.PurchaseOrderSizes.RemoveRange(po.Sizes);
        _db.PurchaseOrders.Remove(po);
        await _db.SaveChangesAsync();
        return true;
    }

    // Mirrors the legacy Excel PO import: sniffs PO/Style/Buyer/Color/Size/Qty/Tolerance columns,
    // skips POs that already exist (matched on PO number + style + color), converts a decimal
    // tolerance fraction (e.g. 0.05) to a percentage the same way the desktop importer did.
    private static string Describe(string po, string style, string colour) =>
        colour.Length > 0 ? $"PO {po} - {style} - {colour}" : $"PO {po} - {style}";

    public async Task<PurchaseOrderImportResult> ImportExcelAsync(Stream fileStream)
    {
        var result = new PurchaseOrderImportResult();
        using var package = new ExcelPackage(fileStream);
        var sheet = package.Workbook.Worksheets.FirstOrDefault();
        if (sheet is null || sheet.Dimension is null)
        {
            result.Errors.Add("The uploaded file has no data.");
            return result;
        }

        var columnMap = new Dictionary<string, int>();
        for (var col = 1; col <= sheet.Dimension.End.Column; col++)
        {
            var header = sheet.Cells[1, col].Text.Trim().ToLowerInvariant();
            if (header.Contains("po")) columnMap["po"] = col;
            else if (header.Contains("style")) columnMap["style"] = col;
            else if (header == "buyer" || header.Contains("customer")) columnMap["buyer"] = col;
            else if (header.Contains("color") || header.Contains("colour")) columnMap["color"] = col;
            else if (header.Contains("size")) columnMap["size"] = col;
            else if (header.Contains("qty") || header.Contains("quantity")) columnMap["qty"] = col;
            else if (header.Contains("tolerance")) columnMap["tolerance"] = col;
        }

        if (!columnMap.ContainsKey("po") || !columnMap.ContainsKey("style") || !columnMap.ContainsKey("size") || !columnMap.ContainsKey("qty"))
        {
            result.Errors.Add("Could not find PO, Style, Size, and Qty columns in the header row.");
            return result;
        }

        var grouped = new Dictionary<(string Po, string Style, string Color), (decimal Tolerance, string Buyer, List<(string Size, int Qty)> Sizes)>();
        for (var row = 2; row <= sheet.Dimension.End.Row; row++)
        {
            var poNumber = sheet.Cells[row, columnMap["po"]].Text.Trim();
            var styleCode = sheet.Cells[row, columnMap["style"]].Text.Trim().ToUpperInvariant();
            var colorCode = columnMap.TryGetValue("color", out var colorCol) ? sheet.Cells[row, colorCol].Text.Trim().ToUpperInvariant() : string.Empty;
            var sizeCode = sheet.Cells[row, columnMap["size"]].Text.Trim().ToUpperInvariant();
            var buyer = columnMap.TryGetValue("buyer", out var buyerCol) ? sheet.Cells[row, buyerCol].Text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(poNumber) || string.IsNullOrWhiteSpace(styleCode) || string.IsNullOrWhiteSpace(sizeCode))
                continue;

            var qty = int.TryParse(sheet.Cells[row, columnMap["qty"]].Text.Trim(), out var q) ? q : 0;
            decimal tolerancePercent = 0;
            if (columnMap.TryGetValue("tolerance", out var tolCol))
            {
                var raw = sheet.Cells[row, tolCol].Text.Trim();
                if (decimal.TryParse(raw, out var t))
                    tolerancePercent = t <= 1 ? t * 100 : t; // legacy: fraction like 0.05 => 5%
            }

            var key = (poNumber, styleCode, colorCode);
            if (!grouped.TryGetValue(key, out var entry))
            {
                entry = (tolerancePercent, buyer, new List<(string, int)>());
            }
            entry.Sizes.Add((sizeCode, qty));
            grouped[key] = entry;
        }

        var customers = await _db.Customers.ToListAsync();

        foreach (var kvp in grouped)
        {
            var (poNumber, styleCode, colorCode) = kvp.Key;
            var style = await _db.Styles
                .Include(s => s.Colors).ThenInclude(c => c.Sizes)
                .FirstOrDefaultAsync(s => s.StyleCode == styleCode);

            // a style that is not in PTS yet is created from the PO file, so styles need no upload of their own
            if (style is null)
            {
                if (string.IsNullOrWhiteSpace(kvp.Value.Buyer))
                {
                    result.Errors.Add($"Style '{styleCode}' is new and the file has no Buyer for it - PO {poNumber} skipped.");
                    continue;
                }

                var buyerName = _buyers.Resolve(kvp.Value.Buyer);
                var customer = customers.FirstOrDefault(c => _buyers.Resolve(c.CustomerName) == buyerName);
                if (customer is null)
                {
                    customer = new Customer { CustomerName = buyerName, CustomerType = "Buyer" };
                    _db.Customers.Add(customer);
                    customers.Add(customer);
                }

                style = new Style { StyleCode = styleCode, Customer = customer };
                _db.Styles.Add(style);
                result.NewStyles++;
            }

            StyleColor? styleColor = null;
            if (colorCode.Length > 0)
            {
                styleColor = style.Colors.FirstOrDefault(c => string.Equals(c.ColorCode?.Trim(), colorCode, StringComparison.OrdinalIgnoreCase));
                if (styleColor is null)
                {
                    styleColor = new StyleColor { ColorCode = colorCode, ModifiedDate = DateTime.UtcNow, Sizes = new List<StyleColorSize>() };
                    style.Colors.Add(styleColor);
                    result.NewColors++;
                }

                // the database ignores capitals and spaces in a size code ("OneSize" = "ONESIZE"), so compare the same way here
                foreach (var size in kvp.Value.Sizes.Select(s => s.Size.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!styleColor.Sizes.Any(z => string.Equals(z.SizeCode?.Trim(), size, StringComparison.OrdinalIgnoreCase)))
                        styleColor.Sizes.Add(new StyleColorSize { SizeCode = size, SortOrder = SizeSorter.SortOrderFor(size) });
                }
            }
            await _db.SaveChangesAsync(); // the style / colour need their ids for the duplicate check below

            var exists = await DuplicateExistsAsync(poNumber, style.StyleId, styleColor?.StyleColorId);
            if (exists)
            {
                result.Skipped++;
                result.SkippedItems.Add(Describe(poNumber, styleCode, colorCode));
                continue;
            }

            var po = new PurchaseOrder
            {
                StyleId = style.StyleId,
                StyleColorId = styleColor?.StyleColorId,
                PONumber = poNumber,
                Tolerance = kvp.Value.Tolerance,
                SourceSystem = SourceSystem.Pts
            };
            foreach (var (size, qty) in kvp.Value.Sizes)
            {
                po.Sizes.Add(new PurchaseOrderSize { SizeCode = size, Qty = qty, FinalQty = CalculateFinalQty(qty, kvp.Value.Tolerance) });
            }
            po.Quantity = po.Sizes.Sum(s => s.FinalQty);

            _db.PurchaseOrders.Add(po);
            result.NewOrders++;
            result.InsertedItems.Add(Describe(poNumber, styleCode, colorCode));
        }

        await _db.SaveChangesAsync();
        return result;
    }
}
