using System.Security.Claims;
using System.Text.Json;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services.Assistant;

/// <summary>سطر في بطاقة تأكيد التنفيذ: عنوان وقيمة من بيانات حقيقية.</summary>
public sealed record ZakiActionLine(string Label, string Value);

/// <summary>
/// فعل مقترح بانتظار تأكيد صريح. يُبنى خادميًا من بيانات حقيقية،
/// ولا يُنفذ أبدًا إلا بضغطة تأكيد من صاحب الطلب نفسه.
/// </summary>
public sealed class ZakiPendingAction
{
    public required string Token { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required IReadOnlyList<ZakiActionLine> Lines { get; init; }
    public string State { get; set; } = "Pending"; // Pending | Executed | Cancelled | Failed
    public string? ResultText { get; set; }
    internal string Username { get; init; } = "";
    internal DateTime ExpiresAt { get; init; }
    internal Func<ClaimsPrincipal, Task<(bool Ok, string Message)>>? Execute { get; set; }
}

/// <summary>نتيجة اقتراح فعل: بطاقة تأكيد، أو رفض/توضيح بلا أي كتابة.</summary>
public sealed record ZakiActionProposal(
    ZakiPendingAction? Pending, string ModelJson, bool Denied, string? UserText = null);

/// <summary>
/// «زكي المنفذ» — مرحلة أولى آمنة.
/// النموذج يقترح الفعل ووسائطه فقط؛ الخادم يتحقق من الهوية والصلاحية
/// والبيانات ويعيد عرض التأكيد من بيانات حقيقية، ولا يثق بنص النموذج.
/// شروط التنفيذ كلها معًا:
/// 1) frm_ZakiAssistant:Edit أو Admin.
/// 2) صلاحية الفعل الأصلية نفسها كما في شاشته (خادميًا).
/// 3) بطاقة تأكيد واضحة وضغطة تأكيد صريحة من صاحب الطلب.
/// 4) سجل تدقيق لكل طلب وتأكيد وتنفيذ ورفض وإلغاء.
/// ممنوع نهائيًا في هذه المرحلة: الحذف، الدفع، الاعتماد المالي،
/// تغيير الصلاحيات، تغيير الأسعار/التكاليف، أي إرسال خارجي.
/// الأفعال المنفذة: إنشاء مهمة عامة وإسنادها، تعليق/تحديث تقدم على
/// مهمة عامة لأطرافها، إنشاء إعلان «ما الجديد» مسودة أو مفعّلًا.
/// </summary>
public sealed class ZakiActionService
{
    public const string CreateTaskTool = "propose_create_general_task";
    public const string CommentTool = "propose_task_comment";
    public const string AnnouncementTool = "propose_create_announcement";

    private static readonly string[] ToolNames = { CreateTaskTool, CommentTool, AnnouncementTool };
    public static bool Handles(string toolName) => ToolNames.Contains(toolName);

