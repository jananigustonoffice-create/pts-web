using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PTS.Migration;
using PTS.Web.Data;

var config = new ConfigurationBuilder()
    .AddUserSecrets<Program>()
    .Build();

var ptsConnStr = config.GetConnectionString("LegacyPts") ?? throw new InvalidOperationException("ConnectionStrings:LegacyPts not set (dotnet user-secrets).");
var inventryConnStr = config.GetConnectionString("LegacyInventry") ?? throw new InvalidOperationException("ConnectionStrings:LegacyInventry not set.");
var targetConnStr = config.GetConnectionString("TargetPtsWeb") ?? throw new InvalidOperationException("ConnectionStrings:TargetPtsWeb not set.");

Console.WriteLine("PTS one-time data migration");
Console.WriteLine("Source: legacy PTS + INVENTRY (read-only)");
Console.WriteLine("Target: PTS_Web");
Console.WriteLine();
Console.WriteLine("This will INSERT historical data into PTS_Web. It does not modify the legacy databases.");

// Console.ReadLine() prompts don't work under non-interactive automation, so confirmation is via
// command-line flag instead: run as `dotnet run -- --yes` to proceed non-interactively.
if (!args.Contains("--yes"))
{
    Console.WriteLine("Pass --yes to confirm and run (e.g. `dotnet run -- --yes`). Exiting without changes.");
    return;
}
var wipeRequested = args.Contains("--wipe");

var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
optionsBuilder.UseSqlServer(targetConnStr);

await using var db = new AppDbContext(optionsBuilder.Options);

var hasExistingData = await db.Customers.AnyAsync() || await db.Styles.AnyAsync() || await db.HourlyProductions.AnyAsync();
if (hasExistingData)
{
    if (!wipeRequested)
    {
        Console.WriteLine("PTS_Web already contains data. Re-running the migration would create duplicates.");
        Console.WriteLine("Pass --wipe as well to delete existing PTS_Web business data first (e.g. `dotnet run -- --yes --wipe`). Exiting without changes.");
        return;
    }

    Console.WriteLine("Wiping existing business data...");
    await db.Database.ExecuteSqlRawAsync("""
        DELETE FROM IERecords;
        DELETE FROM HourlyProductions;
        DELETE FROM LineInRecordSizes;
        DELETE FROM LineInRecords;
        DELETE FROM ManufacturingOrders;
        DELETE FROM ProductionForecasts;
        DELETE FROM PurchaseOrderSizes;
        DELETE FROM PurchaseOrders;
        DELETE FROM StyleColorSizes;
        DELETE FROM StyleColors;
        DELETE FROM Styles;
        DELETE FROM FactoryLines;
        DELETE FROM Factories;
        DELETE FROM Customers;
        DELETE FROM DepartmentReasons;
        """);
}

var reader = new LegacyReader(ptsConnStr, inventryConnStr);
var migrator = new Migrator(reader, db);

var sw = System.Diagnostics.Stopwatch.StartNew();
await migrator.RunAsync();
sw.Stop();

Console.WriteLine();
Console.WriteLine($"Done in {sw.Elapsed:mm\\:ss}.");
