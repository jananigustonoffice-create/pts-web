using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Services;

public class StyleService
{
    private readonly AppDbContext _db;
    private readonly InventoryStyleService _inventory;
    private readonly BuyerNameService _buyers;

    public StyleService(AppDbContext db, InventoryStyleService inventory, BuyerNameService buyers)
    {
        _db = db;
        _inventory = inventory;
        _buyers = buyers;
    }

    /// <summary>
    /// The Styles list: styles created in PTS plus (read-only) styles from the INVENTRY database, searched,
    /// split into buyer tabs and cut into pages. A style that exists in both places is shown once, as the PTS one.
    /// </summary>
    public async Task<StyleListViewModel> GetPageAsync(string? term, string? buyer, int page, int pageSize)
    {
        term = term?.Trim();
        buyer = string.IsNullOrWhiteSpace(buyer) ? null : buyer.Trim();

        var ptsStyles = await _db.Styles
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Colors)
                .ThenInclude(c => c.Sizes)
            .OrderByDescending(s => s.StyleId)
            .ToListAsync();

        var rows = ptsStyles.Select(s => new StyleRow
        {
            StyleId = s.StyleId,
            StyleCode = s.StyleCode,
            BuyerName = _buyers.Resolve(s.Customer.CustomerName),
            Colours = s.Colors.OrderBy(c => c.ColorCode)
                .Select(c => new StyleRowColour(c.StyleColorId, c.ColorCode, c.Sizes.OrderBy(z => z.SortOrder).Select(z => z.SizeCode).ToList()))
                .ToList()
        }).ToList();

        var inventory = await _inventory.GetAllAsync();
        var known = rows.Select(r => (r.BuyerName.ToUpperInvariant(), r.StyleCode.ToUpperInvariant())).ToHashSet();
        rows.AddRange(inventory.Styles
            .Where(i => !known.Contains((_buyers.Resolve(i.BuyerName), i.StyleCode.ToUpperInvariant())))
            .Select(i => new StyleRow
            {
                StyleCode = i.StyleCode,
                BuyerName = _buyers.Resolve(i.BuyerName),
                FromInventory = true,
                Colours = i.Colours.Select(c => new StyleRowColour(null, c.Code, c.Sizes)).ToList()
            }));

        if (!string.IsNullOrEmpty(term))
        {
            bool Has(string? value) => value != null && value.Contains(term, StringComparison.OrdinalIgnoreCase);
            rows = rows.Where(r => Has(r.StyleCode) || Has(r.BuyerName) || r.Colours.Any(c => Has(c.Code))).ToList();
        }

        // one tab per buyer, counted over the search results
        var tabs = rows
            .GroupBy(r => r.BuyerName.ToUpperInvariant())
            .Select(g => new StyleBuyerTab(g.Key, g.Count()))
            .OrderBy(t => t.BuyerName)
            .ToList();

        var filtered = buyer is null
            ? rows
            : rows.Where(r => string.Equals(r.BuyerName, buyer, StringComparison.OrdinalIgnoreCase)).ToList();

