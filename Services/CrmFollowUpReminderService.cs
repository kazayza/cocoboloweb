using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// تذكيرات متابعة CRM الاستباقية (الخطوة ٤) — مرة واحدة يوميًا بعد 8 صباحًا
/// بتوقيت القاهرة (نفس نمط DeliveryReminderService / GeneralTaskReminderService):
///  أ) متابعات Leads المفتوحة (LeadInteractions غير المكتملة ذات
///     NextFollowUpDate) المستحقة اليوم أو المتأخرة → إشعار للموظف المسند إليه
///     (موظف التفاعل، وإلا الموظف المسند إليه الـ Lead).
///  ب) فرص البيع المفتوحة التي NextFollowUpDate مستحق اليوم أو متأخر
///     → إشعار للموظف المسند إليه الفرصة.
///  ج) تصعيد إداري: متابعة/فرصة متأخرة أكثر من ٣ أيام → إشعار لدور
///     مدير المبيعات (SalesManager) مرة واحدة لكل (عنصر × تاريخ استحقاق).
///
/// عدم التكرار: علامات في سجل التدقيق (AuditLogs) بنفس نمط الخدمتين
/// السابقتين — التذكير اليومي مرة لكل (عنصر × يوم)، فالمتأخر يُذكَّر به
/// يوميًا مرة واحدة لا في كل تشغيل، والتصعيد مرة لكل تاريخ استحقاق.
/// أي فشل (مثل اختلاف مخطط قاعدة البيانات) يُسجَّل تحذيرًا ويُتخطى القسم
/// المتعثر بهدوء — الخدمة لا تُسقط التطبيق أبدًا.
/// </summary>
public class CrmFollowUpReminderService : BackgroundService
{
    private const string LeadReminderAction        = "CrmLeadFollowUpReminder";
    private const string OpportunityReminderAction = "CrmOpportunityFollowUpReminder";
    private const string EscalationAction          = "CrmFollowUpOverdueEscalation";
    private const string SystemUser                = "system";
    private const string LeadTable                 = "LeadInteractions";
    private const string OpportunityTable          = "SalesOpportunities";

    // مراحل الإغلاق (نفس IsClosedStageId في OpportunityService):
    // 3 = ناجحة، 4 = خسارة، 5 = غير مهتم — لا تذكير لفرصة مغلقة.
    private static readonly int[] ClosedStageIds = { 3, 4, 5 };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CrmFollowUpReminderService> _logger;
    private DateTime _lastDailyRunDate = DateTime.MinValue;

    public CrmFollowUpReminderService(
        IServiceScopeFactory scopeFactory,
        ILogger<CrmFollowUpReminderService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // استنى شوية بعد قيام التطبيق (نفس نمط خدمة تذكير التسليمات)
        try { await Task.Delay(TimeSpan.FromMinutes(3), stoppingToken); }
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
                _logger.LogWarning(ex, "CRM follow-up reminders: run failed (will retry next tick)");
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

        // كل قسم مستقل: تعثر قسم (مخطط/بيانات) لا يمنع الآخر
        try { await RemindLeadsAsync(db, notify, audit, today, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "CRM follow-up reminders: lead section failed (skipped today)");
        }

        try { await RemindOpportunitiesAsync(db, notify, audit, today, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "CRM follow-up reminders: opportunity section failed (skipped today)");
        }
    }

