using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

// Master list of the reasons a line can give when its hourly QC-out is below target.
[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class ReasonController : Controller
{
    private readonly AppDbContext _db;

    public ReasonController(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(string? q, string? department, int page = 1, int pageSize = 10)
    {
        var all = await _db.DepartmentReasons.AsNoTracking().OrderBy(r => r.Department).ThenBy(r => r.Reason).ToListAsync();

        var searched = string.IsNullOrWhiteSpace(q)
            ? all
            : all.Where(r => r.Reason.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)
                || r.Department.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        var model = new ReasonListViewModel
        {
            Query = q,
            Department = department,
            AllCount = searched.Count,
            Tabs = searched.GroupBy(r => r.Department).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())).ToList(),
            Items = string.IsNullOrWhiteSpace(department)
                ? searched
                : searched.Where(r => string.Equals(r.Department, department, StringComparison.OrdinalIgnoreCase)).ToList()
        };

        model.PageSize = new[] { 10, 25, 50, 100 }.Contains(pageSize) ? pageSize : 10;
        model.ShownCount = model.Items.Count;
        model.Page = Math.Min(Math.Max(page, 1), model.TotalPages);
        model.Items = model.Items.Skip((model.Page - 1) * model.PageSize).Take(model.PageSize).ToList();
        return View(model);
    }

    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private async Task<ReasonFormViewModel> WithOptions(ReasonFormViewModel m)
    {
        m.DepartmentOptions = await _db.DepartmentReasons.Select(r => r.Department).Distinct().OrderBy(d => d).ToListAsync();
        return m;
    }

    private async Task<IActionResult> FormView(ReasonFormViewModel m)
    {
        await WithOptions(m);
        return IsAjax ? PartialView("_Form", m) : View(m);
    }

    private async Task<IActionResult> InvalidForm(ReasonFormViewModel m)
    {
        await WithOptions(m);
        if (!IsAjax) return View(m);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return PartialView("_Form", m);
    }

    private IActionResult Saved(string message)
    {
        TempData["Success"] = message;
        return IsAjax ? Json(new { ok = true }) : RedirectToAction(nameof(Index));
    }

    // the code is only for the system (it must be unique); users never type it
    private async Task<string> NextCodeAsync()
    {
        var codes = (await _db.DepartmentReasons.Select(r => r.ReasonCode).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = codes.Count + 1; ; i++)
        {
            var code = "R" + i.ToString("000");
            if (!codes.Contains(code)) return code;
        }
    }

    public Task<IActionResult> Create() => FormView(new ReasonFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReasonFormViewModel model)
    {
        model.Department = (model.Department ?? "").Trim().ToUpperInvariant();
        model.Reason = (model.Reason ?? "").Trim();
        if (await _db.DepartmentReasons.AnyAsync(r => r.Department == model.Department && r.Reason == model.Reason))
            ModelState.AddModelError(nameof(model.Reason), "This reason already exists in this department.");
        if (!ModelState.IsValid) return await InvalidForm(model);

        _db.DepartmentReasons.Add(new DepartmentReason { Department = model.Department, Reason = model.Reason, ReasonCode = await NextCodeAsync() });
        await _db.SaveChangesAsync();
        return Saved("Reason added.");
    }

    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.DepartmentReasons.FindAsync(id);
        if (r is null) return NotFound();
        return await FormView(new ReasonFormViewModel { DepartmentReasonId = r.DepartmentReasonId, Department = r.Department, Reason = r.Reason });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(ReasonFormViewModel model)
    {
        model.Department = (model.Department ?? "").Trim().ToUpperInvariant();
        model.Reason = (model.Reason ?? "").Trim();
        if (await _db.DepartmentReasons.AnyAsync(r => r.Department == model.Department && r.Reason == model.Reason && r.DepartmentReasonId != model.DepartmentReasonId))
            ModelState.AddModelError(nameof(model.Reason), "This reason already exists in this department.");
        if (!ModelState.IsValid) return await InvalidForm(model);

        var r = await _db.DepartmentReasons.FindAsync(model.DepartmentReasonId);
        if (r is null) return NotFound();
        r.Department = model.Department;
        r.Reason = model.Reason;
        await _db.SaveChangesAsync();
        return Saved("Reason updated.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await _db.DepartmentReasons.FindAsync(id);
        if (r is not null)
        {
            _db.DepartmentReasons.Remove(r);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Reason deleted. Hours that already used it keep their text.";
        }
        return RedirectToAction(nameof(Index));
    }
}
