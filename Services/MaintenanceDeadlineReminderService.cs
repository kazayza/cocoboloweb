using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// موعد حل/تسليم أوامر الصيانة (افتراضيًا الإنشاء + 7 أيام):
///  أ) تذكير قبل الموعد بيومين لمدير الإنتاج ومدير المصنع ومسؤول التسليمات.
///  ب) تصعيد صباح اليوم التالي للتجاوز للإدارة (المدير العام ومدير الحسابات)
///     مع نفس المسؤولين — مرة واحدة لكل (أمر × موعد).
/// عدم التكرار بعلامات في سجل التدقيق بنفس نمط GeneralTaskReminderService.
/// أي فشل يُسجَّل تحذيرًا ويُتخطى بهدوء — الخدمة لا تُسقط التطبيق أبدًا.
/// </summary>
public class MaintenanceDeadlineReminderService : BackgroundService
{
    private const string ReminderAction   = "MaintenanceDueReminder";
    private const string EscalationAction = "MaintenanceDueEscalation";
    private const string SystemUser       = "system";
    private const string TableName        = "DeliveryMaintenanceItems";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MaintenanceDeadlineReminderService> _logger;
    private DateTime _lastDailyRunDate = DateTime.MinValue;

    public MaintenanceDeadlineReminderService(
        IServiceScopeFactory scopeFactory,
        ILogger<MaintenanceDeadlineReminderService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = CairoNow();
                if (now.Hour >= 8 && _lastDailyRunDate != now.Date)
                {
                    await RunDailyAsync(now.Date, stoppingToken);
                    _lastDailyRunDate = now.Date;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Maintenance deadline reminders: run failed (will retry next tick)");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    private async Task RunDailyAsync(DateTime today, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<db24804Context>>();

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var horizon = today.AddDays(2);
        var orders = await db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => !m.IsVoided
                        && m.DueDate != null
                        && m.DueDate <= horizon
                        && !DeliveryMaintenanceStatuses.Terminal.Contains(m.Status))
            .Select(m => new
            {
                m.MaintenanceId,
                m.TransactionId,
                m.IssueDescription,
                DueDate = m.DueDate!.Value,
                InvoiceRef = m.Transaction.ReferenceNumber
            })
            .ToListAsync(ct);

        foreach (var o in orders)
        {
            ct.ThrowIfCancellationRequested();
            var due = o.DueDate.Date;
            var overdue = due < today;
            var action = overdue ? EscalationAction : ReminderAction;
            var marker = $"{(overdue ? "MaintEsc" : "MaintRem")}:{o.MaintenanceId}:{due:yyyyMMdd}";
            if (await MarkerExistsAsync(db, action, marker, ct)) continue;

            var invoiceRef = o.InvoiceRef ?? $"#{o.TransactionId}";
            string title, message;
            string[] roles;
            if (overdue)
            {
                var lateDays = (today - due).Days;
                title = "🚨 تصعيد: أمر صيانة تجاوز موعد الحل";
                message = $"أمر صيانة #{o.MaintenanceId} على الفاتورة {invoiceRef} تجاوز موعد الحل {due:yyyy/MM/dd} بمتأخر {lateDays} يوم ولم يُغلق بعد.\nالعيب: {o.IssueDescription}";
                roles = new[]
                {
                    SystemRoles.GeneralManager, SystemRoles.AccountManager,
                    SystemRoles.ProductionManager, SystemRoles.FactoryManager,
                    SystemRoles.DeliveryOfficer, SystemRoles.HrOperation
                };
            }
            else
            {
                title = "⏰ تذكير: موعد حل صيانة يقترب";
                message = $"أمر صيانة #{o.MaintenanceId} على الفاتورة {invoiceRef} موعد حله {due:yyyy/MM/dd}.\nالعيب: {o.IssueDescription}";
                roles = new[]
                {
                    SystemRoles.ProductionManager, SystemRoles.FactoryManager,
                    SystemRoles.DeliveryOfficer, SystemRoles.HrOperation
                };
            }

            foreach (var role in roles.Distinct())
            {
                try
                {
                    await notify.NotifyRoleAsync(title, message, role, SystemUser,
                        "delivery-maintenance", "Transactions", o.TransactionId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Maintenance deadline notification failed for role {Role}", role);
                }
            }

            await audit.LogAsync<object>(TableName, action, marker, null,
                new { o.MaintenanceId, DueDate = due, Overdue = overdue }, SystemUser);
        }
    }

    private static async Task<bool> MarkerExistsAsync(
        db24804Context db, string actionType, string marker, CancellationToken ct)
        => await db.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.TableName == TableName &&
            a.ActionType == actionType &&
            a.PrimaryKeyValue == marker, ct);

    private static DateTime CairoNow()
    {
        var utc = DateTime.UtcNow;
        foreach (var id in new[] { "Egypt Standard Time", "Africa/Cairo" })
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(id);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return utc.AddHours(2);
    }
}
