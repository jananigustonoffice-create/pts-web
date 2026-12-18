using PTS.Web.Services;

namespace PTS.Web.Services;

// Every evening (default 21:00, server time) the unfinished part (WIP = plan - QC out) of today's plan on every line
// moves to the next production day, the same as the "Move all WIP to next day" button.
// Settings (appsettings.json):  "AutoMoveWip": { "Enabled": true, "Time": "21:00" }
public class AutoMoveWipService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _config;
    private readonly ILogger<AutoMoveWipService> _log;
    private DateTime _lastRunDay = DateTime.MinValue;

    public AutoMoveWipService(IServiceScopeFactory scopes, IConfiguration config, ILogger<AutoMoveWipService> log)
    {
        _scopes = scopes;
        _config = config;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_config.GetValue("AutoMoveWip:Enabled", true))
                {
                    var runAt = TimeSpan.TryParse(_config["AutoMoveWip:Time"], out var t) ? t : new TimeSpan(21, 0, 0);
                    var now = DateTime.Now;
                    // once a day, after the set time (also when the app was down at that time and starts later the same evening)
                    if (now.TimeOfDay >= runAt && _lastRunDay != now.Date)
                    {
                        using var scope = _scopes.CreateScope();
                        var service = scope.ServiceProvider.GetRequiredService<LineInRecordService>();
                        var (lines, pieces, target) = await service.MoveWipToNextDayAsync(now.Date, null);
                        _lastRunDay = now.Date;
                        _log.LogInformation("Auto move WIP: {Pieces} pieces on {Lines} line(s) moved from {From:dd MMM yyyy} to {To:dd MMM yyyy}.", pieces, lines, now.Date, target);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Auto move WIP failed; it will try again in a few minutes.");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
            catch (TaskCanceledException) { }
        }
    }
}
