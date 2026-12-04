using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin)]
public class UsersController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly AppDbContext _db;
    private readonly PTS.Web.Services.AuditService _audit;

    public UsersController(UserManager<ApplicationUser> userManager, AppDbContext db, PTS.Web.Services.AuditService audit)
    {
        _userManager = userManager;
        _db = db;
        _audit = audit;
    }

    private async Task<List<SelectListItem>> DepartmentItemsAsync(int? current = null) =>
        await _db.Departments.Where(d => d.IsActive || d.DepartmentId == current).OrderBy(d => d.DepartmentName)
            .Select(d => new SelectListItem { Value = d.DepartmentId.ToString(), Text = d.DepartmentName }).ToListAsync();

    private async Task<List<SelectListItem>> FactoryItemsAsync() =>
        await _db.Factories.OrderBy(f => f.FactoryName)
            .Select(f => new SelectListItem { Value = f.FactoryId.ToString(), Text = f.FactoryName })
            .ToListAsync();

    // ==========================================
    // INDEX - List all users
    // ==========================================
    public async Task<IActionResult> Index()
    {
        var users = _userManager.Users.OrderBy(u => u.DisplayName).ToList();
        var items = new List<UserListItemViewModel>();
        var factoryNames = await _db.Factories.ToDictionaryAsync(f => f.FactoryId, f => f.FactoryName);
        var deptNames = await _db.Departments.ToDictionaryAsync(d => d.DepartmentId, d => d.DepartmentName);
        foreach (var user in users)
        {
            items.Add(new UserListItemViewModel
            {
                Id = user.Id,
                DisplayName = user.DisplayName,
                Email = user.Email ?? string.Empty,
                Roles = await _userManager.GetRolesAsync(user),
                LockedOut = await _userManager.IsLockedOutAsync(user),
                DepartmentName = user.DepartmentId is int did && deptNames.TryGetValue(did, out var dname) ? dname : string.Empty,
                FactoryName = user.FactoryId is int fid && factoryNames.TryGetValue(fid, out var fname) ? fname : string.Empty
            });
        }
        return View(items);
    }

    // ==========================================
    // CREATE - GET
    // ==========================================
    public async Task<IActionResult> Create()
    {
        return View(new CreateUserViewModel { AvailableRoles = Models.Roles.All.ToList(), FactoryItems = await FactoryItemsAsync(), DepartmentItems = await DepartmentItemsAsync() });
    }

    // ==========================================
    // CREATE - POST
    // ==========================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserViewModel model)
    {
        model.AvailableRoles = Models.Roles.All.ToList();
        model.FactoryItems = await FactoryItemsAsync();
        model.DepartmentItems = await DepartmentItemsAsync();
        if (!ModelState.IsValid)
            return View(model);

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            DisplayName = model.DisplayName,
            FactoryId = model.FactoryId,
            DepartmentId = model.DepartmentId,
            EmailConfirmed = true
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, model.Role);
        TempData["Success"] = $"User {model.Email} created.";
        return RedirectToAction(nameof(Index));
    }

    // ==========================================
    // ✅ EDIT - GET
    // ==========================================
    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        if (string.IsNullOrEmpty(id))
            return NotFound();

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        var roles = await _userManager.GetRolesAsync(user);

        var model = new EditUserViewModel
        {
            Id = user.Id,
            DisplayName = user.DisplayName,
            Email = user.Email ?? string.Empty,
            SelectedRole = roles.FirstOrDefault() ?? string.Empty,
            AvailableRoles = Models.Roles.All.ToList(),
            FactoryId = user.FactoryId,
            FactoryItems = await FactoryItemsAsync(),
            DepartmentId = user.DepartmentId,
            DepartmentItems = await DepartmentItemsAsync(user.DepartmentId)
        };

        return View(model);
    }

    // ==========================================
    // ✅ EDIT - POST
    // ==========================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditUserViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableRoles = Models.Roles.All.ToList();
            model.FactoryItems = await FactoryItemsAsync();
            model.DepartmentItems = await DepartmentItemsAsync(model.DepartmentId);
            return View(model);
        }

        var user = await _userManager.FindByIdAsync(model.Id);
        if (user is null)
            return NotFound();

        // Update user info
        user.DisplayName = model.DisplayName;
        user.FactoryId = model.FactoryId;
        user.DepartmentId = model.DepartmentId;
        user.Email = model.Email;
        user.UserName = model.Email;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            foreach (var error in updateResult.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            model.AvailableRoles = Models.Roles.All.ToList();
            model.FactoryItems = await FactoryItemsAsync();
            model.DepartmentItems = await DepartmentItemsAsync(model.DepartmentId);
            return View(model);
        }

        // Update role
        var currentRoles = await _userManager.GetRolesAsync(user);
        await _userManager.RemoveFromRolesAsync(user, currentRoles);

        if (!string.IsNullOrEmpty(model.SelectedRole))
        {
            await _userManager.AddToRoleAsync(user, model.SelectedRole);
        }

        // ✅ Update password if provided
        if (!string.IsNullOrEmpty(model.NewPassword))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var passwordResult = await _userManager.ResetPasswordAsync(user, token, model.NewPassword);

            if (!passwordResult.Succeeded)
            {
                foreach (var error in passwordResult.Errors)
                    ModelState.AddModelError(string.Empty, $"Password Error: {error.Description}");
                model.AvailableRoles = Models.Roles.All.ToList();
                return View(model);
            }

            TempData["Success"] = $"User {user.DisplayName} updated and password changed!";
        }
        else
        {
            TempData["Success"] = $"User {user.DisplayName} updated successfully!";
        }

        return RedirectToAction(nameof(Index));
    }

    // ==========================================
    // ✅ DELETE - POST
    // ==========================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        if (string.IsNullOrEmpty(id))
            return BadRequest();

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        // Don't allow deleting yourself
        var currentUserId = _userManager.GetUserId(User);
        if (user.Id == currentUserId)
        {
            TempData["Error"] = "You cannot delete your own account!";
            return RedirectToAction(nameof(Index));
        }

        var result = await _userManager.DeleteAsync(user);
        if (result.Succeeded)
        {
            TempData["Success"] = $"User {user.DisplayName} deleted successfully!";
        }
        else
        {
            TempData["Error"] = "Failed to delete user.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ==========================================
    // PRIVILEGES - which screens a user may open / add / edit / delete on
    // ==========================================
    [HttpGet]
    public async Task<IActionResult> Permissions(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var role = (await _userManager.GetRolesAsync(user)).FirstOrDefault() ?? "";
        var saved = await _db.UserScreenPermissions.Where(p => p.UserId == id).ToListAsync();

        var vm = new UserPermissionsViewModel
        {
            UserId = id,
            DisplayName = user.DisplayName,
            Role = role,
            IsAdmin = role == Models.Roles.Admin,
            FollowsRole = saved.Count == 0,
            Rows = Screens.All.Select(s =>
            {
                var row = saved.FirstOrDefault(x => x.ScreenKey == s.Key);
                // not set up yet: show what the role gives, so the admin starts from a sensible place
                var (v, a, e, d, dl) = row is not null ? (row.CanView, row.CanAdd, row.CanEdit, row.CanDelete, row.CanDownload) : RoleDefault(role);
                return new ScreenPermissionRow { ScreenKey = s.Key, Title = s.Title, CanView = v, CanAdd = a, CanEdit = e, CanDelete = d, CanDownload = dl };
            }).ToList()
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Permissions(UserPermissionsViewModel model, bool followRole = false)
    {
        var user = await _userManager.FindByIdAsync(model.UserId);
        if (user is null) return NotFound();

        var old = await _db.UserScreenPermissions.Where(p => p.UserId == model.UserId).ToListAsync();
        _db.UserScreenPermissions.RemoveRange(old);

        string summary;
        if (followRole)
        {
            summary = "Privileges reset: follows the role";
        }
        else
        {
            var rows = model.Rows.Where(r => Screens.All.Any(s => s.Key == r.ScreenKey)).ToList();
            foreach (var r in rows)
            {
                // a box ticked without "View" would never work, so View is implied
                var view = r.CanView || r.CanAdd || r.CanEdit || r.CanDelete || r.CanDownload;
                _db.UserScreenPermissions.Add(new UserScreenPermission
                {
                    UserId = model.UserId, ScreenKey = r.ScreenKey,
                    CanView = view, CanAdd = r.CanAdd, CanEdit = r.CanEdit, CanDelete = r.CanDelete, CanDownload = r.CanDownload
                });
            }
            summary = string.Join("; ", rows.Select(r =>
                $"{r.ScreenKey}: {(string.Join("/", new[] { r.CanView || r.CanAdd || r.CanEdit || r.CanDelete ? "View" : null, r.CanAdd ? "Add" : null, r.CanEdit ? "Edit" : null, r.CanDelete ? "Delete" : null, r.CanDownload ? "Download" : null }.Where(x => x != null)) is { Length: > 0 } t ? t : "none")}"));
        }
        await _db.SaveChangesAsync();
        await _audit.LogAsync("Edited", "UserPrivileges", user.Email, summary);

        TempData["Success"] = $"Privileges saved for {user.DisplayName}.";
        return RedirectToAction(nameof(Index));
    }

    private static (bool View, bool Add, bool Edit, bool Delete, bool Download) RoleDefault(string role) => role switch
    {
        Models.Roles.Admin => (true, true, true, true, true),
        Models.Roles.Supervisor => (true, true, true, false, true),
        _ => (true, false, false, false, true)
    };

    // ==========================================
    // TOGGLE LOCK - Lock/Unlock User
    // ==========================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLock(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        if (await _userManager.IsLockedOutAsync(user))
            await _userManager.SetLockoutEndDateAsync(user, null);
        else
            await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);

        return RedirectToAction(nameof(Index));
    }
}