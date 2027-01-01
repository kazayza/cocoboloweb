using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// ربط المهمة العامة بمستند في النظام: الأنواع المعتمدة + عناوينها العربية
/// + مسار صفحة كل نوع. العنوان (Title) لقطة تُحفظ وقت الإنشاء على المهمة،
/// والمسار يُبنى من النوع والرقم وقت العرض.
///
/// أنواع الإسناد (EngineerAssignment / DesignAssignment): الرقم المرتبط هو
/// رقم العميل (PartyId)، والمسار يفتح مركز مراجعة أوامر التشغيل بمعامل
/// العميل ونوع الإسناد، فيختار المركز فاتورة مفتوحة أو يعرض اختيارًا واضحًا
/// أو لوحة إسناد على مستوى العميل إن لم توجد فاتورة مفتوحة. لا تُربط مهمة
/// إسناد مهندس بملف العميل في CRM أبدًا، لأن المسؤول بها (مدير المصنع
/// غالبًا) لا يملك صلاحية ملف العميل فيُعاد إلى الرئيسية برسالة رفض.
///
/// نوع المتابعة (FollowUp): داخلي لتصعيد مهام المتابعة، لا يظهر في قائمة
/// اختيار المستند. يُحفظ مفتاح المتابعة في LinkedEntityTitle بصيغة
/// «followup:{key}|{عنوان عربي اختياري}|{مسار داخلي اختياري}» حتى لا
/// يحتاج مخططًا جديدًا، ويُمنع تكرار تصعيد مفتوح لنفس المفتاح.
/// </summary>
public static class GeneralTaskLinks
{
    public const string Invoice = "Invoice";
    public const string Delivery = "Delivery";
    public const string JobOrder = "JobOrder";
    public const string ExecutionOrder = "ExecutionOrder";
    public const string Quotation = "Quotation";
    public const string Customer = "Customer";
    public const string Maintenance = "Maintenance";
    public const string EngineerAssignment = "EngineerAssignment";
    public const string DesignAssignment = "DesignAssignment";
    public const string FollowUp = "FollowUp";

    public const string ExecutionKind = "execution";
    public const string DesignKind = "design";

    public static readonly IReadOnlyList<(string Type, string Label)> Types = new[]
    {
        (Invoice, "فاتورة بيع"),
        (Delivery, "تسليمة"),
        (JobOrder, "أمر تشغيل"),
        (ExecutionOrder, "أمر تنفيذ"),
        (Quotation, "عرض سعر"),
        (Customer, "عميل"),
        (Maintenance, "بند صيانة تسليم"),
        (EngineerAssignment, "إسناد مهندس تنفيذ لعميل"),
        (DesignAssignment, "إسناد مهندس تصميم لعميل"),
    };

    /// <summary>الأنواع التي يجوز للمستخدم اختيارها يدويًا عند ربط مستند.</summary>
    public static bool IsValidType(string? type)
        => type is Invoice or Delivery or JobOrder or ExecutionOrder or Quotation
            or Customer or Maintenance or EngineerAssignment or DesignAssignment;

    public static bool IsAssignmentType(string? type)
        => type is EngineerAssignment or DesignAssignment;

    public static string LabelFor(string? type) => type switch
    {
        Invoice => "فاتورة بيع",
        Delivery => "تسليمة",
        JobOrder => "أمر تشغيل",
        ExecutionOrder => "أمر تنفيذ",
        Quotation => "عرض سعر",
        Customer => "عميل",
        Maintenance => "صيانة تسليم",
        EngineerAssignment => "إسناد مهندس تنفيذ",
        DesignAssignment => "إسناد مهندس تصميم",
        FollowUp => "متابعة",
        _ => "مستند"
    };

    /// <summary>نوع الإسناد من نوع الرابط: execution / design / null.</summary>
    public static string? AssignmentKindForType(string? type) => type switch
    {
        EngineerAssignment => ExecutionKind,
        DesignAssignment => DesignKind,
        _ => null
    };

    public static string TypeForAssignmentKind(string? kind)
        => NormalizeKind(kind) == DesignKind ? DesignAssignment : EngineerAssignment;