    /// <summary>باب التنفيذ: Edit أو Admin فقط — View يقرأ ولا ينفذ أبدًا.</summary>
    public static bool CanExecute(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true
           && (user.IsInRole("Admin") || user.HasClaim("Permission", ScreenPermissions.ZakiAssistantEdit));

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly ITaskService _tasks;
    private readonly AnnouncementService _announcements;
    private readonly IAuditService _audit;
    private readonly Dictionary<string, ZakiPendingAction> _pending = new();
    private readonly object _lock = new();

    public ZakiActionService(
        IDbContextFactory<db24804Context> dbFactory,
        ITaskService tasks,
        AnnouncementService announcements,
        IAuditService audit)
    {
        _dbFactory = dbFactory;
        _tasks = tasks;
        _announcements = announcements;
        _audit = audit;
    }

    /// <summary>
    /// أدوات التنفيذ المتاحة لهذا المستخدم: باب Edit أولًا، ثم صلاحية
    /// كل فعل الأصلية. من لا يجتاز البابين لا يرى الأداة أصلًا.
    /// </summary>
    public IReadOnlyList<AiToolDefinition> DefinitionsFor(ClaimsPrincipal user)
    {
        if (!CanExecute(user)) return Array.Empty<AiToolDefinition>();
        var list = new List<AiToolDefinition>();
        if (GeneralTaskPermissions.CanCreate(user))
            list.Add(new AiToolDefinition(CreateTaskTool,
                "اقتراح إنشاء مهمة عامة وإسنادها لموظف. لا ينفذ فورًا: يعرض بطاقة تأكيد للمستخدم أولًا. استخدمه فقط عندما يطلب المستخدم صراحة إنشاء/إسناد مهمة أو تكليفًا أو متابعة أو تصعيدًا لموظف.",
                Schema(new()
                {
                    ["description"] = Str("نص المهمة المطلوب تنفيذها"),
                    ["assignee_name"] = Str("اسم الموظف المسؤول كما قاله المستخدم"),
                    ["due_date"] = Str("تاريخ الاستحقاق yyyy-MM-dd إن ذُكر"),
                    ["due_time"] = Str("وقت الاستحقاق HH:mm بنظام 24 ساعة إن ذكره المستخدم صراحة (مثال: 11:00 لعبارة الساعة 11 صباحًا، و23:00 لعبارة 11 مساءً). لا تخترع وقتًا إن لم يُذكر"),
                    ["priority"] = Str("الأولوية: Low أو Medium أو High أو Urgent إن ذُكرت")
                }, "description", "assignee_name")));
        // التعليق متاح لأطراف المهمة؛ الفحص الحقيقي عند الاقتراح والتنفيذ.
        list.Add(new AiToolDefinition(CommentTool,
            "اقتراح إضافة تعليق أو تحديث تقدم على مهمة عامة برقمها. لا ينفذ فورًا: يعرض بطاقة تأكيد أولًا. استخدمه فقط عندما يطلب المستخدم صراحة التعليق على مهمة أو تسجيل تقدمها.",
            Schema(new()
            {
                ["task_id"] = new { type = "integer", description = "رقم المهمة العامة" },
                ["body"] = Str("نص التعليق أو تحديث التقدم"),
                ["kind"] = Str("Comment لتعليق أو Progress لتحديث تقدم")
            }, "task_id", "body")));
        if (AnnouncementService.CanEdit(user))
            list.Add(new AiToolDefinition(AnnouncementTool,
                "اقتراح إنشاء إعلان «ما الجديد» للمستخدمين. لا ينفذ فورًا: يعرض بطاقة تأكيد أولًا. استخدمه فقط عندما يطلب المستخدم صراحة إنشاء إعلان ما الجديد.",
                Schema(new()
                {
                    ["title"] = Str("عنوان الإعلان"),
                    ["body"] = Str("نص الإعلان"),
                    ["benefit1"] = Str("فائدة أولى إن ذُكرت"),
                    ["benefit2"] = Str("فائدة ثانية إن ذُكرت"),
                    ["duration_days"] = new { type = "integer", description = "مدة الظهور بالأيام" },
                    ["activate"] = new { type = "boolean", description = "true للتفعيل فورًا، false لمسودة غير مفعّلة" }
                }, "title", "body")));
        return list;
    }

    private static object Str(string description) => new { type = "string", description };

    private static object Schema(Dictionary<string, object> props, params string[] required) => new
    {
        type = "object",
        properties = props,
        required
    };

    /// <summary>يبني بطاقة تأكيد من اقتراح النموذج بعد التحقق الخادمي الكامل.</summary>
    public async Task<ZakiActionProposal> ProposeAsync(
        ClaimsPrincipal user, string toolName, string argumentsJson, CancellationToken ct = default)
    {
        var username = user.Identity?.Name ?? "";
        if (!CanExecute(user))
        {
            await AuditAsync("Rejected", toolName, username, "لا صلاحية تنفيذ (يلزم تعديل زكي أو أدمن)");
            return Denied("التنفيذ غير متاح لصلاحيتك. يمكنك السؤال والقراءة فقط.");
        }

        JsonElement args;
        try { args = JsonDocument.Parse(argumentsJson).RootElement; }
        catch { return Clarify("لم أفهم تفاصيل الطلب. أعد صياغته بوضوح."); }

        return toolName switch
        {
            CreateTaskTool => await ProposeTaskAsync(user, username, args, ct),
            CommentTool => await ProposeCommentAsync(user, username, args, ct),
            AnnouncementTool => await ProposeAnnouncementAsync(user, username, args),
            _ => Denied("هذا الفعل غير متاح.")
        };
    }

    private async Task<ZakiActionProposal> ProposeTaskAsync(
        ClaimsPrincipal user, string username, JsonElement args, CancellationToken ct)
    {
        if (!GeneralTaskPermissions.CanCreate(user))
        {
            await AuditAsync("Rejected", CreateTaskTool, username, "لا صلاحية إنشاء مهام عامة");
            return Denied("ليس لديك صلاحية إنشاء مهام عامة، فلا أستطيع تنفيذ هذا الطلب.");
        }

        var description = GetString(args, "description")?.Trim();
        var assigneeName = GetString(args, "assignee_name")?.Trim();
        if (string.IsNullOrWhiteSpace(description) || description.Length > 1000)
            return Clarify("اكتب نص المهمة بوضوح حتى أعرضها للتأكيد.");
        if (string.IsNullOrWhiteSpace(assigneeName))
            return Clarify("لمن أُسند المهمة؟ اذكر اسم الموظف.");

        var due = DateTime.Today.AddDays(1);
        // الافتراضي العاشرة صباحًا كحوار «مهامي»، لكن الوقت الصريح الذي
        // يقوله المستخدم يُحترم دائمًا ولا يُستبدل بالافتراضي.
        var dueTime = new TimeOnly(10, 0);
        if (GetString(args, "due_date") is { } dueText
            && DateTime.TryParse(NormalizeDigits(dueText), out var parsed))
        {
            due = parsed.Date;
            if (parsed.TimeOfDay != TimeSpan.Zero)
                dueTime = TimeOnly.FromDateTime(parsed);
        }
        if (GetString(args, "due_time") is { } dueTimeText
            && !string.IsNullOrWhiteSpace(dueTimeText))
        {
            if (!TryParseDueTime(dueTimeText, out dueTime))
                return Clarify("لم أفهم وقت الاستحقاق. اذكره بصيغة واضحة، مثال: الساعة 11 صباحًا.");
        }
        if (due < DateTime.Today)
            return Clarify("تاريخ الاستحقاق في الماضي. اذكر تاريخًا قادمًا.");

        var priority = NormalizePriority(GetString(args, "priority"));

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var needle = assigneeName.NormalizeArabic();
        var employees = await db.Employees.AsNoTracking()
            .Where(e => e.FullName != null)
            .Select(e => new { e.EmployeeId, e.FullName, e.Status, e.EndDate })
            .ToListAsync(ct);
        var assignable = employees.Where(e => IsAssignable(e.Status, e.EndDate)).ToList();
        var matches = assignable
            .Where(e => e.FullName!.NormalizeArabic().Contains(needle))
            .ToList();
        // الاسم الأول وحده («ندى») يطابق بداية الاسم الكامل؛ إن كان وحيدًا
        // بهذه الصورة فهو المقصود حتى لو ظهرت الحروف داخل اسم آخر.
        var startsWith = assignable
            .Where(e =>
            {
                var full = e.FullName!.NormalizeArabic();
                return full == needle || full.StartsWith(needle + " ", StringComparison.Ordinal);
            })
            .ToList();
        if (startsWith.Count == 1) matches = startsWith;
        if (matches.Count == 0)
            return Clarify($"لم أجد موظفًا نشطًا باسم «{assigneeName}». تحقق من الاسم.");
        if (matches.Count > 1)
        {
            var names = string.Join("، ", matches.Take(5).Select(m => m.FullName));
            return Clarify($"وجدت أكثر من موظف يطابق الاسم: {names}. حدّد المقصود بالاسم الكامل.");
        }

        var assignee = matches[0];

        // نوع مهمة حقيقي من الأنواع المفعّلة، لا فراغ ولا صفر: حوار
        // «مهامي» يختار نوعًا من القائمة نفسها، وترك النوع فارغًا في
        // مسار زكي كان الفرق الوحيد في المراجع الاختيارية عند الحفظ
        // الذي اصطدم بقيد مفتاح خارجي حي (547). يُفضَّل نوع عام/متابعة
        // إن وُجد، وإلا أول نوع مفعّل، ويظهر في بطاقة التأكيد.
        var taskTypes = await db.TaskTypes.AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.TaskTypeId)
            .Select(t => new { t.TaskTypeId, t.TaskTypeName, t.TaskTypeNameAr })
            .ToListAsync(ct);
        // مهمة داخلية: نوع عام/داخلي فقط، لا «متابعة مع العميل» ولا أي
        // نوع عميل/ليد/فرصة. إن لم يوجد نوع عام بقي النوع فارغًا تمامًا
        // كافتراضي حوار «مهامي» — لا يُخترع نوع ولا يُفرض نوع غريب.
        bool IsClientType(string? ar, string? en) =>
            (ar ?? "").Contains("عميل") || (ar ?? "").Contains("ليد")
            || (ar ?? "").Contains("فرصة")
            || (en ?? "").Contains("Customer", StringComparison.OrdinalIgnoreCase)
            || (en ?? "").Contains("Client", StringComparison.OrdinalIgnoreCase)
            || (en ?? "").Contains("Lead", StringComparison.OrdinalIgnoreCase)
            || (en ?? "").Contains("Opportunity", StringComparison.OrdinalIgnoreCase);
        var taskType = taskTypes.FirstOrDefault(t =>
                !IsClientType(t.TaskTypeNameAr, t.TaskTypeName)
                && ((t.TaskTypeNameAr ?? "").Contains("عام")
                    || (t.TaskTypeNameAr ?? "").Contains("داخلي")
                    || (t.TaskTypeName ?? "").Contains("General", StringComparison.OrdinalIgnoreCase)
                    || (t.TaskTypeName ?? "").Contains("Internal", StringComparison.OrdinalIgnoreCase)));
        var taskTypeLabel = taskType?.TaskTypeNameAr ?? taskType?.TaskTypeName;

        var dto = new GeneralEmployeeTaskDto
        {
            AssignedTo = assignee.EmployeeId,
            TaskTypeId = taskType?.TaskTypeId,
            TaskDescription = description,
            DueDate = due,
            // الوقت الصريح من المستخدم، أو العاشرة صباحًا افتراضيًا كحوار «مهامي».
            DueTime = dueTime,
            ReminderMinutes = 30,
            Priority = priority
        };
        var lines = new List<ZakiActionLine>
        {
            new("المهمة", description),
            new("المسؤول", assignee.FullName ?? assigneeName),
            new("الاستحقاق", due.ToString("yyyy-MM-dd") + " الساعة " + dueTime.ToString("HH:mm")),
            new("الأولوية", PriorityLabel(priority))
        };
        if (!string.IsNullOrWhiteSpace(taskTypeLabel))
            lines.Add(new ZakiActionLine("نوع المهمة", taskTypeLabel));
        var pending = NewPending(username, CreateTaskTool, "إنشاء مهمة عامة وإسنادها",
            lines,
            async confirmer =>
            {
                // إعادة فحص الصلاحية الأصلية لحظة التنفيذ نفسها، بهوية
                // المؤكِّد الصريحة وسياق مستقل داخل خدمة المهام.
                var (ok, message, _) = await _tasks.AddGeneralEmployeeTaskAsync(dto, confirmer);
                return (ok, ok ? $"أُنشئت المهمة وأُسندت إلى {assignee.FullName}." : message);
            });
        await AuditAsync("Proposed", pending.Token, username,
            $"مهمة إلى {assignee.FullName} استحقاق {due:yyyy-MM-dd} {dueTime:HH:mm}: {description}");
        return Ready(pending);
    }

