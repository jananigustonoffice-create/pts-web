using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Controllers;

public class DepartmentFormViewModel
{
    public int DepartmentId { get; set; }

    [Required, StringLength(10)]
    [RegularExpression(@"^[a-zA-Z0-9]+$", ErrorMessage = "Code may only contain letters and numbers.")]
    public string DepartmentCode { get => _c; set => _c = (value ?? "").Trim().ToUpperInvariant(); }
    private string _c = "";

    [Required, StringLength(100)]
    public string DepartmentName { get => _n; set => _n = (value ?? "").Trim().ToUpperInvariant(); }
    private string _n = "";

    public bool IsActive { get; set; } = true;
}

[Authorize(Roles = Roles.Admin)]
public class DepartmentController : Controller
{
    private readonly AppDbContext _db;

    public DepartmentController(AppDbContext db) { _db = db; }

    public async Task<IActionResult> Index()
    {
        var users = await _db.Users.Where(u => u.DepartmentId != null).GroupBy(u => u.DepartmentId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        ViewData["UserCounts"] = users;
        return View(await _db.Departments.AsNoTracking().OrderBy(d => d.DepartmentName).ToListAsync());
    }

    public IActionResult Create() => View("Form", new DepartmentFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DepartmentFormViewModel m)
    {
        await CheckDuplicatesAsync(m);
        if (!ModelState.IsValid) return View("Form", m);
        _db.Departments.Add(new Department { DepartmentCode = m.DepartmentCode, DepartmentName = m.DepartmentName, IsActive = m.IsActive });
        await _db.SaveChangesAsync();
        TempData["Success"] = "Department created.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d is null) return NotFound();
        return View("Form", new DepartmentFormViewModel { DepartmentId = d.DepartmentId, DepartmentCode = d.DepartmentCode, DepartmentName = d.DepartmentName, IsActive = d.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(DepartmentFormViewModel m)
    {
        await CheckDuplicatesAsync(m);
        if (!ModelState.IsValid) return View("Form", m);
        var d = await _db.Departments.FindAsync(m.DepartmentId);
        if (d is null) return NotFound();
        d.DepartmentCode = m.DepartmentCode;
        d.DepartmentName = m.DepartmentName;
        d.IsActive = m.IsActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Department updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d is null) return NotFound();
        if (await _db.Users.AnyAsync(u => u.DepartmentId == id))
        {
            TempData["Error"] = "This department has users in it and can't be deleted. Move the users first, or mark it inactive.";
            return RedirectToAction(nameof(Index));
        }
        _db.Departments.Remove(d);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Department deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task CheckDuplicatesAsync(DepartmentFormViewModel m)
    {
        if (await _db.Departments.AnyAsync(d => d.DepartmentCode == m.DepartmentCode && d.DepartmentId != m.DepartmentId))
            ModelState.AddModelError(nameof(m.DepartmentCode), "A department with this code already exists.");
        if (await _db.Departments.AnyAsync(d => d.DepartmentName == m.DepartmentName && d.DepartmentId != m.DepartmentId))
            ModelState.AddModelError(nameof(m.DepartmentName), "A department with this name already exists.");
    }
}
