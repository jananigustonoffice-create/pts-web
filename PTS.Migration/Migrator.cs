using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Migration;

// One-time migration: reads the legacy PTS + INVENTRY databases (read-only) and writes once into
// PTS_Web. Real production data showed that HourlyTracking/RecorderMaster/MOMaster/LineRecorderMaster
// reference style codes and PO numbers that mostly live in the legacy StyleMaster table or, for many
// records, only in the external INVENTRY ERP (RecorderMaster.POID matches INVENTRY's
// MODEL_STYLE_ORDER_SIZE.LIST_NO directly - verified against live data before writing this). Both
// PTS's own POMaster/StyleDetails tables turned out to hold small amounts of disconnected test data,
// not real production orders, so this migrator resolves/creates Style and PurchaseOrder rows on demand
// from whichever source actually has the data, rather than assuming PTS's own master tables are complete.
public class Migrator
{
    private readonly LegacyReader _reader;
    private readonly AppDbContext _db;
    private readonly List<string> _warnings = new();
    private readonly Dictionary<string, int> _counts = new();

    private readonly Dictionary<int, int> _customerMap = new();
    private readonly Dictionary<int, int> _factoryMap = new();
    private readonly Dictionary<string, int> _styleMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _poMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int StyleId, string ColorCode), int> _styleColorMap = new();

    private Dictionary<string, LegacyStyleMaster> _styleMasterByCode = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, InventoryBuyer> _buyerByCode = new(StringComparer.OrdinalIgnoreCase);
    private ILookup<string, InventoryModelStyle> _modelStylesByModel = Enumerable.Empty<InventoryModelStyle>().ToLookup(x => x.Model);
    private int? _legacyImportCustomerId;

    public Migrator(LegacyReader reader, AppDbContext db)
    {
        _reader = reader;
        _db = db;
    }

    public async Task RunAsync()
    {
        Console.WriteLine("Loading reference data (StyleMaster, INVENTRY BUYER/MODEL_STYLE)...");
        var styleMasterRows = await _reader.GetStyleMasterAsync();
        _styleMasterByCode = styleMasterRows.GroupBy(s => s.StyleCode).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        try
        {
            var buyers = await _reader.GetInventoryBuyersAsync();
            _buyerByCode = buyers.GroupBy(b => b.BuyerCode).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var modelStyles = await _reader.GetInventoryModelStylesAsync();
            _modelStylesByModel = modelStyles.ToLookup(m => m.Model, StringComparer.OrdinalIgnoreCase);
            Console.WriteLine($"  INVENTRY reference loaded: {buyers.Count} buyers, {modelStyles.Count} model/style/color rows.");
        }
        catch (Exception ex)
        {
            _warnings.Add($"Could not reach INVENTRY reference data ({ex.Message}) - style/PO resolution will fall back to PTS-only data.");
        }

        await MigrateCustomersAsync();
        await MigrateFactoriesAsync();
        await MigrateDepartmentReasonsAsync();
        await MigrateStyleMasterAsync();
        await MigratePoMasterAsync();
        await MigrateForecastsAsync();
        await MigrateManufacturingOrdersAsync();
        await MigrateLineInRecordsAsync();
        await MigrateHourlyTrackingAsync();
        await MigrateIeRecordsAsync();

        PrintSummary();
    }

    // ---------- Master data ----------

    private async Task MigrateCustomersAsync()
    {
        var rows = await _reader.GetCustomersAsync();
        foreach (var c in rows)
        {
            var entity = new Customer { CustomerName = c.CustomerName, CustomerType = string.IsNullOrWhiteSpace(c.CustomerType) ? "External" : c.CustomerType };
            _db.Customers.Add(entity);
            await _db.SaveChangesAsync();
            _customerMap[c.CustomerId] = entity.CustomerId;
        }
        _counts["Customers"] = rows.Count;
    }

    private async Task<int> GetOrCreateLegacyImportCustomerAsync()
    {
        if (_legacyImportCustomerId.HasValue) return _legacyImportCustomerId.Value;
        var existing = await _db.Customers.FirstOrDefaultAsync(c => c.CustomerName == "Legacy Import");
        if (existing is not null) { _legacyImportCustomerId = existing.CustomerId; return existing.CustomerId; }

        var entity = new Customer { CustomerName = "Legacy Import", CustomerType = "Internal" };
        _db.Customers.Add(entity);
        await _db.SaveChangesAsync();
        _legacyImportCustomerId = entity.CustomerId;
        return entity.CustomerId;
    }

    private async Task<int> GetOrCreateCustomerFromBuyerAsync(string buyerCode)
    {
        if (!_buyerByCode.TryGetValue(buyerCode, out var buyer))
            return await GetOrCreateLegacyImportCustomerAsync();

        var existing = await _db.Customers.FirstOrDefaultAsync(c => c.CustomerName == buyer.BuyerName);
        if (existing is not null) return existing.CustomerId;

        var entity = new Customer { CustomerName = string.IsNullOrWhiteSpace(buyer.BuyerName) ? buyerCode : buyer.BuyerName, CustomerType = "Buyer" };
        _db.Customers.Add(entity);
        await _db.SaveChangesAsync();
        return entity.CustomerId;
    }

    private async Task MigrateFactoriesAsync()
    {
        var factories = await _reader.GetFactoriesAsync();
        var lines = await _reader.GetFactoryLinesAsync();

        foreach (var f in factories)
        {
            var entity = new Factory
            {
                FactoryCode = f.FactoryCode,
                FactoryName = f.FactoryName,
                WorkingHours = f.WorkingHours,
                CycleTime = f.WorkingHours, // legacy Factory.CTime column does not exist in production; desktop app itself defaults CTime = WorkingHours
                NoOfLines = f.NoOfLines,
                CreatedDate = f.CreatedDate,
                ModifiedDate = f.ModifiedDate
            };
            _db.Factories.Add(entity);
            await _db.SaveChangesAsync();
            _factoryMap[f.FactoryId] = entity.FactoryId;

            foreach (var l in lines.Where(l => l.FactoryId == f.FactoryId))
            {
                _db.FactoryLines.Add(new FactoryLine { FactoryId = entity.FactoryId, LineNo = l.LineNo, CreatedDate = l.CreatedDate, ModifiedDate = l.ModifiedDate });
            }
        }
        await _db.SaveChangesAsync();
        _counts["Factories"] = factories.Count;
        _counts["FactoryLines"] = lines.Count;
    }

    private async Task MigrateDepartmentReasonsAsync()
    {
        var rows = await _reader.GetDepartmentReasonsAsync();
        foreach (var r in rows.GroupBy(r => r.ReasonCode).Select(g => g.First()))
            _db.DepartmentReasons.Add(new DepartmentReason { Department = r.Department, ReasonCode = r.ReasonCode, Reason = r.Reason });
        await _db.SaveChangesAsync();
        _counts["DepartmentReasons"] = rows.Count;
    }

    private async Task MigrateStyleMasterAsync()
    {
        foreach (var s in _styleMasterByCode.Values)
            await EnsureStyleAsync(s.StyleCode);
        _counts["Styles (from PTS StyleMaster)"] = _styleMap.Count;
    }

    // Resolves a style code to a new Style row, creating it on demand: PTS.StyleMaster first,
    // then INVENTRY.MODEL_STYLE (also creating StyleColor rows from its color list), else a
    // placeholder under the "Legacy Import" customer.
    private async Task<int> EnsureStyleAsync(string rawCode)
    {
        var code = (rawCode ?? string.Empty).Trim();
        if (code.Length == 0) code = "UNKNOWN";
        if (_styleMap.TryGetValue(code, out var existingId)) return existingId;

        if (_styleMasterByCode.TryGetValue(code, out var sm))
        {
            var customerId = _customerMap.TryGetValue(sm.CustomerId, out var mapped) ? mapped : await GetOrCreateLegacyImportCustomerAsync();
            var entity = new Style
            {
                CustomerId = customerId,
                StyleCode = code,
                SewingQty = sm.SewingQty,
                HelperQty = sm.HelperQty,
                HeatQty = sm.HeatQty,
                TotalQty = sm.TotalQty,
                SourceSystem = SourceSystem.Pts
            };
            _db.Styles.Add(entity);
            await _db.SaveChangesAsync();
            _styleMap[code] = entity.StyleId;
            return entity.StyleId;
        }

        var inventoryRows = _modelStylesByModel[code].ToList();
        if (inventoryRows.Count > 0)
        {
            var buyerCode = inventoryRows.First().BuyerCode;
            var customerId = await GetOrCreateCustomerFromBuyerAsync(buyerCode);
            var smv = inventoryRows.First().SMV;
            var entity = new Style
            {
                CustomerId = customerId,
                StyleCode = code,
                SewingQty = 0,
                HelperQty = 0,
                HeatQty = 0,
                TotalQty = smv,
                SourceSystem = SourceSystem.Inventory
            };
            _db.Styles.Add(entity);
            await _db.SaveChangesAsync();
            _styleMap[code] = entity.StyleId;

            foreach (var color in inventoryRows.Select(r => r.Color).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase))
                await EnsureStyleColorAsync(entity.StyleId, color);

            return entity.StyleId;
        }

        var placeholder = new Style
        {
            CustomerId = await GetOrCreateLegacyImportCustomerAsync(),
            StyleCode = code,
            SourceSystem = SourceSystem.Pts
        };
        _db.Styles.Add(placeholder);
        await _db.SaveChangesAsync();
        _styleMap[code] = placeholder.StyleId;
        _warnings.Add($"Style code '{code}' was not found in PTS StyleMaster or INVENTRY MODEL_STYLE - created as a bare placeholder.");
        return placeholder.StyleId;
    }

    private async Task<int?> EnsureStyleColorAsync(int styleId, string? colorCode)
    {
        if (string.IsNullOrWhiteSpace(colorCode)) return null;
        var key = (styleId, colorCode.Trim());
        if (_styleColorMap.TryGetValue(key, out var existingId)) return existingId;

        var entity = new StyleColor { StyleId = styleId, ColorCode = colorCode.Trim(), ModifiedDate = DateTime.UtcNow };
        _db.StyleColors.Add(entity);
        await _db.SaveChangesAsync();
        _styleColorMap[key] = entity.StyleColorId;
        return entity.StyleColorId;
    }

    // ---------- Purchase orders ----------

    // PurchaseOrder's real uniqueness constraint is (PONumber, StyleId, StyleColorId). Two independent
    // legacy sources can coincidentally produce the same PONumber text (e.g. a POMaster.PONumber value
    // and an unrelated RecorderMaster.POID that happens to stringify the same way), so every PO creation
    // path funnels through here to dedupe against that same tuple, not just against its own raw source id.
    private readonly Dictionary<(string PONumber, int StyleId, int? StyleColorId), int> _poByTuple = new();

    private async Task<int> CreateOrGetPurchaseOrderAsync(string poNumber, int styleId, int? styleColorId, int quantity, decimal tolerance, SourceSystem source, IEnumerable<(string SizeCode, int Qty, int FinalQty)>? sizes = null)
    {
        var tupleKey = (poNumber.Trim(), styleId, styleColorId);
        if (_poByTuple.TryGetValue(tupleKey, out var existingId)) return existingId;

        var entity = new PurchaseOrder
        {
            StyleId = styleId,
            StyleColorId = styleColorId,
            PONumber = poNumber.Trim(),
            Quantity = quantity,
            Tolerance = tolerance,
            SourceSystem = source
        };
        if (sizes is not null)
            foreach (var s in sizes)
                entity.Sizes.Add(new PurchaseOrderSize { SizeCode = s.SizeCode, Qty = s.Qty, FinalQty = s.FinalQty });

        _db.PurchaseOrders.Add(entity);
        await _db.SaveChangesAsync();
        _poByTuple[tupleKey] = entity.PurchaseOrderId;
        return entity.PurchaseOrderId;
    }

    private async Task MigratePoMasterAsync()
    {
        var rows = await _reader.GetPoMasterAsync();
        foreach (var po in rows)
        {
            var styleId = await EnsureStyleAsync(po.StyleId);
            var styleColorId = await EnsureStyleColorAsync(styleId, po.Colour);
            var details = await _reader.GetPoDetailAsync(po.POId);
            var sizes = details.Select(d => (d.Sizes, d.Qty, d.Qty + (int)Math.Round(d.Qty * (d.Tolerance ?? 0) / 100m)));

            var newId = await CreateOrGetPurchaseOrderAsync(po.PONumber, styleId, styleColorId, po.Quantity, po.Tolerance ?? 0, SourceSystem.Pts, sizes);
            _poMap[po.POId.ToString()] = newId;
        }
        _counts["PurchaseOrders (from PTS POMaster)"] = rows.Count;
    }

    // Historical operational rows (RecorderMaster.POID, HourlyTracking.PONum) turned out to reference
    // INVENTRY's MODEL_STYLE_ORDER_SIZE.LIST_NO directly, not PTS's own POMaster. Rather than
    // reconstructing the exact original PO catalog from INVENTRY (a much larger, loosely-related
    // company-wide ERP), this creates a minimal PurchaseOrder header from the historical record itself -
    // enough to browse/report on correctly. It won't carry the original per-size order ceiling, so the
    // new app's PO-quantity check will simply have nothing to compare against for these legacy orders.
    private async Task<int> EnsurePurchaseOrderAsync(string rawId, int styleId, string? colorCode, int knownQty)
    {
        var key = rawId.Trim();
        if (_poMap.TryGetValue(key, out var existingId)) return existingId;

        var styleColorId = await EnsureStyleColorAsync(styleId, colorCode);
        var newId = await CreateOrGetPurchaseOrderAsync(key, styleId, styleColorId, knownQty, 0, SourceSystem.Inventory);
        _poMap[key] = newId;
        return newId;
    }

    // ---------- Operational data ----------

    private async Task MigrateForecastsAsync()
    {
        var rows = await _reader.GetForecastsAsync();
        var skipped = 0;
        foreach (var f in rows)
        {
            if (!decimal.TryParse(f.Forecast, out var qty)) { skipped++; continue; }
            var styleId = await EnsureStyleAsync(f.StyleCode);
            if (!_factoryMap.TryGetValue(f.FactoryId, out var factoryId)) { skipped++; continue; }

            _db.ProductionForecasts.Add(new ProductionForecast
            {
                FactoryId = factoryId,
                LineNo = f.LineNo,
                StyleId = styleId,
                RecordedDate = f.RecordedDate.Date,
                ForecastQty = qty,
                CreatedBy = f.CreatedBy,
                CreatedDate = f.CreatedDate,
                ModifiedDate = f.ModifiedDate
            });
        }
        await SaveIgnoringDuplicatesAsync();
        _counts["ProductionForecasts"] = rows.Count - skipped;
        if (skipped > 0) _warnings.Add($"Skipped {skipped} LineRecorderMaster rows (non-numeric forecast or unknown factory).");
    }

    private async Task MigrateManufacturingOrdersAsync()
    {
        var rows = await _reader.GetManufacturingOrdersAsync();
        var skipped = 0;
        foreach (var m in rows)
        {
            if (!_factoryMap.TryGetValue(m.FactoryId, out var factoryId)) { skipped++; continue; }
            var styleId = await EnsureStyleAsync(m.StyleCode);

            _db.ManufacturingOrders.Add(new ManufacturingOrder
            {
                Date = m.Date.Date,
                FactoryId = factoryId,
                LineNo = m.LineNo,
                StyleId = styleId,
                Forecast = m.Forecast,
                SMV = m.SMV,
                MOQty = m.MOQty,
                HelperQty = m.Helper,
                LayMO = m.LayMO,
                LayHelper = m.LayHelper,
                CreatedDate = m.CreatedDate,
                ModifiedDate = m.ModifiedDate
            });
        }
        await SaveIgnoringDuplicatesAsync();
        _counts["ManufacturingOrders"] = rows.Count - skipped;
        if (skipped > 0) _warnings.Add($"Skipped {skipped} MOMaster rows (unknown factory).");
    }

    private async Task MigrateLineInRecordsAsync()
    {
        var masters = await _reader.GetRecorderMasterAsync();
        var details = await _reader.GetRecorderDetailsAsync();
        var detailsByRecorder = details.ToLookup(d => d.RecorderId);
        var skipped = 0;

        foreach (var rm in masters)
        {
            if (!_factoryMap.TryGetValue(rm.FactoryId, out var factoryId)) { skipped++; continue; }
            var styleId = await EnsureStyleAsync(rm.StyleCode);
            var rowDetails = detailsByRecorder[rm.RecorderId].ToList();
            var qty = rowDetails.Sum(d => d.Quantity);
            var poId = await EnsurePurchaseOrderAsync(rm.POId.ToString(), styleId, rm.ColorCode, qty);

            var entity = new LineInRecord
            {
                PurchaseOrderId = poId,
                StyleId = styleId,
                FactoryId = factoryId,
                LineNo = rm.LineNo,
                ColorCode = rm.ColorCode,
                RecordedDate = rm.RecordedDate
            };
            foreach (var d in rowDetails)
                entity.Sizes.Add(new LineInRecordSize { SizeCode = d.Size, Quantity = d.Quantity });

            _db.LineInRecords.Add(entity);
        }
        await SaveIgnoringDuplicatesAsync();
        _counts["LineInRecords"] = masters.Count - skipped;
        _counts["LineInRecordSizes"] = details.Count;
        if (skipped > 0) _warnings.Add($"Skipped {skipped} RecorderMaster rows (unknown factory).");
    }

    private async Task MigrateHourlyTrackingAsync()
    {
        var rows = await _reader.GetHourlyTrackingAsync();
        var skipped = 0;

        foreach (var h in rows)
        {
            if (!_factoryMap.TryGetValue(h.FactoryId, out var factoryId)) { skipped++; continue; }
            var styleId = await EnsureStyleAsync(h.StyleCode);
            var poRawId = h.PONum?.ToString() ?? $"HT-{h.FactoryId}-{h.LineNo}-{styleId}";
            var poId = await EnsurePurchaseOrderAsync(poRawId, styleId, h.ColurCode, h.LineIn);

            _db.HourlyProductions.Add(new HourlyProduction
            {
                FactoryId = factoryId,
                LineNo = h.LineNo,
                Hour = h.Hour,
                LineIn = h.LineIn,
                QCOut = h.QCOut,
                RecordedDate = h.RecordedDate,
                StyleId = styleId,
                PurchaseOrderId = poId,
                ColorCode = h.ColurCode ?? string.Empty,
                Reason = h.Reason,
                EnteredBy = h.EnterBy ?? string.Empty
            });
        }
        await SaveIgnoringDuplicatesAsync();
        _counts["HourlyProductions"] = rows.Count - skipped;
        if (skipped > 0) _warnings.Add($"Skipped {skipped} HourlyTracking rows (unknown factory).");
    }

    private async Task MigrateIeRecordsAsync()
    {
        var rows = await _reader.GetIeRecordsAsync();
        var skipped = 0;

        foreach (var ie in rows)
        {
            if (!_factoryMap.TryGetValue(ie.FactoryId, out var factoryId)) { skipped++; continue; }
            int? styleId = string.IsNullOrWhiteSpace(ie.Style) ? null : await EnsureStyleAsync(ie.Style);

            _db.IERecords.Add(new IERecord
            {
                FactoryId = factoryId,
                LineNo = ie.LineId,
                StyleId = styleId,
                Sewing = ie.Sewing,
                Helper = ie.Helper,
                Total = ie.Total,
                RecordDate = ie.RecordDate,
                CreatedBy = "legacy-import"
            });
        }
        await SaveIgnoringDuplicatesAsync();
        _counts["IERecords"] = rows.Count - skipped;
        if (skipped > 0) _warnings.Add($"Skipped {skipped} IERecords rows (unknown factory).");
    }

    // Legacy data occasionally violates the new schema's uniqueness rules (e.g. duplicate
    // Factory+Line+Style+Date combinations from a buggy save path in the old app). Rather than
    // aborting the whole batch, save row-by-row so one bad row just gets logged and skipped.
    private async Task SaveIgnoringDuplicatesAsync()
    {
        var entries = _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList();
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            foreach (var entry in entries)
                entry.State = EntityState.Detached;

            foreach (var entry in entries)
            {
                entry.State = EntityState.Added;
                try { await _db.SaveChangesAsync(); }
                catch (DbUpdateException ex)
                {
                    entry.State = EntityState.Detached;
                    _warnings.Add($"Skipped one {entry.Entity.GetType().Name} row: {ex.InnerException?.Message ?? ex.Message}");
                }
            }
        }
    }

    private void PrintSummary()
    {
        Console.WriteLine();
        Console.WriteLine("=== Migration summary ===");
        foreach (var kvp in _counts)
            Console.WriteLine($"  {kvp.Key}: {kvp.Value}");
        Console.WriteLine($"  Styles total (PTS + INVENTRY + placeholders): {_styleMap.Count}");
        Console.WriteLine($"  Purchase orders total (all sources): {_poMap.Count}");

        if (_warnings.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"=== {_warnings.Count} warning(s) ===");
            foreach (var w in _warnings.Take(50))
                Console.WriteLine($"  - {w}");
            if (_warnings.Count > 50)
                Console.WriteLine($"  ... and {_warnings.Count - 50} more.");
        }
    }
}
