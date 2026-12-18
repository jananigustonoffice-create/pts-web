using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;
using PTS.Web.Services;

// EPPlus 7 requires an explicit license context. NonCommercial matches what the legacy desktop app used;
// confirm with the business whether a commercial EPPlus license is actually required before go-live.
OfficeOpenXml.ExcelPackage.LicenseContext = OfficeOpenXml.LicenseContext.NonCommercial;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found. Set it via user-secrets (dev) or environment/appsettings (production).");

builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AuthorizeFilter());
    options.Filters.Add<PermissionAndAuditFilter>();
});

builder.Services.AddScoped<AuditService>();
builder.Services.AddSingleton<CadreService>();
builder.Services.AddScoped<ScreenAccess>();
builder.Services.AddScoped<PermissionAndAuditFilter>();
builder.Services.AddScoped<CustomerService>();
builder.Services.AddScoped<FactoryService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<BuyerNameService>();
builder.Services.AddSingleton<ColourSwatchService>();
builder.Services.AddScoped<InventoryStyleService>();
builder.Services.AddScoped<StyleService>();
builder.Services.AddScoped<PurchaseOrderService>();
builder.Services.AddScoped<ManufacturingOrderService>();
builder.Services.AddScoped<ForecastService>();
builder.Services.AddScoped<ProductionBoardService>();
builder.Services.AddScoped<HourlyReportService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<LineInRecordService>();
builder.Services.AddScoped<HourlyProductionService>();
builder.Services.AddScoped<QcScanService>();
builder.Services.AddHostedService<AutoMoveWipService>();
builder.Services.AddScoped<IERecordService>();
builder.Services.AddScoped<ReportService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
