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

    // ── تعريفات موحدة: الاعتماد الكامل، العدّ، النسبة، الترقيم، بوابة البدء ──
    // «أُنجزت» مرحلة = انتهت واكتملت اعتماداتها كلها؛ المنتهية بانتظار
    // اعتماد لا تُحسب منجزة في أي شاشة. الإنتاج اعتماداته أربعة (الجودة،
    // مدير الإنتاج، مدير المصنع، مهندس التنفيذ)، والصيانة ثلاثة بلا تنفيذ.

    public static bool IsFullyApproved(string? status, string? qualityStatus,
        DateTime? productionApprovedAt, DateTime? factoryApprovedAt,
        DateTime? executionApprovedAt, bool isMaintenance)
        => status == "Done" && qualityStatus == "Approved"
           && productionApprovedAt.HasValue && factoryApprovedAt.HasValue
           && (isMaintenance || executionApprovedAt.HasValue);

    public static bool IsFullyApproved(ProductionStage s, bool isMaintenance = false)
        => IsFullyApproved(s.Status, s.QualityStatus, s.ProductionApprovedAt,
            s.FactoryApprovedAt, s.ExecutionApprovedAt, isMaintenance);

    /// <summary>انتهت ومسؤول الجودة لم يعتمدها بعد — تعريف «بانتظار الجودة» الوحيد.</summary>
    public static bool IsAwaitingQuality(string? status, string? qualityStatus)
        => status == "Done" && qualityStatus != "Approved";

    public static bool IsAwaitingQuality(ProductionStage s)
        => IsAwaitingQuality(s.Status, s.QualityStatus);

    /// <summary>انتهت ولم تكتمل اعتماداتها — تعريف «بانتظار الاعتماد» الوحيد.</summary>
    public static bool IsAwaitingApproval(ProductionStage s, bool isMaintenance = false)
        => s.Status == "Done" && !IsFullyApproved(s, isMaintenance);

    /// <summary>عدد المراحل المنجزة فعلًا: منتهية ومعتمدة بالكامل فقط.</summary>
    public static int CompletedCount(IEnumerable<ProductionStage> stages, bool isMaintenance = false)
        => stages.Count(s => IsFullyApproved(s, isMaintenance));

    /// <summary>نسبة تقدّم الخطة الوحيدة في كل الشاشات: المنجز المعتمد ÷ الكل.</summary>
    public static int ProgressPercent(int completed, int total)
        => total <= 0 ? 0 : (int)Math.Round(completed * 100.0 / total);

    public static int ProgressPercent(IEnumerable<ProductionStage> stages, bool isMaintenance = false)
    {
        var list = stages as ICollection<ProductionStage> ?? stages.ToList();
        return ProgressPercent(CompletedCount(list, isMaintenance), list.Count);
    }

    /// <summary>
    /// رقم المرحلة الأصلي في العشر الثابتة (الدهان 5 دائمًا ولو اختيرت
    /// مرحلتان فقط في خطة صيانة). الموضع داخل القائمة بديل فقط لبيانات
    /// قديمة بلا ترتيب مسجل.
    /// </summary>
    public static int StageNumber(int sortOrder, int positionInPlan)
        => sortOrder > 0 ? sortOrder : positionInPlan;

    public static int StageNumber(ProductionStage s, int positionInPlan)
        => StageNumber(s.SortOrder, positionInPlan);

    private static bool IsPaint(ProductionStage s) => s.StageName.Contains("دهان");
    private static bool IsUpholstery(ProductionStage s) => s.StageName.Contains("تنجيد");

    /// <summary>
    /// المراحل السابقة التي تمنع بدء هذه المرحلة: كل سابقة لم تنتهِ
    /// وتُعتمد بالكامل. السابقات تُحدَّد بالاعتمادات الصريحة إن وُجدت،
    /// وإلا بطريقة البدء (After سابقتها، With متوازية معها فتنتظر
    /// سابقاتها هي)، وإلا بكل ما قبلها في الترتيب. الدهان والتنجيد
    /// متوازيان في الإنتاج فلا ينتظر أحدهما الآخر، وما بعدهما ينتظرهما
    /// معًا. الصيانة تسلسلية دائمًا بلا توازٍ.
    /// </summary>
    public static List<ProductionStage> StartBlockers(
        ProductionStage stage,
        IReadOnlyList<ProductionStage> planStages,
        IReadOnlyDictionary<int, List<int>>? dependencies = null,
        IReadOnlyDictionary<int, (string Mode, int? RefStageId)>? startModes = null,
        bool isMaintenance = false)
    {
        var byId = planStages.ToDictionary(s => s.StageId);
        var ordered = planStages.OrderBy(s => s.SortOrder).ThenBy(s => s.StageId).ToList();

        HashSet<int> DirectPredecessors(ProductionStage current, out bool explicitDeps, HashSet<int>? seen = null)
        {
            explicitDeps = false;
            seen ??= new HashSet<int>();
            if (!seen.Add(current.StageId)) return new HashSet<int>();
            if (dependencies != null
                && dependencies.TryGetValue(current.StageId, out var deps)
                && deps.Count > 0)
            {
                explicitDeps = true;
                return deps.Where(id => id != current.StageId && byId.ContainsKey(id)).ToHashSet();
            }
            if (!isMaintenance && startModes != null
                && startModes.TryGetValue(current.StageId, out var mode)
                && mode.RefStageId is int refId && byId.TryGetValue(refId, out var refStage))
            {
                if (mode.Mode == "After") return new HashSet<int> { refId };
                if (mode.Mode == "With")
                    return DirectPredecessors(refStage, out _, seen);
            }
            var position = ordered.FindIndex(s => s.StageId == current.StageId);
            return ordered.Take(Math.Max(0, position)).Select(s => s.StageId).ToHashSet();
        }

        var direct = DirectPredecessors(stage, out var explicitDeps);
        // توسعة متعدية: سابقة السابقة تمنع أيضًا، حتى لا يمر بدء فوق
        // مرحلة أقدم لم تُعتمد لمجرد أن الوسيطة اعتُمدت خارج الترتيب.
        var predecessorIds = new HashSet<int>();
        var stack = new Stack<int>(direct);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (id == stage.StageId || !predecessorIds.Add(id)) continue;
            foreach (var pred in DirectPredecessors(byId[id], out _))
                stack.Push(pred);
        }

        if (!isMaintenance && !explicitDeps)
        {
            // التوازي المقرر: التنجيد لا ينتظر الدهان.
            if (IsUpholstery(stage))
                predecessorIds.RemoveWhere(id => IsPaint(byId[id]));
            // وما بعد الزوج ينتظر أطولهما: الدهان والتنجيد معًا.
            if (!IsPaint(stage) && !IsUpholstery(stage))
                foreach (var pair in ordered.Where(s =>
                             (IsPaint(s) || IsUpholstery(s)) && s.SortOrder < stage.SortOrder))
                    predecessorIds.Add(pair.StageId);
        }

        return ordered
            .Where(s => predecessorIds.Contains(s.StageId)
                        && !IsFullyApproved(s, isMaintenance))
            .ToList();
    }

    /// <summary>سبب منع البدء بصياغة واحدة، أو null إن كان البدء مسموحًا.</summary>
    public static string? StartBlockReason(
        ProductionStage stage,
        IReadOnlyList<ProductionStage> planStages,
        IReadOnlyDictionary<int, List<int>>? dependencies = null,
        IReadOnlyDictionary<int, (string Mode, int? RefStageId)>? startModes = null,
        bool isMaintenance = false)
    {
        var blockers = StartBlockers(stage, planStages, dependencies, startModes, isMaintenance);
        if (blockers.Count == 0) return null;
        var first = blockers[0];
        var detail = first.Status != "Done" ? "لم تنتهِ بعد"
            : IsAwaitingQuality(first) ? "انتهت وبانتظار اعتماد الجودة"
            : "انتهت وبانتظار باقي الاعتمادات";
        var rest = blockers.Count > 1
            ? $" وسابقات أخرى لم تُعتمد: {string.Join("، ", blockers.Skip(1).Select(s => s.StageName))}."
            : "";
        return $"لا تبدأ «{stage.StageName}» قبل انتهاء واعتماد «{first.StageName}» ({detail}).{rest}";
    }
}
