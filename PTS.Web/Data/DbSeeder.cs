using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Models;

namespace PTS.Web.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        // The old "LineOperator" role is gone: its users become normal Users (view only) until an admin raises them.
        const string oldRole = "LineOperator";
        if (await roleManager.RoleExistsAsync(oldRole))
        {
            foreach (var u in await userManager.GetUsersInRoleAsync(oldRole))
            {
                await userManager.RemoveFromRoleAsync(u, oldRole);
                await userManager.AddToRoleAsync(u, Roles.Viewer);
            }
            var old = await roleManager.FindByNameAsync(oldRole);
            if (old is not null) await roleManager.DeleteAsync(old);
        }

        // Starter departments so the Department dropdown on Create User isn't empty. Only when none exist yet;
        // further ones are maintained on the Department screen.
        var db = services.GetRequiredService<AppDbContext>();
        if (!await db.Departments.AnyAsync())
        {
            db.Departments.AddRange(
                new Department { DepartmentCode = "CUT", DepartmentName = "CUTTING", IsActive = true },
                new Department { DepartmentCode = "IE", DepartmentName = "IE", IsActive = true },
                new Department { DepartmentCode = "SEW", DepartmentName = "SEWING", IsActive = true });
            await db.SaveChangesAsync();
        }

        const string adminEmail = "admin@pts.local";
        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                DisplayName = "Administrator",
                EmailConfirmed = true
            };
            var result = await userManager.CreateAsync(admin, "ChangeMe#2026");
            if (result.Succeeded)
                await userManager.AddToRoleAsync(admin, Roles.Admin);
        }
    }
}
