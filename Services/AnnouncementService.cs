using System.Security.Claims;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>عنصر جاهز للعرض في نافذة «ما الجديد والمناسبات».</summary>
public sealed class AnnouncementItem
{
    public int? AnnouncementId { get; set; }
    public string? OccasionKey { get; set; }
    public string Kind { get; set; } = "WhatsNew";
    public string? OccasionType { get; set; }
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public string? Benefit1 { get; set; }
    public string? Benefit2 { get; set; }
    public string? TargetUrl { get; set; }
    public string UserDisplayName { get; set; } = "";
    public int Year { get; set; } = DateTime.Today.Year;
}

/// <summary>
/// نظام «ما الجديد والمناسبات»: شارة «جديد» في القائمة، نافذة بعد الدخول
/// مرة واحدة لكل مستخدم، وتهنئات مناسبات متحركة وعيد ميلاد الموظف باسمه.
/// الجداول تُنشأ تلقائيًا بأمان عند أول استخدام إن غابت، وأي فشل قراءة
/// يتحلل إلى «لا شيء يُعرض» فلا خطأ أحمر ولا بطء عند الدخول، ولا توسيع
/// لأي صلاحية: الإعلان المرتبط بشاشة لا يظهر إلا لمن يفتحها أصلًا.
/// </summary>
public sealed class AnnouncementService
{
    // سياق مستقل لكل عملية: القائمة الجانبية ونافذة التهنئة وشاشة الإدارة
    // تعمل معًا في الدائرة نفسها، وتشارك سياق واحد يجعل تحميل القائمة
    // يفشل متقطعًا («عملية ثانية بدأت على السياق نفسه») رغم وجود البيانات.
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private static int _schemaReady;
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);

    public AnnouncementService(IDbContextFactory<db24804Context> dbFactory) => _dbFactory = dbFactory;

    // نفس استثناءي مواءمة القائمة: بوابتهما بالصلاحية وحدها حتى للأدمن.
    private static readonly string[] ClaimOnlyForms = { "frm_PartiesList", "frmEmployeeLoans" };

    public static bool CanOpenForm(ClaimsPrincipal? user, string? formName)
    {
        if (string.IsNullOrWhiteSpace(formName)) return true;
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole("Admin") && !ClaimOnlyForms.Contains(formName)) return true;
        return user.HasClaim("Permission", $"{formName}:View");
    }

    public static bool CanManage(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true
           && (user.IsInRole("Admin")
               || user.HasClaim("Permission", ScreenPermissions.AnnouncementsView)
               || user.HasClaim("Permission", ScreenPermissions.AnnouncementsEdit));

    public static bool CanEdit(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true
           && (user.IsInRole("Admin")
               || user.HasClaim("Permission", ScreenPermissions.AnnouncementsEdit)
               || user.HasClaim("Permission", "frm_Announcements:Add"));

    private static int? UserIdOf(ClaimsPrincipal? user)
        => int.TryParse(user?.FindFirst("UserId")?.Value, out var id) ? id : null;

    /// <summary>إنشاء الجدولين وصلاحية الإدارة إن غابت — إضافة فقط وآمن للتكرار.</summary>
    private async Task EnsureSchemaAsync(db24804Context db)
    {
        if (Volatile.Read(ref _schemaReady) == 1) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (_schemaReady == 1) return;
            await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.Announcements', N'U') IS NULL
CREATE TABLE dbo.Announcements (
    AnnouncementID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Announcements PRIMARY KEY,
    Kind NVARCHAR(20) NOT NULL CONSTRAINT DF_Announcements_Kind DEFAULT N'WhatsNew',
    OccasionType NVARCHAR(30) NULL,
    Title NVARCHAR(200) NOT NULL,
    Body NVARCHAR(1000) NULL,
    Benefit1 NVARCHAR(300) NULL,
    Benefit2 NVARCHAR(300) NULL,
    TargetUrl NVARCHAR(300) NULL,
    TargetFormName NVARCHAR(100) NULL,
    AudienceType NVARCHAR(20) NOT NULL CONSTRAINT DF_Announcements_Audience DEFAULT N'All',
    AudienceValue NVARCHAR(100) NULL,
    StartDate DATETIME2 NOT NULL,
    EndDate DATETIME2 NULL,
    DurationDays INT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_Announcements_Active DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Announcements_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2 NULL
);
IF OBJECT_ID(N'dbo.AnnouncementViews', N'U') IS NULL
CREATE TABLE dbo.AnnouncementViews (
    AnnouncementViewID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AnnouncementViews PRIMARY KEY,
    AnnouncementID INT NULL,
    OccasionKey NVARCHAR(60) NULL,
    UserID INT NOT NULL,
    SeenAt DATETIME2 NOT NULL CONSTRAINT DF_AnnouncementViews_SeenAt DEFAULT SYSDATETIME(),
    OpenedAt DATETIME2 NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnnouncementViews_User' AND object_id = OBJECT_ID(N'dbo.AnnouncementViews'))
CREATE INDEX IX_AnnouncementViews_User ON dbo.AnnouncementViews (UserID, AnnouncementID);");
            await ScreenPermissions.EnsureAnnouncementsPermissionAsync(db);
            Volatile.Write(ref _schemaReady, 1);
        }
        finally { SchemaLock.Release(); }
    }

    private async Task<(string displayName, int? branchId, DateTime? birthDate)> UserFactsAsync(db24804Context db, int userId)
    {
        var row = await db.Users.AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => new { u.FullName, u.Username, u.EmployeeId, u.DefaultBranchId })
            .FirstOrDefaultAsync();
        if (row == null) return ("", null, null);
        int? branchId = row.DefaultBranchId;
        DateTime? birthDate = null;
        string displayName = !string.IsNullOrWhiteSpace(row.FullName) ? row.FullName.Trim() : row.Username;
        if (row.EmployeeId is int employeeId)
        {
            var emp = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId)
                .Select(e => new { e.FullName, e.BranchId, e.BirthDate })
                .FirstOrDefaultAsync();
            if (emp != null)
            {
                if (!string.IsNullOrWhiteSpace(emp.FullName)) displayName = emp.FullName.Trim();
                branchId ??= emp.BranchId;
                birthDate = emp.BirthDate;
            }
        }
        return (displayName, branchId, birthDate);
    }

    private bool AudienceMatches(Announcement a, ClaimsPrincipal user, int? branchId)
    {
        if (!CanOpenForm(user, a.TargetFormName)) return false;
        return a.AudienceType switch
        {
            "Role" => !string.IsNullOrWhiteSpace(a.AudienceValue) && user.IsInRole(a.AudienceValue),
            "Branch" => int.TryParse(a.AudienceValue, out var b) && branchId == b,
            "Permission" => CanOpenForm(user, a.AudienceValue),
            _ => true
        };
    }

    private async Task<List<Announcement>> ActiveForAsync(db24804Context db, ClaimsPrincipal user, int? branchId)
    {
        var today = DateTime.Today;
        var rows = await db.Announcements.AsNoTracking()
            .Where(a => a.IsActive && a.StartDate <= today.AddDays(1))
            .OrderBy(a => a.StartDate).ThenBy(a => a.AnnouncementId)
            .ToListAsync();
        return rows
            .Where(a => a.StartDate.Date <= today && today <= a.EffectiveEndDate)
            .Where(a => AudienceMatches(a, user, branchId))
            .ToList();
    }

    /// <summary>
    /// طابور النوافذ بعد الدخول: عيد الميلاد أولًا، ثم التهنئات، ثم «ما الجديد».
    /// كل عنصر مرة واحدة لكل مستخدم.
    /// </summary>
    public async Task<List<AnnouncementItem>> GetPopupQueueAsync(ClaimsPrincipal? user)
    {
        var result = new List<AnnouncementItem>();
        if (user?.Identity?.IsAuthenticated != true || UserIdOf(user) is not int userId)
            return result;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var (displayName, branchId, birthDate) = await UserFactsAsync(db, userId);
            var active = await ActiveForAsync(db, user, branchId);
            var seenIds = await db.AnnouncementViews.AsNoTracking()
                .Where(v => v.UserId == userId && v.AnnouncementId != null)
                .Select(v => v.AnnouncementId!.Value)
                .ToListAsync();
            var seen = seenIds.ToHashSet();

            // عيد ميلاد الموظف/المستخدم باسمه، مرة واحدة كل عام: في يومه،
            // أو عند أول دخول خلال 3 أيام بعده إن كان في إجازة يومها،
            // ولا تظهر بعد ذلك. مفتاح السنة يمنع تكرارها في العام نفسه.
            var today = DateTime.Today;
            if (birthDate is DateTime bd
                && BirthdayDaysLate(bd, today) is int daysLate and >= 0 and <= 3)
            {
                var birthdayYear = today.AddDays(-daysLate).Year;
                var key = $"Birthday:{birthdayYear}";
                var already = await db.AnnouncementViews.AsNoTracking()
                    .AnyAsync(v => v.UserId == userId && v.OccasionKey == key);
                // إعلان عيد ميلاد محفوظ يخصّص النص، وإيقافه يوقف التهنئة.
                var custom = active.FirstOrDefault(a =>
                    a.Kind == "Occasion" && a.OccasionType == "Birthday");
                var suppressed = await db.Announcements.AsNoTracking().AnyAsync(a =>
                    a.Kind == "Occasion" && a.OccasionType == "Birthday" && !a.IsActive);
                if (!already && !suppressed && (custom == null || !seen.Contains(custom.AnnouncementId)))
                {
                    result.Add(new AnnouncementItem
                    {
                        AnnouncementId = custom?.AnnouncementId,
                        OccasionKey = key,
                        Kind = "Occasion",
                        OccasionType = "Birthday",
                        Title = custom?.Title ?? "عيد ميلاد سعيد",
                        Body = daysLate == 0
                            ? custom?.Body
                              ?? "تتمنى لك إدارة كوكوبولو عامًا جديدًا مليئًا بالصحة والنجاح، وشكرًا لجهدك وعطائك معنا."
                            : LateBirthdayBody(daysLate, custom?.Body),
                        UserDisplayName = displayName,
                        Year = birthdayYear
                    });
                }
            }

            foreach (var a in active.Where(a => a.Kind == "Occasion" && a.OccasionType != "Birthday"))
            {
                if (seen.Contains(a.AnnouncementId)) continue;
                result.Add(ToItem(a, displayName));
            }
            foreach (var a in active.Where(a => a.Kind == "WhatsNew"))
            {
                if (seen.Contains(a.AnnouncementId)) continue;
                result.Add(ToItem(a, displayName));
            }
        }
        catch { return new List<AnnouncementItem>(); }
        return result;
    }

    /// <summary>
    /// كم يومًا مضى على عيد ميلاده هذا العام: 0 في يومه، و1..3 إن
    /// تأخر دخوله، وسالب إن لم يأتِ بعد. مولود 29 فبراير يُهنَّأ في
    /// 28 فبراير في السنوات غير الكبيسة، وعيد ميلاد آخر ديسمبر يلحق
    /// صاحبه في أول يناير ضمن المهلة نفسها.
    /// </summary>
    private static int BirthdayDaysLate(DateTime birthDate, DateTime today)
    {
        var thisYear = BirthdayInYear(birthDate, today.Year);
        var birthday = thisYear <= today ? thisYear : BirthdayInYear(birthDate, today.Year - 1);
        return (today - birthday).Days;
    }

    private static string LateBirthdayBody(int daysLate, string? customBody)
    {
        var when = daysLate switch
        {
            1 => "أمس",
            2 => "قبل يومين",
            _ => "قبل ثلاثة أيام"
        };
        var opening = $"كل عام وأنت بخير، وإن تأخرت تهنئتنا قليلًا فقد كان عيد ميلادك {when}، "
                      + "ولم نشأ أن يمر دون أن نهنئك.";
        return string.IsNullOrWhiteSpace(customBody)
            ? opening + " تتمنى لك إدارة كوكوبولو عامًا جديدًا مليئًا بالصحة والنجاح، وشكرًا لجهدك وعطائك معنا."
            : opening + " " + customBody.Trim();
    }

    private static AnnouncementItem ToItem(Announcement a, string displayName) => new()
    {
        AnnouncementId = a.AnnouncementId,
        Kind = a.Kind,
        OccasionType = a.OccasionType,
        Title = a.Title,
        Body = a.Body,
        Benefit1 = a.Benefit1,
        Benefit2 = a.Benefit2,
        TargetUrl = a.TargetUrl,
        UserDisplayName = displayName,
        Year = DateTime.Today.Year
    };

    /// <summary>روابط الشاشات التي تحمل شارة «جديد» لهذا المستخدم الآن.</summary>
    public async Task<List<string>> GetBadgeUrlsAsync(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true || UserIdOf(user) is not int userId)
            return new List<string>();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var (_, branchId, _) = await UserFactsAsync(db, userId);
            var active = await ActiveForAsync(db, user, branchId);
            var openedIds = await db.AnnouncementViews.AsNoTracking()
                .Where(v => v.UserId == userId && v.AnnouncementId != null && v.OpenedAt != null)
                .Select(v => v.AnnouncementId!.Value)
                .ToListAsync();
            var opened = openedIds.ToHashSet();
            return active
                .Where(a => a.Kind == "WhatsNew"
                            && !string.IsNullOrWhiteSpace(a.TargetUrl)
                            && !opened.Contains(a.AnnouncementId))
                .Select(a => NormalizeUrl(a.TargetUrl!))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch { return new List<string>(); }
    }

    public static string NormalizeUrl(string url)
    {
        var path = url.Trim();
        var q = path.IndexOfAny(new[] { '?', '#' });
        if (q >= 0) path = path[..q];
        if (!path.StartsWith('/')) path = "/" + path;
        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    /// <summary>تسجيل مشاهدة نافذة حتى لا تتكرر.</summary>
    public async Task MarkSeenAsync(ClaimsPrincipal? user, int? announcementId, string? occasionKey)
    {
        if (UserIdOf(user) is not int userId) return;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var exists = await db.AnnouncementViews.AnyAsync(v => v.UserId == userId
                && ((announcementId != null && v.AnnouncementId == announcementId)
                    || (occasionKey != null && v.OccasionKey == occasionKey)));
            if (exists) return;
            db.AnnouncementViews.Add(new AnnouncementView
            {
                AnnouncementId = announcementId,
                OccasionKey = occasionKey,
                UserId = userId,
                SeenAt = DateTime.Now
            });
            await db.SaveChangesAsync();
        }
        catch { /* المشاهدة لا تكسر التنقل أبدًا */ }
    }

    /// <summary>فتح المستخدم شاشة مرتبطة: تسقط شارتها.</summary>
    public async Task MarkOpenedByUrlAsync(ClaimsPrincipal? user, string url)
    {
        if (UserIdOf(user) is not int userId) return;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var path = NormalizeUrl(url);
            var ids = await db.Announcements.AsNoTracking()
                .Where(a => a.Kind == "WhatsNew" && a.TargetUrl != null)
                .Select(a => new { a.AnnouncementId, a.TargetUrl })
                .ToListAsync();
            var matchIds = ids
                .Where(a => string.Equals(NormalizeUrl(a.TargetUrl!), path, StringComparison.OrdinalIgnoreCase))
                .Select(a => a.AnnouncementId)
                .ToList();
            if (matchIds.Count == 0) return;
            var views = await db.AnnouncementViews
                .Where(v => v.UserId == userId && v.AnnouncementId != null
                            && matchIds.Contains(v.AnnouncementId.Value))
                .ToListAsync();
            foreach (var id in matchIds)
            {
                var view = views.FirstOrDefault(v => v.AnnouncementId == id);
                if (view == null)
                {
                    db.AnnouncementViews.Add(new AnnouncementView
                    {
                        AnnouncementId = id,
                        UserId = userId,
                        SeenAt = DateTime.Now,
                        OpenedAt = DateTime.Now
                    });
                }
                else if (view.OpenedAt == null)
                {
                    view.OpenedAt = DateTime.Now;
                }
            }
            await db.SaveChangesAsync();
        }
        catch { /* الشارة لا تكسر التنقل أبدًا */ }
    }

    // ---------- إدارة المالك ----------
    public async Task<List<Announcement>> ListAllAsync()
    {
        // محاولتان بسياق مستقل لكل منهما: أول فتح بعد النشر ينشئ الجداول،
        // وأي تعثر عابر لا يترك القائمة فارغة رغم وجود البيانات.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var db = await _dbFactory.CreateDbContextAsync();
                await EnsureSchemaAsync(db);
                return await db.Announcements.AsNoTracking()
                    .OrderByDescending(a => a.StartDate).ThenByDescending(a => a.AnnouncementId)
                    .ToListAsync();
            }
            catch when (attempt == 0)
            {
                await Task.Delay(300);
            }
        }
    }

    public async Task SaveAsync(Announcement item, string? username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        item.Title = item.Title.Trim();
        item.TargetUrl = string.IsNullOrWhiteSpace(item.TargetUrl) ? null : NormalizeUrl(item.TargetUrl);
        item.TargetFormName = string.IsNullOrWhiteSpace(item.TargetFormName) ? null : item.TargetFormName.Trim();
        item.AudienceValue = item.AudienceType == "All" || string.IsNullOrWhiteSpace(item.AudienceValue)
            ? null : item.AudienceValue.Trim();
        if (item.DurationDays is > 0)
            item.EndDate = item.StartDate.Date.AddDays(item.DurationDays.Value - 1);
        if (item.AnnouncementId == 0)
        {
            // حماية من الحفظ المزدوج: نفس الإعلان من نفس المستخدم خلال
            // دقيقتين يُعد إرسالًا مكررًا فلا تُنشأ نسخة ثانية.
            var since = DateTime.Now.AddMinutes(-2);
            var duplicate = await db.Announcements.AsNoTracking().FirstOrDefaultAsync(a =>
                a.Title == item.Title && a.Kind == item.Kind
                && a.OccasionType == item.OccasionType
                && a.StartDate == item.StartDate
                && a.AudienceType == item.AudienceType
                && a.AudienceValue == item.AudienceValue
                && a.CreatedBy == username && a.CreatedAt >= since);
            if (duplicate != null)
            {
                item.AnnouncementId = duplicate.AnnouncementId;
                return;
            }
            item.CreatedBy = username;
            item.CreatedAt = DateTime.Now;
            db.Announcements.Add(item);
        }
        else
        {
            var existing = await db.Announcements.FirstOrDefaultAsync(a => a.AnnouncementId == item.AnnouncementId)
                ?? throw new InvalidOperationException("الإعلان غير موجود.");
            existing.Kind = item.Kind;
            existing.OccasionType = item.OccasionType;
            existing.Title = item.Title;
            existing.Body = item.Body;
            existing.Benefit1 = item.Benefit1;
            existing.Benefit2 = item.Benefit2;
            existing.TargetUrl = item.TargetUrl;
            existing.TargetFormName = item.TargetFormName;
            existing.AudienceType = item.AudienceType;
            existing.AudienceValue = item.AudienceValue;
            existing.StartDate = item.StartDate;
            existing.EndDate = item.EndDate;
            existing.DurationDays = item.DurationDays;
            existing.IsActive = item.IsActive;
            existing.UpdatedAt = DateTime.Now;
        }
        await db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(int announcementId, bool isActive)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var existing = await db.Announcements.FirstOrDefaultAsync(a => a.AnnouncementId == announcementId);
        if (existing == null) return;
        existing.IsActive = isActive;
        existing.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int announcementId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var views = await db.AnnouncementViews.Where(v => v.AnnouncementId == announcementId).ToListAsync();
        db.AnnouncementViews.RemoveRange(views);
        var existing = await db.Announcements.FirstOrDefaultAsync(a => a.AnnouncementId == announcementId);
        if (existing != null) db.Announcements.Remove(existing);
        await db.SaveChangesAsync();
    }

    /// <summary>إحصاء مشاهدة إعلان: من رآه فعلًا ومن يستهدفه أصلًا.</summary>
    public sealed class ViewStat
    {
        public int Seen { get; init; }
        public int Targeted { get; init; }
        public int Percent => Targeted <= 0 ? 0
            : Math.Min(100, (int)Math.Round(100.0 * Seen / Targeted));
    }

    /// <summary>
    /// «رآه X من Y» لكل إعلان. X مستخدمون متميزون سجّلوا مشاهدة، وY
    /// المستخدمون النشطون الذين يطابقون الجمهور فعلًا الآن بنفس قواعد
    /// الظهور: بوابة الشاشة المرتبطة (الأدمن يتجاوزها إلا الاستثناءين
    /// بالصلاحية وحدها)، والدور، وفرع المستخدم (الافتراضي أو فرع
    /// الموظف)، وصلاحية العرض. الأساس هو الحالة الحالية للمستخدمين
    /// والصلاحيات، فتغيّر الجمهور بعد النشر ينعكس في الرقم.
    /// </summary>
    public async Task<Dictionary<int, ViewStat>> ViewStatsAsync()
    {
        var result = new Dictionary<int, ViewStat>();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var announcements = await db.Announcements.AsNoTracking()
                .Select(a => new { a.AnnouncementId, a.TargetFormName, a.AudienceType, a.AudienceValue })
                .ToListAsync();
            if (announcements.Count == 0) return result;

            var (users, formsByUser) = await LoadAudienceAsync(db);

            var seenRows = await db.AnnouncementViews.AsNoTracking()
                .Where(v => v.AnnouncementId != null)
                .Select(v => new { AnnouncementId = v.AnnouncementId!.Value, v.UserId })
                .Distinct()
                .ToListAsync();
            var seenByAnnouncement = seenRows
                .GroupBy(v => v.AnnouncementId)
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (var a in announcements)
            {
                result[a.AnnouncementId] = new ViewStat
                {
                    Seen = seenByAnnouncement.GetValueOrDefault(a.AnnouncementId),
                    Targeted = users.Count(u => AudienceMatchesUser(
                        u, formsByUser, a.TargetFormName, a.AudienceType, a.AudienceValue))
                };
            }
        }
        catch { /* الإحصاء لا يكسر قائمة الإدارة أبدًا */ }
        return result;
    }

    private sealed record AudienceUser(int UserId, string? Role, int? BranchId, string DisplayName);

    /// <summary>المستخدمون النشطون وصلاحيات عرضهم وفرع كل منهم، لحساب الجمهور المستحق.</summary>
    private static async Task<(List<AudienceUser> Users, Dictionary<int, HashSet<string>> FormsByUser)>
        LoadAudienceAsync(db24804Context db)
    {
        var rows = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false)
            .Select(u => new { u.UserId, u.Role, u.DefaultBranchId, u.EmployeeId, u.FullName, u.Username })
            .ToListAsync();
        var employeeBranch = await db.Employees.AsNoTracking()
            .Select(e => new { e.EmployeeId, e.BranchId })
            .ToDictionaryAsync(e => e.EmployeeId, e => e.BranchId);
        var viewForms = await (from up in db.UserPermissions.AsNoTracking()
                               join p in db.Permissions.AsNoTracking()
                                   on up.PermissionId equals p.PermissionId
                               where up.CanView
                               select new { up.UserId, p.FormName }).ToListAsync();
        var formsByUser = viewForms
            .GroupBy(v => v.UserId)
            .ToDictionary(g => g.Key,
                g => g.Select(v => v.FormName).ToHashSet(StringComparer.OrdinalIgnoreCase));
        var users = rows.Select(u => new AudienceUser(
            u.UserId,
            u.Role,
            u.DefaultBranchId
                ?? (u.EmployeeId is int eid && employeeBranch.TryGetValue(eid, out var b) ? b : null),
            string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName)).ToList();
        return (users, formsByUser);
    }

    private static bool AudienceMatchesUser(AudienceUser u, Dictionary<int, HashSet<string>> formsByUser,
        string? targetFormName, string audienceType, string? audienceValue)
    {
        bool CanOpen(string? formName)
        {
            if (string.IsNullOrWhiteSpace(formName)) return true;
            if (string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase)
                && !ClaimOnlyForms.Contains(formName)) return true;
            return formsByUser.TryGetValue(u.UserId, out var forms) && forms.Contains(formName);
        }

        if (!CanOpen(targetFormName)) return false;
        return audienceType switch
        {
            "Role" => !string.IsNullOrWhiteSpace(audienceValue)
                      && string.Equals(u.Role, audienceValue, StringComparison.OrdinalIgnoreCase),
            "Branch" => int.TryParse(audienceValue, out var branch) && u.BranchId == branch,
            "Permission" => CanOpen(audienceValue),
            _ => true
        };
    }

    /// <summary>من رأى إعلانًا فعلًا ومتى، ومن لم يره بعد من جمهوره المستحق.</summary>
    public sealed class ViewerList
    {
        public List<(string Name, DateTime SeenAt)> Seen { get; init; } = new();
        public List<string> NotSeen { get; init; } = new();
    }

    /// <summary>
    /// أسماء من سجّلوا مشاهدة الإعلان فعلًا مع وقت أول مشاهدة، وأسماء
    /// المستحقين الآن بنفس قواعد الجمهور والصلاحيات ممن لم يروه بعد.
    /// الاسم والوقت فقط، بلا أي بيان حساس. تُستدعى من شاشة الإدارة
    /// وحدها، وبوابتها كما هي للأدمن وحامل صلاحية الشاشة.
    /// </summary>
    public async Task<ViewerList> ViewersAsync(int announcementId)
    {
        var result = new ViewerList();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var announcement = await db.Announcements.AsNoTracking()
                .Where(a => a.AnnouncementId == announcementId)
                .Select(a => new { a.TargetFormName, a.AudienceType, a.AudienceValue })
                .FirstOrDefaultAsync();
            if (announcement == null) return result;

            var views = await db.AnnouncementViews.AsNoTracking()
                .Where(v => v.AnnouncementId == announcementId)
                .GroupBy(v => v.UserId)
                .Select(g => new { UserId = g.Key, SeenAt = g.Min(v => v.SeenAt) })
                .ToListAsync();
            var seenIds = views.Select(v => v.UserId).ToHashSet();

            // أسماء من رأوه حتى لو تغيّرت صلاحياتهم أو نشاطهم بعد المشاهدة.
            var seenNames = await db.Users.AsNoTracking()
                .Where(u => seenIds.Contains(u.UserId))
                .Select(u => new { u.UserId, u.FullName, u.Username })
                .ToDictionaryAsync(u => u.UserId,
                    u => string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName);
            result.Seen.AddRange(views
                .Select(v => (Name: seenNames.GetValueOrDefault(v.UserId, "مستخدم"), v.SeenAt))
                .OrderByDescending(v => v.SeenAt));

            var (users, formsByUser) = await LoadAudienceAsync(db);
            result.NotSeen.AddRange(users
                .Where(u => !seenIds.Contains(u.UserId)
                            && AudienceMatchesUser(u, formsByUser, announcement.TargetFormName,
                                announcement.AudienceType, announcement.AudienceValue))
                .Select(u => u.DisplayName)
                .OrderBy(n => n));
        }
        catch { /* القائمة لا تكسر شاشة الإدارة أبدًا */ }
        return result;
    }

    public async Task<List<Branch>> BranchesAsync()
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            return await db.Branches.AsNoTracking()
                .Where(b => b.IsActive)
                .OrderBy(b => b.BranchNameAr)
                .ToListAsync();
        }
        catch { return new List<Branch>(); }
    }

    /// <summary>عيد ميلاد قريب لموظف على رأس العمل.</summary>
    public sealed class UpcomingBirthday
    {
        public string FullName { get; init; } = "";
        public DateTime Date { get; init; }
        public int DaysRemaining { get; init; }
    }

    /// <summary>
    /// أعياد ميلاد الموظفين على رأس العمل (نشط أو بالإجازة) خلال الأيام
    /// القادمة مرتبة بالأقرب، وعدد من بلا تاريخ ميلاد مسجل. الاسم
    /// والتاريخ فقط، بلا رقم قومي ولا أي بيان حساس. مولود 29 فبراير
    /// يُحسب في 28 فبراير في السنوات غير الكبيسة كما في التهنئة نفسها.
    /// </summary>
    public async Task<(List<UpcomingBirthday> Items, int WithoutBirthDate)> UpcomingBirthdaysAsync(int days = 30)
    {
        var items = new List<UpcomingBirthday>();
        var without = 0;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var employees = await db.Employees.AsNoTracking()
                .Where(e => e.Status == "نشط" || e.Status == "بالإجازة")
                .Select(e => new { e.FullName, e.BirthDate })
                .ToListAsync();
            var today = DateTime.Today;
            foreach (var e in employees)
            {
                if (e.BirthDate is not DateTime bd) { without++; continue; }
                var next = BirthdayInYear(bd, today.Year);
                if (next < today) next = BirthdayInYear(bd, today.Year + 1);
                var remaining = (next - today).Days;
                if (remaining <= days)
                    items.Add(new UpcomingBirthday
                    {
                        FullName = e.FullName,
                        Date = next,
                        DaysRemaining = remaining
                    });
            }
            items = items.OrderBy(i => i.DaysRemaining).ThenBy(i => i.FullName).ToList();
        }
        catch { /* القسم لا يكسر شاشة الإدارة أبدًا */ }
        return (items, without);
    }

    private static DateTime BirthdayInYear(DateTime birthDate, int year)
    {
        var day = birthDate.Month == 2 && birthDate.Day == 29 && !DateTime.IsLeapYear(year)
            ? 28 : birthDate.Day;
        return new DateTime(year, birthDate.Month, day);
    }
}