    private async Task<ZakiActionProposal> ProposeCommentAsync(
        ClaimsPrincipal user, string username, JsonElement args, CancellationToken ct)
    {
        var taskId = GetInt(args, "task_id");
        var body = GetString(args, "body")?.Trim();
        var kind = string.Equals(GetString(args, "kind"), "Progress", StringComparison.OrdinalIgnoreCase)
            ? "Progress" : "Comment";
        if (taskId <= 0 || string.IsNullOrWhiteSpace(body) || body.Length > 2000)
            return Clarify("اذكر رقم المهمة ونص التعليق بوضوح.");

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var task = await db.CrmTasks.AsNoTracking()
            .Where(t => t.TaskId == taskId && t.IsActive)
            .Select(t => new { t.TaskId, t.TaskDescription, t.TaskScope, t.AssignedTo, t.CreatedBy, t.Status })
            .FirstOrDefaultAsync(ct);
        // لا كشف لوجود مهمة لا يشارك فيها السائل: الرفض واحد في الحالتين.
        if (task == null
            || !string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase)
            || !await IsParticipantAsync(db, user, username, task.AssignedTo, task.CreatedBy, taskId, ct))
        {
            await AuditAsync("Rejected", CommentTool, username, $"مهمة {taskId} غير متاحة للسائل");
            return Denied("هذه المهمة غير متاحة لك، فلا أستطيع التعليق عليها.");
        }
        if ((task.Status == "Completed" || task.Status == "Cancelled") && kind == "Progress")
            return Clarify("المهمة منتهية، فيمكن إضافة تعليق فقط دون تحديث تقدم.");

