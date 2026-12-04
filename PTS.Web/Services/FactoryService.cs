using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Services;

public class FactoryService
{
    private readonly AppDbContext _db;

    public FactoryService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Factory>> SearchAsync(string? term)
    {
        var query = _db.Factories.Include(f => f.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            query = query.Where(f => f.FactoryName.Contains(term) || f.FactoryCode.Contains(term));
        }
        return await query.OrderByDescending(f => f.FactoryId).ToListAsync();
    }

    public Task<Factory?> GetAsync(int id) =>
        _db.Factories.Include(f => f.Lines).FirstOrDefaultAsync(f => f.FactoryId == id);

    public Task<bool> CodeExistsAsync(string code, int? excludeId = null) =>
        _db.Factories.AnyAsync(f => f.FactoryCode == code && (excludeId == null || f.FactoryId != excludeId));

    public Task<bool> NameExistsAsync(string name, int? excludeId = null) =>
        _db.Factories.AnyAsync(f => f.FactoryName == name && (excludeId == null || f.FactoryId != excludeId));

    public async Task<Factory> CreateAsync(Factory factory, List<string> lineNumbers)
    {
        factory.Lines = lineNumbers.Select(l => new FactoryLine { LineNo = l }).ToList();
        _db.Factories.Add(factory);
        await _db.SaveChangesAsync();
        return factory;
    }

    public async Task UpdateAsync(Factory factory, List<string> lineNumbers)
    {
        var existing = await _db.Factories.Include(f => f.Lines).FirstAsync(f => f.FactoryId == factory.FactoryId);
        existing.FactoryCode = factory.FactoryCode;
        existing.FactoryName = factory.FactoryName;
        existing.WorkingHours = factory.WorkingHours;
        existing.CycleTime = factory.CycleTime;
        existing.NoOfLines = factory.NoOfLines;
        existing.Region = factory.Region;
        existing.Note = factory.Note;
        existing.ModifiedDate = DateTime.Now;

        _db.FactoryLines.RemoveRange(existing.Lines);
        existing.Lines = lineNumbers.Select(l => new FactoryLine { LineNo = l }).ToList();

        await _db.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var factory = await GetAsync(id);
        if (factory is null) return false;

        var inUse = await _db.ManufacturingOrders.AnyAsync(m => m.FactoryId == id)
            || await _db.HourlyProductions.AnyAsync(h => h.FactoryId == id)
            || await _db.LineInRecords.AnyAsync(r => r.FactoryId == id);
        if (inUse) return false;

        _db.FactoryLines.RemoveRange(factory.Lines);
        _db.Factories.Remove(factory);
        await _db.SaveChangesAsync();
        return true;
    }
}