    // ─── أ) متابعات Leads المستحقة/المتأخرة ────────────────────────────────────
    private async Task RemindLeadsAsync(
        db24804Context db, NotificationService notify, IAuditService audit,
        DateTime today, CancellationToken ct)
    {
        var dueBefore = today.AddDays(1); // مستحق اليوم أو قبله
        var rows = await db.LeadInteractions.AsNoTracking()
            .Where(i => !i.IsCompleted
                        && i.NextFollowUpDate != null
                        && i.NextFollowUpDate < dueBefore
                        && !i.Lead.IsConverted
                        && i.Lead.LeadStatus != "محول"
                        && i.Lead.LeadStatus != "مرفوض")
            .Select(i => new
            {
                i.LeadInteractionId,
                i.LeadId,
                LeadName = i.Lead.FullName,
                EmployeeId = i.EmployeeId ?? i.Lead.AssignedEmployeeId,
                DueDate = i.NextFollowUpDate!.Value
            })
            .ToListAsync(ct);

        // تذكير واحد لكل Lead بأقدم متابعة مفتوحة (الأكثر تأخرًا)
        var perLead = rows
            .GroupBy(r => r.LeadId)
            .Select(g => g.OrderBy(r => r.DueDate).First())
            .ToList();

        var usernames = await ResolveUsernamesAsync(db, perLead.Select(r => r.EmployeeId), ct);

        foreach (var r in perLead)
        {
            ct.ThrowIfCancellationRequested();
            var lateDays = (today - r.DueDate.Date).Days;

            var marker = $"LeadFollowUp:{r.LeadId}:{today:yyyyMMdd}";
            if (!await MarkerExistsAsync(db, LeadTable, LeadReminderAction, marker, ct))
            {
                if (r.EmployeeId.HasValue && usernames.TryGetValue(r.EmployeeId.Value, out var user))
                {
                    await notify.AddAsync(
                        title: lateDays > 0 ? "🔴 متابعة Lead متأخرة" : "⏰ متابعة Lead مستحقة اليوم",
                        message: lateDays > 0
                            ? $"متابعة مُسندة إليك تجاوزت موعدها ولم تكتمل بعد (متأخرة {lateDays} يوم).\nالعميل المحتمل: {r.LeadName}\nكان المطلوب قبل: {r.DueDate:yyyy/MM/dd}"
                            : $"متابعة مُسندة إليك مستحقة اليوم.\nالعميل المحتمل: {r.LeadName}\nالمطلوب قبل: {r.DueDate:yyyy/MM/dd}",
                        recipientUser: user,
                        createdBy: SystemUser,
                        formName: "crm/leads/my",
                        relatedTable: LeadTable,
                        relatedId: r.LeadInteractionId);
                }

                await audit.LogAsync<object>(LeadTable, LeadReminderAction, marker, null,
                    new { r.LeadId, r.LeadInteractionId, r.EmployeeId, DueDate = r.DueDate, LateDays = lateDays },
                    SystemUser);
            }

            if (lateDays > 3)
            {
                var escMarker = $"LeadFollowUpEscalation:{r.LeadId}:{r.DueDate:yyyyMMdd}";
                if (!await MarkerExistsAsync(db, LeadTable, EscalationAction, escMarker, ct))
                {
                    await notify.NotifyRoleAsync(
                        "🚨 تصعيد: متابعة Lead متأخرة أكثر من ٣ أيام",
                        $"متابعة عميل محتمل متأخرة {lateDays} يوم دون إتمام.\nالعميل المحتمل: {r.LeadName}\nكان المطلوب قبل: {r.DueDate:yyyy/MM/dd}",
                        SystemRoles.SalesManager, SystemUser,
                        formName: "crm/leads/my",
                        relatedTable: LeadTable,
                        relatedId: r.LeadInteractionId);

                    await audit.LogAsync<object>(LeadTable, EscalationAction, escMarker, null,
                        new { r.LeadId, r.LeadInteractionId, r.EmployeeId, DueDate = r.DueDate, LateDays = lateDays },
                        SystemUser);
                }
            }
        }
    }

