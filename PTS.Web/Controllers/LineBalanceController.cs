using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.Services;

namespace PTS.Web.Controllers;

// Line balancing from the cadre database: the lines (teams) of a factory for a day with budget / allocated / present / absent,
// jumpers and skill grades. The forecast, SMV and efficiency are typed in by hand, and the cadre can be moved up and down.
[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class LineBalanceController : Controller
{
    private readonly CadreService _cadre;
    private readonly AppDbContext _db;

    public LineBalanceController(CadreService cadre, AppDbContext db)
    {
        _cadre = cadre;
        _db = db;
    }

    public async Task<IActionResult> Index(int? factoryId)
    {
        var factories = new List<CadreFactory>();
        string? error = null;
        try { factories = await _cadre.GetFactoriesAsync(); }
        catch (Exception ex) { error = ex.Message; }
        if (factoryId is null || !factories.Any(f => f.Id == factoryId)) factoryId = factories.FirstOrDefault()?.Id;
        ViewData["Factories"] = factories;
        ViewData["FactoryId"] = factoryId;
        ViewData["Configured"] = _cadre.Configured;
        ViewData["Error"] = error;
        return View();
    }

    private static readonly string[] Noise = { "PVT", "LTD", "LIMITED", "PRIVATE", "THE", "AND" };
    private static HashSet<string> Tokens(string s) =>
        Regex.Split((s ?? "").ToUpperInvariant(), @"[^A-Z0-9]+").Where(t => t.Length > 1 && !Noise.Contains(t)).ToHashSet();

    [HttpGet]
    public async Task<IActionResult> Data(int factoryId, DateTime? date)
    {
        var day = (date ?? DateTime.Today).Date;
        CadreSnapshot? cadre; string? error = null;
        try { cadre = await _cadre.GetAsync(factoryId, day); }
        catch (Exception ex) { cadre = null; error = ex.Message; }
        if (cadre is null) return Json(new { date = day.ToString("yyyy-MM-dd"), configured = _cadre.Configured, error, lines = Array.Empty<object>() });

        // the working hours of the matching PTS factory (the same company), else 9
        decimal workingHours = 9;
        var mine = Tokens(cadre.FactoryName);
        var match = (await _db.Factories.AsNoTracking().Select(f => new { f.FactoryName, f.WorkingHours }).ToListAsync())
            .Select(f => new { f.WorkingHours, Score = Tokens(f.FactoryName).Count(mine.Contains) }).OrderByDescending(x => x.Score).FirstOrDefault();
        if (match is not null && match.Score > 0 && match.WorkingHours > 0) workingHours = match.WorkingHours;

        return Json(new
        {
            date = day.ToString("yyyy-MM-dd"),
            configured = true, error,
            factoryName = cadre.FactoryName,
            dataDate = cadre.DataDate.ToString("yyyy-MM-dd"),
            workingHours,
            poolPresent = cadre.PoolPresent,
            poolAssigned = cadre.PoolAssigned,
            skillMonth = cadre.SkillMonth,
            skills = cadre.Skills.Select(s => new { category = s.Category, grade = s.Grade, benchmark = s.Benchmark, count = s.Count }),
            lines = cadre.Lines.Select(l => new
            {
                name = l.Name, budget = l.Budget, allocated = l.Allocated, absent = l.Absent, present = Math.Max(0, l.Allocated - l.Absent),
                helperAllocated = l.HelperAllocated, helperAbsent = l.HelperAbsent, helperPresent = Math.Max(0, l.HelperAllocated - l.HelperAbsent),
                jumpers = l.Jumpers
            })
        });
    }
}
