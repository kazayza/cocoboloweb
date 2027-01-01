using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using COCOBOLOERPNEW.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using static COCOBOLOERPNEW.Services.Assistant.ZakiInvoiceQueries;

namespace COCOBOLOERPNEW.Services.Assistant;

/// <summary>
/// الملخص الصباحي من زكي: كل يوم بعد الساعة المحددة (بتوقيت القاهرة، الافتراضي 8 الصبح)،
/// كل مستخدم نشط بيتبعتله إشعار واحد في جرس الإشعارات فيه اللي مستعجل ومسموح له يشوفه.
/// - مفيش موديل ذكاء اصطناعي هنا: النص بيتكوّن بقوالب من أرقام قواعد البيانات (تكلفة توكنز = 0).
/// - الصلاحيات بتتحسب من جدول UserPermissions زي تسجيل الدخول بالظبط (BuildPrincipalAsync).
///   لو اتغير منطق تسجيل الدخول في Program.cs لازم يتغير هنا كمان.
/// - مرة واحدة في اليوم لكل مستخدم (بنفحص إشعار اتبعت النهارده قبل ما نعمل واحد جديد).
/// - المستخدم اللي مفيهوش أي بند مستعجل مابياخدش إشعار.
/// </summary>
public class ZakiDailyDigestService : BackgroundService
{
    private const string DigestTitle = "ملخص صباحي من زكي";
    private const string DigestCreator = "زكي";
    private const int UndeliveredAfterDays = 7;

    private const string StatusDelivered = "تم التسليم";
    private const string StatusReturned = "مرتجع";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationPushQueue _pushQueue;
    private readonly AssistantOptions _opt;
    private readonly ILogger<ZakiDailyDigestService> _logger;
    private readonly ZakiDigestPreferences _prefs;
    private readonly int _dateBufferDays;
    private DateTime _lastRunDate = DateTime.MinValue;

    public ZakiDailyDigestService(
        IDbContextFactory<db24804Context> dbFactory,
        NotificationPushQueue pushQueue,
        IOptions<AssistantOptions> options,
        ZakiDigestPreferences prefs,
        IConfiguration config,
        ILogger<ZakiDailyDigestService> logger)
    {
        _dbFactory = dbFactory;
        _pushQueue = pushQueue;
        _opt = options.Value;
        _prefs = prefs;
        _logger = logger;
        // نفس هامش إخفاء تاريخ الاستحقاق في الشاشات وأدوات زكي (Delivery:DateBufferDays)
        _dateBufferDays = config.GetValue<int?>("Delivery:DateBufferDays") is int b && b >= 0 ? b : 4;
    }

