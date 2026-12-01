namespace COCOBOLOERPNEW.Services;

public class ExecutionSampleClockService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExecutionSampleClockService> _logger;
    private DateTime _lastRunDate = DateTime.MinValue;

    public ExecutionSampleClockService(IServiceScopeFactory scopeFactory, ILogger<ExecutionSampleClockService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(4), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = CairoNow();
                if (now.Hour >= 8 && _lastRunDate != now.Date)
                {
                    using var scope = _scopeFactory.CreateScope();
                    var samples = scope.ServiceProvider.GetRequiredService<ExecutionSampleService>();
                    await samples.RunDueAsync(now);
                    _lastRunDate = now.Date;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Execution sample clock failed");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(20), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    private static DateTime CairoNow()
    {
        foreach (var id in new[] { "Egypt Standard Time", "Africa/Cairo" })
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(id);
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return DateTime.UtcNow.AddHours(2);
    }
}