    public static string? NormalizeKind(string? kind)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant();
        return k switch
        {
            "execution" or "engineer" or "engineerassignment" => ExecutionKind,
            "design" or "designassignment" => DesignKind,
            _ => null
        };
    }

    /// <summary>
    /// مسار لوحة إسناد مهندس لعميل دون الحاجة إلى رقم فاتورة: مركز المراجعة
    /// يستقبل رقم العميل ونوع الإسناد ويحسم الفاتورة المفتوحة بنفسه.
    /// </summary>
    public static string RouteForAssignment(int partyId, string? kind)
        => $"/factory/job-order-review-center?partyId={partyId}&assign={NormalizeKind(kind) ?? ExecutionKind}";

    /// <summary>مسار لوحة الإسناد لفاتورة معلومة.</summary>
    public static string RouteForAssignmentInvoice(int invoiceId, string? kind)
        => $"/factory/job-order-review-center/{invoiceId}?assign={NormalizeKind(kind) ?? ExecutionKind}";

    public static string? RouteFor(string? type, int? id)
        => RouteFor(type, id, null);

    public static string? RouteFor(string? type, int? id, string? linkedTitle)
    {
        if (type == FollowUp)
        {
            var route = ParseFollowUpTitle(linkedTitle).Route;
            return IsSafeInternalRoute(route) ? route : "/my-tasks?tab=general";
        }
        if (!id.HasValue || id.Value <= 0) return null;
        return type switch
        {
            Invoice => $"/sales/invoices/{id.Value}",
            Delivery => $"/sales-delivery-status/{id.Value}",
            JobOrder => $"/sales/invoices/{id.Value}/job-order",
            ExecutionOrder => $"/sales/invoices/{id.Value}/execution",
            Quotation => $"/quotations/{id.Value}",
            Customer => $"/crm/customers/{id.Value}",
            Maintenance => $"/delivery-maintenance?maintenanceId={id.Value}",
            EngineerAssignment => RouteForAssignment(id.Value, ExecutionKind),
            DesignAssignment => RouteForAssignment(id.Value, DesignKind),
            _ => null
        };
    }

    /// <summary>
    /// مسار فتح المستند المرتبط بمهمة قائم، مع تصحيح المهام القديمة:
    /// مهمة مرتبط بعميل لكن عنوانه/وصفه إسناد مهندس يُفتح على لوحة
    /// الإسناد لا على ملف العميل في CRM. تستخدمه حوارات التفاصيل والقوائم.
    /// </summary>
    public static string? RouteForTask(string? type, int? id, string? title, string? description)
    {
        var kind = AssignmentKindFor(title, description, type);
        if (kind != null && id.HasValue && id.Value > 0
            && (IsAssignmentType(type) || type == Customer))
            return RouteForAssignment(id.Value, kind);
        return RouteFor(type, id, title);
    }

    /// <summary>
    /// هل هذا المهمة مهمة إسناد مهندس؟ يُحسم من نوع الرابط أولًا، ثم من
    /// العنوان/الوصف بصيغ الإسناد المعروفة (إسناد/تعيين + مهندس تنفيذ/تصميم)
    /// حتى تُصحَّح المهام القديمة المرتبطة بعميل.
    /// </summary>
    public static bool IsEngineerAssignmentTask(string? title, string? description, string? type)
        => AssignmentKindFor(title, description, type) != null;

    /// <summary>نوع إسناد المهمة (execution/design) أو null إن لم يكن إسنادًا.</summary>
    public static string? AssignmentKindFor(string? title, string? description, string? type)
    {
        var byType = AssignmentKindForType(type);
        if (byType != null) return byType;

        var text = NormalizeArabic($"{title} {description}");
        if (text.Length == 0) return null;
        var hasAssignVerb = text.Contains("اسناد") || text.Contains("تعيين")
            || text.Contains("عين مهندس") || text.Contains("اسند مهندس");
        if (!hasAssignVerb) return null;
        if (text.Contains("مهندس تنفيذ") || text.Contains("مهندس التنفيذ"))
            return ExecutionKind;
        if (text.Contains("مهندس تصميم") || text.Contains("مهندس التصميم"))
            return DesignKind;
        return null;
    }

    /// <summary>تطبيع عربي خفيف للمطابقة: همزات وتاء مربوطة وألف مقصورة وتشكيل.</summary>
    public static string NormalizeArabic(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var chars = text.Trim().ToLowerInvariant()
            .Where(c => c is not ('ً' or 'ٌ' or 'ٍ' or 'َ' or 'ُ' or 'ِ' or 'ّ' or 'ْ' or 'ـ'))
            .Select(c => c switch
            {
                'إ' or 'أ' or 'آ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                'ؤ' => 'و',
                'ئ' => 'ي',
                _ => c
            })
            .ToArray();
        return string.Join(" ", new string(chars).Split(
            new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
    }

    // ─── مفاتيح متابعة التصعيد (FollowUp) ────────────────────────────────

    private const string FollowUpPrefix = "followup:";

    /// <summary>
    /// مفتاح متابعة آمن: حروف وأرقام و«:» و«-» و«_» فقط، حتى 120 حرفًا.
    /// الصيغة الموصى بها «{المصدر}:{رقم المصدر}:{السبب}» مثل
    /// «job-order:123:execution-assignment».
    /// </summary>
    public static string? SanitizeFollowUpKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var original = key.Trim();
        var clean = new string(original
            .Where(c => char.IsLetterOrDigit(c) || c is ':' or '-' or '_' or '.')
            .ToArray()).Trim(':');
        if (clean.Length < 3) return null;
        if (clean.Length <= 120 && clean == original) return clean;
        // مفتاح طويل أو فيه مسار/مسافات: يُختصر مع بصمة ثابتة من الأصل
        // حتى يبقى منع التكرار دقيقًا لنفس المصدر ولا يتصادم مصدران.
        var hash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(original)))[..16].ToLowerInvariant();
        var head = clean.Length > 90 ? clean[..90].Trim(':') : clean;
        return $"{head}-{hash}";
    }

    /// <summary>رقم المصدر من مفتاح المتابعة إن كان مقطعه الثاني رقمًا.</summary>
    public static int? FollowUpSourceId(string? key)
    {
        var parts = (key ?? "").Split(':');
        return parts.Length >= 2 && int.TryParse(parts[1], out var id) && id > 0 ? id : null;
    }

    public static string BuildFollowUpTitle(string key, string? displayTitle, string? route)
    {
        var title = (displayTitle ?? "").Replace("|", " ").Trim();
        if (title.Length > 120) title = title[..120];
        var safeRoute = IsSafeInternalRoute(route) ? route!.Trim() : "";
        var value = $"{FollowUpPrefix}{key}|{title}|{safeRoute}";
        return value.Length > 250 ? value[..250] : value;
    }

    public static (string? Key, string? Title, string? Route) ParseFollowUpTitle(string? linkedTitle)
    {
        if (string.IsNullOrWhiteSpace(linkedTitle)
            || !linkedTitle.StartsWith(FollowUpPrefix, StringComparison.OrdinalIgnoreCase))
            return (null, null, null);
        var parts = linkedTitle[FollowUpPrefix.Length..].Split('|');
        return (parts.ElementAtOrDefault(0)?.Trim(),
                NullIfBlank(parts.ElementAtOrDefault(1)),
                NullIfBlank(parts.ElementAtOrDefault(2)));
    }

    /// <summary>عنوان العرض العربي لمهمة متابعة، أو «متابعة» عند غيابه.</summary>
    public static string FollowUpDisplayTitle(string? linkedTitle)
        => ParseFollowUpTitle(linkedTitle).Title ?? "متابعة";

    public static bool IsSafeInternalRoute(string? route)
        => !string.IsNullOrWhiteSpace(route)
           && route.Trim().StartsWith('/')
           && !route.Trim().StartsWith("//")
           && !route.Contains('\\')
           && !route.Contains("://");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// إغلاق المهام العامة المفتوحة المطابقة لإسناد مهندس لعميل بعد تعيين