        var dto = new AddTaskCommentDto { TaskId = taskId, Body = body, Kind = kind };
        var pending = NewPending(username, CommentTool,
            kind == "Progress" ? "تسجيل تحديث تقدم على مهمة" : "إضافة تعليق على مهمة",
            new[]
            {
                new ZakiActionLine("المهمة", $"#{taskId} — {Truncate(task.TaskDescription, 120)}"),
                new ZakiActionLine(kind == "Progress" ? "التقدم" : "التعليق", body)
            },
            async confirmer =>
            {
                var (ok, message) = await _tasks.AddTaskCommentAsync(dto, confirmer);
                return (ok, ok ? "سُجّل على المهمة." : message);
            });
        await AuditAsync("Proposed", pending.Token, username, $"تعليق على مهمة {taskId}: {body}");
        return Ready(pending);
    }

    private async Task<ZakiActionProposal> ProposeAnnouncementAsync(
        ClaimsPrincipal user, string username, JsonElement args)
    {
        if (!AnnouncementService.CanEdit(user))
        {
            await AuditAsync("Rejected", AnnouncementTool, username, "لا صلاحية إدارة ما الجديد");
            return Denied("ليس لديك صلاحية إدارة «ما الجديد والمناسبات»، فلا أستطيع تنفيذ هذا الطلب.");
        }

        var title = GetString(args, "title")?.Trim();
        var body = GetString(args, "body")?.Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 200
            || string.IsNullOrWhiteSpace(body) || body.Length > 1000)
            return Clarify("اذكر عنوان الإعلان ونصه بوضوح.");

