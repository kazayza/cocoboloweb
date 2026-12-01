namespace COCOBOLOERPNEW.Services;

public class ProductionStageClockService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProductionStageClockService> _logger;

    public ProductionStageClockService(IServiceScopeFactory scopeFactory, ILogger<ProductionStageClockService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var schedule = scope.ServiceProvider.GetRequiredService<ProductionStageScheduleService>();
                await schedule.RunDueAsync(CairoNow());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Production stage clock failed");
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
        return DateTime.Now;
    }
}