/// المقعد فعلًا، من أي مسار تعيين. تُغلق فقط المهام المرتبطة بهذا
/// العميل ونوع الإسناد نفسه: رابط إسناد صريح، أو رابط عميل قديم بعنوان
/// إسناد، أو تصعيد متابعة بمفتاح إسناد على إحدى فواتير العميل. لا تُمس
/// أي مهام أخرى. الإغلاق إلغاء موثّق بسبب واضح وطابع وقت ومنفّذ.
/// </summary>
public static class EngineerAssignmentTaskCloser
{
    public static async Task<int> CloseAsync(
        db24804Context db, int partyId, string kind, string actor, string? engineerName)
    {
        var normalized = GeneralTaskLinks.NormalizeKind(kind);
        if (partyId <= 0 || normalized == null) return 0;
        try
        {
            var assignmentType = GeneralTaskLinks.TypeForAssignmentKind(normalized);
            var candidates = await db.CrmTasks
                .Where(t => t.IsActive && t.TaskScope == "General"
                    && (t.Status == "Pending" || t.Status == "In Progress")
                    && ((t.LinkedEntityId == partyId
                            && (t.LinkedEntityType == assignmentType
                                || t.LinkedEntityType == GeneralTaskLinks.Customer))
                        || t.PartyId == partyId
                        || (t.LinkedEntityType == GeneralTaskLinks.FollowUp
                            && t.LinkedEntityTitle != null
                            && t.LinkedEntityTitle.Contains("-assignment"))))
                .ToListAsync();
            if (candidates.Count == 0) return 0;

            // تصعيدات المتابعة بمفتاح إسناد على فاتورة من فواتير العميل.
            var invoiceIds = candidates.Any(t => t.LinkedEntityType == GeneralTaskLinks.FollowUp)
                ? (await db.Transactions.AsNoTracking()
                    .Where(t => t.PartyId == partyId)
                    .Select(t => t.TransactionId).ToListAsync()).ToHashSet()
                : new HashSet<int>();

            var label = normalized == GeneralTaskLinks.DesignKind
                ? "مهندس التصميم" : "مهندس التنفيذ";
            var reason = string.IsNullOrWhiteSpace(engineerName)
                ? $"أُغلق تلقائيًا بعد تعيين {label} للعميل."
                : $"أُغلق تلقائيًا بعد تعيين {engineerName} {label} للعميل.";
            var now = DateTime.Now;
            var closed = 0;
            foreach (var task in candidates)
            {
                if (!Matches(task, partyId, normalized, assignmentType, invoiceIds))
                    continue;
                task.Status = "Cancelled";
                task.CancelledAt = now;
                task.CancelledBy = string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim();
                task.CancellationReason = reason;
                closed++;
            }
            if (closed > 0)
                await db.SaveChangesAsync();
            return closed;
        }
        catch
        {
            // إغلاق المهام المطابقة لا يُفشل التعيين نفسه أبدًا.
            return 0;
        }
    }

    private static bool Matches(
        CrmTask task, int partyId, string kind, string assignmentType, HashSet<int> invoiceIds)
    {
        if (task.LinkedEntityType == assignmentType && task.LinkedEntityId == partyId)
            return true;
        if ((task.LinkedEntityType == GeneralTaskLinks.Customer && task.LinkedEntityId == partyId)
            || task.PartyId == partyId)
            return GeneralTaskLinks.AssignmentKindFor(
                task.LinkedEntityTitle, task.TaskDescription, task.LinkedEntityType) == kind;
        if (task.LinkedEntityType == GeneralTaskLinks.FollowUp)
        {
            var key = GeneralTaskLinks.ParseFollowUpTitle(task.LinkedEntityTitle).Key ?? "";
            var sourceId = GeneralTaskLinks.FollowUpSourceId(key);
            var keyKind = key.Contains("design-assignment", StringComparison.OrdinalIgnoreCase)
                ? GeneralTaskLinks.DesignKind
                : key.Contains("execution-assignment", StringComparison.OrdinalIgnoreCase)
                    ? GeneralTaskLinks.ExecutionKind
                    : null;
            return keyKind == kind && sourceId.HasValue && invoiceIds.Contains(sourceId.Value);
        }
        return false;
    }
}