        var duration = GetInt(args, "duration_days");
        if (duration <= 0) duration = 14;
        if (duration > 365) duration = 365;
        var activate = GetBool(args, "activate");
        var item = new Announcement
        {
            Kind = "WhatsNew",
            Title = title,
            Body = body,
            Benefit1 = Truncate(GetString(args, "benefit1")?.Trim(), 300),
            Benefit2 = Truncate(GetString(args, "benefit2")?.Trim(), 300),
            AudienceType = "All",
            StartDate = DateTime.Today,
            DurationDays = duration,
            IsActive = activate
        };
        var pending = NewPending(username, AnnouncementTool, "إنشاء إعلان «ما الجديد»",
            new[]
            {
                new ZakiActionLine("العنوان", title),
                new ZakiActionLine("النص", Truncate(body, 200) ?? ""),
                new ZakiActionLine("الجمهور", "كل المستخدمين (في حدود صلاحية الشاشة المرتبطة إن وُجدت)"),
                new ZakiActionLine("المدة", $"{duration} يومًا من اليوم"),
                new ZakiActionLine("الحالة", activate ? "مفعّل فورًا" : "مسودة غير مفعّلة")
            },
            async _ =>
            {
                await _announcements.SaveAsync(item, username);
                return (true, activate
                    ? "أُنشئ الإعلان وفُعّل."
                    : "أُنشئ الإعلان مسودة غير مفعّلة، وتفعيله من شاشة «ما الجديد والمناسبات».");
            });
        await AuditAsync("Proposed", pending.Token, username, $"إعلان «{title}» مدة {duration} مفعّل={activate}");
        return Ready(pending);
    }

    /// <summary>
    /// تنفيذ بعد ضغطة تأكيد صريحة: صاحب الطلب نفسه، صلاحية التنفيذ
    /// قائمة، مرة واحدة فقط مهما تكرر الضغط.
    /// </summary>
    public async Task<(bool Ok, string Message)> ConfirmAsync(ClaimsPrincipal user, string token)
    {
        var username = user.Identity?.Name ?? "";
        ZakiPendingAction? pending;
        lock (_lock)
        {
            if (!_pending.TryGetValue(token, out pending))
                return (false, "انتهت صلاحية بطاقة التأكيد. اطلب من جديد.");
            if (!string.Equals(pending.Username, username, StringComparison.OrdinalIgnoreCase))
                return (false, "هذه البطاقة ليست لك.");
            if (pending.State != "Pending")
                return (false, pending.ResultText ?? "نُفّذ هذا الطلب أو أُلغي من قبل، فلا يتكرر.");
            if (pending.ExpiresAt < DateTime.Now)
            {
                pending.State = "Failed";
                pending.ResultText = "انتهت صلاحية بطاقة التأكيد. اطلب من جديد.";
                return (false, pending.ResultText);
            }
            if (!CanExecute(user))
            {
                pending.State = "Failed";
                pending.ResultText = "لم تعد لديك صلاحية تنفيذ، فلم يُنفذ شيء.";
                return (false, pending.ResultText);
            }
            // حجز ذري قبل أي كتابة: ضغطة ثانية تجد الحالة تغيرت فلا تكتب.
            pending.State = "Executing";
        }

        await AuditAsync("Confirmed", pending.Token, username, pending.Title);
        try
        {
            var (ok, message) = await pending.Execute!(user);
            lock (_lock)
            {
                pending.State = ok ? "Executed" : "Failed";
                pending.ResultText = message;
            }
            await AuditAsync(ok ? "Executed" : "Rejected", pending.Token, username, message);
            return (ok, message);
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                pending.State = "Failed";
                pending.ResultText = "تعذر التنفيذ الآن، ولم يُكتب شيء. حاول مرة أخرى.";
            }
            // نوع الاستثناء فقط للتشخيص، بلا رسالته ولا أي بيانات.
            await AuditAsync("Rejected", pending.Token, username,
                $"فشل تنفيذ غير متوقع: {ex.GetType().FullName}");
            return (false, pending.ResultText);
        }
    }

    /// <summary>إلغاء بطاقة التأكيد: لا كتابة إطلاقًا، ويُسجل في التدقيق.</summary>
    public async Task<(bool Ok, string Message)> CancelAsync(ClaimsPrincipal user, string token)
    {
        var username = user.Identity?.Name ?? "";
        lock (_lock)
        {
            if (!_pending.TryGetValue(token, out var pending)
                || !string.Equals(pending.Username, username, StringComparison.OrdinalIgnoreCase))
                return (false, "انتهت صلاحية بطاقة التأكيد.");
            if (pending.State != "Pending")
                return (false, pending.ResultText ?? "هذا الطلب منتهٍ من قبل.");
            pending.State = "Cancelled";
            pending.ResultText = "أُلغي الطلب، ولم يُنفذ شيء.";
        }
        await AuditAsync("Cancelled", token, username, "ألغاه صاحب الطلب قبل التنفيذ");
        return (true, "أُلغي الطلب، ولم يُنفذ شيء.");
    }

    private ZakiPendingAction NewPending(
        string username, string kind, string title,
        IReadOnlyList<ZakiActionLine> lines,
        Func<ClaimsPrincipal, Task<(bool Ok, string Message)>> execute)
    {
        var pending = new ZakiPendingAction
        {
            Token = Guid.NewGuid().ToString("N"),
            Kind = kind,
            Title = title,
            Lines = lines,
            Username = username,
            ExpiresAt = DateTime.Now.AddMinutes(10),
            Execute = execute
        };
        lock (_lock)
        {
            // تنظيف البطاقات المنتهية حتى لا تتراكم في الجلسة.
            foreach (var stale in _pending.Values
                         .Where(p => p.ExpiresAt < DateTime.Now && p.State != "Executing")
                         .Select(p => p.Token).ToList())
                _pending.Remove(stale);
            _pending[pending.Token] = pending;
        }
        return pending;
    }

    private async Task<bool> IsParticipantAsync(
        db24804Context db, ClaimsPrincipal user, string username,
        int assignedTo, string? createdBy, int taskId, CancellationToken ct)
    {
        if (GeneralTaskPermissions.CanManageAll(user)) return true;
        if (string.Equals(createdBy, username, StringComparison.OrdinalIgnoreCase)) return true;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync(ct);
        if (employeeId is int emp && emp == assignedTo) return true;
        if (employeeId is int mentioned)
            return await db.TaskCommentMentions.AsNoTracking()
                .AnyAsync(m => m.MentionedEmployeeId == mentioned
                               && m.Comment.TaskId == taskId, ct);
        return false;
    }

    private Task AuditAsync(string stage, string key, string username, string detail)
        => _audit.LogAsync("ZakiActions", $"ZakiAction{stage}", key, null,
            new { Detail = ZakiSecurity.RedactForLog(detail) }, username);

    private static ZakiActionProposal Ready(ZakiPendingAction pending) => new(pending,
        "{\"حالة\":\"بانتظار تأكيد المستخدم\",\"تعليمات\":\"عُرضت بطاقة تأكيد للمستخدم. قل له إن التنفيذ ينتظر ضغطة تأكيده، ولا تدّعِ أن شيئًا نُفذ.\"}",
        Denied: false,
        UserText: "جهزت لك بطاقة التأكيد بالبيانات الحقيقية. راجعها واضغط «تأكيد التنفيذ» إن كانت صحيحة، ولن يُنفذ شيء قبل ضغطتك.");

    private static ZakiActionProposal Denied(string message) => new(null,
        JsonSerializer.Serialize(new Dictionary<string, string> { ["رفض"] = message }), Denied: true,
        UserText: message);

    private static ZakiActionProposal Clarify(string message) => new(null,
        JsonSerializer.Serialize(new Dictionary<string, string> { ["توضيح"] = message }), Denied: false,
        UserText: message);

    private static bool IsAssignable(string? status, DateTime? endDate)
        => (endDate == null || endDate.Value.Date > DateTime.Today)
           && status is "نشط" or "Active" or "Working" or "بالإجازة" or "إجازة" or "OnLeave";

    // أرقام عربية مشرقية (١١) إلى غربية (11) قبل أي تحليل.
    private static string NormalizeDigits(string text)
        => new(text.Select(c => c is >= '٠' and <= '٩' ? (char)('0' + c - '٠') : c).ToArray());

    // يقبل HH:mm وH:mm وساعة وحدها، مع «صباحًا/مساءً» أو AM/PM إن وُجدت.
    private static bool TryParseDueTime(string text, out TimeOnly time)
    {
        time = default;
        var t = NormalizeDigits(text).Trim();
        var evening = t.Contains("مساء") || t.Contains("PM", StringComparison.OrdinalIgnoreCase);
        var morning = t.Contains("صباح") || t.Contains("AM", StringComparison.OrdinalIgnoreCase);
        var digits = new string(t.Where(c => char.IsDigit(c) || c == ':').ToArray()).Trim(':');
        if (string.IsNullOrEmpty(digits)) return false;
        if (!digits.Contains(':')) digits += ":00";
        if (!TimeOnly.TryParse(digits, out time)) return false;
        if (evening && time.Hour < 12) time = time.AddHours(12);
        else if (morning && time.Hour == 12) time = time.AddHours(-12);
        return true;
    }

    private static string NormalizePriority(string? priority) => priority?.Trim().ToLowerInvariant() switch
    {
        "low" or "منخفضة" => "Low",
        "high" or "عالية" => "High",
        "urgent" or "عاجلة" => "Urgent",
        _ => "Medium"
    };

    private static string PriorityLabel(string priority) => priority switch
    {
        "Low" => "منخفضة",
        "High" => "عالية",
        "Urgent" => "عاجلة",
        _ => "متوسطة"
    };

    private static string? GetString(JsonElement args, string name)
        => args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static int GetInt(JsonElement args, string name)
        => args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
           && v.TryGetInt32(out var n) ? n : 0;

    private static bool GetBool(JsonElement args, string name)
        => args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Truncate(string? text, int max)
        => string.IsNullOrEmpty(text) || text.Length <= max ? text : text[..max] + "…";
}
