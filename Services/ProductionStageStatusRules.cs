using COCOBOLOERPNEW.Models;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// تعريف واحد لحالة المرحلة تستعمله الخطة والمتابعة ولوحة الإنتاج وتقارير
/// المصنع، حتى لا تقول شاشة «لم تبدأ» وأخرى «متأخرة» عن المرحلة نفسها.
/// الحالة المسجلة تبقى كما هي في قاعدة البيانات؛ هذه قاعدة عرض ومتابعة:
/// مرحلة لم يُضغط «بدء» عليها لكن موعد بدئها المخطط مرّ فهي جارية حسب
/// الخطة وتحتاج إجراءً، ومرحلة تجاوزت نهايتها المخطط ولم تنتهِ متأخرة
/// ولو لم يُسجَّل بدؤها. النسبة انقضاء مدة لا إنجاز عمل.
/// </summary>
public static class ProductionStageStatusRules
{
    public static bool IsDone(string? status, DateTime? actualEnd)
        => status is "Done" or "Approved" || actualEnd.HasValue;

    public static bool IsDone(ProductionStage s) => IsDone(s.Status, s.ActualEnd);

    /// <summary>بدأت رسميًا بزر «بدء» أو بتاريخ بدء فعلي مسجل.</summary>
    public static bool StartedRecorded(string? status, DateTime? actualStart)
        => status == "Started" || actualStart.HasValue;

    /// <summary>جارية: بدأت رسميًا، أو مرّ موعد بدئها المخطط ولم تنتهِ.</summary>
    public static bool IsRunning(string? status, DateTime? plannedStart,
        DateTime? actualStart, DateTime? actualEnd, DateTime? today = null)
        => !IsDone(status, actualEnd)
           && (StartedRecorded(status, actualStart)
               || (plannedStart.HasValue && plannedStart.Value.Date <= (today ?? DateTime.Today)));

    public static bool IsRunning(ProductionStage s, DateTime? today = null)
        => IsRunning(s.Status, s.PlannedStart, s.ActualStart, s.ActualEnd, today);

    /// <summary>متأخرة: تجاوزت نهايتها المخطط ولم تنتهِ، بدأت رسميًا أم لا.</summary>
    public static bool IsLate(string? status, DateTime? plannedEnd,
        DateTime? actualEnd, DateTime? today = null)
        => !IsDone(status, actualEnd) && plannedEnd.HasValue
           && plannedEnd.Value.Date < (today ?? DateTime.Today);

    public static bool IsLate(ProductionStage s, DateTime? today = null)
        => IsLate(s.Status, s.PlannedEnd, s.ActualEnd, today);

    public static int LateDays(DateTime? plannedEnd, DateTime? today = null)
        => plannedEnd.HasValue
            ? Math.Max(0, ((today ?? DateTime.Today) - plannedEnd.Value.Date).Days) : 0;

    /// <summary>جارية حسب الخطة لكن لم يُسجَّل بدؤها بزر «بدء».</summary>
    public static bool RunningUnrecorded(string? status, DateTime? plannedStart,
        DateTime? actualStart, DateTime? actualEnd, DateTime? today = null)
        => IsRunning(status, plannedStart, actualStart, actualEnd, today)
           && !StartedRecorded(status, actualStart);

    public static string Text(string? status, DateTime? plannedStart,
        DateTime? actualStart, DateTime? actualEnd, string? qualityStatus = null,
        DateTime? today = null)
    {
        if (IsDone(status, actualEnd))
            return qualityStatus == "Approved" ? "انتهت" : "انتهت — بانتظار الاعتماد";
        if (StartedRecorded(status, actualStart)) return "بدأت";
        if (RunningUnrecorded(status, plannedStart, actualStart, actualEnd, today))
            return "جارية حسب الخطة — لم يُسجَّل بدؤها";
        return "لم تبدأ";
    }

    public static string Text(ProductionStage s, DateTime? today = null)
        => Text(s.Status, s.PlannedStart, s.ActualStart, s.ActualEnd, s.QualityStatus, today);

    /// <summary>نسبة انقضاء المدة المخطط، لا نسبة إنجاز العمل.</summary>
    public static int ElapsedPercent(DateTime? plannedStart, DateTime? plannedEnd,
        DateTime? today = null)
    {
        if (!plannedStart.HasValue || !plannedEnd.HasValue) return 0;
        var start = plannedStart.Value.Date;
        var end = plannedEnd.Value.Date;
        var now = today ?? DateTime.Today;
        if (now < start) return 0;
        var total = Math.Max(1, (end - start).Days + 1);
        var elapsed = Math.Min(total, (now - start).Days + 1);
        return (int)Math.Round(elapsed * 100.0 / total);
    }

    public static int ElapsedPercent(ProductionStage s, DateTime? today = null)
        => IsDone(s) ? 100 : ElapsedPercent(s.PlannedStart, s.PlannedEnd, today);

    /// <summary>خطة مستوردة من بيانات قديمة: لا دعوة اجتماع لها.</summary>
    public static bool IsImportedPlan(string? createdBy)
        => !string.IsNullOrWhiteSpace(createdBy)
           && createdBy.TrimStart().StartsWith("import-", StringComparison.OrdinalIgnoreCase);

    /// <summary>تجاوز متوقع للتسليم: مرحلة غير منتهية تنتهي مخططًا بعد التسليم.</summary>
    public static bool ForecastOverrun(IEnumerable<ProductionStage> stages, DateTime due)
        => stages.Any(s => !IsDone(s) && s.PlannedEnd.HasValue
                           && s.PlannedEnd.Value.Date > due.Date);

    public static int UndatedCount(IEnumerable<ProductionStage> stages)
        => stages.Count(s => !IsDone(s)
                              && (!s.PlannedStart.HasValue || !s.PlannedEnd.HasValue));
}