    private sealed record UserRow(int UserId, string Username, string? Role, DateTime? CrmAccessFromDate);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // استنى شوية بعد قيام التطبيق
        try { await Task.Delay(TimeSpan.FromMinutes(18), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = CairoNow();
                if (_opt.DigestEnabled && now.Hour >= _opt.DigestHour && _lastRunDate != now.Date)
                {
                    await RunOnceAsync(now.Date, stoppingToken);
                    _lastRunDate = now.Date;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Zaki digest: run failed");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    /// <summary>يبعت الملخص لكل المستخدمين النشطين. أي خطأ في مستخدم مابيوقفش الباقيين.</summary>
    public async Task RunOnceAsync(DateTime day, CancellationToken ct)
    {
        List<UserRow> users;
        await using (var db = await _dbFactory.CreateDbContextAsync(ct))
        {
            users = await db.Users.AsNoTracking()
                .Where(u => u.IsActive == true)
                .Select(u => new UserRow(u.UserId, u.Username, u.Role, u.CrmAccessFromDate))
                .ToListAsync(ct);
        }

        // المستخدمين اللي ملغيين الاشتراك مابياخدوش الملخص
        var optedOut = await _prefs.GetOptedOutUsersAsync(ct);

        var sent = 0;
        foreach (var u in users)
        {
            if (optedOut.Contains(u.Username))
                continue;

            try
            {
                if (await SendForUserAsync(u, day, ct))
                    sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Zaki digest: failed for user {User}", u.Username);
            }
        }

        _logger.LogInformation("Zaki digest: sent {Sent} of {Total} users for {Day:yyyy-MM-dd}",
            sent, users.Count, day);
    }

    private async Task<bool> SendForUserAsync(UserRow u, DateTime day, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var principal = await BuildPrincipalAsync(db, u, ct);
        // ملخص زكي جزء من استخدام زكي: لا يُرسل لمن لا صلاحية استخدام له.
        if (!ScreenPermissions.CanUseZaki(principal))
            return false;

        // ما نبعتش تاني لو الملخص اتبعت النهارده
        var alreadySent = await db.Notifications.AsNoTracking().AnyAsync(n =>
            n.RecipientUser == u.Username && n.CreatedBy == DigestCreator
            && n.Title == DigestTitle && n.CreatedAt >= day, ct);
        if (alreadySent)
            return false;

        var lines = await BuildLinesAsync(db, principal, day, ct);
        if (lines.Count == 0)
            return false;

        var notification = new Notification
        {
            Title = DigestTitle,
            Message = string.Join("\n", lines) + "\n\nالتفاصيل في شاشات الفواتير والتسليم والموافقات.",
            RecipientUser = u.Username,
            CreatedBy = DigestCreator,
            CreatedAt = DateTime.Now,
            IsRead = false,
            ReminderEnabled = false
        };
        db.Notifications.Add(notification);

        await db.SaveChangesAsync(ct);

        // دفع الهاتف بعد الحفظ — كان الملخص الصباحي صامتًا على الهواتف
        _pushQueue.Enqueue(new NotificationPushJob
        {
            Title = notification.Title,
            Message = notification.Message,
            RecipientUser = u.Username,
            CreatedBy = DigestCreator,
            NotificationId = notification.NotificationId > 0 ? notification.NotificationId : null
        });
        return true;
    }

    /// <summary>
    /// بنود موجز الصباح لعرضها في صفحة زكي الكاملة: نفس بنود الملخص الصباحي
    /// وبنفس فحص الصلاحيات، قراءة فقط وبلا إرسال إشعار.
    /// </summary>
    public async Task<List<string>> GetMorningBriefLinesAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        if (!ScreenPermissions.CanUseZaki(principal))
            return new List<string>();

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        return await BuildLinesAsync(db, principal, CairoNow().Date, ct);
    }

    /// <summary>البنود المستعجلة للمستخدم، كل بند بنفس شروط الشاشة/الأداة المقابلة</summary>
    private async Task<List<string>> BuildLinesAsync(
        db24804Context db, ClaimsPrincipal principal, DateTime day, CancellationToken ct)
    {
        var lines = new List<string>();
        var scope = await BuildScopeAsync(db, principal, null);

        if (CanViewSalesInvoices(principal))
        {
            var overdue = Base(db, scope, TransactionTypes.Sale)
                .Where(t => t.GrandTotal > t.PaidAmount && t.DueDate.HasValue && t.DueDate.Value < day);

            var count = await overdue.CountAsync(ct);
            if (count > 0)
            {
                var remaining = await overdue.SumAsync(t => (decimal?)(t.GrandTotal - t.PaidAmount), ct) ?? 0m;
                lines.Add($"• فواتير بيع متأخرة السداد: {count} فاتورة، المتبقي {Money(remaining)}");
            }
        }

        if (CanViewPurchaseInvoices(principal))
        {
            // فواتير الشراء المرآة مستبعدة زي شاشة المشتريات
            var overdue = Base(db, scope, TransactionTypes.Purchase)
                .Where(t => (t.ReferenceType == null || !t.ReferenceType.StartsWith(MirrorPrefix))
                            && t.GrandTotal > t.PaidAmount && t.DueDate.HasValue && t.DueDate.Value < day);

            var count = await overdue.CountAsync(ct);
            if (count > 0)
            {
                var remaining = await overdue.SumAsync(t => (decimal?)(t.GrandTotal - t.PaidAmount), ct) ?? 0m;
                lines.Add($"• فواتير شراء متأخرة السداد: {count} فاتورة، المتبقي علينا {Money(remaining)}");
            }
        }

        if (CanViewDeliveryStatus(principal))
        {
            var cutoff = day.AddDays(-UndeliveredAfterDays);
            var count = await Base(db, scope, TransactionTypes.Sale)
                .Where(t => t.IsDelivered != true && t.TransactionDate < cutoff)
                .CountAsync(ct);

            if (count > 0)
                lines.Add($"• فواتير لم تُسلَّم من أكتر من {UndeliveredAfterDays} أيام: {count} فاتورة");
        }

        // قسم التسليمات (Phase 2): مخطط النهاردة + المتأخرة — لنفس صلاحيات شاشة متابعة التسليمات
        if (DeliveryPermissions.CanView(principal))
            lines.AddRange(await BuildDeliveryLinesAsync(db, principal, day, ct));

        if (ZakiApprovalsService.CanViewPriceRequests(principal))
        {
            var pending = await db.PriceChangeRequests.AsNoTracking()
                .CountAsync(r => r.Status == "Pending", ct);

            if (pending > 0)
                lines.Add($"• طلبات تغيير أسعار معلقة محتاجة مراجعة: {pending}");
        }

        if (ZakiStockAlertsService.CanView(principal))
        {
            // الصنف النافد: مجموع رصيده في كل المخازن صفر أو أقل (نفس تعريف أداة المخزون المنخفض)
            var outOfStock = await db.StockLevels.AsNoTracking()
                .GroupBy(s => s.ProductId)
                .Select(g => new { Total = g.Sum(x => x.Quantity) })
                .CountAsync(x => x.Total <= 0, ct);

            if (outOfStock > 0)
                lines.Add($"• أصناف رصيدها صفر في المخزن: {outOfStock}");
        }

        if (ZakiSalesDocumentsService.CanViewInvoiceHistory(principal))
        {
            var count = await db.Transactions.AsNoTracking()
                .CountAsync(t => t.EditStatus == InvoiceEditStatuses.Pending
                                 && (t.InvoiceStatus == null || t.InvoiceStatus != CancelledStatus), ct);

            if (count > 0)
                lines.Add($"• طلبات تعديل فواتير معلقة محتاجة اعتماد: {count}");
        }

        return lines;
    }

    /// <summary>
    /// قسم التسليمات في الملخص: مخطط النهاردة + عدد المتأخرة + أهم 3 متأخرات (عميل/موعد/مسؤول).
    /// نفس قواعد شاشة متابعة التسليمات وأدوات التسليمات في زكي بالظبط:
    /// - المصدر هو VwSalesDeliveryStatus، والأرقام على «التاريخ المعروض» للمستخدم ده
    ///   (المستثنون: الحقيقي — غيرهم: منقوص هامش الأيام، ولا يسبق تاريخ الفاتورة).
    /// - مفيش مبالغ ولا أرقام تليفونات في الملخص.
    /// </summary>
    private async Task<List<string>> BuildDeliveryLinesAsync(
        db24804Context db, ClaimsPrincipal principal, DateTime day, CancellationToken ct)
    {
        var lines = new List<string>();
        var seeReal = DeliveryPermissions.CanSeeRealDeliveryDate(principal);
        var shift = seeReal ? 0 : _dateBufferDays;

        // مخطط النهاردة على التاريخ المعروض: الحقيقي في نافذة مُزاحة +الهامش للمخفيين
        var plannedRaw = await db.VwSalesDeliveryStatuses.AsNoTracking()
            .Where(x => x.DueDate.HasValue
                && x.DueDate.Value >= day.AddDays(shift) && x.DueDate.Value < day.AddDays(1 + shift))
            .Select(x => new { x.TransactionDate, x.DueDate })
            .ToListAsync(ct);

        var plannedCount = plannedRaw
            .Count(x => ShownDue(x.DueDate!.Value, x.TransactionDate, seeReal).Date == day);

        if (plannedCount > 0)
            lines.Add($"• تسليمات مخططة النهاردة: {plannedCount}");

        // المتأخرة: لسه مش نهائية وموعدها المعروض فات
        var overdueRaw = await db.VwSalesDeliveryStatuses.AsNoTracking()
            .Where(x => x.DueDate.HasValue && x.DueDate.Value < day.AddDays(shift)
                && x.DeliveryStatus != StatusDelivered && x.DeliveryStatus != StatusReturned)
            .Select(x => new { x.TransactionDate, x.PartyName, x.DueDate, x.DeliveryEmployeeName })
            .ToListAsync(ct);

        var overdue = overdueRaw
            .Select(x => new
            {
                x.PartyName,
                x.DeliveryEmployeeName,
                Shown = ShownDue(x.DueDate!.Value, x.TransactionDate, seeReal)
            })
            .Where(x => x.Shown.Date < day)
            .OrderBy(x => x.Shown)
            .ToList();

        if (overdue.Count > 0)
        {
            lines.Add($"• تسليمات متأخرة: {overdue.Count}");
            foreach (var o in overdue.Take(3))
            {
                var emp = string.IsNullOrWhiteSpace(o.DeliveryEmployeeName)
                    ? "غير مُسند لمسؤول تسليم"
                    : o.DeliveryEmployeeName;
                lines.Add($"  - {o.PartyName} — الموعد {o.Shown:yyyy-MM-dd} — {emp}");
            }
        }

        return lines;
    }

    /// <summary>التاريخ المعروض للمستخدم: الحقيقي للمستثنين، ومنقوصًا الهامش لغيرهم (ولا يسبق تاريخ الفاتورة)</summary>
    private DateTime ShownDue(DateTime realDue, DateTime? transactionDate, bool seeReal)
    {
        if (seeReal) return realDue;
        var shown = realDue.AddDays(-_dateBufferDays);
        return transactionDate.HasValue && shown < transactionDate.Value ? transactionDate.Value : shown;
    }

    /// <summary>
    /// بيبني ClaimsPrincipal للمستخدم من قاعدة البيانات بنفس شكل تسجيل الدخول:
    /// الاسم، الدور، UserId، تاريخ الاطلاع، وصلاحيات الـ View.
    /// </summary>
    private static async Task<ClaimsPrincipal> BuildPrincipalAsync(
        db24804Context db, UserRow u, CancellationToken ct)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, u.Username),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(u.Role) ? "User" : u.Role),
            new("UserId", u.UserId.ToString())
        };

        if (u.CrmAccessFromDate.HasValue)
            claims.Add(new Claim("CrmAccessFrom", u.CrmAccessFromDate.Value.ToString("yyyy-MM-dd")));

        var perms = await (
            from up in db.UserPermissions.AsNoTracking()
            join p in db.Permissions.AsNoTracking() on up.PermissionId equals p.PermissionId
            where up.UserId == u.UserId && (up.CanView || (p.FormName == "frm_ZakiAssistant" && up.CanEdit))
            select new { p.FormName, up.CanView, up.CanEdit }
        ).ToListAsync(ct);

        foreach (var perm in perms.Where(p => !string.IsNullOrWhiteSpace(p.FormName)))
        {
            if (perm.CanView)
                claims.Add(new Claim("Permission", $"{perm.FormName}:View"));
            // تعديل زكي وحده يكفي لاستخدامه سؤالًا، دون أي أداة أو تنفيذ إضافي.
            if (perm.FormName == "frm_ZakiAssistant" && perm.CanEdit)
                claims.Add(new Claim("Permission", ScreenPermissions.ZakiAssistantEdit));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "ZakiDigest"));
    }

    private static DateTime CairoNow()
    {
        var utc = DateTime.UtcNow;
        foreach (var id in new[] { "Egypt Standard Time", "Africa/Cairo" })
        {
            try
            {
                return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(id));
            }
            catch (TimeZoneNotFoundException)
            {
                // الاسم التاني (ويندوز / لينكس)
            }
        }
        return utc.AddHours(2);
    }
}
