using COCOBOLOERPNEW.Models;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// تعريف واحد للفوز والخسارة والتأخير في CRM — مصدر واحد للحقيقة (خطوة CRM 3).
/// مستخدم في: OpportunityService، LeadsCrmService، CrmDashboardService،
/// RecoveryService، InteractionService.
/// ⚠️ إن تغيّرت أرقام المراحل في قاعدة البيانات فحدّثها هنا فقط.
///
/// التعريف المعتمد:
///  - فوز (Won): المرحلة رقم 3، أو مرحلة اسمها يحتوي كلمة من WonKeywords.
///  - خسارة (Lost): المرحلة 4 (خسارة) أو 5 (غير مهتم)، أو اسم يحتوي كلمة من
///    LostKeywords — بشرط ألا تكون مرحلة فوز (الفوز يسبق عند التعارض).
///  - مفتوحة (Open): ليست فوزًا ولا خسارة.
///  - متأخرة (Overdue): موعد متابعة/استحقاق مفتوح تاريخه قبل اليوم
///    (تاريخ اليوم نفسه ليس متأخرًا).
/// </summary>
public static class CrmStages
{
    public const int WonStageId = 3;           // تم البيع
    public const int LostStageId = 4;          // خسارة
    public const int NotInterestedStageId = 5; // غير مهتم

    /// <summary>كلمات اسم مرحلة الفوز (عربي/إنجليزي) — كانت مكررة في 3 خدمات.</summary>
    public static readonly string[] WonKeywords = { "تم البيع", "بيع", "Closed Deal" };

    /// <summary>كلمات اسم مرحلة الخسارة (عربي/إنجليزي) — كانت مكررة في 3 خدمات.</summary>
    public static readonly string[] LostKeywords = { "خسارة", "Lost", "غير مهتم", "Not Interested" };

    /// <summary>هل المرحلة من مراحل الخروج (نهاية دورة البيع بخسارة)؟</summary>
    public static bool IsExitStage(int stageId)
        => stageId == LostStageId || stageId == NotInterestedStageId;

    /// <summary>هل المرحلة مغلقة (فوز أو خسارة) برقمها الثابت؟</summary>
    public static bool IsClosedStage(int stageId)
        => stageId == WonStageId || IsExitStage(stageId);

    public static bool IsWonStage(int stageId, string? stageNameAr, string? stageName)
        => stageId == WonStageId
           || WonKeywords.Any(k => (stageNameAr ?? "").Contains(k) || (stageName ?? "").Contains(k));

    public static bool IsLostStage(int stageId, string? stageNameAr, string? stageName)
        => !IsWonStage(stageId, stageNameAr, stageName)
           && (IsExitStage(stageId)
               || LostKeywords.Any(k => (stageNameAr ?? "").Contains(k) || (stageName ?? "").Contains(k)));

    /// <summary>أرقام مراحل الفوز من قائمة مراحل محمّلة.</summary>
    public static HashSet<int> WonStageIds(IEnumerable<SalesStage> stages)
        => stages.Where(s => IsWonStage(s.StageId, s.StageNameAr, s.StageName))
                 .Select(s => s.StageId).ToHashSet();

    /// <summary>أرقام مراحل الخسارة من قائمة مراحل محمّلة (الفوز مستبعد دائمًا).</summary>
    public static HashSet<int> LostStageIds(IEnumerable<SalesStage> stages)
        => stages.Where(s => IsLostStage(s.StageId, s.StageNameAr, s.StageName))
                 .Select(s => s.StageId).ToHashSet();

    // ═══════════ التأخير (تعريف واحد) ═══════════
    // ملحوظة: داخل استعلامات EF يُكتب الشرط نفسه حرفيًا (‏&lt; today‏) لأن EF
    // لا يترجم استدعاء الدالة؛ أي تغيير في التعريف يجب أن ينعكس في الموضعين.

    /// <summary>متابعة متأخرة: موعدها موجود وقبل اليوم.</summary>
    public static bool IsOverdueFollowUp(DateTime? followUpDate, DateTime today)
        => followUpDate.HasValue && followUpDate.Value < today;

    /// <summary>مهمة متأخرة: نشطة وغير مكتملة واستحقاقها قبل اليوم.</summary>
    public static bool IsOverdueTask(DateTime dueDate, string? status, bool isActive, DateTime today)
        => isActive && status != "Completed" && dueDate < today;
}