        var vm = new StyleListViewModel
        {
            Tabs = tabs,
            Query = term,
            Buyer = buyer,
            PageSize = pageSize,
            TotalCount = filtered.Count,
            TotalColours = filtered.Sum(r => r.Colours.Count),
            InventoryCount = filtered.Count(r => r.FromInventory),
            InventoryConfigured = _inventory.IsConfigured,
            InventoryAvailable = inventory.Available || !_inventory.IsConfigured
        };
        vm.Page = Math.Clamp(page, 1, vm.TotalPages);
        vm.Items = filtered.Skip((vm.Page - 1) * pageSize).Take(pageSize).ToList();
        return vm;
    }

    public async Task<List<Style>> SearchAsync(string? term)
    {
        var query = _db.Styles
            .Include(s => s.Customer)
            .Include(s => s.Colors)
                .ThenInclude(c => c.Sizes)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(term))
        {
            query = query.Where(s =>
                s.StyleCode.Contains(term) ||
                s.Customer.CustomerName.Contains(term));

            return await query.OrderByDescending(s => s.StyleId).ToListAsync();
        }

        return await query.OrderByDescending(s => s.StyleId).Take(10).ToListAsync();
    }

    public Task<Style?> GetAsync(int id) =>
        _db.Styles
            .Include(s => s.Colors)
                .ThenInclude(c => c.Sizes)
            .FirstOrDefaultAsync(s => s.StyleId == id);

    public Task<bool> CodeExistsAsync(string code, int? excludeId = null) =>
        _db.Styles.AnyAsync(s =>
            s.StyleCode == code &&
            (excludeId == null || s.StyleId != excludeId));

    public Task<List<CustomerOption>> GetCustomerOptionsAsync() =>
        _db.Customers
            .OrderBy(c => c.CustomerName)
            .Select(c => new CustomerOption
            {
                CustomerId = c.CustomerId,
                CustomerName = c.CustomerName
            })
            .ToListAsync();

    public async Task<Style> SaveAsync(StyleFormViewModel model)
    {
        Style style;

        if (model.StyleId == 0)
        {
            style = new Style
            {
                CustomerId = model.CustomerId,
                StyleCode = model.StyleCode,
                SewingQty = model.SewingQty,
                HelperQty = model.HelperQty,
                HeatQty = model.HeatQty,
                TotalQty = model.SewingQty + model.HelperQty + model.HeatQty
            };
            _db.Styles.Add(style);

            if (model.Colors != null)
            {
                foreach (var row in model.Colors)
                {
                    var sizes = SizeSorter.ParseCsv(row.SizesCsv);
                    style.Colors.Add(new StyleColor
                    {
                        ColorCode = row.ColorCode?.Trim(),
                        ModifiedDate = DateTime.UtcNow,
                        Sizes = sizes.Select(s => new StyleColorSize
                        {
                            SizeCode = s,
                            SortOrder = SizeSorter.SortOrderFor(s)
                        }).ToList()
                    });
                }
            }
        }
        else
        {
      
            style = await _db.Styles
                .Include(s => s.Colors)
                    .ThenInclude(c => c.Sizes)
                .FirstAsync(s => s.StyleId == model.StyleId);

            style.ModifiedDate = DateTime.UtcNow;
            style.CustomerId = model.CustomerId;
            style.StyleCode = model.StyleCode;
            style.SewingQty = model.SewingQty;
            style.HelperQty = model.HelperQty;
            style.HeatQty = model.HeatQty;
            style.TotalQty = model.SewingQty + model.HelperQty + model.HeatQty;

            var existingColors = style.Colors.ToList();

            // ✅ FIX: StyleColorRowViewModel 
            var incomingColors = model.Colors ?? new List<StyleColorRowViewModel>();

       
            int matchCount = Math.Min(existingColors.Count, incomingColors.Count);

            for (int i = 0; i < matchCount; i++)
            {
                var existing = existingColors[i];
                var incoming = incomingColors[i];

                
                existing.ColorCode = incoming.ColorCode?.Trim();
                existing.ModifiedDate = DateTime.UtcNow;

                
                var newSizes = SizeSorter.ParseCsv(incoming.SizesCsv);
                existing.Sizes = newSizes
                    .Select(s => new StyleColorSize
                    {
                        SizeCode = s,
                        SortOrder = SizeSorter.SortOrderFor(s)
                    })
                    .ToList();
            }

            
            for (int i = matchCount; i < incomingColors.Count; i++)
            {
                var incoming = incomingColors[i];
                var sizes = SizeSorter.ParseCsv(incoming.SizesCsv);

                style.Colors.Add(new StyleColor
                {
                    StyleId = style.StyleId,
                    ColorCode = incoming.ColorCode?.Trim(),
                    ModifiedDate = DateTime.UtcNow,
                    Sizes = sizes.Select(s => new StyleColorSize
                    {
                        SizeCode = s,
                        SortOrder = SizeSorter.SortOrderFor(s)
                    }).ToList()
                });
            }

           
            for (int i = matchCount; i < existingColors.Count; i++)
            {
                var toRemove = existingColors[i];

                bool hasPurchaseOrders = await _db.PurchaseOrders
                    .AnyAsync(p => p.StyleColorId == toRemove.StyleColorId);

                if (hasPurchaseOrders)
                {
                    throw new InvalidOperationException(
                        $"Colour '{toRemove.ColorCode}' cannot be removed because " +
                        $"it is already used in purchase orders.");
                }

                _db.StyleColorSizes.RemoveRange(toRemove.Sizes);
                _db.StyleColors.Remove(toRemove);
            }
        }

        await _db.SaveChangesAsync();
        return style;
    }

    
    public async Task<bool> DeleteAsync(int id)
    {
        var style = await GetAsync(id);
        if (style is null) return false;

        var inUse = await _db.PurchaseOrders.AnyAsync(p => p.StyleId == id);
        if (inUse) return false;

        _db.Styles.Remove(style);
        await _db.SaveChangesAsync();
        return true;
    }

   
    public async Task<bool> DeleteColorAsync(int styleColorId)
    {
        var color = await _db.StyleColors
            .Include(c => c.Sizes)
            .FirstOrDefaultAsync(c => c.StyleColorId == styleColorId);

        if (color is null) return false;

      
        bool hasPurchaseOrders = await _db.PurchaseOrders
            .AnyAsync(p => p.StyleColorId == styleColorId);

        if (hasPurchaseOrders)
            return false;

        _db.StyleColorSizes.RemoveRange(color.Sizes);
        _db.StyleColors.Remove(color);
        await _db.SaveChangesAsync();

        
        var style = await _db.Styles
            .Include(s => s.Colors)
            .FirstOrDefaultAsync(s => s.StyleId == color.StyleId);

        if (style != null && !style.Colors.Any())
        {
            _db.Styles.Remove(style);
            await _db.SaveChangesAsync();
        }

        return true;
    }
}