    // ─── ب) فرص البيع المستحقة/المتأخرة المتابعة ───────────────────────────────
    private async Task RemindOpportunitiesAsync(
        db24804Context db, NotificationService notify, IAuditService audit,
        DateTime today, CancellationToken ct)
    {
        var dueBefore = today.AddDays(1); // مستحق اليوم أو قبله
        var opps = await db.SalesOpportunities.AsNoTracking()
            .Where(o => o.IsActive
                        && o.ClosedAt == null
                        && !ClosedStageIds.Contains(o.StageId)
                        && o.NextFollowUpDate != null
                        && o.NextFollowUpDate < dueBefore)
            .Select(o => new
            {
                o.OpportunityId,
                ClientName = o.Party.PartyName,
                o.EmployeeId,
                EmployeeName = o.Employee != null ? o.Employee.FullName : null,
                DueDate = o.NextFollowUpDate!.Value
            })
            .ToListAsync(ct);

        var usernames = await ResolveUsernamesAsync(db, opps.Select(o => o.EmployeeId), ct);

        foreach (var o in opps)
        {
            ct.ThrowIfCancellationRequested();
            var lateDays = (today - o.DueDate.Date).Days;

            var marker = $"OpportunityFollowUp:{o.OpportunityId}:{today:yyyyMMdd}";
            if (!await MarkerExistsAsync(db, OpportunityTable, OpportunityReminderAction, marker, ct))
            {
                if (o.EmployeeId.HasValue && usernames.TryGetValue(o.EmployeeId.Value, out var user))
                {
                    await notify.AddAsync(
                        title: lateDays > 0 ? "🔴 متابعة فرصة متأخرة" : "⏰ متابعة فرصة مستحقة اليوم",
                        message: lateDays > 0
                            ? $"متابعة فرصة مُسندة إليك تجاوزت موعدها ولم تتم بعد (متأخرة {lateDays} يوم).\nالعميل: {o.ClientName}\nكان المطلوب قبل: {o.DueDate:yyyy/MM/dd}"
                            : $"متابعة فرصة مُسندة إليك مستحقة اليوم.\nالعميل: {o.ClientName}\nالمطلوب قبل: {o.DueDate:yyyy/MM/dd}",
                        recipientUser: user,
                        createdBy: SystemUser,
                        formName: "crm/opportunities",
                        relatedTable: OpportunityTable,
                        relatedId: o.OpportunityId);
                }

                await audit.LogAsync<object>(OpportunityTable, OpportunityReminderAction, marker, null,
                    new { o.OpportunityId, o.EmployeeId, DueDate = o.DueDate, LateDays = lateDays },
                    SystemUser);
            }

            if (lateDays > 3)
            {
                var escMarker = $"OpportunityFollowUpEscalation:{o.OpportunityId}:{o.DueDate:yyyyMMdd}";
                if (!await MarkerExistsAsync(db, OpportunityTable, EscalationAction, escMarker, ct))
                {
                    await notify.NotifyRoleAsync(
                        "🚨 تصعيد: متابعة فرصة متأخرة أكثر من ٣ أيام",
                        $"متابعة فرصة بيع متأخرة {lateDays} يوم دون إتمام.\nالعميل: {o.ClientName}\nالمكلَّف: {o.EmployeeName ?? "غير مسندة"}\nكان المطلوب قبل: {o.DueDate:yyyy/MM/dd}",
                        SystemRoles.SalesManager, SystemUser,
                        formName: "crm/opportunities",
                        relatedTable: OpportunityTable,
                        relatedId: o.OpportunityId);

                    await audit.LogAsync<object>(OpportunityTable, EscalationAction, escMarker, null,
                        new { o.OpportunityId, o.EmployeeId, DueDate = o.DueDate, LateDays = lateDays },
                        SystemUser);
                }
            }
        }
    }

    private static async Task<bool> MarkerExistsAsync(
        db24804Context db, string table, string actionType, string marker, CancellationToken ct)
        => await db.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.TableName == table &&
            a.ActionType == actionType &&
            a.PrimaryKeyValue == marker, ct);

    /// <summary>خريطة موظف → اسم حسابه النشط (استعلام واحد لكل قسم)</summary>
    private static async Task<Dictionary<int, string>> ResolveUsernamesAsync(
        db24804Context db, IEnumerable<int?> employeeIds, CancellationToken ct)
    {
        var ids = employeeIds
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();

        var users = await db.Users.AsNoTracking()
            .Where(u => u.EmployeeId != null && ids.Contains(u.EmployeeId.Value) && u.IsActive == true)
            .Select(u => new { EmployeeId = u.EmployeeId!.Value, u.Username })
            .ToListAsync(ct);

        return users
            .Where(u => !string.IsNullOrWhiteSpace(u.Username))
            .GroupBy(u => u.EmployeeId)
            .ToDictionary(g => g.Key, g => g.First().Username!);
    }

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
