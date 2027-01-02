using System.Data.Common;
using System.Diagnostics;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// «مهامي من النظام» — تجميع قراءة فقط من المصادر الأصلية، بلا نسخ مهام
/// وبلا جداول جديدة. كل بطاقة تشير إلى شاشتها الأصلية، ولا تحمل سعرًا
/// أو تكلفة أو راتبًا.
///
/// النطاق خادمي بالكامل: الموظف يرى مهامه، والمدير المباشر يرى فريقه
/// (Employees.DirectManagerId — المرؤوسون المباشرون ومن تحتهم)، ومدير
/// الفرع يرى فرعه (Branches.ManagerEmployeeId وEmployees.BranchId)،
/// والأدمن والمدير العام يريان الكل. مهام الدور (اعتماد مدير المصنع
/// مثلًا) تظهر لحامل الدور في «مهامي»، وللمدير إن كان حامل الدور في
/// فريقه أو فرعه. مهام خامات المصنع لا تظهر أصلًا إلا للمصنع ومدير
/// الحسابات والأدمن والمحاسب، التزامًا بقاعدة إخفاء الخامات عن المعرض.
/// مدير الموارد البشرية يرى كل مهام الموارد البشرية ومتابعة تأخير
/// المصنع، وعمليات الموارد البشرية ترى الجزء التشغيلي منهما؛ الرؤية
/// للمتابعة والتصعيد ولا تمنح تنفيذ المرحلة أو اعتماد الراتب.
/// </summary>
public class SystemTasksService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly int _deliveryDateBufferDays;
    private readonly IMemoryCache? _cache;
    private readonly ILogger<SystemTasksService>? _logger;
    private readonly bool _logTimings;
    private readonly PerformanceMonitor? _monitor;

    // سياق مشترك قصير العمر (موظفون/مستخدمون/أطراف/صلاحيات وجهات/
    // مقاعد/فحص بنية): 30 ثانية فقط، فلا تتأخر إزالة صلاحية أو تغيير
    // مقعد أكثر من ذلك. الكائنات المخزنة لا تُعدَّل بعد التخزين أبدًا؛
    // كل طلب يبني مجموعاته الخاصة فوقها قراءةً فقط.
    private static readonly TimeSpan ContextCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly SemaphoreSlim ContextCacheGate = new(1, 1);
    private const string ContextCacheKey = "systemtasks:context:v1";

    public SystemTasksService(IDbContextFactory<db24804Context> dbFactory,
        IConfiguration? configuration = null,
        IMemoryCache? cache = null,
        ILogger<SystemTasksService>? logger = null,
        PerformanceMonitor? monitor = null)
    {
        _dbFactory = dbFactory;
        _cache = cache;
        _logger = logger;
        _monitor = monitor;
        var buffer = configuration?.GetValue<int?>("Delivery:DateBufferDays");
        _deliveryDateBufferDays = buffer is >= 0 ? buffer.Value : 4;
        // قياس زمن المصادر مغلق افتراضيًا؛ يُفتح بإعداد
        // Performance:LogTimings=true عند الحاجة للتشخيص فقط.
        _logTimings = configuration?.GetValue<bool>("Performance:LogTimings") ?? false;
    }

    private void LogTiming(string source, long elapsedMs, int taskCount, bool failed = false)
    {
        // قياس المالك المرئي يعمل دائمًا في الذاكرة؛ سجل التشخيص وحده
        // يبقى مشروطًا بـ Performance:LogTimings.
        if (!string.IsNullOrWhiteSpace(source))
            _monitor?.Record(source == "total" ? "مهامي: الإجمالي"
                : source == "context" ? "مهامي: السياق المشترك"
                : $"مهامي: {source}", elapsedMs);
        if (!_logTimings || _logger == null) return;
        // زمن وعدد فقط: لا أسماء ولا بيانات حساسة ولا سجل لكل صف.
        _logger.LogInformation(
            "SystemTasks source {Source} elapsedMs={ElapsedMs} tasks={TaskCount} failed={Failed}",
            source, elapsedMs, taskCount, failed);
    }

    // ------------------------------------------------------------ النطاق

    /// <param name="includeAllScopes">
    /// شاشة «مهامي» تحتاج كل التبويبات وعداداتها في طلب واحد فتبقى
    /// true. من يطلب نطاقًا واحدًا فقط (نقطة البيانات) يمرر false،
    /// فلا تُجمع مصادر لا يمكن أن تظهر في النطاق المطلوب وحده.
    /// </param>
    public async Task<SystemTasksView> GetAsync(ClaimsPrincipal user, SystemTaskScope requested,
        bool includeAllScopes = true)
    {
        var totalWatch = (_logTimings || _monitor != null) ? Stopwatch.StartNew() : null;
        var view = new SystemTasksView();
        if (user?.Identity?.IsAuthenticated != true)
        {
            view.Message = "سجّل الدخول أولًا.";
            return view;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var ctx = await LoadContextAsync(db, user, view, requested, includeAllScopes);
        if (ctx == null)
        {
            view.Message = "حسابك غير مربوط بموظف نشط أو بيانات الدخول غير محسومة. تواصل مع مدير النظام.";
            return view;
        }

        view.CanTeam = ctx.TeamIds.Count > 0;
        view.CanManageGeneral = ctx.CanManageGeneral;
        view.CanHumanResources = ctx.CanHumanResources;
        view.CanFactoryFollowUp = ctx.CanFactoryFollowUp;
        // «الكل» للشركة للأدمن والمدير العام فقط. مدير الحسابات يرى كل
        // المهام العامة في «مهامي» ولا يأخذ نطاق الشركة كله.
        view.CanAll = ctx.IsAdmin || ctx.IsGeneralManager;
        view.CanBranch = ctx.ManagedBranchIds.Count > 0 || view.CanAll;
        view.EmployeeName = ctx.EmployeeName;
        view.EmployeeId = ctx.EmployeeId;
        view.AllowedBranches = ctx.BranchNames
            .Where(b => view.CanAll || view.CanHumanResources || ctx.ManagedBranchIds.Contains(b.Key))
            .OrderBy(b => b.Value)
            .Select(b => new SystemTaskBranch(b.Key, b.Value)).ToList();

        var scope = requested switch
        {
            SystemTaskScope.Team when view.CanTeam => SystemTaskScope.Team,
            SystemTaskScope.Branch when view.CanBranch => SystemTaskScope.Branch,
            SystemTaskScope.HumanResources when view.CanHumanResources => SystemTaskScope.HumanResources,
            SystemTaskScope.FactoryFollowUp when view.CanFactoryFollowUp => SystemTaskScope.FactoryFollowUp,
            SystemTaskScope.All when view.CanAll => SystemTaskScope.All,
            _ => SystemTaskScope.Mine
        };
        view.Scope = scope;

        // نطاق واحد مطلوب وحده: تبويب الموارد البشرية لا يعرض إلا
        // مهامها، وتبويب متابعة المصنع لا يعرض إلا مهام المصنع، فلا
        // تُجمع بقية المصادر أصلًا. أما «مهامي/فريقي/فرعي/كل الشركة»
        // فتتداخل مصادرها (ومهام التصعيد العامة تُخفى بوجود مهمة
        // نظامها)، فتُجمع كلها كما كانت حتى لا تتغير النتائج.
        if (!includeAllScopes && scope == SystemTaskScope.HumanResources)
        {
            ctx.RunFactory = ctx.RunOrdinary = ctx.RunGeneral = false;
        }
        else if (!includeAllScopes && scope == SystemTaskScope.FactoryFollowUp)
        {
            ctx.RunOrdinary = ctx.RunHr = ctx.RunGeneral = false;
        }

        var all = new List<SystemTaskItem>();
        await CollectAsync(db, ctx, all, view);
        all = Deduplicate(all);

        // ترتيب واحد للكل ثم تصفية لكل نطاق: الترتيب ثابت (stable)
        // فالنتيجة مطابقة لترتيب كل نطاق وحده، بلا إعادة فرز ست مرات.
        var sorted = all
            .OrderBy(t => t.IsCompleted || t.IsCancelled)
            .ThenByDescending(t => t.IsOverdue)
            .ThenBy(t => t.PriorityRank)
            .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
            .ThenByDescending(t => t.IsApproval)
            .ThenBy(t => t.ClientName)
            .ThenBy(t => t.Title)
            .ToList();
        List<SystemTaskItem> ForScope(SystemTaskScope sc) => sorted
            .Where(t => Visible(ctx, sc, t))
            .ToList();
        view.Tasks = ForScope(scope);
        if (includeAllScopes)
        {
            view.ScopeTasks[SystemTaskScope.Mine] = ForScope(SystemTaskScope.Mine);
            if (view.CanTeam) view.ScopeTasks[SystemTaskScope.Team] = ForScope(SystemTaskScope.Team);
            if (view.CanBranch) view.ScopeTasks[SystemTaskScope.Branch] = ForScope(SystemTaskScope.Branch);
            if (view.CanHumanResources) view.ScopeTasks[SystemTaskScope.HumanResources] = ForScope(SystemTaskScope.HumanResources);
            if (view.CanFactoryFollowUp) view.ScopeTasks[SystemTaskScope.FactoryFollowUp] = ForScope(SystemTaskScope.FactoryFollowUp);
            if (view.CanAll) view.ScopeTasks[SystemTaskScope.All] = ForScope(SystemTaskScope.All);
        }
        else
        {
            view.ScopeTasks[scope] = ForScope(scope);
        }
        view.Ready = true;
        if (totalWatch != null)
            LogTiming("total", totalWatch.ElapsedMilliseconds, all.Count);
        return view;
    }

    public static string ScopeName(SystemTaskScope scope) => scope switch
    {
        SystemTaskScope.Team => "team",
        SystemTaskScope.Branch => "branch",
        SystemTaskScope.HumanResources => "hr",
        SystemTaskScope.FactoryFollowUp => "factory",
        SystemTaskScope.All => "all",
        _ => "mine"
    };

    private static List<SystemTaskItem> Deduplicate(List<SystemTaskItem> all)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<SystemTaskItem>(all.Count);
        foreach (var task in all
                     .OrderBy(t => t.IsCompleted || t.IsCancelled)
                     .ThenBy(t => t.PriorityRank)
                     .ThenBy(t => t.DueDate ?? DateTime.MaxValue))
        {
            if (string.IsNullOrWhiteSpace(task.FollowUpKey))
                task.FollowUpKey = $"{task.SourceKey}:{task.Route}:{task.Title}";
            if (seen.Add(task.FollowUpKey)) result.Add(task);
        }
        return result;
    }

    private static bool Visible(Viewer ctx, SystemTaskScope scope, SystemTaskItem t)
    {
        if (!CanOpenDestination(ctx, t)) return false;
        if (ctx.EmployeeId is int excluded && t.ExcludeEmployeeIds.Contains(excluded)
            && scope == SystemTaskScope.Mine)
            return false;

        bool Mine() =>
            (t.Kind == "general" && ctx.CanManageGeneral)
            || t.AudienceRoleKeys.Any(role => RoleIs(ctx.Role, role))
            || (t.SubstituteRoleKey != null && RoleIs(ctx.Role, t.SubstituteRoleKey))
            || (ctx.EmployeeId is int me && t.EmployeeIds.Contains(me))
            || (ctx.UserId > 0 && t.UserIds.Contains(ctx.UserId))
            || (t.RoleKey != null && RoleIs(ctx.Role, t.RoleKey))
            || (ctx.IsAdmin && t.IsApproval && t.RoleKey != null);

        return scope switch
        {
            SystemTaskScope.Mine => Mine(),
            // مهام الموارد البشرية لا تتسرب إلى فريقي/فرعي؛ مكانها تبويبها.
            SystemTaskScope.Team => t.Area != "hr"
                && t.EmployeeIds.Any(id => ctx.TeamIds.Contains(id)),
            SystemTaskScope.Branch => t.Area != "hr"
                && (ctx.IsAdmin || ctx.IsGeneralManager
                    || t.EmployeeIds.Any(id => ctx.BranchEmployeeIds.Contains(id))
                    || t.BranchIds.Any(b => ctx.ManagedBranchIds.Contains(b))
                    || (t.DocumentBranchId is int doc && ctx.ManagedBranchIds.Contains(doc))),
            SystemTaskScope.HumanResources => t.Area == "hr"
                && (ctx.IsHrManager || (ctx.IsHrOperation && t.HrOperational)),
            SystemTaskScope.FactoryFollowUp => t.Area == "factory" && ctx.CanFactoryFollowUp,
            SystemTaskScope.All => ctx.IsAdmin || (ctx.IsGeneralManager && t.Area != "hr"),
            _ => Mine()
        };
    }

    private static bool CanOpenDestination(Viewer ctx, SystemTaskItem t)
    {
        var user = ctx.Principal;
        return t.Restriction switch
        {
            "maintenance" => DeliveryPermissions.CanViewMaintenance(user),
            "delivery" => DeliveryPermissions.CanView(user),
            "complaint" => ComplaintPermissions.CanViewAll(user)
                || (ctx.EmployeeId is int me && t.DestinationOwnerEmployeeId == me)
                || (!string.IsNullOrWhiteSpace(t.DestinationCreator)
                    && string.Equals(t.DestinationCreator, ctx.Username,
                        StringComparison.OrdinalIgnoreCase)),
            "crm-lead" => CrmSecurity.CanViewLeads(user),
            "crm-opportunity" => ctx.IsAdmin
                || ctx.Permissions.Contains("frmNewInteraction:View"),
            "crm-task" => CrmSecurity.CanViewCrmTasks(user),
            "purchase-draft" => MaterialGates.CanCreatePurchaseRequest(user)
                || MaterialGates.CanViewAllPurchaseRequests(user),
            "purchase-review" => MaterialGates.CanReviewPurchaseRequest(user)
                || MaterialGates.CanViewAllPurchaseRequests(user),
            "purchase-approval" => MaterialGates.CanApprovePurchaseRequest(user)
                || MaterialGates.CanViewAllPurchaseRequests(user),
            "purchase-invoice" => MaterialGates.CanWritePurchaseInvoices(user)
                || MaterialGates.CanViewAllPurchaseRequests(user),
            "issue" => MaterialGates.CanViewIssueReport(user),
            // توافق مع أي قيمة قديمة أثناء التطوير المتوازي.
            "purchase" => ctx.PurchaseAllowed,
            _ => true
        };
    }

    // ------------------------------------------------------------ السياق

    private sealed class Viewer
    {
        public ClaimsPrincipal Principal = new(new ClaimsIdentity());
        public int UserId;
        public string Username = "";
        public string Role = "";
        public int? EmployeeId;
        public string EmployeeName = "";
        public int? BranchId;
        public bool IsAdmin;
        public bool IsGeneralManager;
        public bool IsHrManager;
        public bool IsHrOperation;
        public bool CanHumanResources;
        public bool CanFactoryFollowUp;
        public bool CanManageGeneral;
        public bool PurchaseAllowed;
        public bool IssueAllowed;
        public bool CanSeeRealDeliveryDate;
        public HashSet<string> Permissions = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<int> TeamIds = new();
        public HashSet<int> ManagedBranchIds = new();
        public HashSet<int> BranchEmployeeIds = new();
        public HashSet<int> ExecutionAssignmentPartyIds = new();
        public HashSet<int> DesignAssignmentPartyIds = new();
        public bool SeatsUnavailable;
        public bool ReviewStatesUnavailable;
        public bool ImagesUnavailable;

        public Dictionary<int, EmployeeRow> Employees = new();
        public Dictionary<int, UserRow> UsersById = new();
        public Dictionary<string, UserRow> UsersByName = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, List<UserRow>> UsersByEmployee = new();
        public Dictionary<int, HashSet<string>> PermissionsByUser = new();
        public Dictionary<int, string> PartyNames = new();
        public Dictionary<int, string> BranchNames = new();
        public Dictionary<string, List<UserRow>> RoleHolders = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, (int? Design, int? Execution)> Seats = new();
        public Dictionary<int, OrderRow> Orders = new();
        public Dictionary<int, TxRow> Transactions = new();

        // أي مجموعات مصادر تُجمع في هذا الطلب (انظر GetAsync).
        public bool RunFactory = true;
        public bool RunOrdinary = true;
        public bool RunHr = true;
        public bool RunGeneral = true;

        // تحميل مشترك داخل الطلب الواحد فقط: خطة/مرحلة/صيانة/فاتورة
        // تُقرأ مرة وتُعاد للمصادر التالية بدل تكرار الاستعلام نفسه.
        // لا يخرج شيء من هذا إلى التخزين المشترك بين المستخدمين.
        public List<PlanRow>? SavedPlans;
        public Dictionary<int, PlanRow> PlansById = new();
        public Dictionary<int, List<StageRow>> StagesByPlan = new();
        public HashSet<int> StagePlansLoaded = new();
        public Dictionary<int, StageRow> StagesById = new();
        public Dictionary<int, MaintenanceRow> MaintenanceById = new();
        public HashSet<int> MaintenanceLoaded = new();
        public List<TxRow>? OpenSaleInvoices;
    }

    private sealed record EmployeeRow(int Id, string Name, int? BranchId, int? ManagerId, string? JobTitle,
        string Status, string? Department, bool HasNationalId, bool HasMobile,
        DateTime? HireDate, DateTime? EndDate, int? BioCode, bool PermanentlyExempt);
    private sealed record UserRow(int Id, string Username, int? EmployeeId, string Role);
    private sealed record OrderRow(int Id, int TransactionId, string Status, DateTime DueDate,
        string? PeerStatus, string? PeerBy, DateTime? PeerSentAt, DateTime CreatedAt);
    private sealed record GeneralRow(int TaskId, int AssignedTo, DateTime DueDate, TimeOnly? DueTime,
        string? TaskDescription, string Status, string Priority, string? CreatedBy, DateTime CreatedAt,
        int? PartyId, string? LinkedEntityType, int? LinkedEntityId, string? LinkedEntityTitle,
        DateTime? CompletedDate, DateTime? CancelledAt, string? TypeName);
    private sealed record TxRow(int Id, int PartyId, int? BranchId, DateTime? DueDate, int? EmpId,
        int? DeliveryEmployeeId, bool? IsDelivered, string CreatedBy,
        DateTime TransactionDate, string? InvoiceStatus, string? ReferenceNumber);

    private static TxRow Tx(int id, int partyId, int? branchId, DateTime? due, int? empId,
        int? deliveryEmployeeId, bool? delivered, string createdBy, DateTime transactionDate,
        string? invoiceStatus, string? referenceNumber)
        => new(id, partyId, branchId, due, empId, deliveryEmployeeId, delivered, createdBy,
            transactionDate, invoiceStatus, referenceNumber);

    // إسقاطات أعمدة فقط لما تستخدمه المصادر فعلًا، بدل تحميل كيانات
    // كاملة (تعليمات/ملاحظات مراحل، حقول صيانة مالية لا تخص مهامي).
    private sealed record PlanRow(int PlanId, int ExecutionOrderId, string PlanKind,
        int? MaintenanceId, string Status);
    private sealed record StageRow(int StageId, int PlanId, string StageName, string Status,
        DateTime? PlannedStart, DateTime? PlannedEnd, DateTime? ActualStart, DateTime? ActualEnd,
        int? WorkerUserId, string? WorkerName, int? QualityUserId, string? QualityUserName,
        string QualityStatus, DateTime? ProductionApprovedAt, DateTime? FactoryApprovedAt,
        DateTime? ExecutionApprovedAt, DateTime? Penalty1At, DateTime? Penalty2At,
        DateTime? Penalty4At);
    private sealed record MaintenanceRow(int MaintenanceId, int? PartyId, int TransactionId,
        string Status, bool IsVoided, string IssueDescription, int? ResponsibleEmployeeId,
        int? HandledByEmployeeId, DateTime? DueDate, DateTime? ClientDeliveredAt,
        string? CostBearer, string? PenaltyDecision, int? PenaltyId, DateTime CreatedAt,
        DateTime? ClosedAt);

    private static async Task<List<PlanRow>> EnsureSavedPlansAsync(db24804Context db, Viewer ctx)
    {
        if (ctx.SavedPlans != null) return ctx.SavedPlans;
        var rows = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.Status == "Saved")
            .Select(p => new PlanRow(p.PlanId, p.ExecutionOrderId, p.PlanKind,
                p.MaintenanceId, p.Status))
            .ToListAsync();
        foreach (var row in rows) ctx.PlansById[row.PlanId] = row;
        ctx.SavedPlans = rows;
        return rows;
    }

    private static async Task EnsurePlansByIdAsync(db24804Context db, Viewer ctx,
        IEnumerable<int> planIds)
    {
        var missing = planIds.Distinct()
            .Where(id => !ctx.PlansById.ContainsKey(id)).ToList();
        foreach (var chunk in missing.Chunk(500))
        {
            var rows = await db.ProductionPlans.AsNoTracking()
                .Where(p => chunk.Contains(p.PlanId))
                .Select(p => new PlanRow(p.PlanId, p.ExecutionOrderId, p.PlanKind,
                    p.MaintenanceId, p.Status))
                .ToListAsync();
            foreach (var row in rows) ctx.PlansById[row.PlanId] = row;
        }
    }

    private static Task<List<StageRow>> QueryStagesAsync(IQueryable<ProductionStage> query)
        => query.Select(s => new StageRow(s.StageId, s.PlanId, s.StageName, s.Status,
                s.PlannedStart, s.PlannedEnd, s.ActualStart, s.ActualEnd,
                s.WorkerUserId, s.WorkerName, s.QualityUserId, s.QualityUserName,
                s.QualityStatus, s.ProductionApprovedAt, s.FactoryApprovedAt,
                s.ExecutionApprovedAt, s.Penalty1At, s.Penalty2At, s.Penalty4At))
            .ToListAsync();

    /// <summary>مراحل خطط بعينها، تُحمَّل مرة واحدة داخل الطلب.</summary>
    private static async Task<List<StageRow>> EnsureStagesForPlansAsync(db24804Context db,
        Viewer ctx, IEnumerable<int> planIds)
    {
        var wanted = planIds.Distinct().ToList();
        var result = new List<StageRow>();
        foreach (var planId in wanted)
            if (ctx.StagesByPlan.TryGetValue(planId, out var cached))
                result.AddRange(cached);
        var missing = wanted.Where(id => !ctx.StagePlansLoaded.Contains(id)).ToList();
        foreach (var chunk in missing.Chunk(500))
        {
            var rows = await QueryStagesAsync(db.ProductionStages.AsNoTracking()
                .Where(s => chunk.Contains(s.PlanId)));
            foreach (var group in rows.GroupBy(s => s.PlanId))
            {
                ctx.StagesByPlan[group.Key] = group.ToList();
                foreach (var stage in group) ctx.StagesById[stage.StageId] = stage;
            }
            // تُعلَّم الخطة محمّلة بعد نجاح الاستعلام فقط، فمصدر لاحق
            // يعيد المحاولة إن تعذر هذا المصدر في منتصف الطريق.
            foreach (var planId in chunk)
            {
                ctx.StagePlansLoaded.Add(planId);
                ctx.StagesByPlan.TryAdd(planId, new List<StageRow>());
            }
            result.AddRange(rows);
        }
        return result;
    }

    private static async Task EnsureStagesByIdAsync(db24804Context db, Viewer ctx,
        IEnumerable<int> stageIds)
    {
        var missing = stageIds.Distinct()
            .Where(id => !ctx.StagesById.ContainsKey(id)).ToList();
        foreach (var chunk in missing.Chunk(500))
        {
            var rows = await QueryStagesAsync(db.ProductionStages.AsNoTracking()
                .Where(s => chunk.Contains(s.StageId)));
            foreach (var row in rows) ctx.StagesById[row.StageId] = row;
        }
    }

    private static Task<List<MaintenanceRow>> QueryMaintenanceAsync(
        IQueryable<DeliveryMaintenanceItem> query)
        => query.Select(m => new MaintenanceRow(m.MaintenanceId, m.PartyId, m.TransactionId,
                m.Status, m.IsVoided, m.IssueDescription, m.ResponsibleEmployeeId,
                m.HandledByEmployeeId, m.DueDate, m.ClientDeliveredAt, m.CostBearer,
                m.PenaltyDecision, m.PenaltyId, m.CreatedAt, m.ClosedAt))
            .ToListAsync();

    private static void CacheMaintenance(Viewer ctx, IEnumerable<MaintenanceRow> rows)
    {
        foreach (var row in rows)
        {
            ctx.MaintenanceById[row.MaintenanceId] = row;
            ctx.MaintenanceLoaded.Add(row.MaintenanceId);
        }
    }

    private static async Task EnsureMaintenanceByIdsAsync(db24804Context db, Viewer ctx,
        IEnumerable<int> maintenanceIds)
    {
        var missing = maintenanceIds.Distinct()
            .Where(id => !ctx.MaintenanceLoaded.Contains(id)).ToList();
        foreach (var chunk in missing.Chunk(500))
        {
            var rows = await QueryMaintenanceAsync(db.DeliveryMaintenanceItems.AsNoTracking()
                .Where(m => chunk.Contains(m.MaintenanceId)));
            CacheMaintenance(ctx, rows);
            foreach (var id in chunk) ctx.MaintenanceLoaded.Add(id);
        }
    }

    /// <summary>
    /// لقطة سياق مشتركة بين كل المستخدمين لمدة 30 ثانية: موظفون
    /// ومستخدمون وأسماء أطراف وفروع وصلاحيات شاشات الوجهة ومقاعد
    /// المهندسين. لا تحمل أي قرار رؤية لعارض بعينه؛ الرؤية تُحسب
    /// لكل طلب من دور العارض وصلاحياته فوق اللقطة، فلا تسريب بين
    /// مستخدمين. القواميس والقوائم هنا قراءة فقط بعد البناء.
    /// </summary>
    private sealed class ContextSnapshot
    {
        public required List<EmployeeRow> EmployeeList;
        public required Dictionary<int, EmployeeRow> Employees;
        public required List<UserRow> Users;
        public required Dictionary<int, UserRow> UsersById;
        public required Dictionary<string, UserRow> UsersByName;
        public required Dictionary<int, List<UserRow>> UsersByEmployee;
        public required Dictionary<string, List<UserRow>> RoleHolders;
        public required Dictionary<int, HashSet<string>> PermissionsByUser;
        public required Dictionary<int, string> PartyNames;
        public required Dictionary<int, string> BranchNames;
        public required Dictionary<int, List<int>> ManagedBranchesByEmployee;
        public required Dictionary<int, (int? Design, int? Execution)> Seats;
        // 0 = قُرئت، 1 = الجدول غير موجود، 2 = تعذرت القراءة.
        public required int SeatsState;
    }

    private async Task<ContextSnapshot> LoadSnapshotAsync(db24804Context db)
    {
        if (_cache != null
            && _cache.TryGetValue(ContextCacheKey, out ContextSnapshot? cached)
            && cached != null)
            return cached;
        await ContextCacheGate.WaitAsync();
        try
        {
            if (_cache != null
                && _cache.TryGetValue(ContextCacheKey, out cached)
                && cached != null)
                return cached;
            var watch = (_logTimings || _monitor != null) ? Stopwatch.StartNew() : null;
            var snapshot = await BuildSnapshotAsync(db);
            _cache?.Set(ContextCacheKey, snapshot, ContextCacheTtl);
            if (watch != null)
                LogTiming("context", watch.ElapsedMilliseconds, snapshot.EmployeeList.Count);
            return snapshot;
        }
        finally { ContextCacheGate.Release(); }
    }

    private async Task<ContextSnapshot> BuildSnapshotAsync(db24804Context db)
    {
        // استعلامات اللقطة مستقلة تمامًا؛ تعمل بتوازٍ بسياق قاعدة
        // لكل استعلام حتى لا ينتظر مستخدم ثانٍ إعادة بناء اللقطة
        // كلها متتابعة عند انتهاء عمرها. النتائج والقواميس كما كانت.
        async Task<List<EmployeeRow>> LoadEmployeesAsync()
        {
            await using var d = await _dbFactory.CreateDbContextAsync();
            return await d.Employees.AsNoTracking()
                .Select(e => new EmployeeRow(e.EmployeeId, e.FullName, e.BranchId, e.DirectManagerId, e.JobTitle,
                    e.Status, e.Department,
                    e.NationalId != null && e.NationalId.Trim().Length == 14
                        && !EF.Functions.Like(e.NationalId.Trim(), "%[^0-9]%"),
                    e.MobilePhone != null && e.MobilePhone.Trim() != "",
                    e.HireDate, e.EndDate, e.BioEmployeeId, e.IsPermanentlyExempt == true))
                .ToListAsync();
        }
        async Task<List<UserRow>> LoadUsersAsync()
        {
            await using var d = await _dbFactory.CreateDbContextAsync();
            return await d.Users.AsNoTracking()
                .Where(u => u.IsActive != false && u.Username != null)
                .Select(u => new UserRow(u.UserId, u.Username!, u.EmployeeId, u.Role ?? ""))
                .ToListAsync();
        }
        async Task<Dictionary<int, string>> LoadPartyNamesAsync()
        {
            await using var d = await _dbFactory.CreateDbContextAsync();
            return (await d.Parties.AsNoTracking()
                    .Select(p => new { p.PartyId, p.PartyName }).ToListAsync())
                .GroupBy(p => p.PartyId).ToDictionary(g => g.Key, g => g.First().PartyName);
        }
        async Task<List<(int BranchId, string BranchName, int? ManagerEmployeeId)>> LoadBranchesAsync()
        {
            await using var d = await _dbFactory.CreateDbContextAsync();
            var rows = await d.Branches.AsNoTracking()
                .Where(b => b.IsActive)
                .Select(b => new { b.BranchId, BranchName = b.BranchNameAr, b.ManagerEmployeeId })
                .ToListAsync();
            return rows.Select(b => (b.BranchId, b.BranchName, b.ManagerEmployeeId)).ToList();
        }


        // صلاحيات الشاشات المقصودة فقط، لتقييم قدرة المسند إليه على
        // فتح وجهته دون تحميل كل صلاحيات النظام.
        var destinationForms = new[]
        {
            "frmDeliveryMaintenance", "frmInvoiceDeliveryStatus", "frm_Complaints_Main",
            "frm_LeadsCRM", "frmNewInteraction", "frmDailyTasks", "frmCrmTasks",
            "frm_LostRecovery", "frmDailyExemptions", "frm_EmployeePenalties",
            "frm_EmployeePenaltiesDirectSign", "frm_EmpolyeeShifts", "frm_Employeeslist"
        };
        async Task<Dictionary<int, HashSet<string>>> LoadPermissionsAsync()
        {
            await using var d = await _dbFactory.CreateDbContextAsync();
            var rows = await (
                from up in d.UserPermissions.AsNoTracking()
                join permission in d.Permissions.AsNoTracking()
                    on up.PermissionId equals permission.PermissionId
                where destinationForms.Contains(permission.FormName)
                select new
                {
                    up.UserId, permission.FormName, up.CanView, up.CanAdd, up.CanEdit, up.CanDelete
                }).ToListAsync();
            var byUser = new Dictionary<int, HashSet<string>>();
            foreach (var row in rows)
            {
                if (!byUser.TryGetValue(row.UserId, out var set))
                    byUser[row.UserId] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (row.CanView) set.Add(row.FormName + ":View");
                if (row.CanAdd) set.Add(row.FormName + ":Add");
                if (row.CanEdit) set.Add(row.FormName + ":Edit");
                if (row.CanDelete) set.Add(row.FormName + ":Delete");
            }
            return byUser;
        }
        async Task<(Dictionary<int, (int? Design, int? Execution)> Seats, int State)> LoadSeatsAsync()
        {
            var seats = new Dictionary<int, (int? Design, int? Execution)>();
            try
            {
                await using var d = await _dbFactory.CreateDbContextAsync();
                if (!await TableExistsAsync(d, "JobOrderEngineers"))
                    return (seats, 1);
                await RawAsync(d,
                    "SELECT PartyId, DesignEmployeeId, ExecutionEmployeeId FROM dbo.JobOrderEngineers",
                    r =>
                    {
                        seats[r.GetInt32(0)] = (
                            r.IsDBNull(1) ? null : r.GetInt32(1),
                            r.IsDBNull(2) ? null : r.GetInt32(2));
                    });
                return (seats, 0);
            }
            catch { return (seats, 2); }
        }

        var employeesTask = LoadEmployeesAsync();
        var usersTask = LoadUsersAsync();
        var partyNamesTask = LoadPartyNamesAsync();
        var branchRowsTask = LoadBranchesAsync();
        var permissionsTask = LoadPermissionsAsync();
        var seatsTask = LoadSeatsAsync();
        var employees = await employeesTask;
        var users = await usersTask;
        var partyNames = await partyNamesTask;
        var branchRows = await branchRowsTask;
        var permissionsByUser = await permissionsTask;
        var (seats, seatsState) = await seatsTask;
        var employeeById = employees.GroupBy(e => e.Id)
            .ToDictionary(g => g.Key, g => g.First());
        var branchNames = branchRows.GroupBy(b => b.BranchId)
            .ToDictionary(g => g.Key, g => g.First().BranchName);
        var managedBranches = branchRows
            .Where(b => b.ManagerEmployeeId.HasValue)
            .GroupBy(b => b.ManagerEmployeeId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(b => b.BranchId).Distinct().ToList());

        var roleHolders = new Dictionary<string, List<UserRow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in users.Where(u => !string.IsNullOrWhiteSpace(u.Role)))
        {
            if (u.EmployeeId is int empId
                && (!employeeById.TryGetValue(empId, out var emp) || !IsWorkingEmployee(emp)))
                continue;
            var key = NormalizeRole(u.Role);
            if (!roleHolders.TryGetValue(key, out var list))
                roleHolders[key] = list = new List<UserRow>();
            list.Add(u);
            // أسماء الأدوار العربية للمقاعد تصل إلى المفتاح الإنجليزي نفسه.
            var alias = key switch
            {
                "مهندستصميم" => NormalizeRole(SystemRoles.DesignEngineer),
                "مهندستنفيذ" => NormalizeRole(SystemRoles.ExecutionEngineer),
                _ => null
            };
            if (alias != null && alias != key)
            {
                if (!roleHolders.TryGetValue(alias, out var aliasList))
                    roleHolders[alias] = aliasList = new List<UserRow>();
                if (!aliasList.Any(x => x.Id == u.Id)) aliasList.Add(u);
            }
        }

        return new ContextSnapshot
        {
            EmployeeList = employees,
            Employees = employeeById,
            Users = users,
            UsersById = users.GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First()),
            UsersByName = users.GroupBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase),
            UsersByEmployee = users.Where(u => u.EmployeeId is > 0)
                .GroupBy(u => u.EmployeeId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList()),
            RoleHolders = roleHolders,
            PermissionsByUser = permissionsByUser,
            PartyNames = partyNames,
            BranchNames = branchNames,
            ManagedBranchesByEmployee = managedBranches,
            Seats = seats,
            SeatsState = seatsState
        };
    }

    private async Task<Viewer?> LoadContextAsync(db24804Context db, ClaimsPrincipal principal,
        SystemTasksView view, SystemTaskScope requested, bool includeAllScopes)
    {
        var snapshot = await LoadSnapshotAsync(db);
        var employees = snapshot.EmployeeList;
        var users = snapshot.Users;
        var employeeById = snapshot.Employees;

        // الهوية: NameIdentifier/UserId الداخلي أولًا إن وُجد، ولا يُقبل
        // إن خالف اسم الدخول. بلا معرف داخلي نرجع لاسم المستخدم، وإن
        // تكرر الاسم بين حسابات نشطة فلا نختار واحدًا بالتخمين.
        var claimIds = new[]
            {
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                principal.FindFirst("UserId")?.Value
            }
            .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).Distinct().ToList();
        UserRow? me = null;
        if (claimIds.Count > 0)
        {
            if (claimIds.Count != 1 || !int.TryParse(claimIds[0], out var claimUserId)
                || claimUserId <= 0)
                return null;
            me = users.FirstOrDefault(u => u.Id == claimUserId);
            if (me == null) return null;
            var identityName = principal.Identity?.Name?.Trim();
            if (!string.IsNullOrWhiteSpace(identityName)
                && !string.Equals(identityName, me.Username, StringComparison.OrdinalIgnoreCase))
                return null;
        }
        else
        {
            var username = principal.Identity?.Name?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(username)) return null;
            var matches = users.Where(u => string.Equals(u.Username, username,
                StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count != 1) return null;
            me = matches[0];
        }

        var isAdmin = RoleIs(me.Role, SystemRoles.Admin);
        var isGeneralManager = RoleIs(me.Role, SystemRoles.GeneralManager);
        EmployeeRow? myEmployee = null;
        if (me.EmployeeId is int linkedId)
            employeeById.TryGetValue(linkedId, out myEmployee);
        var employeeUsable = myEmployee != null && IsWorkingEmployee(myEmployee);
        if (me.EmployeeId.HasValue && !employeeUsable && !isAdmin && !isGeneralManager)
            return null;

        var ctx = new Viewer
        {
            Principal = principal,
            UserId = me.Id,
            Username = me.Username,
            Role = me.Role,
            EmployeeId = employeeUsable ? me.EmployeeId : null,
            // مراجع للقطة المشتركة قراءةً فقط؛ لا تُعدَّل في أي مصدر.
            Employees = snapshot.Employees,
            UsersById = snapshot.UsersById,
            UsersByName = snapshot.UsersByName,
            UsersByEmployee = snapshot.UsersByEmployee,
            RoleHolders = snapshot.RoleHolders,
            PermissionsByUser = snapshot.PermissionsByUser,
            PartyNames = snapshot.PartyNames,
            BranchNames = snapshot.BranchNames,
            Seats = snapshot.Seats
        };
        ctx.Permissions = principal.Claims
            .Where(c => c.Type == "Permission" && !string.IsNullOrWhiteSpace(c.Value))
            .Select(c => c.Value.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ctx.PermissionsByUser.TryGetValue(ctx.UserId, out var dbPermissions))
            ctx.Permissions.UnionWith(dbPermissions);
        // نبني مطالبات موحدة من قاعدة البيانات والدور الحالي حتى تعمل
        // بوابات الشاشات نفسها حتى إن نقصت مطالبة من جلسة قديمة.
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, ctx.Username),
            new(ClaimTypes.NameIdentifier, ctx.UserId.ToString()),
            new("UserId", ctx.UserId.ToString()),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(ctx.Role) ? "User" : ctx.Role)
        };
        claims.AddRange(ctx.Permissions.Select(p => new Claim("Permission", p)));
        ctx.Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "SystemTasks"));

        ctx.IsAdmin = isAdmin;
        ctx.IsGeneralManager = isGeneralManager;
        ctx.IsHrManager = RoleIs(ctx.Role, SystemRoles.HrManager) || RoleIs(ctx.Role, "HRManager");
        ctx.IsHrOperation = RoleIs(ctx.Role, SystemRoles.HrOperation);
        ctx.CanHumanResources = ctx.IsHrManager || ctx.IsHrOperation;
        ctx.CanFactoryFollowUp = ctx.CanHumanResources;
        ctx.CanManageGeneral = ctx.IsAdmin || ctx.IsGeneralManager
            || RoleIs(ctx.Role, SystemRoles.AccountManager);
        ctx.PurchaseAllowed = MaterialGates.CanViewAllPurchaseRequests(ctx.Principal)
            || MaterialGates.CanCreatePurchaseRequest(ctx.Principal);
        ctx.IssueAllowed = MaterialGates.CanViewIssueReport(ctx.Principal);
        ctx.CanSeeRealDeliveryDate = DeliveryPermissions.CanSeeRealDeliveryDate(ctx.Principal);

        if (ctx.EmployeeId is int myId && myEmployee != null)
        {
            ctx.EmployeeName = myEmployee.Name;
            ctx.BranchId = myEmployee.BranchId;
            var children = employees.Where(e => e.ManagerId.HasValue)
                .GroupBy(e => e.ManagerId!.Value)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Id).ToList());
            var frontier = new Queue<int>(new[] { myId });
            var seen = new HashSet<int> { myId };
            while (frontier.Count > 0)
            {
                var manager = frontier.Dequeue();
                if (!children.TryGetValue(manager, out var direct)) continue;
                foreach (var id in direct)
                    if (seen.Add(id))
                    {
                        ctx.TeamIds.Add(id);
                        frontier.Enqueue(id);
                    }
            }
            ctx.ManagedBranchIds = snapshot.ManagedBranchesByEmployee
                .TryGetValue(myId, out var managed)
                ? managed.ToHashSet() : new HashSet<int>();
            if (ctx.ManagedBranchIds.Count > 0)
                ctx.BranchEmployeeIds = employees
                    .Where(e => e.BranchId is int b && ctx.ManagedBranchIds.Contains(b))
                    .Select(e => e.Id).ToHashSet();
        }
        else
        {
            ctx.EmployeeName = me.Username;
        }

        // تبويب الموارد البشرية وحده لا يحتاج مقاعد ولا أوامر تنفيذ.
        var hrOnly = !includeAllScopes
                     && requested == SystemTaskScope.HumanResources
                     && ctx.CanHumanResources;
        if (!hrOnly)
        {
            if (snapshot.SeatsState != 0)
            {
                if (snapshot.SeatsState == 1) ctx.SeatsUnavailable = true;
                AddSourceUnavailable(view, "مقاعد مهندسي أمر التشغيل",
                    new[] { SystemTaskScope.Mine, SystemTaskScope.Team, SystemTaskScope.Branch,
                        SystemTaskScope.FactoryFollowUp, SystemTaskScope.All });
            }

            // أوامر العمل المفتوحة فقط؛ التاريخية المسلمة/الملغية لا تدخل
            // السياق ولا تصنع مهام نظير أو عينة أو خطة.
            var orderRows = await (
                from o in db.ExecutionOrders.AsNoTracking()
                join t in db.Transactions.AsNoTracking() on o.TransactionId equals t.TransactionId
                where o.Status != "Cancelled" && o.Status != "Delivered" && o.Status != "Completed"
                      && t.TransactionType == TransactionTypes.Sale
                      && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                      && t.IsDelivered != true
                select new
                {
                    Order = new OrderRow(o.ExecutionOrderId, o.TransactionId, o.Status, o.DueDate,
                        o.PeerReviewStatus, o.PeerReviewBy, o.PeerReviewSentAt, o.CreatedAt),
                    Tx = new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                        t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy, t.TransactionDate,
                        t.InvoiceStatus, t.ReferenceNumber)
                }).ToListAsync();
            foreach (var row in orderRows)
            {
                ctx.Orders[row.Order.Id] = row.Order;
                ctx.Transactions[row.Tx.Id] = row.Tx;
            }
        }

        return ctx;
    }

    private async Task<TxRow?> TransactionAsync(db24804Context db, Viewer ctx, int id)
    {
        if (ctx.Transactions.TryGetValue(id, out var cached)) return cached;
        await EnsureTransactionsAsync(db, ctx, new[] { id });
        return ctx.Transactions.GetValueOrDefault(id);
    }

    private static async Task EnsureTransactionsAsync(db24804Context db, Viewer ctx,
        IEnumerable<int> ids)
    {
        var missing = ids.Where(id => id > 0 && !ctx.Transactions.ContainsKey(id))
            .Distinct().ToList();
        foreach (var chunk in missing.Chunk(500))
        {
            var rows = await db.Transactions.AsNoTracking()
                .Where(t => chunk.Contains(t.TransactionId))
                .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                    t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy, t.TransactionDate,
                    t.InvoiceStatus, t.ReferenceNumber))
                .ToListAsync();
            foreach (var row in rows) ctx.Transactions[row.Id] = row;
        }
    }

    private static bool IsWorkingEmployee(EmployeeRow e)
        => (e.Status == EmployeeStatuses.Active || e.Status == "Active"
            || e.Status == EmployeeStatuses.OnLeave)
           && (e.EndDate == null || e.EndDate.Value.Date > DateTime.Today);

    private static bool SeatIsValid(Viewer ctx, int? employeeId, string role)
    {
        if (employeeId is not int id || id <= 0) return false;
        if (!ctx.Employees.TryGetValue(id, out var employee) || !IsWorkingEmployee(employee))
            return false;
        return ctx.UsersByEmployee.TryGetValue(id, out var users)
               && users.Any(u => RoleIs(u.Role, role));
    }

    private DateTime? DisplayDeliveryDate(Viewer ctx, DateTime? realDue, DateTime? transactionDate)
    {
        if (!realDue.HasValue || ctx.CanSeeRealDeliveryDate) return realDue;
        var shown = realDue.Value.Date.AddDays(-_deliveryDateBufferDays);
        if (transactionDate.HasValue && shown < transactionDate.Value.Date)
            shown = transactionDate.Value.Date;
        return shown;
    }

    // ------------------------------------------------------------ التجميع

    private async Task CollectAsync(db24804Context db, Viewer ctx,
        List<SystemTaskItem> all, SystemTasksView view)
    {
        var ordinary = new[]
        {
            SystemTaskScope.Mine, SystemTaskScope.Team, SystemTaskScope.Branch,
            SystemTaskScope.All
        };
        var factory = ordinary.Concat(new[] { SystemTaskScope.FactoryFollowUp }).ToArray();

        // الاعتماديات الحقيقية فقط تبقى متتابعة: مراجعة أمر التشغيل
        // تسجل مقاعد الإسناد والفواتير المفتوحة، والمراحل تسجل مقاعد
        // إسناد إضافية، والمهام العامة أخيرًا لأن إخفاء مهام الإسناد
        // القديمة يعتمد على تلك المقاعد. ما بينهما مصادر مستقلة:
        // لا يقرأ أحدها نتيجة آخر، وكل ما تشترك فيه ذاكرة تحميل داخل
        // الطلب (خطط/مراحل/صيانة/فواتير) وهي مجرد حفظ لصفوف قاعدة
        // البيانات. لذلك تعمل بتوازٍ محدود، كل مصدر بسياق قاعدة
        // ونسخة سياق وقائمة خاصة به، ثم تُدمج النتائج بترتيب المصادر
        // الأصلي نفسه فلا يتغير ترتيب ولا عدد ولا رؤية.
        if (ctx.RunFactory)
        {
            await TryAsync(() => JobOrderTasksAsync(db, ctx, all, view), view,
                "مراجعة أمر التشغيل", factory, all);
            await TryAsync(() => StageTasksAsync(db, ctx, all), view, "مراحل الإنتاج", factory, all);
        }

        var units = new List<SourceUnit>();
        if (ctx.RunFactory)
        {
            units.Add(new("مراجعة النظير", factory,
                (d, c, l, v) => PeerReviewTasksAsync(d, c, l)));
            units.Add(new("العينة", factory,
                (d, c, l, v) => SampleTasksAsync(d, c, l, v)));
            units.Add(new("دعوات خطة الإنتاج", factory,
                (d, c, l, v) => PlanInvitationTasksAsync(d, c, l)));
            units.Add(new("حفظ خطة الإنتاج", factory,
                (d, c, l, v) => PlanCreationTasksAsync(d, c, l)));
        }
        if (ctx.RunOrdinary)
        {
            var complaintScopes = ComplaintPermissions.CanViewAll(ctx.Principal)
                || ctx.TeamIds.Count > 0 || ctx.ManagedBranchIds.Count > 0
                || ctx.IsAdmin || ctx.IsGeneralManager
                ? ordinary : new[] { SystemTaskScope.Mine };
            units.Add(new("الشكاوى", complaintScopes,
                (d, c, l, v) => ComplaintTasksAsync(d, c, l)));
            if (DeliveryPermissions.CanViewMaintenance(ctx.Principal))
                units.Add(new("الصيانة", ordinary,
                    (d, c, l, v) => MaintenanceTasksAsync(d, c, l)));
            if (DeliveryPermissions.CanView(ctx.Principal))
                units.Add(new("التسليمات", ordinary,
                    (d, c, l, v) => DeliveryTasksAsync(d, c, l)));
            if (ctx.PurchaseAllowed)
                units.Add(new("طلبات شراء الخامات", ordinary,
                    (d, c, l, v) => PurchaseRequestTasksAsync(d, c, l)));
            if (ctx.IssueAllowed)
                units.Add(new("صرف الخامات", ordinary,
                    (d, c, l, v) => MaterialIssueTasksAsync(d, c, l)));
            if (CrmSecurity.CanViewLeads(ctx.Principal)
                || CrmSecurity.CanViewCrmTasks(ctx.Principal)
                || ctx.IsAdmin || ctx.Permissions.Contains("frmNewInteraction:View"))
                units.Add(new("متابعات العملاء", ordinary,
                    (d, c, l, v) => CrmTasksAsync(d, c, l)));
        }
        if (ctx.RunHr)
            units.AddRange(HumanResourcesUnits(ctx));

        await RunUnitsAsync(db, ctx, units, all, view);

        if (ctx.RunGeneral)
            await TryAsync(() => GeneralTasksAsync(db, ctx, all, view), view, "المهام العامة", ordinary, all);
    }

    private sealed record SourceUnit(string Label, SystemTaskScope[] Scopes,
        Func<db24804Context, Viewer, List<SystemTaskItem>, SystemTasksView, Task> Work);

    /// <summary>
    /// نسخة سياق لمصدر متوازٍ: مراجع اللقطة المشتركة قراءةً فقط كما
    /// هي، وذاكرات التحميل القابلة للكتابة تُنسخ حتى لا يتشارك
    /// مصدران قاموسًا واحدًا. لا قرار رؤية جديد هنا؛ النسخة تحمل
    /// دور العارض وصلاحياته ومقاعده نفسها حرفيًا.
    /// </summary>
    private static Viewer CloneViewer(Viewer ctx) => new()
    {
        Principal = ctx.Principal,
        UserId = ctx.UserId,
        Username = ctx.Username,
        Role = ctx.Role,
        EmployeeId = ctx.EmployeeId,
        EmployeeName = ctx.EmployeeName,
        BranchId = ctx.BranchId,
        IsAdmin = ctx.IsAdmin,
        IsGeneralManager = ctx.IsGeneralManager,
        IsHrManager = ctx.IsHrManager,
        IsHrOperation = ctx.IsHrOperation,
        CanHumanResources = ctx.CanHumanResources,
        CanFactoryFollowUp = ctx.CanFactoryFollowUp,
        CanManageGeneral = ctx.CanManageGeneral,
        PurchaseAllowed = ctx.PurchaseAllowed,
        IssueAllowed = ctx.IssueAllowed,
        CanSeeRealDeliveryDate = ctx.CanSeeRealDeliveryDate,
        Permissions = ctx.Permissions,
        TeamIds = ctx.TeamIds,
        ManagedBranchIds = ctx.ManagedBranchIds,
        BranchEmployeeIds = ctx.BranchEmployeeIds,
        ExecutionAssignmentPartyIds = new(ctx.ExecutionAssignmentPartyIds),
        DesignAssignmentPartyIds = new(ctx.DesignAssignmentPartyIds),
        SeatsUnavailable = ctx.SeatsUnavailable,
        ReviewStatesUnavailable = ctx.ReviewStatesUnavailable,
        ImagesUnavailable = ctx.ImagesUnavailable,
        Employees = ctx.Employees,
        UsersById = ctx.UsersById,
        UsersByName = ctx.UsersByName,
        UsersByEmployee = ctx.UsersByEmployee,
        PermissionsByUser = ctx.PermissionsByUser,
        PartyNames = ctx.PartyNames,
        BranchNames = ctx.BranchNames,
        RoleHolders = ctx.RoleHolders,
        Seats = ctx.Seats,
        Orders = ctx.Orders,
        Transactions = new(ctx.Transactions),
        RunFactory = ctx.RunFactory,
        RunOrdinary = ctx.RunOrdinary,
        RunHr = ctx.RunHr,
        RunGeneral = ctx.RunGeneral,
        SavedPlans = ctx.SavedPlans,
        PlansById = new(ctx.PlansById),
        StagesByPlan = new(ctx.StagesByPlan),
        StagePlansLoaded = new(ctx.StagePlansLoaded),
        StagesById = new(ctx.StagesById),
        MaintenanceById = new(ctx.MaintenanceById),
        MaintenanceLoaded = new(ctx.MaintenanceLoaded),
        OpenSaleInvoices = ctx.OpenSaleInvoices
    };

    /// <summary>
    /// تشغيل المصادر المستقلة بتوازٍ محدود (ثلاثة كحد أقصى حتى لا
    /// يتحول مستخدمان متزامنان إلى سيل استعلامات على القاعدة).
    /// كل مصدر يحتفظ بسلوك فشله القديم: جزئيته تبقى، واسمه يُسجل
    /// في نطاقاته، والدمج بترتيب القائمة الأصلي لا بترتيب الانتهاء.
    /// </summary>
    private async Task RunUnitsAsync(db24804Context db, Viewer ctx,
        List<SourceUnit> units, List<SystemTaskItem> all, SystemTasksView view)
    {
        if (units.Count == 0) return;

        // الخطط المحفوظة يحتاجها أكثر من مصدر؛ تُقرأ مرة قبل التوازي
        // بدل أن يقرأها كل مصدر في نسخته. فشلها هنا لا يُسقط شيئًا:
        // كل مصدر يعيد المحاولة بنفسه ويسجل فشله كما كان.
        if (ctx.SavedPlans == null
            && units.Any(u => u.Label is "دعوات خطة الإنتاج" or "حفظ خطة الإنتاج" or "التسليمات"))
        {
            try { await EnsureSavedPlansAsync(db, ctx); }
            catch { /* المصادر نفسها تتعامل مع الفشل وتسجله */ }
        }

        var results = new List<SystemTaskItem>[units.Count];
        var unavailable = new SystemTasksView[units.Count];
        using var gate = new SemaphoreSlim(3, 3);
        var running = units.Select(async (unit, index) =>
        {
            await gate.WaitAsync();
            try
            {
                var list = new List<SystemTaskItem>();
                var localView = new SystemTasksView();
                await using var unitDb = await _dbFactory.CreateDbContextAsync();
                await TryAsync(() => unit.Work(unitDb, CloneViewer(ctx), list, localView),
                    localView, unit.Label, unit.Scopes, list);
                results[index] = list;
                unavailable[index] = localView;
            }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(running);

        for (var i = 0; i < units.Count; i++)
        {
            all.AddRange(results[i]);
            foreach (var label in unavailable[i].SourcesUnavailable)
            {
                var scopes = unavailable[i].SourcesUnavailableByScope
                    .Where(kv => kv.Value.Contains(label))
                    .Select(kv => Enum.Parse<SystemTaskScope>(
                        kv.Key switch
                        {
                            "team" => nameof(SystemTaskScope.Team),
                            "branch" => nameof(SystemTaskScope.Branch),
                            "hr" => nameof(SystemTaskScope.HumanResources),
                            "factory" => nameof(SystemTaskScope.FactoryFollowUp),
                            "all" => nameof(SystemTaskScope.All),
                            _ => nameof(SystemTaskScope.Mine)
                        }))
                    .ToArray();
                AddSourceUnavailable(view, label,
                    scopes.Length > 0 ? scopes : units[i].Scopes);
            }
        }
    }

    private static void AddSourceUnavailable(SystemTasksView? view, string? sourceLabel,
        IEnumerable<SystemTaskScope>? scopes = null)
    {
        if (view == null || string.IsNullOrWhiteSpace(sourceLabel)) return;
        if (!view.SourcesUnavailable.Contains(sourceLabel))
            view.SourcesUnavailable.Add(sourceLabel);
        foreach (var scope in scopes ?? new[] { SystemTaskScope.Mine })
        {
            var key = ScopeName(scope);
            if (!view.SourcesUnavailableByScope.TryGetValue(key, out var list))
                view.SourcesUnavailableByScope[key] = list = new List<string>();
            if (!list.Contains(sourceLabel)) list.Add(sourceLabel);
        }
    }

    /// <summary>
    /// مصدر يتعذر قراءته لا يُسقط الشاشة كلها، لكنه لا يختفي بصمت:
    /// يُسجَّل اسمه في النطاقات التي كان سيؤثر فيها فقط.
    /// </summary>
    private async Task TryAsync(Func<Task> work,
        SystemTasksView? view = null, string? sourceLabel = null,
        IEnumerable<SystemTaskScope>? scopes = null,
        List<SystemTaskItem>? all = null)
    {
        var before = all?.Count ?? 0;
        var watch = (_logTimings || _monitor != null) ? Stopwatch.StartNew() : null;
        var failed = false;
        try { await work(); }
        catch
        {
            failed = true;
            AddSourceUnavailable(view, sourceLabel, scopes);
        }
        finally
        {
            if (watch != null)
                LogTiming(sourceLabel ?? "", watch.ElapsedMilliseconds,
                    all == null ? 0 : all.Count - before, failed);
        }
    }

    // ---- مراجعة أمر التشغيل والصور الناقصة ----

    private async Task JobOrderTasksAsync(db24804Context db, Viewer ctx,
        List<SystemTaskItem> all, SystemTasksView view)
    {
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Sale
                        && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                        && t.IsDelivered != true)
            .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy, t.TransactionDate,
                t.InvoiceStatus, t.ReferenceNumber))
            .ToListAsync();
        foreach (var tx in invoices) ctx.Transactions[tx.Id] = tx;
        // فواتير البيع المفتوحة تُقرأ مرة واحدة؛ التسليمات تشتق منها.
        ctx.OpenSaleInvoices = invoices;
        if (invoices.Count == 0) return;
        var invoiceIds = invoices.Select(i => i.Id).ToList();

        var states = new Dictionary<int, (string Phase, string? FactoryClose, string? ProductionClose, int Round)>();
        var clientApproved = new HashSet<int>();
        try
        {
            if (!await TableExistsAsync(db, "JobOrderReviewStates")
                || !await TableExistsAsync(db, "JobOrderReviews"))
            {
                ctx.ReviewStatesUnavailable = true;
            }
            else
            {
                await RawInChunksAsync(db, invoiceIds,
                    ids => "SELECT TransactionId, Phase, FactoryCloseKind, ProductionCloseKind, RoundNo " +
                           "FROM dbo.JobOrderReviewStates WHERE TransactionId IN (" + ids + ")",
                    r => states[r.GetInt32(0)] = (
                        r.IsDBNull(1) ? JobOrderReviewService.PhaseReviewing : r.GetString(1),
                        r.IsDBNull(2) ? null : r.GetString(2),
                        r.IsDBNull(3) ? null : r.GetString(3),
                        r.IsDBNull(4) ? 1 : r.GetInt32(4)));
                var lastKind = new Dictionary<int, (int Round, int Id, string Kind)>();
                await RawInChunksAsync(db, invoiceIds,
                    ids => "SELECT TransactionId, RoundNo, ReviewId, Kind FROM dbo.JobOrderReviews " +
                           "WHERE Kind IN ('ClientApproved','ClientChange') AND TransactionId IN (" + ids + ")",
                    r =>
                    {
                        var id = r.GetInt32(0);
                        var row = (r.GetInt32(1), r.GetInt32(2), r.GetString(3));
                        if (!lastKind.TryGetValue(id, out var cur)
                            || row.Item1 > cur.Round || (row.Item1 == cur.Round && row.Item2 > cur.Id))
                            lastKind[id] = row;
                    });
                foreach (var (id, row) in lastKind)
                    if (row.Kind == JobOrderReviewService.KindClientApproved
                        && (!states.TryGetValue(id, out var st) || st.Round == row.Round))
                        clientApproved.Add(id);
            }
        }
        catch
        {
            ctx.ReviewStatesUnavailable = true;
        }
        if (ctx.ReviewStatesUnavailable)
            AddSourceUnavailable(view, "حالة مراجعة أمر التشغيل",
                new[] { SystemTaskScope.Mine, SystemTaskScope.Team, SystemTaskScope.Branch,
                    SystemTaskScope.FactoryFollowUp, SystemTaskScope.All });

        var approvedInvoices = ctx.Orders.Values
            .Where(o => o.Status == "Approved").Select(o => o.TransactionId).ToHashSet();
        var orderDue = ctx.Orders.Values.GroupBy(o => o.TransactionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Id).First().DueDate);
        DateTime? RealDue(TxRow tx) => orderDue.TryGetValue(tx.Id, out var od) ? od : tx.DueDate;
        int PhaseRank(TxRow tx)
        {
            if (approvedInvoices.Contains(tx.Id) || clientApproved.Contains(tx.Id)) return 4;
            if (!states.TryGetValue(tx.Id, out var st)) return 3;
            return st.Phase switch
            {
                JobOrderReviewService.PhaseReviewing => 0,
                JobOrderReviewService.PhaseWaiting => 1,
                JobOrderReviewService.PhaseFollowUp => 2,
                _ => 0
            };
        }
        TxRow BestInvoice(IEnumerable<TxRow> rows) => rows
            .OrderBy(PhaseRank)
            .ThenBy(tx => RealDue(tx) ?? DateTime.MaxValue)
            .ThenByDescending(tx => tx.TransactionDate)
            .ThenByDescending(tx => tx.Id)
            .First();

        // مراجعة كل فاتورة قائمة ما لم يعتمد العميل أو يصدر أمر معتمد.
        // لا يشترط وجود مقعد أو حالة مراجعة لبدء ظهور العمل.
        var included = invoices
            .Where(tx => !approvedInvoices.Contains(tx.Id) && !clientApproved.Contains(tx.Id))
            .ToList();
        var missing = new Dictionary<int, (int Design, int Execution)>();
        if (included.Count > 0)
        {
            try
            {
                missing = await MissingImagesAsync(db, included.Select(i => i.Id).ToList());
            }
            catch
            {
                ctx.ImagesUnavailable = true;
            }
        }
        if (ctx.ImagesUnavailable)
            AddSourceUnavailable(view, "صور أمر التشغيل",
                new[] { SystemTaskScope.Mine, SystemTaskScope.Team, SystemTaskScope.Branch,
                    SystemTaskScope.FactoryFollowUp, SystemTaskScope.All });

        string ImageDetail(int count, string label)
            => ctx.ImagesUnavailable
                ? "تعذر التحقق من الصور المطلوبة الآن"
                : count > 0 ? $"{label}: {count}" : "الصور المطلوبة مكتملة";
        string WithReviewWarning(string detail)
            => ctx.ReviewStatesUnavailable
                ? detail + " — تعذر التحقق من حالة المراجعة الآن" : detail;

        // مقعد تنفيذ واحد لكل عميل لديه عمل مفتوح، حتى لو لم تبدأ
        // المراجعة أو لم يوجد مهندس تصميم. الفاتورة المفتوحة الأصلح
        // هي وجهة الإسناد، والموعد هو أقرب موعد عمل للعميل.
        foreach (var partyGroup in included.GroupBy(tx => tx.PartyId))
        {
            ctx.Seats.TryGetValue(partyGroup.Key, out var seat);
            if (SeatIsValid(ctx, seat.Execution, SystemRoles.ExecutionEngineer)) continue;
            var chosen = BestInvoice(partyGroup);
            var client = ClientName(ctx, partyGroup.Key);
            var earliest = partyGroup.Select(RealDue).Where(d => d.HasValue)
                .Select(d => d!.Value).DefaultIfEmpty().Min();
            var detail = seat.Execution.HasValue
                ? "مقعد مهندس التنفيذ مسجل لموظف غير صالح أو غير نشط ويحتاج إعادة تعيين"
                : "لا مهندس تنفيذ مسندًا لهذا العميل بعد";
            if (partyGroup.Count() > 1)
                detail += $" — لدى العميل {partyGroup.Count()} فواتير بيع مفتوحة";
            if (ctx.SeatsUnavailable)
                detail += " — تعذر التحقق من المقعد الحالي الآن";
            ctx.ExecutionAssignmentPartyIds.Add(partyGroup.Key);
            Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                "تعيين مهندس تنفيذ للعميل", client, WithReviewWarning(detail),
                earliest == default ? null : earliest,
                $"/customers/{partyGroup.Key}/job-spec?invoice={chosen.Id}&assign=execution",
                chosen.BranchId, roleKey: SystemRoles.FactoryManager,
                area: "factory", followUpKey: $"job-order-party:{partyGroup.Key}:execution-assignment",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                roleInTask: "مدير المصنع", approval: true,
                referenceLabel: $"فاتورة {chosen.Id}", searchReference: chosen.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: chosen.TransactionDate);
        }

        // مقعد التصميم واحد لكل عميل عند وجود مراجعة/متابعة أو صور 3D
        // ناقصة. لا ننتظر اكتمال مقعد التنفيذ.
        foreach (var partyGroup in included.GroupBy(tx => tx.PartyId))
        {
            ctx.Seats.TryGetValue(partyGroup.Key, out var seat);
            if (SeatIsValid(ctx, seat.Design, SystemRoles.DesignEngineer)) continue;
            var missingDesign = partyGroup.Sum(tx =>
                missing.TryGetValue(tx.Id, out var m) ? m.Design : 0);
            var hasReviewWork = partyGroup.Any(tx => states.ContainsKey(tx.Id));
            if (!hasReviewWork && missingDesign == 0 && !ctx.ImagesUnavailable) continue;
            var chosen = BestInvoice(partyGroup);
            var detail = seat.Design.HasValue
                ? "مقعد مهندس التصميم مسجل لموظف غير صالح أو غير نشط ويحتاج إعادة تعيين"
                : "لا مهندس تصميم مسندًا لهذا العميل بعد";
            detail += ctx.ImagesUnavailable
                ? " — تعذر التحقق من صور 3D الآن"
                : missingDesign > 0 ? $" — صور 3D ناقصة: {missingDesign}" : "";
            ctx.DesignAssignmentPartyIds.Add(partyGroup.Key);
            Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                "تعيين مهندس تصميم للعميل", ClientName(ctx, partyGroup.Key),
                WithReviewWarning(detail), RealDue(chosen),
                $"/customers/{partyGroup.Key}/job-spec?invoice={chosen.Id}&assign=design",
                chosen.BranchId, roleKey: SystemRoles.FactoryManager,
                area: "factory", followUpKey: $"job-order-party:{partyGroup.Key}:design-assignment",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                roleInTask: "مدير المصنع", approval: true,
                referenceLabel: $"فاتورة {chosen.Id}", searchReference: chosen.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: chosen.TransactionDate);
        }

        foreach (var tx in invoices.Where(tx =>
                     clientApproved.Contains(tx.Id) && !approvedInvoices.Contains(tx.Id)))
        {
            ctx.Seats.TryGetValue(tx.PartyId, out var seat);
            var designSeat = SeatIsValid(ctx, seat.Design, SystemRoles.DesignEngineer)
                ? seat.Design : null;
            var salesId = tx.EmpId
                ?? (ctx.UsersByName.TryGetValue(tx.CreatedBy ?? "", out var creator)
                    ? creator.EmployeeId : null);
            if (salesId is int sid
                && (!ctx.Employees.TryGetValue(sid, out var salesEmployee)
                    || !IsWorkingEmployee(salesEmployee)))
                salesId = null;
            var people = new[] { salesId, designSeat }
                .Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();
            Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                "إنشاء أمر تنفيذ بعد موافقة العميل", ClientName(ctx, tx.PartyId),
                "وافق العميل ولم يصدر أمر تنفيذ معتمد بعد",
                RealDue(tx), $"/sales/invoices/{tx.Id}/job-order", tx.BranchId,
                employeeIds: people,
                audienceRoleKeys: people.Count == 0
                    ? new[] { SystemRoles.Sales, SystemRoles.SalesManager } : null,
                area: "factory", followUpKey: $"job-order:{tx.Id}:execution-order-creation",
                escalationEmployeeIds: people.Count > 0
                    ? people : RoleEmployeeIds(ctx, SystemRoles.SalesManager, SystemRoles.Sales),
                roleInTask: "المبيعات ومهندس التصميم", approval: true,
                referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
        }

        foreach (var tx in included)
        {
            var hasState = states.TryGetValue(tx.Id, out var state);
            ctx.Seats.TryGetValue(tx.PartyId, out var seat);
            var phase = hasState ? state.Phase : JobOrderReviewService.PhaseReviewing;
            var client = ClientName(ctx, tx.PartyId);
            var due = RealDue(tx);
            var route = $"/customers/{tx.PartyId}/job-spec?invoice={tx.Id}";
            missing.TryGetValue(tx.Id, out var miss);
            var executionSeat = SeatIsValid(ctx, seat.Execution, SystemRoles.ExecutionEngineer)
                ? seat.Execution : null;
            var designSeat = SeatIsValid(ctx, seat.Design, SystemRoles.DesignEngineer)
                ? seat.Design : null;

            if (phase != JobOrderReviewService.PhaseReviewing
                && executionSeat != null && (miss.Execution > 0 || ctx.ImagesUnavailable))
                Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                    "استكمال صور التنفيذ المطلوبة", client,
                    WithReviewWarning(ImageDetail(miss.Execution, "صور مطلوبة ناقصة للتنفيذ")),
                    due, route, tx.BranchId, employeeId: executionSeat,
                    area: "factory", followUpKey: $"job-order:{tx.Id}:execution-images",
                    escalationEmployeeIds: new[] { executionSeat.Value },
                    roleInTask: "مهندس التنفيذ",
                    referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                    dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
            if (phase != JobOrderReviewService.PhaseReviewing
                && designSeat != null && (miss.Design > 0 || ctx.ImagesUnavailable))
                Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                    "استكمال صورة 3D للمنتجات", client,
                    WithReviewWarning(ImageDetail(miss.Design, "صور 3D ناقصة")),
                    due, route, tx.BranchId, employeeId: designSeat,
                    area: "factory", followUpKey: $"job-order:{tx.Id}:design-images",
                    escalationEmployeeIds: new[] { designSeat.Value },
                    roleInTask: "مهندس التصميم",
                    referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                    dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);

            if (phase == JobOrderReviewService.PhaseReviewing)
            {
                if (executionSeat != null)
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "مراجعة أمر التشغيل وإنهاؤها", client,
                        WithReviewWarning(ImageDetail(miss.Execution, "صور مطلوبة ناقصة للتنفيذ")),
                        due, route, tx.BranchId, employeeId: executionSeat,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:execution-review",
                        escalationEmployeeIds: new[] { executionSeat.Value },
                        roleInTask: "مهندس التنفيذ",
                        referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                        dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
                if (designSeat != null && (miss.Design > 0 || ctx.ImagesUnavailable))
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "استكمال صورة 3D للمنتجات", client,
                        WithReviewWarning(ImageDetail(miss.Design, "صور 3D ناقصة")),
                        due, route, tx.BranchId, employeeId: designSeat,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:design-images",
                        escalationEmployeeIds: new[] { designSeat.Value },
                        roleInTask: "مهندس التصميم",
                        referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                        dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
            }
            else if (phase == JobOrderReviewService.PhaseWaiting)
            {
                var anyOpen = false;
                if (string.IsNullOrWhiteSpace(state.FactoryClose))
                {
                    anyOpen = true;
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "اعتماد مراجعة أمر التشغيل", client, "بانتظار إغلاق دور مدير المصنع",
                        due, route, tx.BranchId, roleKey: SystemRoles.FactoryManager,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:factory-close",
                        escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                        roleInTask: "مدير المصنع", approval: true,
                        referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                        dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
                }
                if (string.IsNullOrWhiteSpace(state.ProductionClose))
                {
                    anyOpen = true;
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "اعتماد مراجعة أمر التشغيل", client, "بانتظار إغلاق دور مدير الإنتاج",
                        due, route, tx.BranchId, roleKey: SystemRoles.ProductionManager,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:production-close",
                        escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.ProductionManager),
                        roleInTask: "مدير الإنتاج", approval: true,
                        referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                        dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
                }
                if (!anyOpen)
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "حسم حالة مراجعة أمر تشغيل عالقة", client,
                        "أغلق المديران دوريهما ولم تنتقل المراجعة إلى متابعة العميل",
                        due, route, tx.BranchId, roleKey: SystemRoles.Admin,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:stuck-waiting",
                        escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.Admin),
                        roleInTask: "مدير النظام", approval: true,
                        referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                        dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
            }
            else if (phase == JobOrderReviewService.PhaseFollowUp)
            {
                var salesId = tx.EmpId
                    ?? (ctx.UsersByName.TryGetValue(tx.CreatedBy ?? "", out var creator)
                        ? creator.EmployeeId : null);
                if (salesId is int sid
                    && (!ctx.Employees.TryGetValue(sid, out var salesEmployee)
                        || !IsWorkingEmployee(salesEmployee)))
                    salesId = null;
                var people = new[] { designSeat, salesId }
                    .Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();
                Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                    "متابعة موافقة العميل على أمر التشغيل", client,
                    "تسجيل موافقة العميل أو طلب تعديله",
                    due, $"/customers/{tx.PartyId}/job-spec?invoice={tx.Id}", tx.BranchId, employeeIds: people,
                    roleKey: people.Count == 0 ? SystemRoles.Sales : null,
                    audienceRoleKeys: people.Count == 0
                        ? new[] { SystemRoles.Sales, SystemRoles.SalesManager } : null,
                    area: "factory", followUpKey: $"job-order:{tx.Id}:client-follow-up",
                    escalationEmployeeIds: people.Count > 0
                        ? people : RoleEmployeeIds(ctx, SystemRoles.SalesManager, SystemRoles.Sales),
                    roleInTask: "مهندس التصميم والمبيعات",
                    referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                    dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
            }
            else
            {
                Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                    "حسم حالة مراجعة أمر تشغيل غير معروفة", client,
                    "حالة المراجعة المسجلة غير معروفة وتحتاج حسم مدير النظام",
                    due, route, tx.BranchId, roleKey: SystemRoles.Admin,
                    area: "factory", followUpKey: $"job-order:{tx.Id}:unknown-phase",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.Admin),
                    roleInTask: "مدير النظام", approval: true,
                    referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                    dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
            }
        }
    }

    private async Task<Dictionary<int, (int Design, int Execution)>> MissingImagesAsync(
        db24804Context db, List<int> invoiceIds)
    {
        var result = new Dictionary<int, (int, int)>();
        if (!await TableExistsAsync(db, "JobOrderImages"))
            throw new InvalidOperationException("JobOrderImages unavailable");

        var details = new List<(int DetailId, int TransactionId, int ProductId)>();
        foreach (var chunk in invoiceIds.Chunk(500))
        {
            var rows = await db.TransactionDetails.AsNoTracking()
                .Where(d => chunk.Contains(d.TransactionId))
                .Select(d => new { d.DetailId, d.TransactionId, d.ProductId })
                .ToListAsync();
            details.AddRange(rows.Select(r => (r.DetailId, r.TransactionId, r.ProductId)));
        }
        if (details.Count == 0) return result;

        var productIds = details.Select(d => d.ProductId).Distinct().ToList();
        var components = new List<(int ComponentId, int ProductId, int? LinkedProductId)>();
        foreach (var chunk in productIds.Chunk(500))
        {
            var rows = await db.ProductComponents.AsNoTracking()
                .Where(c => chunk.Contains(c.ProductId) && c.Quantity > 0)
                .Select(c => new { c.ComponentId, c.ProductId, c.LinkedProductId })
                .ToListAsync();
            components.AddRange(rows.Select(r => (r.ComponentId, r.ProductId, r.LinkedProductId)));
        }

        // الخامات والمكونات غير النشطة ليست قطعًا تُرسم. أعمدة النشاط
        // قد لا توجد في كل بيئة، فتُقرأ خامًا عند وجودها فقط.
        if (components.Count > 0)
        {
            var excluded = new HashSet<int>();
            if (await ColumnExistsAsync(db, "ProductComponents", "ComponentKind"))
                await RawInChunksAsync(db, components.Select(c => c.ComponentId).Distinct().ToList(),
                    ids => "SELECT ComponentID FROM dbo.ProductComponents " +
                           "WHERE ComponentKind = 'Material' AND ComponentID IN (" + ids + ")",
                    r => excluded.Add(r.GetInt32(0)));
            if (await ColumnExistsAsync(db, "ProductComponents", "IsActive"))
                await RawInChunksAsync(db, components.Select(c => c.ComponentId).Distinct().ToList(),
                    ids => "SELECT ComponentID FROM dbo.ProductComponents " +
                           "WHERE ISNULL(IsActive, 1) = 0 AND ComponentID IN (" + ids + ")",
                    r => excluded.Add(r.GetInt32(0)));
            if (await ColumnExistsAsync(db, "Products", "IsActive"))
            {
                var inactiveProducts = new HashSet<int>();
                var allProductIds = productIds
                    .Concat(components.Where(c => c.LinkedProductId.HasValue)
                        .Select(c => c.LinkedProductId!.Value))
                    .Distinct().ToList();
                await RawInChunksAsync(db, allProductIds,
                    ids => "SELECT ProductID FROM dbo.Products " +
                           "WHERE ISNULL(IsActive, 1) = 0 AND ProductID IN (" + ids + ")",
                    r => inactiveProducts.Add(r.GetInt32(0)));
                details = details.Where(d => !inactiveProducts.Contains(d.ProductId)).ToList();
                components = components.Where(c =>
                    !inactiveProducts.Contains(c.ProductId)
                    && !(c.LinkedProductId.HasValue
                         && inactiveProducts.Contains(c.LinkedProductId.Value))).ToList();
            }
            components = components.Where(c => !excluded.Contains(c.ComponentId)).ToList();
        }
        var componentsByProduct = components.GroupBy(c => c.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(c => c.ComponentId).Distinct().ToList());

        var ready = new HashSet<string>();
        await RawInChunksAsync(db, invoiceIds,
            ids => "SELECT TransactionId, DetailId, ComponentId, ImageKind, Status " +
                   "FROM dbo.JobOrderImages WHERE Status <> 'Superseded' " +
                   "AND TransactionId IN (" + ids + ")",
            r =>
            {
                var status = r.IsDBNull(4) ? "" : r.GetString(4);
                if (status is not ("Ready" or "Approved" or "NotApplicable" or "ExceptionApproved"))
                    return;
                var kind = JobOrderEngineerTaskService.NormalizeKind(
                    r.IsDBNull(3) ? "" : r.GetString(3));
                ready.Add($"{r.GetInt32(0)}|{r.GetInt32(1)}|" +
                          $"{(r.IsDBNull(2) ? "" : r.GetInt32(2).ToString())}|{kind}");
            });

        foreach (var d in details)
        {
            var (design, execution) = result.GetValueOrDefault(d.TransactionId);
            if (!ready.Contains($"{d.TransactionId}|{d.DetailId}||{JobOrderEngineerTaskService.Model3D}"))
                design++;
            var pieces = componentsByProduct.GetValueOrDefault(d.ProductId);
            if (pieces is { Count: > 0 })
            {
                foreach (var piece in pieces)
                    foreach (var kind in new[] { JobOrderEngineerTaskService.Drawing, JobOrderEngineerTaskService.Manufacturing })
                        if (!ready.Contains($"{d.TransactionId}|{d.DetailId}|{piece}|{kind}"))
                            execution++;
            }
            else
            {
                foreach (var kind in new[] { JobOrderEngineerTaskService.Drawing, JobOrderEngineerTaskService.Manufacturing })
                    if (!ready.Contains($"{d.TransactionId}|{d.DetailId}||{kind}"))
                        execution++;
            }
            result[d.TransactionId] = (design, execution);
        }
        return result;
    }

    private static int StagePenaltyDays(StageRow stage)
        => (stage.Penalty1At.HasValue ? 1 : 0)
           + (stage.Penalty2At.HasValue ? 2 : 0)
           + (stage.Penalty4At.HasValue ? 4 : 0);

    private static string StageFollowUpDetail(StageRow stage, string baseDetail)
    {
        var parts = new List<string> { baseDetail };
        if (stage.PlannedEnd.HasValue)
        {
            var late = (DateTime.Today - stage.PlannedEnd.Value.Date).Days;
            if (late > 0) parts.Add($"متأخرة {late} يوم عن الموعد المخطط");
            else if (late == 0) parts.Add("تنتهي اليوم");
        }
        if (stage.WorkerUserId == null) parts.Add("بلا مسؤول مرحلة");
        if (stage.QualityUserId == null) parts.Add("بلا مسؤول جودة");
        var penaltyDays = StagePenaltyDays(stage);
        if (penaltyDays > 0) parts.Add($"ترتب على التأخير جزاء {penaltyDays} يوم");
        return string.Join(" — ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static List<int> RoleEmployeeIds(Viewer ctx, params string[] roles)
        => roles.SelectMany(role => ctx.RoleHolders.TryGetValue(NormalizeRole(role), out var holders)
                ? holders.Where(h => h.EmployeeId is > 0).Select(h => h.EmployeeId!.Value)
                : Enumerable.Empty<int>())
            .Distinct().ToList();

    // ---- مراحل الإنتاج والصيانة واعتماداتها والتعذر وتعديل التاريخ ----

    private async Task StageTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var plans = await EnsureSavedPlansAsync(db, ctx);
        if (plans.Count == 0) return;
        var stages = await EnsureStagesForPlansAsync(db, ctx,
            plans.Select(p => p.PlanId));
        var stageById = stages.GroupBy(s => s.StageId)
            .ToDictionary(g => g.Key, g => g.First());
        var today = DateTime.Today;

        var maintenanceIds = plans.Where(p => p.MaintenanceId.HasValue)
            .Select(p => p.MaintenanceId!.Value).Distinct().ToList();
        await EnsureMaintenanceByIdsAsync(db, ctx, maintenanceIds);
        var maintenanceItems = maintenanceIds
            .Where(id => ctx.MaintenanceById.ContainsKey(id))
            .ToDictionary(id => id, id => ctx.MaintenanceById[id]);
        await EnsureTransactionsAsync(db, ctx,
            maintenanceItems.Values.Select(m => m.TransactionId));

        var planInfo = new Dictionary<int, (string Client, int? BranchId, string Route,
            bool Maintenance, int? PartyId, int? InvoiceId, bool Stuck)>();
        foreach (var plan in plans)
        {
            var maintenance = plan.PlanKind == MaintenanceStagePlanService.KindMaintenance;
            if (maintenance)
            {
                if (plan.MaintenanceId is not int mid
                    || !maintenanceItems.TryGetValue(mid, out var item)
                    || item.IsVoided || item.Status == DeliveryMaintenanceStatuses.Cancelled)
                {
                    planInfo[plan.PlanId] = ("صيانة", null,
                        $"/factory/maintenance-plans/{plan.PlanId}", true, null, null, true);
                    continue;
                }
                var tx = ctx.Transactions.GetValueOrDefault(item.TransactionId);
                var partyId = item.PartyId ?? tx?.PartyId;
                planInfo[plan.PlanId] = (
                    partyId is int pid ? ClientName(ctx, pid) : "صيانة",
                    tx?.BranchId, $"/factory/maintenance-plans/{plan.PlanId}",
                    true, partyId, tx?.Id, false);
            }
            else if (ctx.Orders.TryGetValue(plan.ExecutionOrderId, out var order))
            {
                var tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
                planInfo[plan.PlanId] = (
                    tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                    tx?.BranchId, $"/factory/production-plans/{plan.ExecutionOrderId}",
                    false, tx?.PartyId, tx?.Id, false);
            }
            else
            {
                // خطة محفوظة لأمر ملغي/مسلم/مفقود لا تصنع عمل مرحلة،
                // لكنها تظهر إداريًا مرة واحدة بدل الاختفاء الصامت.
                planInfo[plan.PlanId] = ("عميل", null,
                    $"/factory/production-plans/{plan.ExecutionOrderId}",
                    false, null, null, true);
            }
        }

        foreach (var stuckPlan in plans.Where(p => planInfo[p.PlanId].Stuck))
        {
            var info = planInfo[stuckPlan.PlanId];
            Add(all, ctx, info.Maintenance ? "maintenance" : "stage",
                info.Maintenance ? "الصيانة" : "مراحل الإنتاج",
                "حسم خطة إنتاج عالقة", info.Client,
                "الخطة محفوظة لكن أمرها أو صيانتها غير قائم أو ملغي أو مسلم",
                null, info.Route, info.BranchId, roleKey: SystemRoles.Admin,
                area: "factory", followUpKey: $"plan:{stuckPlan.PlanId}:stuck",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.Admin),
                roleInTask: "مدير النظام", approval: true,
                referenceLabel: $"خطة {stuckPlan.PlanId}",
                searchReference: stuckPlan.PlanId.ToString());
        }

        foreach (var stage in stages)
        {
            if (!planInfo.TryGetValue(stage.PlanId, out var info) || info.Stuck) continue;
            var source = info.Maintenance ? "صيانة" : "مراحل الإنتاج";
            var sourceKey = info.Maintenance ? "maintenance" : "stage";
            var knownStatus = stage.Status is "Pending" or "Started" or "Done" or "Approved";
            if (!knownStatus && !stage.ActualEnd.HasValue)
            {
                Add(all, ctx, sourceKey, source,
                    $"حسم حالة مرحلة {stage.StageName} غير المعروفة", info.Client,
                    "حالة المرحلة المسجلة غير معروفة وتحتاج حسم مدير النظام",
                    stage.PlannedEnd, info.Route, info.BranchId,
                    roleKey: SystemRoles.Admin, area: "factory",
                    followUpKey: $"stage:{stage.StageId}:unknown-status",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.Admin),
                    roleInTask: "مدير النظام", approval: true,
                    referenceLabel: $"مرحلة {stage.StageId}",
                    searchReference: stage.StageId.ToString());
                continue;
            }

            if (!ProductionStageStatusRules.IsDone(stage.Status, stage.ActualEnd))
            {
                var actionable = ProductionStageStatusRules.StartedRecorded(stage.Status, stage.ActualStart)
                    || (stage.PlannedStart.HasValue && stage.PlannedStart.Value.Date <= today.AddDays(7));
                var followUp = (stage.PlannedEnd.HasValue && stage.PlannedEnd.Value.Date <= today)
                    || stage.WorkerUserId == null || stage.QualityUserId == null
                    || StagePenaltyDays(stage) > 0;
                if (!actionable && !followUp) continue;
                var started = ProductionStageStatusRules.StartedRecorded(stage.Status, stage.ActualStart);
                var workerEmployeeId = EmployeeOfUser(ctx, stage.WorkerUserId);
                if (workerEmployeeId is int wid
                    && (!ctx.Employees.TryGetValue(wid, out var worker) || !IsWorkingEmployee(worker)))
                    workerEmployeeId = null;
                var planned = stage.PlannedStart.HasValue
                    ? $"الموعد المخطط: {stage.PlannedStart.Value:yyyy/MM/dd} إلى {stage.PlannedEnd:yyyy/MM/dd}"
                    : "بلا مواعيد مخططة";
                Add(all, ctx, sourceKey, source,
                    started ? $"إنهاء مرحلة {stage.StageName}" : $"بدء مرحلة {stage.StageName}",
                    info.Client, StageFollowUpDetail(stage, planned),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    userId: workerEmployeeId.HasValue ? stage.WorkerUserId : null,
                    employeeId: workerEmployeeId,
                    audienceRoleKeys: workerEmployeeId == null
                        ? new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager } : null,
                    displayEmployeeName: workerEmployeeId == null ? "غير مسندة بعد" : null,
                    escalationEmployeeIds: workerEmployeeId is int workerId
                        ? new[] { workerId }
                        : RoleEmployeeIds(ctx, SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                    area: "factory", followUpKey: $"stage:{stage.StageId}:work",
                    roleInTask: workerEmployeeId == null
                        ? "مدير الإنتاج / مدير المصنع — تعيين مسؤول" : "مسؤول المرحلة",
                    approval: workerEmployeeId == null,
                    unassignedLabel: stage.WorkerName,
                    referenceLabel: $"مرحلة {stage.StageId}",
                    searchReference: stage.StageId.ToString());

                var qualityEmployeeId = EmployeeOfUser(ctx, stage.QualityUserId);
                if (qualityEmployeeId is int qid
                    && (!ctx.Employees.TryGetValue(qid, out var quality) || !IsWorkingEmployee(quality)))
                    qualityEmployeeId = null;
                if (qualityEmployeeId == null && (actionable || followUp))
                    Add(all, ctx, sourceKey, source,
                        $"تعيين مسؤول جودة لمرحلة {stage.StageName}", info.Client,
                        StageFollowUpDetail(stage, planned),
                        stage.PlannedEnd, info.Route, info.BranchId,
                        audienceRoleKeys: new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager },
                        displayEmployeeName: "غير مسندة بعد",
                        escalationEmployeeIds: RoleEmployeeIds(ctx,
                            SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                        area: "factory", followUpKey: $"stage:{stage.StageId}:quality-assignment",
                        roleInTask: "مدير الإنتاج / مدير المصنع", approval: true,
                        referenceLabel: $"مرحلة {stage.StageId}",
                        searchReference: stage.StageId.ToString());
                continue;
            }

            if (stage.QualityStatus != "Approved")
            {
                var qualityEmployeeId = EmployeeOfUser(ctx, stage.QualityUserId);
                if (qualityEmployeeId is int qid
                    && (!ctx.Employees.TryGetValue(qid, out var quality) || !IsWorkingEmployee(quality)))
                    qualityEmployeeId = null;
                Add(all, ctx, sourceKey, source,
                    $"اعتماد جودة مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد الجودة"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    userId: qualityEmployeeId.HasValue ? stage.QualityUserId : null,
                    employeeId: qualityEmployeeId,
                    audienceRoleKeys: qualityEmployeeId == null
                        ? new[] { SystemRoles.ProductionOfficer, SystemRoles.ProductionManager } : null,
                    roleInTask: "مسؤول الجودة", approval: true,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:quality-approval",
                    escalationEmployeeIds: qualityEmployeeId is int qualityId
                        ? new[] { qualityId }
                        : RoleEmployeeIds(ctx, SystemRoles.ProductionOfficer, SystemRoles.ProductionManager),
                    substituteRoleKey: SystemRoles.ProductionOfficer,
                    unassignedLabel: stage.QualityUserName,
                    referenceLabel: $"مرحلة {stage.StageId}",
                    searchReference: stage.StageId.ToString());
            }
            if (!stage.ProductionApprovedAt.HasValue)
                Add(all, ctx, sourceKey, source,
                    $"اعتماد مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مدير الإنتاج"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    roleKey: SystemRoles.ProductionManager,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:production-approval",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.ProductionManager),
                    roleInTask: "مدير الإنتاج", approval: true,
                    referenceLabel: $"مرحلة {stage.StageId}",
                    searchReference: stage.StageId.ToString());
            if (!stage.FactoryApprovedAt.HasValue)
                Add(all, ctx, sourceKey, source,
                    $"اعتماد مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مدير المصنع"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    roleKey: SystemRoles.FactoryManager,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:factory-approval",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                    roleInTask: "مدير المصنع", approval: true,
                    referenceLabel: $"مرحلة {stage.StageId}",
                    searchReference: stage.StageId.ToString());
            if (!info.Maintenance && !stage.ExecutionApprovedAt.HasValue)
            {
                int? seat = info.PartyId is int pid && ctx.Seats.TryGetValue(pid, out var s)
                    && SeatIsValid(ctx, s.Execution, SystemRoles.ExecutionEngineer)
                    ? s.Execution : null;
                if (seat != null)
                    Add(all, ctx, sourceKey, source,
                        $"اعتماد مرحلة {stage.StageName}", info.Client,
                        StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مهندس التنفيذ المسند"),
                        stage.PlannedEnd, info.Route, info.BranchId, employeeId: seat,
                        area: "factory", followUpKey: $"stage:{stage.StageId}:execution-approval",
                        escalationEmployeeIds: new[] { seat.Value },
                        roleInTask: "مهندس التنفيذ", approval: true,
                        referenceLabel: $"مرحلة {stage.StageId}",
                        searchReference: stage.StageId.ToString());
                else if (info.PartyId is int partyId)
                {
                    // مهمة الإسناد العامة للعميل موجودة أصلًا من مصدر
                    // أمر التشغيل؛ لا نكررها لكل مرحلة. نسجل الحاجة هنا
                    // فقط إن لم يكن للعميل فاتورة مفتوحة صنعت المهمة.
                    if (!ctx.ExecutionAssignmentPartyIds.Contains(partyId))
                    {
                        ctx.ExecutionAssignmentPartyIds.Add(partyId);
                        Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                            "تعيين مهندس تنفيذ للعميل", info.Client,
                            StageFollowUpDetail(stage,
                                $"مرحلة {stage.StageName} انتهت ولا مهندس تنفيذ مسندًا للعميل"),
                            stage.PlannedEnd,
                            info.InvoiceId is int assignInvoiceId
                                ? $"/customers/{partyId}/job-spec?invoice={assignInvoiceId}&assign=execution"
                                : info.Route,
                            info.BranchId, roleKey: SystemRoles.FactoryManager,
                            area: "factory",
                            followUpKey: $"job-order-party:{partyId}:execution-assignment",
                            escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                            roleInTask: "مدير المصنع", approval: true,
                            referenceLabel: info.InvoiceId is int inv ? $"فاتورة {inv}" : $"مرحلة {stage.StageId}",
                            searchReference: (info.InvoiceId ?? stage.StageId).ToString());
                    }
                }
            }
        }

        var stageIds = stageById.Keys.ToList();
        var excuses = new List<(int ExcuseId, int StageId, string Note)>();
        foreach (var chunk in stageIds.Chunk(500))
        {
            var rows = await db.ProductionExcuses.AsNoTracking()
                .Where(e => e.Status == "Pending" && chunk.Contains(e.StageId))
                .Select(e => new { e.ExcuseId, e.StageId, e.Note })
                .ToListAsync();
            excuses.AddRange(rows.Select(r => (r.ExcuseId, r.StageId, r.Note)));
        }
        foreach (var excuse in excuses)
        {
            if (!stageById.TryGetValue(excuse.StageId, out var stage)
                || !planInfo.TryGetValue(stage.PlanId, out var info) || info.Stuck) continue;
            Add(all, ctx, "stage", "مراحل الإنتاج",
                $"طلب تعذر في مرحلة {stage.StageName}", info.Client,
                StageFollowUpDetail(stage, string.IsNullOrWhiteSpace(excuse.Note)
                    ? "طلب تعذر بانتظار قرار مدير الإنتاج" : ShortText(excuse.Note)),
                stage.PlannedEnd, info.Route, info.BranchId,
                roleKey: SystemRoles.ProductionManager,
                area: "factory", followUpKey: $"stage:{stage.StageId}:excuse:{excuse.ExcuseId}",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.ProductionManager),
                roleInTask: "مدير الإنتاج", approval: true,
                referenceLabel: $"طلب تعذر {excuse.ExcuseId}",
                searchReference: excuse.ExcuseId.ToString());
        }

        var dateRequests = new List<(int RequestId, int StageId, DateTime NewStart,
            DateTime NewEnd, string Reason)>();
        foreach (var chunk in stageIds.Chunk(500))
        {
            var rows = await db.ProductionStageDateRequests.AsNoTracking()
                .Where(r => r.Status == "Pending" && chunk.Contains(r.StageId))
                .Select(r => new { r.RequestId, r.StageId, r.NewStart, r.NewEnd, r.Reason })
                .ToListAsync();
            dateRequests.AddRange(rows.Select(r =>
                (r.RequestId, r.StageId, r.NewStart, r.NewEnd, r.Reason)));
        }
        foreach (var req in dateRequests)
        {
            if (!stageById.TryGetValue(req.StageId, out var stage)
                || !planInfo.TryGetValue(stage.PlanId, out var info) || info.Stuck) continue;
            Add(all, ctx, "stage", "مراحل الإنتاج",
                $"طلب تعديل تاريخ مرحلة {stage.StageName}", info.Client,
                $"المطلوب: {req.NewStart:yyyy/MM/dd} إلى {req.NewEnd:yyyy/MM/dd} — {ShortText(req.Reason)}",
                stage.PlannedEnd, info.Route, info.BranchId,
                roleKey: SystemRoles.Admin, area: "factory",
                followUpKey: $"stage:{stage.StageId}:date-request:{req.RequestId}",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.Admin),
                roleInTask: "مدير النظام", approval: true,
                referenceLabel: $"طلب تعديل تاريخ {req.RequestId}",
                searchReference: req.RequestId.ToString());
        }
    }

    // مراجعة النظير مستقلة تمامًا عن وجود خطة محفوظة.
    private Task PeerReviewTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        foreach (var order in ctx.Orders.Values.Where(o => o.PeerStatus == "Pending"))
        {
            var tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
            if (tx == null || tx.IsDelivered == true
                || tx.InvoiceStatus == InvoiceStatuses.Cancelled) continue;
            var reviewer = !string.IsNullOrWhiteSpace(order.PeerBy)
                && ctx.UsersByName.TryGetValue(order.PeerBy, out var u) ? u : null;
            if (reviewer?.EmployeeId is int rid
                && (!ctx.Employees.TryGetValue(rid, out var reviewerEmployee)
                    || !IsWorkingEmployee(reviewerEmployee)))
                reviewer = null;
            Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                reviewer == null ? "تعيين مراجع نظير لأمر التنفيذ" : "مراجعة أمر تنفيذ زميل",
                ClientName(ctx, tx.PartyId),
                reviewer == null
                    ? "مراجعة النظير معلقة ولا مراجع صالحًا مسندًا لها"
                    : "تأكيد أمر التنفيذ أو إعادته بالأخطاء",
                order.DueDate, $"/factory/production-plans/{order.Id}", tx.BranchId,
                userId: reviewer?.Id, employeeId: reviewer?.EmployeeId,
                roleKey: reviewer == null ? SystemRoles.FactoryManager : null,
                area: "factory", followUpKey: $"execution-order:{order.Id}:peer-review",
                escalationEmployeeIds: reviewer?.EmployeeId is int reviewerId
                    ? new[] { reviewerId }
                    : RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                roleInTask: reviewer == null ? "مدير المصنع" : "مهندس التنفيذ",
                approval: true, referenceLabel: $"أمر تنفيذ {order.Id}",
                searchReference: order.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
        }
        return Task.CompletedTask;
    }

    // ---- العينة ----

    private async Task SampleTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all, SystemTasksView view)
    {
        var orderIds = ctx.Orders.Keys.ToList();
        var batches = new List<(int BatchId, int ExecutionOrderId, DateTime SentAt,
            DateTime DueAt, string SentBy)>();
        foreach (var chunk in orderIds.Chunk(500))
        {
            var rows = await db.ProductionPlanSampleBatches.AsNoTracking()
                .Where(b => b.Status == "Pending" && chunk.Contains(b.ExecutionOrderId))
                .Select(b => new { b.BatchId, b.ExecutionOrderId, b.SentAt, b.DueAt, b.SentBy })
                .ToListAsync();
            batches.AddRange(rows.Select(r =>
                (r.BatchId, r.ExecutionOrderId, r.SentAt, r.DueAt, r.SentBy)));
        }
        // دفعة واحدة معلقة لكل أمر تنفيذ: الأحدث هي صاحبة القرار.
        var batchByOrder = batches.GroupBy(b => b.ExecutionOrderId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(b => b.SentAt)
                .ThenByDescending(b => b.BatchId).First());

        var sampleRows = new Dictionary<int, (string? Note, DateTime? Due, int? EmployeeId)>();
        if (!await ColumnExistsAsync(db, "ExecutionOrders", "SampleRequired"))
            AddSourceUnavailable(view, "عينة أمر التنفيذ",
                new[] { SystemTaskScope.Mine, SystemTaskScope.Team, SystemTaskScope.Branch,
                    SystemTaskScope.FactoryFollowUp, SystemTaskScope.All });
        else
        {
            var rows = new List<(int OrderId, string? Note, DateTime? Due, int? EmployeeId)>();
            await RawAsync(db,
                "SELECT ExecutionOrderId, SampleNote, SampleDueAt, SampleResponsibleEmployeeId " +
                "FROM dbo.ExecutionOrders WHERE SampleRequired = 1 AND SampleDeliveredAt IS NULL " +
                "AND Status NOT IN ('Cancelled','Delivered','Completed')",
                r => rows.Add((r.GetInt32(0),
                    r.IsDBNull(1) ? null : r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetDateTime(2),
                    r.IsDBNull(3) ? null : r.GetInt32(3))));
            foreach (var row in rows.Where(r => ctx.Orders.ContainsKey(r.OrderId)))
                sampleRows[row.OrderId] = (row.Note, row.Due, row.EmployeeId);
        }

        foreach (var orderId in sampleRows.Keys.Union(batchByOrder.Keys))
        {
            if (!ctx.Orders.TryGetValue(orderId, out var order)) continue;
            var tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
            if (tx == null || tx.IsDelivered == true
                || tx.InvoiceStatus == InvoiceStatuses.Cancelled) continue;
            var client = ClientName(ctx, tx.PartyId);

            if (batchByOrder.TryGetValue(orderId, out var batch))
            {
                var sender = ctx.UsersByName.TryGetValue(batch.SentBy ?? "", out var u) ? u : null;
                if (sender?.EmployeeId is int sid
                    && (!ctx.Employees.TryGetValue(sid, out var senderEmployee)
                        || !IsWorkingEmployee(senderEmployee)))
                    sender = null;
                Add(all, ctx, "sample", "العينة",
                    "متابعة اعتماد العينة لدى العميل", client,
                    (batch.DueAt.Date < DateTime.Today
                        ? $"متأخرة {(DateTime.Today - batch.DueAt.Date).Days} يوم — " : "")
                    + $"أُرسلت في {batch.SentAt:yyyy/MM/dd} وتنتظر قرار العميل",
                    batch.DueAt, $"/factory/production-plans/{orderId}", tx.BranchId,
                    userId: sender?.Id, employeeId: sender?.EmployeeId,
                    roleKey: sender == null ? SystemRoles.FactoryManager : null,
                    area: "factory", followUpKey: $"sample-order:{orderId}:client-decision",
                    escalationEmployeeIds: sender?.EmployeeId is int senderEmployeeId
                        ? new[] { senderEmployeeId }
                        : RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                    roleInTask: sender == null ? "مدير المصنع" : "مهندس التنفيذ",
                    referenceLabel: $"أمر تنفيذ {orderId}",
                    searchReference: orderId.ToString());
                continue;
            }

            var row = sampleRows[orderId];
            var responsible = row.EmployeeId;
            if (responsible is int rid
                && (!ctx.Employees.TryGetValue(rid, out var employee) || !IsWorkingEmployee(employee)))
                responsible = null;
            Add(all, ctx, "sample", "العينة",
                responsible == null ? "تعيين مسؤول عينة العميل" : "تجهيز عينة العميل وتسليمها",
                client,
                (row.Due.HasValue && row.Due.Value.Date < DateTime.Today
                    ? $"متأخرة {(DateTime.Today - row.Due.Value.Date).Days} يوم — " : "")
                + ShortText(row.Note ?? "عينة مطلوبة للعميل"),
                row.Due, $"/factory/production-plans/{orderId}", tx.BranchId,
                employeeId: responsible,
                roleKey: responsible == null ? SystemRoles.FactoryManager : null,
                area: "factory", followUpKey: $"sample-order:{orderId}:prepare",
                escalationEmployeeIds: responsible is int sampleEmployeeId
                    ? new[] { sampleEmployeeId }
                    : RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                roleInTask: responsible == null ? "مدير المصنع" : "مهندس التنفيذ",
                approval: responsible == null,
                referenceLabel: $"أمر تنفيذ {orderId}",
                searchReference: orderId.ToString());
        }
    }

    // ---- دعوات اجتماع الخطة ----

    private async Task PlanInvitationTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var attendees = (await db.ProductionPlanAttendees.AsNoTracking()
            .Where(a => a.Status == "Invited")
            .Select(a => new { a.MeetingId, a.UserId, a.EmployeeName })
            .ToListAsync())
            .Select(a => (a.MeetingId, a.UserId, a.EmployeeName)).ToList();
        if (attendees.Count == 0) return;
        var meetingIds = attendees.Select(a => a.MeetingId).Distinct().ToList();
        var meetings = new Dictionary<int, (int ExecutionOrderId, DateTime? MeetingAt)>();
        foreach (var chunk in meetingIds.Chunk(500))
        {
            var rows = await db.ProductionPlanMeetings.AsNoTracking()
                .Where(m => chunk.Contains(m.MeetingId))
                .Select(m => new { m.MeetingId, m.ExecutionOrderId, m.MeetingAt })
                .ToListAsync();
            foreach (var row in rows) meetings[row.MeetingId] = (row.ExecutionOrderId, row.MeetingAt);
        }
        var orderIds = meetings.Values.Select(m => m.ExecutionOrderId).Distinct().ToHashSet();
        var savedOrderIds = (await EnsureSavedPlansAsync(db, ctx))
            .Where(p => orderIds.Contains(p.ExecutionOrderId))
            .Select(p => p.ExecutionOrderId).ToHashSet();

        foreach (var attendee in attendees)
        {
            if (!meetings.TryGetValue(attendee.MeetingId, out var meeting)
                || !ctx.Orders.TryGetValue(meeting.ExecutionOrderId, out var order)
                || savedOrderIds.Contains(order.Id)) continue;
            var tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
            if (tx == null || tx.IsDelivered == true
                || tx.InvoiceStatus == InvoiceStatuses.Cancelled) continue;
            var employeeId = EmployeeOfUser(ctx, attendee.UserId);
            if (employeeId is int eid
                && (!ctx.Employees.TryGetValue(eid, out var employee) || !IsWorkingEmployee(employee)))
                employeeId = null;
            Add(all, ctx, "stage", "مراحل الإنتاج",
                employeeId == null ? "حسم دعوة خطة لمدعو غير صالح" : "دعوة اجتماع خطة الإنتاج",
                ClientName(ctx, tx.PartyId),
                employeeId == null
                    ? "الدعوة معلقة لمدعو غير نشط أو غير مربوط بموظف"
                    : "قبول الدعوة أو طلب تأجيلها قبل نزول المراحل",
                meeting.MeetingAt, $"/factory/production-plans/{order.Id}", tx.BranchId,
                userId: employeeId.HasValue ? attendee.UserId : null,
                employeeId: employeeId,
                audienceRoleKeys: employeeId == null
                    ? new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager } : null,
                area: "factory",
                followUpKey: $"plan-invitation:{attendee.MeetingId}:{attendee.UserId}",
                escalationEmployeeIds: employeeId is int inviteeId
                    ? new[] { inviteeId }
                    : RoleEmployeeIds(ctx, SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                roleInTask: employeeId == null ? "مدير الإنتاج / مدير المصنع" : "مدعو للاجتماع",
                approval: employeeId == null,
                unassignedLabel: attendee.EmployeeName,
                referenceLabel: $"أمر تنفيذ {order.Id}",
                searchReference: order.Id.ToString());
        }
    }


    private async Task PlanCreationTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var approvedOrders = ctx.Orders.Values.Where(o => o.Status == "Approved").ToList();
        if (approvedOrders.Count == 0) return;
        var orderIds = approvedOrders.Select(o => o.Id).ToList();
        var orderIdSet = orderIds.ToHashSet();
        var saved = (await EnsureSavedPlansAsync(db, ctx))
            .Where(p => orderIdSet.Contains(p.ExecutionOrderId)
                        && p.PlanKind != MaintenanceStagePlanService.KindMaintenance)
            .Select(p => p.ExecutionOrderId).ToHashSet();
        var draft = new HashSet<int>();
        foreach (var chunk in orderIds.Chunk(500))
            draft.UnionWith(await db.ProductionPlans.AsNoTracking()
                .Where(p => chunk.Contains(p.ExecutionOrderId)
                            && p.PlanKind != MaintenanceStagePlanService.KindMaintenance
                            && p.Status != "Saved")
                .Select(p => p.ExecutionOrderId).ToListAsync());
        var pendingInvitationOrders = new HashSet<int>();
        var meetings = new List<(int MeetingId, int ExecutionOrderId)>();
        foreach (var chunk in orderIds.Chunk(500))
        {
            var rows = await db.ProductionPlanMeetings.AsNoTracking()
                .Where(m => chunk.Contains(m.ExecutionOrderId))
                .Select(m => new { m.MeetingId, m.ExecutionOrderId }).ToListAsync();
            meetings.AddRange(rows.Select(r => (r.MeetingId, r.ExecutionOrderId)));
        }
        if (meetings.Count > 0)
        {
            var meetingIds = meetings.Select(m => m.MeetingId).Distinct().ToList();
            var invitedMeetingIds = new HashSet<int>();
            foreach (var chunk in meetingIds.Chunk(500))
                invitedMeetingIds.UnionWith(await db.ProductionPlanAttendees.AsNoTracking()
                    .Where(a => a.Status == "Invited" && chunk.Contains(a.MeetingId))
                    .Select(a => a.MeetingId).ToListAsync());
            pendingInvitationOrders = meetings
                .Where(m => invitedMeetingIds.Contains(m.MeetingId))
                .Select(m => m.ExecutionOrderId).ToHashSet();
        }

        foreach (var order in approvedOrders
                     .Where(o => !saved.Contains(o.Id) && !pendingInvitationOrders.Contains(o.Id)))
        {
            var tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
            if (tx == null || tx.IsDelivered == true
                || tx.InvoiceStatus == InvoiceStatuses.Cancelled) continue;
            ctx.Seats.TryGetValue(tx.PartyId, out var seat);
            var executionSeat = SeatIsValid(ctx, seat.Execution, SystemRoles.ExecutionEngineer)
                ? seat.Execution : null;
            var people = executionSeat.HasValue
                ? new List<int> { executionSeat.Value } : new List<int>();
            Add(all, ctx, "stage", "مراحل الإنتاج",
                draft.Contains(order.Id) ? "حفظ خطة إنتاج مسودة" : "إنشاء خطة الإنتاج وحفظها",
                ClientName(ctx, tx.PartyId),
                draft.Contains(order.Id)
                    ? "خطة الإنتاج مسودة ولم تُحفظ بعد"
                    : "أمر التنفيذ معتمد ولا خطة إنتاج محفوظة بعد",
                order.DueDate, $"/factory/production-plans/{order.Id}", tx.BranchId,
                employeeIds: people,
                audienceRoleKeys: new[]
                {
                    SystemRoles.ProductionManager, SystemRoles.FactoryManager
                },
                displayEmployeeName: people.Count == 0 ? "مدير الإنتاج / مدير المصنع" : null,
                area: "factory", followUpKey: $"plan-creation:{order.Id}",
                escalationEmployeeIds: people.Count > 0
                    ? people
                    : RoleEmployeeIds(ctx, SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                roleInTask: people.Count > 0
                    ? "مهندس التنفيذ" : "مدير الإنتاج / مدير المصنع",
                approval: true,
                referenceLabel: $"أمر تنفيذ {order.Id}",
                searchReference: order.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
        }
    }

    // ---- الشكاوى ----

    private async Task ComplaintTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var complaintQuery = db.Complaints.AsNoTracking()
            .Where(c => c.Status != ComplaintStatus.Resolved
                        && c.Status != ComplaintStatus.Rejected
                        && c.IsActive != false);
        // من لا يرى كل الشكاوى لا تظهر له في أي نطاق إلا المسندة
        // إليه أو التي أنشأها (قاعدة وجهة الشكوى نفسها)، فتُقيَّد في
        // SQL بدل تحميل كل الشكاوى المفتوحة ثم إسقاطها.
        if (!ComplaintPermissions.CanViewAll(ctx.Principal))
        {
            var me = ctx.EmployeeId;
            var username = ctx.Username.ToLowerInvariant();
            complaintQuery = complaintQuery.Where(c =>
                (me != null && c.AssignedTo == me)
                || (c.CreatedBy != null && c.CreatedBy.ToLower() == username));
        }
        var complaints = await complaintQuery
            .Select(c => new
            {
                c.ComplaintId, c.PartyId, c.Subject, c.Status, c.AssignedTo,
                c.EscalationDueAt, c.ComplaintDate, c.TransactionId, c.CreatedBy, c.Priority
            })
            .ToListAsync();
        await EnsureTransactionsAsync(db, ctx,
            complaints.Where(c => c.TransactionId.HasValue).Select(c => c.TransactionId!.Value));

        foreach (var c in complaints)
        {
            var escalated = c.Status == ComplaintStatus.Escalated;
            var assignee = c.AssignedTo;
            var assigneeInvalid = assignee is int aid
                && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
            if (assigneeInvalid) assignee = null;
            var tx = c.TransactionId is int txId
                ? ctx.Transactions.GetValueOrDefault(txId) : null;
            var detail = $"{ShortText(c.Subject)} — الحالة: {ComplaintStatus.ToText(c.Status).Trim(' ', '✅', '❌', '⚠', '️')}";
            if (assigneeInvalid) detail += " — المسند إليه غير نشط ويحتاج إعادة إسناد";
            Add(all, ctx, "complaint", "الشكاوى",
                escalated ? "شكوى مصعدة تحتاج معالجة" : "متابعة شكوى عميل",
                ClientName(ctx, c.PartyId), detail,
                c.EscalationDueAt ?? c.ComplaintDate?.AddDays(2),
                $"/complaints/{c.ComplaintId}", tx?.BranchId,
                employeeId: assignee,
                audienceRoleKeys: assignee == null
                    ? new[] { SystemRoles.Admin, SystemRoles.AccountManager,
                        SystemRoles.SalesManager, SystemRoles.GeneralManager } : null,
                displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                roleInTask: assignee == null ? "إسناد الشكوى" : "مسؤول الشكوى",
                approval: assignee == null || escalated,
                restriction: "complaint",
                followUpKey: $"complaint:{c.ComplaintId}",
                referenceLabel: $"شكوى {c.ComplaintId}",
                searchReference: c.ComplaintId.ToString(),
                priority: c.Priority switch
                {
                    1 => "Urgent", 2 => "High", 3 => "Medium", 4 => "Low", _ => null
                },
                destinationOwnerEmployeeId: assignee,
                destinationCreator: c.CreatedBy);
        }
    }

    // ---- الصيانة ----

    private async Task MaintenanceTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var open = new[]
        {
            DeliveryMaintenanceStatuses.Pending, DeliveryMaintenanceStatuses.InProgress,
            DeliveryMaintenanceStatuses.ReadyForRedelivery, DeliveryMaintenanceStatuses.Unrepairable
        };
        var items = await QueryMaintenanceAsync(db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => open.Contains(m.Status) && !m.IsVoided && m.ClientDeliveredAt == null));
        CacheMaintenance(ctx, items);
        await EnsureTransactionsAsync(db, ctx, items.Select(m => m.TransactionId));
        foreach (var m in items)
        {
            var tx = ctx.Transactions.GetValueOrDefault(m.TransactionId);
            var partyId = m.PartyId ?? tx?.PartyId;
            var title = m.Status switch
            {
                DeliveryMaintenanceStatuses.ReadyForRedelivery => "تسليم الصيانة الجاهزة للعميل",
                DeliveryMaintenanceStatuses.Unrepairable => "قرار صيانة لا تُصلح",
                DeliveryMaintenanceStatuses.InProgress => "إنهاء صيانة جارية",
                _ => "بدء صيانة مطلوبة"
            };
            var assignee = m.ResponsibleEmployeeId ?? m.HandledByEmployeeId;
            var assigneeInvalid = assignee is int aid
                && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
            if (assigneeInvalid) assignee = null;
            var assigneeCanOpen = assignee is int openId
                && EmployeeCanOpen(ctx, openId, "maintenance");
            var detail = ShortText(m.IssueDescription);
            if (assigneeInvalid) detail += " — المسند إليه غير نشط ويحتاج إعادة إسناد";
            else if (assignee.HasValue && !assigneeCanOpen)
                detail += " — المسند إليه لا يملك قدرة فتح شاشة الصيانة ويحتاج منحًا أو إعادة إسناد";
            var fallbackRoles = m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery
                ? new[] { SystemRoles.DeliveryOfficer, SystemRoles.ProductionManager }
                : new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager,
                    SystemRoles.ProductionOfficer };
            Add(all, ctx, "maintenance", "الصيانة", title,
                partyId is int pid ? ClientName(ctx, pid) : "عميل",
                detail, m.DueDate, $"/delivery-maintenance?maintenanceId={m.MaintenanceId}",
                tx?.BranchId, employeeId: assignee,
                audienceRoleKeys: assignee == null || !assigneeCanOpen ? fallbackRoles : null,
                displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                roleInTask: m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery
                    ? "مسؤول التسليم" : "مسؤول الصيانة",
                approval: assignee == null || !assigneeCanOpen,
                restriction: "maintenance",
                followUpKey: $"maintenance:{m.MaintenanceId}:work",
                referenceLabel: $"صيانة {m.MaintenanceId}",
                searchReference: m.MaintenanceId.ToString());
        }
    }

    // ---- التسليمات القريبة والمتأخرة ----

    private async Task DeliveryTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var horizon = DateTime.Today.AddDays(7);
        var queryHorizon = ctx.CanSeeRealDeliveryDate
            ? horizon : horizon.AddDays(_deliveryDateBufferDays);
        // فواتير التسليم مجموعة جزئية من فواتير البيع المفتوحة التي
        // قرأتها مراجعة أمر التشغيل؛ لا استعلام ثانٍ إن نجحت قراءتها.
        var invoices = ctx.OpenSaleInvoices != null
            ? ctx.OpenSaleInvoices
                .Where(tx => tx.DueDate != null && tx.DueDate <= queryHorizon).ToList()
            : await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionType == TransactionTypes.Sale
                            && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                            && t.IsDelivered != true
                            && t.DueDate != null && t.DueDate <= queryHorizon)
                .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                    t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy, t.TransactionDate,
                    t.InvoiceStatus, t.ReferenceNumber))
                .ToListAsync();
        invoices = invoices.Where(tx =>
            DisplayDeliveryDate(ctx, tx.DueDate, tx.TransactionDate) <= horizon).ToList();
        if (invoices.Count == 0) return;
        foreach (var tx in invoices) ctx.Transactions[tx.Id] = tx;

        var invoiceIds = invoices.Select(i => i.Id).ToHashSet();
        var approvedOrders = ctx.Orders.Values
            .Where(o => o.Status == "Approved" && invoiceIds.Contains(o.TransactionId))
            .GroupBy(o => o.TransactionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Id).First());
        var orderIdSet = approvedOrders.Values.Select(o => o.Id).ToHashSet();
        var planByOrder = (await EnsureSavedPlansAsync(db, ctx))
            .Where(p => orderIdSet.Contains(p.ExecutionOrderId))
            .GroupBy(p => p.ExecutionOrderId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.PlanId).First().PlanId);
        await EnsureStagesForPlansAsync(db, ctx, planByOrder.Values.Distinct());
        var stagesByPlan = ctx.StagesByPlan;

        foreach (var tx in invoices)
        {
            var ready = false;
            string productionState;
            if (!approvedOrders.TryGetValue(tx.Id, out var order))
            {
                productionState = "لا أمر تنفيذ معتمدًا بعد";
            }
            else if (!planByOrder.TryGetValue(order.Id, out var planId))
            {
                productionState = "أمر التنفيذ معتمد وخطة الإنتاج غير محفوظة بعد";
            }
            else
            {
                var stages = stagesByPlan.GetValueOrDefault(planId) ?? new List<StageRow>();
                var done = stages.Count(s => ProductionStageStatusRules.IsFullyApproved(
                    s.Status, s.QualityStatus, s.ProductionApprovedAt,
                    s.FactoryApprovedAt, s.ExecutionApprovedAt, false));
                ready = stages.Count > 0 && done == stages.Count;
                productionState = ready
                    ? "اكتملت مراحل الإنتاج واعتماداتها"
                    : $"اكتملت {done} من {stages.Count} مراحل باعتماداتها";
            }

            var assignee = tx.DeliveryEmployeeId;
            var assigneeInvalid = assignee is int aid
                && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
            if (assigneeInvalid) assignee = null;
            var assigneeCanOpen = assignee is int openId
                && EmployeeCanOpen(ctx, openId, "delivery");
            var detail = ready
                ? "الطلب جاهز وموعد التسليم المعروض قريب أو متأخر ولم يُسجَّل التسليم"
                : $"حالة الإنتاج: {productionState} — موعد التسليم المعروض قريب أو متأخر";
            if (assigneeInvalid) detail += " — مسؤول التسليم غير نشط ويحتاج إعادة إسناد";
            else if (assignee.HasValue && !assigneeCanOpen)
                detail += " — مسؤول التسليم لا يملك قدرة فتح شاشة التسليمات ويحتاج منحًا أو إعادة إسناد";
            Add(all, ctx, "delivery", "التسليمات",
                ready ? "تسليم طلب العميل" : "متابعة إنتاج طلب العميل قبل التسليم",
                ClientName(ctx, tx.PartyId), detail, tx.DueDate,
                $"/sales-delivery-status/{tx.Id}", tx.BranchId,
                employeeId: assignee,
                audienceRoleKeys: assignee == null || !assigneeCanOpen
                    ? new[] { SystemRoles.DeliveryOfficer } : null,
                displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                roleInTask: ready ? "مسؤول التسليم" : "مسؤول التسليم — متابعة الإنتاج",
                approval: assignee == null || !assigneeCanOpen,
                restriction: "delivery",
                followUpKey: $"delivery:{tx.Id}",
                referenceLabel: $"فاتورة {tx.Id}", searchReference: tx.Id.ToString(),
                dueIsDeliveryDate: true, transactionDate: tx.TransactionDate);
        }
    }

    // ---- طلبات شراء الخامات وصرفها (للمصرح لهم فقط) ----

    private async Task PurchaseRequestTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var requests = await db.MaterialPurchaseRequests.AsNoTracking()
            .Where(r => r.Status == MaterialPurchaseRequestStatuses.Draft
                        || r.Status == MaterialPurchaseRequestStatuses.PendingFactoryReview
                        || r.Status == MaterialPurchaseRequestStatuses.PendingApproval
                        || r.Status == MaterialPurchaseRequestStatuses.Approved
                        || r.Status == MaterialPurchaseRequestStatuses.PartiallyApproved)
            .Select(r => new
            {
                r.RequestId, r.RequestNumber, r.Status, r.RequestedBy,
                r.RequestingDepartment, r.CreatedAt, r.SubmittedAt, r.ApprovedAt
            })
            .ToListAsync();
        if (requests.Count == 0) return;

        var approvedIds = requests
            .Where(r => r.Status is MaterialPurchaseRequestStatuses.Approved
                or MaterialPurchaseRequestStatuses.PartiallyApproved)
            .Select(r => r.RequestId).ToList();
        var remainingByRequest = new Dictionary<int, decimal>();
        if (approvedIds.Count > 0)
        {
            var approvedQty = new Dictionary<int, decimal>();
            var invoicedQty = new Dictionary<int, decimal>();
            foreach (var chunk in approvedIds.Chunk(500))
            {
                var lines = await db.MaterialPurchaseRequestLines.AsNoTracking()
                    .Where(l => chunk.Contains(l.RequestId))
                    .Select(l => new { l.RequestId, Qty = l.ApprovedQuantity ?? 0 })
                    .ToListAsync();
                foreach (var line in lines)
                    approvedQty[line.RequestId] = approvedQty.GetValueOrDefault(line.RequestId) + line.Qty;
                var invoiceLines = await (
                    from invoice in db.MaterialPurchaseInvoices.AsNoTracking()
                    join line in db.MaterialPurchaseInvoiceLines.AsNoTracking()
                        on invoice.InvoiceId equals line.InvoiceId
                    where invoice.PurchaseRequestId.HasValue
                          && chunk.Contains(invoice.PurchaseRequestId.Value)
                          && invoice.Status != "Cancelled"
                    select new { RequestId = invoice.PurchaseRequestId!.Value, line.Quantity })
                    .ToListAsync();
                foreach (var line in invoiceLines)
                    invoicedQty[line.RequestId] = invoicedQty.GetValueOrDefault(line.RequestId) + line.Quantity;
            }
            foreach (var id in approvedIds)
                remainingByRequest[id] = Math.Max(0,
                    approvedQty.GetValueOrDefault(id) - invoicedQty.GetValueOrDefault(id));
        }

        foreach (var r in requests)
        {
            var route = $"/factory/material-purchase-requests/{r.RequestId}";
            var reference = string.IsNullOrWhiteSpace(r.RequestNumber)
                ? $"طلب شراء {r.RequestId}" : $"طلب شراء {r.RequestNumber}";
            var detail = string.IsNullOrWhiteSpace(r.RequestingDepartment)
                ? $"طلب منذ {r.CreatedAt:yyyy/MM/dd}"
                : $"الجهة الطالبة: {r.RequestingDepartment} — منذ {r.CreatedAt:yyyy/MM/dd}";
            switch (r.Status)
            {
                case MaterialPurchaseRequestStatuses.Draft:
                {
                    var requester = ctx.UsersByName.TryGetValue(r.RequestedBy ?? "", out var u) ? u : null;
                    var canCreate = requester != null && EmployeeCanOpen(ctx,
                        requester.EmployeeId, "purchase-draft", requester);
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        canCreate ? "استكمال طلب شراء خامات وإرساله"
                            : "حسم مسودة طلب شراء خامات بلا طالب صالح",
                        "خامات المصنع",
                        canCreate ? detail : detail + " — الطالب غير صالح أو لا يملك قدرة إنشاء الطلب",
                        null, route, null, userId: canCreate ? requester?.Id : null,
                        employeeId: canCreate ? requester?.EmployeeId : null,
                        audienceRoleKeys: canCreate ? null
                            : new[] { SystemRoles.Admin, "factory" },
                        displayEmployeeName: canCreate ? null : "غير مسندة بعد",
                        roleInTask: canCreate ? "طالب الشراء" : "المصنع / مدير النظام",
                        approval: !canCreate, restriction: "purchase-draft",
                        followUpKey: $"material-purchase-request:{r.RequestId}:draft",
                        referenceLabel: reference, searchReference: r.RequestId.ToString());
                    break;
                }
                case MaterialPurchaseRequestStatuses.PendingFactoryReview:
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "مراجعة طلب شراء خامات", "خامات المصنع", detail,
                        r.SubmittedAt, route, null, roleKey: "factory",
                        audienceRoleKeys: new[] { "factory", SystemRoles.Admin },
                        roleInTask: "المصنع", approval: true, restriction: "purchase-review",
                        followUpKey: $"material-purchase-request:{r.RequestId}:factory-review",
                        referenceLabel: reference, searchReference: r.RequestId.ToString());
                    break;
                case MaterialPurchaseRequestStatuses.PendingApproval:
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "اعتماد كميات طلب شراء خامات", "خامات المصنع", detail,
                        r.SubmittedAt, route, null, roleKey: SystemRoles.AccountManager,
                        audienceRoleKeys: new[] { SystemRoles.AccountManager, SystemRoles.Admin },
                        roleInTask: "مدير الحسابات", approval: true, restriction: "purchase-approval",
                        followUpKey: $"material-purchase-request:{r.RequestId}:approval",
                        referenceLabel: reference, searchReference: r.RequestId.ToString());
                    break;
                case MaterialPurchaseRequestStatuses.Approved:
                case MaterialPurchaseRequestStatuses.PartiallyApproved:
                    if (remainingByRequest.GetValueOrDefault(r.RequestId) <= 0) break;
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "إصدار فاتورة شراء خامات معتمدة", "خامات المصنع",
                        detail + " — بقيت كمية معتمدة لم تُفوتر بعد",
                        r.ApprovedAt, route, null, roleKey: "factory",
                        audienceRoleKeys: new[] { "factory", SystemRoles.Admin },
                        roleInTask: "المصنع", approval: true, restriction: "purchase-invoice",
                        followUpKey: $"material-purchase-request:{r.RequestId}:invoice",
                        referenceLabel: reference, searchReference: r.RequestId.ToString());
                    break;
            }
        }
    }

    private async Task MaterialIssueTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var requests = await db.MaterialIssueRequests.AsNoTracking()
            .Where(r => r.Status == MaterialIssueRequestStatuses.Pending)
            .Select(r => new
            {
                r.IssueRequestId, r.StageId, r.MaterialName, r.RequestedAt,
                r.RequestedByUserId, r.RequestedBy
            })
            .ToListAsync();
        if (requests.Count == 0) return;
        // المراحل والخطط والصيانة من التحميل المشترك داخل الطلب؛
        // ما لم يُقرأ بعد يُقرأ بإسقاط أعمدة فقط.
        await EnsureStagesByIdAsync(db, ctx, requests.Select(r => r.StageId));
        var stages = requests.Select(r => r.StageId).Distinct()
            .Where(id => ctx.StagesById.ContainsKey(id))
            .ToDictionary(id => id, id =>
            {
                var stage = ctx.StagesById[id];
                return (stage.StageName, stage.PlanId, stage.PlannedEnd);
            });
        await EnsurePlansByIdAsync(db, ctx, stages.Values.Select(s => s.PlanId));
        var plans = stages.Values.Select(s => s.PlanId).Distinct()
            .Where(id => ctx.PlansById.ContainsKey(id))
            .ToDictionary(id => id, id =>
            {
                var plan = ctx.PlansById[id];
                return (plan.ExecutionOrderId, plan.PlanKind, plan.MaintenanceId);
            });
        var maintenanceIds = plans.Values.Where(p => p.MaintenanceId.HasValue)
            .Select(p => p.MaintenanceId!.Value).Distinct().ToList();
        await EnsureMaintenanceByIdsAsync(db, ctx, maintenanceIds);
        var maintenanceTx = maintenanceIds
            .Where(id => ctx.MaintenanceById.TryGetValue(id, out var item)
                         && !item.IsVoided
                         && item.Status != DeliveryMaintenanceStatuses.Cancelled)
            .ToDictionary(id => id, id => ctx.MaintenanceById[id].TransactionId);
        await EnsureTransactionsAsync(db, ctx, maintenanceTx.Values);

        foreach (var r in requests)
        {
            var client = "خامات المصنع";
            DateTime? due = null;
            int? branch = null;
            var stageKnown = stages.TryGetValue(r.StageId, out var stage);
            if (stageKnown)
            {
                due = stage.PlannedEnd;
                if (plans.TryGetValue(stage.PlanId, out var plan))
                {
                    TxRow? tx = null;
                    if (plan.MaintenanceId is int mid
                        && maintenanceTx.TryGetValue(mid, out var maintenanceTransactionId))
                        tx = ctx.Transactions.GetValueOrDefault(maintenanceTransactionId);
                    else if (ctx.Orders.TryGetValue(plan.ExecutionOrderId, out var order))
                        tx = ctx.Transactions.GetValueOrDefault(order.TransactionId);
                    if (tx != null)
                    {
                        client = ClientName(ctx, tx.PartyId);
                        branch = tx.BranchId;
                    }
                }
            }
            Add(all, ctx, "material-issue", "صرف الخامات",
                stageKnown ? "صرف خامة مطلوبة لمرحلة" : "حسم طلب صرف خامة بلا مرحلة قائمة",
                client,
                stageKnown
                    ? $"{r.MaterialName} — مرحلة {stage.StageName} — طلب منذ {r.RequestedAt:yyyy/MM/dd}"
                    : $"{r.MaterialName} — المرحلة المرتبطة غير موجودة",
                due ?? r.RequestedAt,
                $"/factory/material-issues?issueRequestId={r.IssueRequestId}", branch,
                roleKey: SystemRoles.MaterialStorekeeper,
                audienceRoleKeys: new[]
                {
                    SystemRoles.MaterialStorekeeper, "factory", SystemRoles.Admin
                },
                roleInTask: "أمين مخزن الخامات / المصنع",
                approval: !stageKnown, restriction: "issue",
                followUpKey: $"material-issue-request:{r.IssueRequestId}",
                referenceLabel: $"طلب صرف {r.IssueRequestId}",
                searchReference: r.IssueRequestId.ToString());
        }
    }

    // ---- متابعات CRM ----

    private async Task CrmTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var horizon = DateTime.Today.AddDays(7);

        // كل نوع متابعة له وجهة وصلاحية؛ ما لا يستطيع العارض فتحه
        // لا يظهر له في أي نطاق، فلا يُحمَّل أصلًا.
        var canLead = CrmSecurity.CanViewLeads(ctx.Principal);
        var canOpportunity = ctx.IsAdmin
            || ctx.Permissions.Contains("frmNewInteraction:View");
        var canCrmTask = CrmSecurity.CanViewCrmTasks(ctx.Principal);
        var tasks = await db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.Status != "Completed" && t.Status != "Cancelled"
                        && t.TaskScope != "General" && t.DueDate <= horizon
                        && ((t.LeadId != null && canLead)
                            || (t.LeadId == null && t.OpportunityId != null && canOpportunity)
                            || (t.LeadId == null && t.OpportunityId == null && canCrmTask)))
            .Select(t => new
            {
                t.TaskId, t.AssignedTo, t.DueDate, t.DueTime, t.TaskDescription,
                t.PartyId, t.LeadId, t.OpportunityId, t.Priority, t.CreatedBy
            })
            .ToListAsync();
        var leadIds = tasks.Where(t => t.LeadId != null).Select(t => t.LeadId!.Value).Distinct().ToList();
        var leadRows = new Dictionary<int, (string Name, bool Closed, int? AssignedEmployeeId)>();
        foreach (var chunk in leadIds.Chunk(500))
        {
            var rows = await db.LeadsCRMs.AsNoTracking()
                .Where(l => chunk.Contains(l.LeadId))
                .Select(l => new { l.LeadId, l.FullName, l.IsConverted, l.LeadStatus, l.AssignedEmployeeId })
                .ToListAsync();
            foreach (var row in rows)
                leadRows[row.LeadId] = (row.FullName,
                    row.IsConverted || row.LeadStatus == "محول" || row.LeadStatus == "مرفوض",
                    row.AssignedEmployeeId);
        }
        var oppIds = tasks.Where(t => t.OpportunityId != null)
            .Select(t => t.OpportunityId!.Value).Distinct().ToList();
        var oppParties = new Dictionary<int, (int PartyId, int? BranchId, bool Closed, int? EmployeeId)>();
        foreach (var chunk in oppIds.Chunk(500))
        {
            var rows = await db.SalesOpportunities.AsNoTracking()
                .Where(o => chunk.Contains(o.OpportunityId))
                .Select(o => new { o.OpportunityId, o.PartyId, o.BranchId, o.StageId, o.EmployeeId, o.IsActive })
                .ToListAsync();
            foreach (var row in rows)
                oppParties[row.OpportunityId] = (row.PartyId, row.BranchId,
                    !row.IsActive || CrmStages.IsClosedStage(row.StageId), row.EmployeeId);
        }

        var openTasks = tasks.Where(t =>
            !(t.LeadId is int lid && leadRows.TryGetValue(lid, out var lr) && lr.Closed)
            && !(t.OpportunityId is int oid && oppParties.TryGetValue(oid, out var oc) && oc.Closed))
            .ToList();
        var leadTaskIds = openTasks.Where(t => t.LeadId.HasValue)
            .Select(t => t.LeadId!.Value).ToHashSet();
        var opportunityTaskIds = openTasks.Where(t => t.OpportunityId.HasValue)
            .Select(t => t.OpportunityId!.Value).ToHashSet();

        foreach (var group in openTasks.GroupBy(t => (
                     Entity: t.LeadId != null ? $"lead:{t.LeadId}"
                         : t.OpportunityId != null ? $"opportunity:{t.OpportunityId}"
                         : t.PartyId != null ? $"party:{t.PartyId}" : $"task:{t.TaskId}",
                     t.AssignedTo)))
        {
            var ordered = group.OrderBy(t => t.DueDate)
                .ThenBy(t => t.DueTime).ThenBy(t => t.TaskId).ToList();
            var t = ordered[0];
            var client = t.PartyId is int pid ? ClientName(ctx, pid)
                : t.LeadId is int lid && leadRows.TryGetValue(lid, out var ln) ? ln.Name
                : t.OpportunityId is int oid && oppParties.TryGetValue(oid, out var op)
                    ? ClientName(ctx, op.PartyId)
                    : "عميل";
            var route = t.LeadId is int lead ? $"/crm/leads/{lead}"
                : t.OpportunityId is int opp ? $"/crm/opportunities/{opp}"
                : t.PartyId is int party ? $"/crm/customers/{party}"
                : "/crm/tasks";
            var restriction = t.LeadId.HasValue ? "crm-lead"
                : t.OpportunityId.HasValue ? "crm-opportunity" : "crm-task";
            var assignee = t.AssignedTo > 0 ? t.AssignedTo : (int?)null;
            var assigneeInvalid = assignee is int aid
                && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
            if (assigneeInvalid) assignee = null;
            var assigneeCanOpen = assignee is int openId
                && EmployeeCanOpen(ctx, openId, restriction);
            var detail = string.IsNullOrWhiteSpace(t.TaskDescription)
                ? "متابعة مستحقة" : ShortText(t.TaskDescription);
            if (ordered.Count > 1)
                detail += $" — و{ordered.Count - 1} متابعات أخرى للجهة نفسها والمسؤول نفسه";
            if (assigneeInvalid) detail += " — المسند إليه غير نشط ويحتاج إعادة إسناد";
            else if (assignee.HasValue && !assigneeCanOpen)
                detail += " — المسند إليه لا يملك قدرة فتح الشاشة ويحتاج منحًا أو إعادة إسناد";
            var branch = t.OpportunityId is int o2 && oppParties.TryGetValue(o2, out var op2)
                ? op2.BranchId
                : assignee is int branchEmployee
                    && ctx.Employees.TryGetValue(branchEmployee, out var branchEmp)
                    ? branchEmp.BranchId : null;
            Add(all, ctx, "crm", "متابعات العملاء", "متابعة عميل", client, detail,
                t.DueTime.HasValue ? t.DueDate.Date.Add(t.DueTime.Value.ToTimeSpan()) : t.DueDate,
                route, branch, employeeId: assignee,
                audienceRoleKeys: assignee == null || !assigneeCanOpen
                    ? new[] { SystemRoles.SalesManager, SystemRoles.AccountManager,
                        SystemRoles.GeneralManager, SystemRoles.Admin } : null,
                displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                roleInTask: assignee == null || !assigneeCanOpen
                    ? "إسناد المتابعة" : "مسؤول المتابعة",
                approval: assignee == null || !assigneeCanOpen,
                restriction: restriction,
                followUpKey: $"crm-task-group:{group.Key.Entity}:{group.Key.AssignedTo}",
                referenceLabel: t.LeadId is int refLead ? $"عميل محتمل {refLead}"
                    : t.OpportunityId is int refOpp ? $"فرصة {refOpp}"
                    : t.PartyId is int refParty ? $"عميل {refParty}" : $"متابعة {t.TaskId}",
                searchReference: (t.LeadId ?? t.OpportunityId ?? t.PartyId ?? t.TaskId).ToString(),
                priority: ordered.Select(x => x.Priority)
                    .OrderBy(PriorityRank).FirstOrDefault());
        }

        if (canLead)
        {
            var interactions = await (from i in db.LeadInteractions.AsNoTracking()
                                      join l in db.LeadsCRMs.AsNoTracking() on i.LeadId equals l.LeadId
                                      where !i.IsCompleted && i.NextFollowUpDate != null
                                            && i.NextFollowUpDate <= horizon
                                            && !l.IsConverted
                                            && l.LeadStatus != "محول" && l.LeadStatus != "مرفوض"
                                      select new
                                      {
                                          i.LeadInteractionId, i.LeadId, i.EmployeeId,
                                          i.NextFollowUpDate, i.Summary, l.FullName, l.AssignedEmployeeId
                                      }).ToListAsync();
            foreach (var group in interactions
                         .Where(i => !leadTaskIds.Contains(i.LeadId))
                         .GroupBy(i => (i.LeadId, EmployeeId: i.EmployeeId ?? i.AssignedEmployeeId)))
            {
                var i = group.OrderBy(x => x.NextFollowUpDate)
                    .ThenBy(x => x.LeadInteractionId).First();
                var assignee = group.Key.EmployeeId;
                var assigneeInvalid = assignee is int aid
                    && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
                if (assigneeInvalid) assignee = null;
                var assigneeCanOpen = assignee is int openId
                    && EmployeeCanOpen(ctx, openId, "crm-lead");
                var detail = string.IsNullOrWhiteSpace(i.Summary)
                    ? "موعد متابعة مستحق" : ShortText(i.Summary);
                if (group.Count() > 1)
                    detail += $" — و{group.Count() - 1} مواعيد متابعة أخرى للعميل المحتمل نفسه";
                if (assigneeInvalid) detail += " — المسند إليه غير نشط ويحتاج إعادة إسناد";
                else if (assignee.HasValue && !assigneeCanOpen)
                    detail += " — المسند إليه لا يملك قدرة فتح شاشة العملاء المحتملين";
                Add(all, ctx, "crm", "متابعات العملاء", "متابعة عميل محتمل", i.FullName,
                    detail, i.NextFollowUpDate, $"/crm/leads/{i.LeadId}",
                    assignee is int branchId && ctx.Employees.TryGetValue(branchId, out var branchEmp)
                        ? branchEmp.BranchId : null,
                    employeeId: assignee,
                    audienceRoleKeys: assignee == null || !assigneeCanOpen
                        ? new[] { SystemRoles.SalesManager, SystemRoles.AccountManager,
                            SystemRoles.GeneralManager, SystemRoles.Admin } : null,
                    displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                    roleInTask: assignee == null || !assigneeCanOpen
                        ? "إسناد المتابعة" : "مسؤول المتابعة",
                    approval: assignee == null || !assigneeCanOpen,
                    restriction: "crm-lead",
                    followUpKey: $"crm-lead-follow-up:{i.LeadId}:{group.Key.EmployeeId?.ToString() ?? "unassigned"}",
                    referenceLabel: $"عميل محتمل {i.LeadId}",
                    searchReference: i.LeadId.ToString());
            }
        }

        if (canOpportunity)
        {
            var opportunities = await db.SalesOpportunities.AsNoTracking()
                .Where(o => o.IsActive && o.NextFollowUpDate != null && o.NextFollowUpDate <= horizon
                            && o.StageId != CrmStages.WonStageId
                            && o.StageId != CrmStages.LostStageId
                            && o.StageId != CrmStages.NotInterestedStageId)
                .Select(o => new
                {
                    o.OpportunityId, o.PartyId, o.EmployeeId, o.BranchId,
                    o.NextFollowUpDate, o.InterestedProduct
                })
                .ToListAsync();
            foreach (var o in opportunities.Where(o => !opportunityTaskIds.Contains(o.OpportunityId)))
            {
                var assignee = o.EmployeeId;
                var assigneeInvalid = assignee is int aid
                    && (!ctx.Employees.TryGetValue(aid, out var employee) || !IsWorkingEmployee(employee));
                if (assigneeInvalid) assignee = null;
                var assigneeCanOpen = assignee is int openId
                    && EmployeeCanOpen(ctx, openId, "crm-opportunity");
                var detail = string.IsNullOrWhiteSpace(o.InterestedProduct)
                    ? "موعد متابعة مستحق" : $"المهتم به: {ShortText(o.InterestedProduct)}";
                if (assigneeInvalid) detail += " — المسند إليه غير نشط ويحتاج إعادة إسناد";
                else if (assignee.HasValue && !assigneeCanOpen)
                    detail += " — المسند إليه لا يملك قدرة فتح شاشة الفرصة";
                Add(all, ctx, "crm", "متابعات العملاء", "متابعة فرصة بيع",
                    ClientName(ctx, o.PartyId), detail, o.NextFollowUpDate,
                    $"/crm/opportunities/{o.OpportunityId}", o.BranchId,
                    employeeId: assignee,
                    audienceRoleKeys: assignee == null || !assigneeCanOpen
                        ? new[] { SystemRoles.SalesManager, SystemRoles.AccountManager,
                            SystemRoles.GeneralManager, SystemRoles.Admin } : null,
                    displayEmployeeName: assignee == null ? "غير مسندة بعد" : null,
                    roleInTask: assignee == null || !assigneeCanOpen
                        ? "إسناد المتابعة" : "مسؤول المتابعة",
                    approval: assignee == null || !assigneeCanOpen,
                    restriction: "crm-opportunity",
                    followUpKey: $"crm-opportunity-follow-up:{o.OpportunityId}",
                    referenceLabel: $"فرصة {o.OpportunityId}",
                    searchReference: o.OpportunityId.ToString());
            }
        }
    }

    // ---- الموارد البشرية: اعتماد ومتابعة من السجلات الأصلية ----

    private static string ShortText(string? value, int max = 140)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }

    private static List<int> DecisionOwners(Viewer ctx, IEnumerable<string> roles,
        int? subjectEmployeeId = null, int? creatorEmployeeId = null)
        => RoleEmployeeIds(ctx, roles.ToArray())
            .Where(id => id != subjectEmployeeId && id != creatorEmployeeId)
            .Distinct().ToList();

    // بوابات مصادر الموارد البشرية كما هي حرفيًا؛ صارت وحدات مستقلة
    // لتعمل مع بقية المصادر المستقلة بتوازٍ محدود ودمج مرتب.
    private List<SourceUnit> HumanResourcesUnits(Viewer ctx)
    {
        var hrScopes = new[] { SystemTaskScope.Mine, SystemTaskScope.HumanResources,
            SystemTaskScope.All };
        var units = new List<SourceUnit>();
        var canApproveExemption = ctx.IsAdmin || ctx.IsGeneralManager
            || RoleIs(ctx.Role, SystemRoles.AccountManager) || ctx.IsHrManager;
        if (canApproveExemption || ctx.CanHumanResources)
            units.Add(new("طلبات الأذونات", hrScopes,
                (d, c, l, v) => ExemptionApprovalTasksAsync(d, c, l)));

        var isDirectManager = ctx.EmployeeId is int me
            && ctx.Employees.Values.Any(e => e.ManagerId == me && IsWorkingEmployee(e));
        var hasDirectSign = ctx.Permissions.Contains("frm_EmployeePenaltiesDirectSign:View");
        if (ctx.CanHumanResources || isDirectManager || hasDirectSign || ctx.IsAdmin)
            units.Add(new("الجزاءات", hrScopes,
                (d, c, l, v) => PenaltyApprovalTasksAsync(d, c, l)));

        if (ctx.CanHumanResources || ctx.IsAdmin)
        {
            units.Add(new("البصمة", hrScopes,
                (d, c, l, v) => BiometricFollowUpTasksAsync(d, c, l)));
            units.Add(new("الشيفتات", hrScopes,
                (d, c, l, v) => ShiftFollowUpTasksAsync(d, c, l)));
            units.Add(new("بيانات الموظفين", hrScopes,
                (d, c, l, v) => EmployeeDataTasksAsync(d, c, l)));
        }

        if (ctx.CanHumanResources || ctx.IsAdmin
            || RoleIs(ctx.Role, SystemRoles.ProductionManager))
            units.Add(new("متسبب الصيانة", hrScopes,
                (d, c, l, v) => MaintenanceCauserTasksAsync(d, c, l)));
        return units;
    }

    private async Task ExemptionApprovalTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var requests = await db.DailyExemptions.AsNoTracking()
            .Where(e => e.Status == ExemptionStatus.Pending
                        || ((e.Status == null || e.Status == "")
                            && (e.ApprovedBy == null || e.ApprovedBy == "")))
            .Select(e => new
            {
                e.ExemptionId, e.EmployeeId, e.BioEmployeeId, e.ExemptionDate,
                e.ReasonCode, e.Description, e.IsFullDay, e.Hours, e.Notes,
                e.CreatedDate, e.CreatedBy
            })
            .ToListAsync();

        foreach (var request in requests)
        {
            EmployeeRow? employee = null;
            if (request.EmployeeId is int employeeId)
                ctx.Employees.TryGetValue(employeeId, out employee);
            if (employee == null)
            {
                var byCode = ctx.Employees.Values
                    .Where(e => IsWorkingEmployee(e) && e.BioCode == request.BioEmployeeId)
                    .ToList();
                if (byCode.Count == 1) employee = byCode[0];
            }

            var employeeName = employee?.Name ?? $"كود بصمة {request.BioEmployeeId}";
            var duration = request.IsFullDay ? "يوم كامل"
                : request.Hours.HasValue ? $"{request.Hours.Value:0.##} ساعة" : "طلب جزئي";
            var detail = $"يوم {request.ExemptionDate:yyyy/MM/dd} — {duration}";
            var note = ShortText(request.Description ?? request.Notes);
            if (!string.IsNullOrWhiteSpace(note)) detail += $" — {note}";
            if (employee == null)
                detail += " — كود البصمة غير محسوم لموظف واحد";

            var creator = !string.IsNullOrWhiteSpace(request.CreatedBy)
                && ctx.UsersByName.TryGetValue(request.CreatedBy, out var creatorUser)
                ? creatorUser.EmployeeId : null;
            // صاحب القرار من أدوار الاعتماد نفسها، ولا يعتمد صاحب الطلب
            // أو منشئه لنفسه. إن كان الموظف أعلى من مديره المباشر فلا
            // يُصعَّد إلى مرؤوسه؛ يُصعَّد إلى صاحب اعتماد مؤهل فوقه.
            var owners = DecisionOwners(ctx, new[]
            {
                SystemRoles.HrManager, SystemRoles.Admin,
                SystemRoles.GeneralManager, SystemRoles.AccountManager
            }, employee?.Id, creator);
            if (owners.Count == 0)
                detail += " — لا صاحب اعتماد مؤهلًا ظاهرًا ويحتاج حسم مدير النظام";
            var route = $"/hr/exemptions?requestId={request.ExemptionId}" +
                        $"&employeeId={employee?.Id.ToString() ?? ""}&code={request.BioEmployeeId}" +
                        $"&status=Pending&search={Uri.EscapeDataString(employeeName)}";
            Add(all, ctx, "hr-exemption", "طلبات الأذونات",
                $"اعتماد طلب {request.ReasonCode}", employeeName, detail,
                request.ExemptionDate, route, employee?.BranchId,
                employeeIds: owners,
                audienceRoleKeys: new[]
                {
                    SystemRoles.Admin, SystemRoles.GeneralManager,
                    SystemRoles.AccountManager, SystemRoles.HrManager
                },
                displayEmployeeName: owners.Count == 0 ? "بلا صاحب اعتماد مؤهل" : null,
                escalationEmployeeIds: owners,
                subjectEmployeeId: employee?.Id,
                branchIdOverride: employee?.BranchId,
                area: "hr", followUpKey: $"hr-exemption:{request.ExemptionId}",
                roleInTask: "اعتماد الطلب", approval: true,
                referenceLabel: $"طلب {request.ExemptionId}",
                searchReference: request.ExemptionId.ToString(),
                excludeEmployeeIds: new[] { employee?.Id, creator }
                    .Where(id => id.HasValue).Select(id => id!.Value));
        }
    }

    private async Task PenaltyApprovalTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var penalties = await db.EmployeePenalties.AsNoTracking()
            .Where(p => p.Status == "Pending")
            .Select(p => new
            {
                p.Id, p.EmployeeId, p.PenaltyType, p.DaysCount, p.TargetMonth,
                p.Reason, p.CreatedBy, p.CreatedAt
            })
            .ToListAsync();
        if (penalties.Count == 0) return;

        var directSignUserIds = ctx.UsersById.Values
            .Where(u => ctx.PermissionsByUser.TryGetValue(u.Id, out var permissions)
                        && permissions.Contains("frm_EmployeePenaltiesDirectSign:View"))
            .Select(u => u.Id).ToList();
        var directSignEmployeeIds = directSignUserIds
            .Select(id => EmployeeOfUser(ctx, id))
            .Where(id => id is > 0).Select(id => id!.Value)
            .Where(id => ctx.Employees.TryGetValue(id, out var e) && IsWorkingEmployee(e))
            .Distinct().ToList();

        foreach (var penalty in penalties)
        {
            ctx.Employees.TryGetValue(penalty.EmployeeId, out var employee);
            var employeeName = employee?.Name ?? "موظف";
            var creatorEmployeeId = EmployeeOfUser(ctx, penalty.CreatedBy);
            var signers = directSignEmployeeIds.ToList();
            if (employee?.ManagerId is int managerId
                && ctx.Employees.TryGetValue(managerId, out var manager)
                && IsWorkingEmployee(manager))
                signers.Add(managerId);
            signers = signers
                .Where(id => id != creatorEmployeeId && id != penalty.EmployeeId)
                .Distinct().ToList();

            // موعد الحسم لا يقف عند أول الشهر: قبل شهر التطبيق يكون
            // آخر يوم من الشهر السابق له أو بعد الإنشاء بثلاثة أيام،
            // أيهما أبعد، وبعد بدء الشهر يكون الإنشاء + ثلاثة أيام.
            DateTime? due = penalty.CreatedAt?.Date.AddDays(3);
            if (DateTime.TryParseExact(penalty.TargetMonth + "-01", "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var monthStart))
            {
                var beforeMonth = monthStart.AddDays(-1);
                due = due.HasValue && due.Value > beforeMonth ? due : beforeMonth;
                if (due.Value < DateTime.Today && monthStart <= DateTime.Today
                    && penalty.CreatedAt.HasValue)
                    due = penalty.CreatedAt.Value.Date.AddDays(3);
            }
            var measure = penalty.PenaltyType == "Days" && penalty.DaysCount.HasValue
                ? $"جزاء {penalty.DaysCount.Value:0.##} يوم"
                : "جزاء بمبلغ ثابت";
            var viewerIsSigner = ctx.EmployeeId is int me && signers.Contains(me);
            var followUpOnly = ctx.IsHrOperation && !viewerIsSigner;
            var detail = $"{measure} — شهر التطبيق {penalty.TargetMonth} — {ShortText(penalty.Reason)}";
            if (signers.Count == 0)
                detail += " — لا موقّع مؤهلًا ظاهرًا ويحتاج حسم مدير الموارد البشرية أو مدير النظام";
            else if (followUpOnly)
                detail += " — متابعة فقط، والتوقيع لصاحب التوقيع المباشر";
            var route = $"/hr/penalties?penaltyId={penalty.Id}&employeeId={penalty.EmployeeId}" +
                        $"&status=Pending&search={Uri.EscapeDataString(employeeName)}";
            Add(all, ctx, "hr-penalty", "الجزاءات",
                signers.Count == 0 ? "متابعة جزاء بلا موقّع مؤهل"
                    : followUpOnly ? "متابعة توقيع جزاء موظف" : "اعتماد جزاء موظف",
                employeeName, detail, due, route, employee?.BranchId,
                employeeIds: signers,
                audienceRoleKeys: new[]
                {
                    SystemRoles.HrManager, SystemRoles.HrOperation, SystemRoles.Admin
                },
                displayEmployeeName: signers.Count == 0 ? "بلا موقّع مؤهل" : null,
                escalationEmployeeIds: signers.Count > 0
                    ? signers
                    : DecisionOwners(ctx, new[] { SystemRoles.HrManager, SystemRoles.Admin },
                        penalty.EmployeeId, creatorEmployeeId),
                subjectEmployeeId: penalty.EmployeeId,
                branchIdOverride: employee?.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-penalty:{penalty.Id}",
                roleInTask: signers.Count == 0 ? "متابعة وحسم الإسناد"
                    : followUpOnly ? "متابعة فقط" : "توقيع / اعتماد الجزاء",
                approval: !followUpOnly,
                referenceLabel: $"جزاء {penalty.Id}",
                searchReference: penalty.Id.ToString(),
                excludeEmployeeIds: new[] { penalty.EmployeeId, creatorEmployeeId }
                    .Where(id => id.HasValue).Select(id => id!.Value));
        }
    }

    private async Task BiometricFollowUpTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var recentFrom = DateTime.Today.AddDays(-44);
        var to = DateTime.Today;
        // آخر 45 يومًا فقط بحسب الكود واليوم في SQL؛ الأقدم من ذلك
        // ملخص مجمع في SQL أسفل، فلا يُحمَّل تاريخ البصمة كله أبدًا.
        var dayRows = await db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate >= recentFrom && b.LogDate <= to)
            .GroupBy(b => new { b.BiometricCode, Date = b.LogDate.Date })
            .Select(g => new
            {
                g.Key.BiometricCode, g.Key.Date, Count = g.Count()
            })
            .ToListAsync();

        var ownersByCode = ctx.Employees.Values
            .Where(e => IsWorkingEmployee(e) && e.BioCode.HasValue)
            .GroupBy(e => e.BioCode!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
        var followUpOnly = ctx.IsHrOperation
            && !ctx.Permissions.Contains("frm_ImportBiometric:View");
        var roleLabel = followUpOnly
            ? "متابعة فقط — المعالجة لمدير الموارد البشرية" : "مراجعة موظفًا موظفًا";
        var titlePrefix = followUpOnly ? "متابعة " : "";

        var unresolvedRecent = dayRows
            .Where(r => r.Date >= recentFrom
                        && (!ownersByCode.TryGetValue(r.BiometricCode, out var owners)
                            || owners.Count != 1))
            .ToList();
        foreach (var group in unresolvedRecent.GroupBy(r => r.BiometricCode).OrderBy(g => g.Key))
        {
            ownersByCode.TryGetValue(group.Key, out var owners);
            var oldest = group.Min(r => r.Date);
            var newest = group.Max(r => r.Date);
            var reason = owners is { Count: > 1 }
                ? $"الكود مكرر بين {owners.Count} موظفين ولم يُحسم صاحبه"
                : "الكود غير مربوط بموظف نشط";
            Add(all, ctx, "hr-biometric", "البصمة",
                $"{titlePrefix}ربط كود بصمة غير محسوم", $"كود بصمة {group.Key}",
                $"{reason} — {group.Sum(r => r.Count)} بصمة في {group.Count()} يوم، من {oldest:yyyy/MM/dd} إلى {newest:yyyy/MM/dd}",
                oldest,
                $"/attendance/logs?code={group.Key}&from={recentFrom:yyyy-MM-dd}&to={to:yyyy-MM-dd}&search={group.Key}",
                null,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                branchIdsOverride: owners?.Select(o => o.BranchId)
                    .Where(b => b.HasValue).Select(b => b!.Value),
                area: "hr", hrOperational: true,
                followUpKey: $"hr-biometric-code:{group.Key}",
                roleInTask: followUpOnly ? roleLabel : "ربط / حسم الكود",
                referenceLabel: $"كود بصمة {group.Key}",
                searchReference: group.Key.ToString());
        }

        var linkedCodes = ownersByCode.Where(x => x.Value.Count == 1)
            .Select(x => x.Key).ToHashSet();
        var attendances = await db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= recentFrom && a.LogDate <= to)
            .GroupBy(a => new { a.BiometricCode, Date = a.LogDate.Date })
            .Select(g => new
            {
                g.Key.BiometricCode, g.Key.Date,
                HasIn = g.Any(a => a.TimeIn != null),
                HasOut = g.Any(a => a.TimeOut != null)
            })
            .ToListAsync();
        var attendanceByKey = attendances
            .ToDictionary(a => (a.BiometricCode, a.Date), a => (a.HasIn, a.HasOut));

        // قاعدة المعالجة المكتملة واضحة: دخول وخروج مسجلان معًا.
        // بصمة واحدة، أو دخول بلا خروج، أو خروج بلا دخول = ناقصة.
        bool IsPending(int code, DateTime date)
            => !attendanceByKey.TryGetValue((code, date), out var attendance)
               || !attendance.HasIn || !attendance.HasOut;

        var pendingLinked = dayRows
            .Where(r => linkedCodes.Contains(r.BiometricCode) && IsPending(r.BiometricCode, r.Date))
            .ToList();
        foreach (var codeGroup in pendingLinked
                     .Where(r => r.Date >= recentFrom)
                     .GroupBy(r => r.BiometricCode))
        {
            var employee = ownersByCode[codeGroup.Key][0];
            if (employee.PermanentlyExempt) continue;
            var oldest = codeGroup.Min(r => r.Date);
            var newest = codeGroup.Max(r => r.Date);
            var single = codeGroup.Count(r => r.Count == 1);
            var noOut = codeGroup.Count(r =>
                attendanceByKey.TryGetValue((r.BiometricCode, r.Date), out var a)
                && a.HasIn && !a.HasOut);
            var noIn = codeGroup.Count(r =>
                attendanceByKey.TryGetValue((r.BiometricCode, r.Date), out var a)
                && !a.HasIn && a.HasOut);
            var parts = new List<string>
            {
                $"{codeGroup.Count()} يوم بانتظار المراجعة والتطبيق، من {oldest:yyyy/MM/dd} إلى {newest:yyyy/MM/dd}"
            };
            if (single > 0) parts.Add($"{single} يوم ببصمة واحدة");
            if (noOut > 0) parts.Add($"{noOut} يوم بدخول بلا خروج");
            if (noIn > 0) parts.Add($"{noIn} يوم بخروج بلا دخول");
            Add(all, ctx, "hr-biometric", "البصمة",
                $"{titlePrefix}مراجعة معالجة بصمة موظف", employee.Name,
                string.Join(" — ", parts), oldest,
                $"/attendance/logs?code={codeGroup.Key}&employeeId={employee.Id}&from={recentFrom:yyyy-MM-dd}&to={to:yyyy-MM-dd}&search={Uri.EscapeDataString(employee.Name)}",
                employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-biometric-employee:{employee.Id}",
                roleInTask: roleLabel,
                referenceLabel: $"كود بصمة {codeGroup.Key}",
                searchReference: codeGroup.Key.ToString());
        }

        // ملخص الأقدم من 45 يومًا مجمعًا في SQL صفًا واحدًا لكل كود:
        // بصمات وأيام وأقدم تاريخ وأيام ناقصة المعالجة، بلا تحميل
        // أي يوم قديم إلى الذاكرة. بطاقة واحدة لغير المحسوم وبطاقة
        // واحدة للمعالجة الناقصة كما كانتا.
        var oldRows = new List<(int Code, int Punches, int Days, DateTime Oldest,
            int PendingDays, int SinglePendingDays, DateTime? OldestPending)>();
        await RawAsync(db,
            "SELECT d.BiometricCode, SUM(d.Cnt), COUNT(*), MIN(d.DayDate), " +
            "SUM(CASE WHEN a.BiometricCode IS NULL OR a.HasIn = 0 OR a.HasOut = 0 THEN 1 ELSE 0 END), " +
            "SUM(CASE WHEN (a.BiometricCode IS NULL OR a.HasIn = 0 OR a.HasOut = 0) AND d.Cnt = 1 THEN 1 ELSE 0 END), " +
            "MIN(CASE WHEN a.BiometricCode IS NULL OR a.HasIn = 0 OR a.HasOut = 0 THEN d.DayDate END) " +
            "FROM (SELECT BiometricCode, CAST(LogDate AS date) AS DayDate, COUNT(*) AS Cnt " +
            "FROM dbo.BiometricLog WHERE LogDate < @from " +
            "GROUP BY BiometricCode, CAST(LogDate AS date)) d " +
            "LEFT JOIN (SELECT BiometricCode, CAST(LogDate AS date) AS DayDate, " +
            "MAX(CASE WHEN TimeIn IS NOT NULL THEN 1 ELSE 0 END) AS HasIn, " +
            "MAX(CASE WHEN TimeOut IS NOT NULL THEN 1 ELSE 0 END) AS HasOut " +
            "FROM dbo.Attendance WHERE LogDate < @from " +
            "GROUP BY BiometricCode, CAST(LogDate AS date)) a " +
            "ON a.BiometricCode = d.BiometricCode AND a.DayDate = d.DayDate " +
            "GROUP BY d.BiometricCode",
            r => oldRows.Add((r.GetInt32(0), r.GetInt32(1), r.GetInt32(2),
                r.GetDateTime(3), r.GetInt32(4), r.GetInt32(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6))),
            ("@from", recentFrom));

        var oldUnresolved = oldRows
            .Where(r => !ownersByCode.TryGetValue(r.Code, out var owners)
                        || owners.Count != 1)
            .ToList();
        if (oldUnresolved.Count > 0)
        {
            var oldestRow = oldUnresolved.OrderBy(r => r.Oldest).ThenBy(r => r.Code).First();
            Add(all, ctx, "hr-biometric", "البصمة",
                $"{titlePrefix}بصمات قديمة غير محسومة", "ملخص البصمة القديمة",
                $"{oldUnresolved.Count} كود غير محسوم، {oldUnresolved.Sum(r => r.Punches)} بصمة في {oldUnresolved.Sum(r => r.Days)} يوم، أقدمها {oldestRow.Oldest:yyyy/MM/dd} للكود {oldestRow.Code}",
                oldestRow.Oldest,
                $"/attendance/logs?code={oldestRow.Code}&from={oldestRow.Oldest:yyyy-MM-dd}&to={recentFrom.AddDays(-1):yyyy-MM-dd}&search={oldestRow.Code}",
                null,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                area: "hr", hrOperational: true,
                followUpKey: "hr-biometric-old-unresolved-summary",
                roleInTask: followUpOnly ? roleLabel : "ربط / حسم الأكواد القديمة",
                referenceLabel: $"أقدم كود {oldestRow.Code}",
                searchReference: oldestRow.Code.ToString());
        }

        var oldPending = oldRows
            .Where(r => r.PendingDays > 0
                        && ownersByCode.TryGetValue(r.Code, out var owners)
                        && owners.Count == 1
                        && !owners[0].PermanentlyExempt)
            .ToList();
        if (oldPending.Count > 0)
        {
            var oldestRow = oldPending
                .OrderBy(r => r.OldestPending).ThenBy(r => r.Code).First();
            var oldestDate = oldestRow.OldestPending!.Value;
            var oldestEmployee = ownersByCode[oldestRow.Code][0];
            var pendingDays = oldPending.Sum(r => r.PendingDays);
            var single = oldPending.Sum(r => r.SinglePendingDays);
            Add(all, ctx, "hr-biometric", "البصمة",
                $"{titlePrefix}معالجة بصمة قديمة ناقصة", "ملخص البصمة القديمة",
                $"{oldPending.Count} موظف، {pendingDays} يوم ناقص المعالجة، أقدمها {oldestDate:yyyy/MM/dd} ل{oldestEmployee.Name}"
                + (single > 0 ? $" — منها {single} يوم ببصمة واحدة" : ""),
                oldestDate,
                $"/attendance/logs?code={oldestRow.Code}&employeeId={oldestEmployee.Id}&from={oldestDate:yyyy-MM-dd}&to={recentFrom.AddDays(-1):yyyy-MM-dd}&search={Uri.EscapeDataString(oldestEmployee.Name)}",
                oldestEmployee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                subjectEmployeeId: oldestEmployee.Id,
                branchIdOverride: oldestEmployee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: "hr-biometric-old-pending-summary",
                roleInTask: roleLabel,
                referenceLabel: $"أقدم كود {oldestRow.Code}",
                searchReference: oldestRow.Code.ToString());
        }
    }

    private async Task ShiftFollowUpTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var today = DateTime.Today;
        var employees = ctx.Employees.Values
            .Where(e => IsWorkingEmployee(e) && !e.PermanentlyExempt)
            .OrderBy(e => e.Name).ToList();
        if (employees.Count == 0) return;
        var employeeIds = employees.Select(e => e.Id).ToList();
        var shifts = new List<(int EmployeeId, DateTime EffectiveFrom, DateTime? EffectiveTo)>();
        foreach (var chunk in employeeIds.Chunk(500))
        {
            var rows = await db.EmployeeShifts.AsNoTracking()
                .Where(s => chunk.Contains(s.EmployeeId)
                            && (s.EffectiveTo == null || s.EffectiveTo >= today))
                .Select(s => new { s.EmployeeId, s.EffectiveFrom, s.EffectiveTo })
                .ToListAsync();
            shifts.AddRange(rows.Select(r => (r.EmployeeId, r.EffectiveFrom, r.EffectiveTo)));
        }
        var shiftsByEmployee = shifts.GroupBy(s => s.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var followUpOnly = ctx.IsHrOperation
            && !ctx.Permissions.Contains("frm_EmpolyeeShifts:Edit")
            && !ctx.Permissions.Contains("frm_EmpolyeeShifts:Add");

        foreach (var employee in employees)
        {
            shiftsByEmployee.TryGetValue(employee.Id, out var employeeShifts);
            employeeShifts ??= new();
            var current = employeeShifts.Count(s =>
                s.EffectiveFrom.Date <= today
                && (s.EffectiveTo == null || s.EffectiveTo.Value.Date >= today));
            var overlaps = new List<DateTime>();
            for (var i = 0; i < employeeShifts.Count; i++)
            for (var j = i + 1; j < employeeShifts.Count; j++)
            {
                var start = employeeShifts[i].EffectiveFrom.Date > employeeShifts[j].EffectiveFrom.Date
                    ? employeeShifts[i].EffectiveFrom.Date : employeeShifts[j].EffectiveFrom.Date;
                var endI = employeeShifts[i].EffectiveTo?.Date ?? DateTime.MaxValue.Date;
                var endJ = employeeShifts[j].EffectiveTo?.Date ?? DateTime.MaxValue.Date;
                var end = endI < endJ ? endI : endJ;
                if (start <= end && end >= today) overlaps.Add(start);
            }

            if (current == 1 && overlaps.Count == 0) continue;
            var problems = new List<string>();
            if (current == 0) problems.Add("لا شيفت ساريًا اليوم");
            if (current > 1) problems.Add($"{current} شيفتات سارية في اليوم نفسه");
            if (overlaps.Count > 0) problems.Add("فترات شيفت متداخلة");
            if (followUpOnly) problems.Add("متابعة فقط، والتعديل لمدير الموارد البشرية");
            var due = overlaps.Count > 0 && overlaps.Min() > today ? overlaps.Min() : today;
            Add(all, ctx, "hr-shift", "الشيفتات",
                followUpOnly
                    ? (current == 0 ? "متابعة تعيين شيفت موظف" : "متابعة تعارض شيفت موظف")
                    : (current == 0 ? "تعيين شيفت موظف" : "مراجعة تعارض شيفت موظف"),
                employee.Name, string.Join(" — ", problems), due,
                $"/shifts?employeeId={employee.Id}&search={Uri.EscapeDataString(employee.Name)}",
                employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-shift:{employee.Id}",
                roleInTask: followUpOnly ? "متابعة فقط" : "مراجعة الشيفت",
                referenceLabel: $"موظف {employee.Id}",
                searchReference: employee.Id.ToString());
        }
    }

    private Task EmployeeDataTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var followUpOnly = ctx.IsHrOperation
            && !ctx.Permissions.Contains("frm_Employeeslist:Edit");
        foreach (var employee in ctx.Employees.Values
                     .Where(IsWorkingEmployee).OrderBy(e => e.Name))
        {
            var missing = new List<string>();
            if (employee.BranchId == null) missing.Add("الفرع");
            if (string.IsNullOrWhiteSpace(employee.Department)) missing.Add("القسم");
            if (string.IsNullOrWhiteSpace(employee.JobTitle)) missing.Add("المسمى الوظيفي");
            if (employee.ManagerId == null) missing.Add("المدير المباشر");
            if (!employee.HasNationalId) missing.Add("الرقم القومي الصحيح المكوّن من أرقام فقط");
            if (!employee.HasMobile) missing.Add("رقم الهاتف");
            if (employee.HireDate == null) missing.Add("تاريخ التعيين");
            if (employee.BioCode == null && !employee.PermanentlyExempt) missing.Add("كود البصمة");
            if (missing.Count == 0) continue;

            Add(all, ctx, "hr-employee-data", "بيانات الموظفين",
                followUpOnly ? "متابعة استكمال بيانات موظف" : "استكمال بيانات موظف",
                employee.Name,
                "الناقص: " + string.Join("، ", missing)
                + (followUpOnly ? " — متابعة فقط، والتعديل لمدير الموارد البشرية" : ""),
                null,
                $"/employees/profile/{employee.Id}?employeeId={employee.Id}&search={Uri.EscapeDataString(employee.Name)}",
                employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.HrManager),
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-employee-data:{employee.Id}",
                roleInTask: followUpOnly ? "متابعة فقط" : "استكمال البيانات",
                referenceLabel: $"موظف {employee.Id}",
                searchReference: employee.Id.ToString());
        }
        return Task.CompletedTask;
    }

    private async Task MaintenanceCauserTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var items = await QueryMaintenanceAsync(db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => !m.IsVoided
                        && m.Status != DeliveryMaintenanceStatuses.Cancelled
                        && m.CostBearer == MaintenanceVocab.BearerCompany
                        && m.PenaltyDecision == null && m.PenaltyId == null));
        CacheMaintenance(ctx, items);
        await EnsureTransactionsAsync(db, ctx, items.Select(m => m.TransactionId));

        foreach (var item in items)
        {
            var tx = ctx.Transactions.GetValueOrDefault(item.TransactionId);
            var partyId = item.PartyId ?? tx?.PartyId;
            var client = partyId is int pid ? ClientName(ctx, pid) : "عميل";
            var causerMissing = item.ResponsibleEmployeeId == null;
            var delivered = item.ClientDeliveredAt.HasValue
                || item.Status == DeliveryMaintenanceStatuses.Redelivered;
            var followUpOnly = ctx.IsHrOperation && !causerMissing;
            var owners = causerMissing
                ? DecisionOwners(ctx, new[]
                    {
                        SystemRoles.ProductionManager, SystemRoles.HrOperation,
                        SystemRoles.Admin, SystemRoles.HrManager
                    })
                : DecisionOwners(ctx, new[]
                    {
                        SystemRoles.HrManager, SystemRoles.ProductionManager, SystemRoles.Admin
                    }, item.ResponsibleEmployeeId);
            var detail = ShortText(item.IssueDescription)
                + (causerMissing
                    ? " — لم يُحدد المتسبب بعد"
                    : " — المتسبب محدد وبانتظار حسم الجزاء أو الإعفاء")
                + (delivered ? " — سُلّمت الصيانة للعميل وبقي حسم الجزاء أو الإعفاء" : "")
                + (followUpOnly ? " — متابعة فقط، والحسم لمدير الموارد البشرية أو مدير الإنتاج" : "");
            var subjectBranch = item.ResponsibleEmployeeId is int subjectId
                && ctx.Employees.TryGetValue(subjectId, out var subject)
                ? subject.BranchId : tx?.BranchId;
            Add(all, ctx, "hr-maintenance-causer", "متسبب الصيانة",
                causerMissing ? "تحديد متسبب صيانة للجزاء"
                    : followUpOnly ? "متابعة حسم جزاء صيانة على الشركة"
                    : "حسم جزاء صيانة على الشركة",
                client, detail,
                delivered ? item.ClientDeliveredAt ?? item.ClosedAt ?? item.DueDate
                    : item.DueDate ?? item.CreatedAt.AddDays(7),
                $"/delivery-maintenance?maintenanceId={item.MaintenanceId}",
                tx?.BranchId,
                employeeIds: owners,
                audienceRoleKeys: causerMissing
                    ? new[]
                    {
                        SystemRoles.Admin, SystemRoles.ProductionManager,
                        SystemRoles.HrManager, SystemRoles.HrOperation
                    }
                    : new[]
                    {
                        SystemRoles.Admin, SystemRoles.ProductionManager,
                        SystemRoles.HrManager, SystemRoles.HrOperation
                    },
                displayEmployeeName: owners.Count == 0 ? "بلا صاحب حسم مؤهل" : null,
                escalationEmployeeIds: owners,
                subjectEmployeeId: item.ResponsibleEmployeeId,
                branchIdOverride: subjectBranch,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-maintenance-causer:{item.MaintenanceId}",
                roleInTask: causerMissing ? "تحديد المتسبب"
                    : followUpOnly ? "متابعة فقط" : "حسم الجزاء / الإعفاء",
                approval: !followUpOnly,
                referenceLabel: $"صيانة {item.MaintenanceId}",
                searchReference: item.MaintenanceId.ToString(),
                excludeEmployeeIds: item.ResponsibleEmployeeId is int excluded
                    ? new[] { excluded } : null);
        }
    }

    // ---- المهام العامة (مدمجة في «مهامي») ----

    private async Task GeneralTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all, SystemTasksView view)
    {
        var mentionedIds = new HashSet<int>();
        if (ctx.EmployeeId is int me)
        {
            await TryAsync(async () =>
            {
                mentionedIds = (await db.TaskCommentMentions.AsNoTracking()
                    .Where(m => m.MentionedEmployeeId == me
                                && m.Comment.Task.TaskScope == TaskScopes.General)
                    .Select(m => m.Comment.TaskId).Distinct().ToListAsync()).ToHashSet();
            }, view, "إشارات المهام العامة", new[] { SystemTaskScope.Mine }, all);
        }

        var recentClosedFrom = DateTime.Today.AddDays(-90);
        var openTasks = await db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                        && t.Status != "Completed" && t.Status != "Cancelled")
            .Select(t => new GeneralRow(t.TaskId, t.AssignedTo, t.DueDate, t.DueTime,
                t.TaskDescription, t.Status, t.Priority, t.CreatedBy, t.CreatedAt, t.PartyId,
                t.LinkedEntityType, t.LinkedEntityId, t.LinkedEntityTitle,
                t.CompletedDate, t.CancelledAt,
                t.TaskType != null ? (t.TaskType.TaskTypeNameAr ?? t.TaskType.TaskTypeName) : null))
            .ToListAsync();
        // المكتملة/الملغية الحديثة فقط وبحد واضح؛ لا تاريخ كامل افتراضيًا.
        var closedTasks = new List<GeneralRow>();
        try
        {
        closedTasks = (await db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                        && (t.Status == "Completed" || t.Status == "Cancelled")
                        && ((t.CompletedDate != null && t.CompletedDate >= recentClosedFrom)
                            || (t.CancelledAt != null && t.CancelledAt >= recentClosedFrom)
                            || (t.CompletedDate == null && t.CancelledAt == null
                                && t.DueDate >= recentClosedFrom)))
            .OrderByDescending(t => t.CompletedDate ?? t.CancelledAt ?? t.DueDate)
            .Take(200)
            .Select(t => new GeneralRow(t.TaskId, t.AssignedTo, t.DueDate, t.DueTime,
                t.TaskDescription, t.Status, t.Priority, t.CreatedBy, t.CreatedAt, t.PartyId,
                t.LinkedEntityType, t.LinkedEntityId, t.LinkedEntityTitle,
                t.CompletedDate, t.CancelledAt,
                t.TaskType != null ? (t.TaskType.TaskTypeNameAr ?? t.TaskType.TaskTypeName) : null))
            .ToListAsync()).ToList();
        }
        catch
        {
            AddSourceUnavailable(view, "المهام العامة المغلقة حديثًا",
                new[] { SystemTaskScope.Mine, SystemTaskScope.Team,
                    SystemTaskScope.Branch, SystemTaskScope.All });
        }
        var tasks = openTasks.Concat(closedTasks)
            .GroupBy(t => t.TaskId).Select(g => g.First()).ToList();

        var linkedTransactionIds = tasks
            .Where(t => t.LinkedEntityId.HasValue
                        && t.LinkedEntityType is GeneralTaskLinks.Invoice
                            or GeneralTaskLinks.Delivery or GeneralTaskLinks.JobOrder
                            or GeneralTaskLinks.ExecutionOrder)
            .Select(t => t.LinkedEntityId!.Value).ToList();
        await EnsureTransactionsAsync(db, ctx, linkedTransactionIds);
        var linkedMaintenanceIds = tasks
            .Where(t => t.LinkedEntityType == GeneralTaskLinks.Maintenance
                        && t.LinkedEntityId.HasValue)
            .Select(t => t.LinkedEntityId!.Value).Distinct().ToList();
        await EnsureMaintenanceByIdsAsync(db, ctx, linkedMaintenanceIds);
        await EnsureTransactionsAsync(db, ctx, linkedMaintenanceIds
            .Where(id => ctx.MaintenanceById.ContainsKey(id))
            .Select(id => ctx.MaintenanceById[id].TransactionId));
        var maintenanceBranches = linkedMaintenanceIds
            .Where(id => ctx.MaintenanceById.ContainsKey(id))
            .ToDictionary(id => id, id => ctx.Transactions
                .GetValueOrDefault(ctx.MaintenanceById[id].TransactionId)?.BranchId);

        var legacyTasks = tasks
            .Select(t => new
            {
                Task = t,
                Kind = GeneralTaskLinks.AssignmentKindFor(
                    t.LinkedEntityTitle, t.TaskDescription, t.LinkedEntityType),
                PartyId = t.LinkedEntityType is GeneralTaskLinks.Customer
                        or GeneralTaskLinks.EngineerAssignment
                        or GeneralTaskLinks.DesignAssignment
                    ? t.LinkedEntityId ?? t.PartyId
                    : t.PartyId
            })
            .Where(x => x.Kind != null && x.PartyId.HasValue)
            .ToList();
        var legacyByTaskId = legacyTasks
            .GroupBy(x => x.Task.TaskId)
            .ToDictionary(g => g.Key, g => g.First());
        var legacyKeepIds = legacyTasks
            .GroupBy(x => (x.PartyId!.Value, x.Kind!))
            .ToDictionary(g => g.Key, g => g
                .OrderBy(x => x.Task.Status == "Completed" || x.Task.Status == "Cancelled")
                .ThenBy(x => x.Task.DueDate).ThenByDescending(x => x.Task.CreatedAt)
                .First().Task.TaskId);
        var systemFollowUpKeys = all.Select(t => t.FollowUpKey)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var followUpKeepIds = tasks
            .Where(t => t.LinkedEntityType == GeneralTaskLinks.FollowUp
                        && t.Status != "Completed" && t.Status != "Cancelled")
            .Select(t => new
            {
                Task = t,
                Key = GeneralTaskLinks.ParseFollowUpTitle(t.LinkedEntityTitle).Key
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .GroupBy(x => x.Key!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g
                .OrderBy(x => x.Task.DueDate).ThenByDescending(x => x.Task.CreatedAt)
                .First().Task.TaskId, StringComparer.OrdinalIgnoreCase);

        foreach (var t in tasks)
        {
            if (t.LinkedEntityType == GeneralTaskLinks.FollowUp
                && t.Status != "Completed" && t.Status != "Cancelled")
            {
                var followUpKey = GeneralTaskLinks.ParseFollowUpTitle(t.LinkedEntityTitle).Key;
                if (!string.IsNullOrWhiteSpace(followUpKey)
                    && (systemFollowUpKeys.Contains(followUpKey)
                        || (followUpKeepIds.TryGetValue(followUpKey, out var followUpKeepId)
                            && t.TaskId != followUpKeepId)))
                    continue;
                // حُلّ المصدر فاختفت مهمة النظام: يُخفى التصعيد بدل بقائه
                // مفتوحًا بلا سبب، بشرط أن يكون المصدر قد جُمع فعلًا لهذا
                // العارض ولم يتعذر مصدر ما (غياب الجمع لا يعني الحل).
                if (!string.IsNullOrWhiteSpace(followUpKey)
                    && !systemFollowUpKeys.Contains(followUpKey)
                    && view.SourcesUnavailable.Count == 0
                    && (ctx.IsAdmin || ctx.CanHumanResources || ctx.CanFactoryFollowUp
                        || followUpKey.StartsWith("job-order", StringComparison.OrdinalIgnoreCase)
                        || followUpKey.StartsWith("stage:", StringComparison.OrdinalIgnoreCase)
                        || followUpKey.StartsWith("plan", StringComparison.OrdinalIgnoreCase)
                        || followUpKey.StartsWith("sample-order:", StringComparison.OrdinalIgnoreCase)
                        || followUpKey.StartsWith("execution-order:", StringComparison.OrdinalIgnoreCase)))
                    continue;
            }
            if (legacyByTaskId.TryGetValue(t.TaskId, out var legacy)
                && legacy.PartyId is int legacyPartyId)
            {
                ctx.Seats.TryGetValue(legacyPartyId, out var seat);
                var isDesign = legacy.Kind == GeneralTaskLinks.DesignKind;
                var seatFilled = isDesign
                    ? SeatIsValid(ctx, seat.Design, SystemRoles.DesignEngineer)
                    : SeatIsValid(ctx, seat.Execution, SystemRoles.ExecutionEngineer);
                var systemExists = isDesign
                    ? ctx.DesignAssignmentPartyIds.Contains(legacyPartyId)
                    : ctx.ExecutionAssignmentPartyIds.Contains(legacyPartyId);
                if (seatFilled || systemExists)
                    continue;
                // إن بقيت بلا مهمة نظام ولا مقعد ممتلئ، تظهر واحدة فقط
                // لكل عميل ونوع إسناد ولا تتكرر المهام القديمة.
                if (legacyKeepIds.TryGetValue((legacyPartyId, legacy.Kind!), out var keepId)
                    && t.TaskId != keepId)
                    continue;
            }

            var creator = !string.IsNullOrWhiteSpace(t.CreatedBy)
                && ctx.UsersByName.TryGetValue(t.CreatedBy, out var cu) ? cu : null;
            var userIds = new List<int>();
            if (creator != null) userIds.Add(creator.Id);
            var mentioned = mentionedIds.Contains(t.TaskId);
            if (mentioned && ctx.UserId > 0) userIds.Add(ctx.UserId);
            var assignedName = ctx.Employees.TryGetValue(t.AssignedTo, out var emp)
                ? emp.Name : "غير محدد";
            var branchId = emp?.BranchId;
            int? documentBranchId = null;
            if (t.LinkedEntityId is int linkedId)
            {
                if (t.LinkedEntityType is GeneralTaskLinks.Invoice
                        or GeneralTaskLinks.Delivery or GeneralTaskLinks.JobOrder
                        or GeneralTaskLinks.ExecutionOrder)
                    documentBranchId = ctx.Transactions.GetValueOrDefault(linkedId)?.BranchId;
                else if (t.LinkedEntityType == GeneralTaskLinks.Maintenance)
                    documentBranchId = maintenanceBranches.GetValueOrDefault(linkedId);
            }
            var relation = ctx.EmployeeId == t.AssignedTo ? "مسؤول عن التنفيذ"
                : creator?.Id == ctx.UserId ? "أنشأته"
                : mentioned ? "ذُكرت في تعليق"
                : "مسؤول عن التنفيذ";
            var linkedDisplayTitle = t.LinkedEntityType == GeneralTaskLinks.FollowUp
                ? GeneralTaskLinks.FollowUpDisplayTitle(t.LinkedEntityTitle)
                : t.LinkedEntityTitle;
            var detailParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(t.TypeName)) detailParts.Add(t.TypeName!);
            if (!string.IsNullOrWhiteSpace(linkedDisplayTitle)) detailParts.Add(linkedDisplayTitle!);
            if (!string.IsNullOrWhiteSpace(t.CreatedBy)) detailParts.Add($"من: {t.CreatedBy}");
            if (mentioned) detailParts.Add("ذُكرت في تعليق");
            var referenceLabel = !string.IsNullOrWhiteSpace(linkedDisplayTitle)
                ? linkedDisplayTitle!
                : t.LinkedEntityId.HasValue
                    ? $"{GeneralTaskLinks.LabelFor(t.LinkedEntityType)} {t.LinkedEntityId.Value}"
                    : $"مهمة {t.TaskId}";
            all.Add(new SystemTaskItem
            {
                Kind = "general",
                GeneralTaskId = t.TaskId,
                GeneralStatus = t.Status,
                Priority = NormalizePriority(t.Priority),
                PriorityRank = PriorityRank(t.Priority),
                CreatedByName = t.CreatedBy ?? "",
                SourceKey = "general",
                SourceLabel = "عامة",
                Title = string.IsNullOrWhiteSpace(t.TaskDescription) ? "مهمة بلا وصف" : t.TaskDescription,
                ClientName = !string.IsNullOrWhiteSpace(linkedDisplayTitle) ? linkedDisplayTitle!
                    : t.PartyId is int pid ? ClientName(ctx, pid) : "—",
                Detail = string.Join(" — ", detailParts),
                DueDate = t.DueTime.HasValue ? t.DueDate.Date.Add(t.DueTime.Value.ToTimeSpan()) : t.DueDate,
                Route = $"/my-tasks?tab=general&taskId={t.TaskId}",
                BranchId = branchId,
                BranchIds = branchId is int b0 ? new List<int> { b0 } : new(),
                BranchName = branchId is int bid && ctx.BranchNames.TryGetValue(bid, out var bn) ? bn : "",
                DocumentBranchId = documentBranchId,
                DocumentBranchName = documentBranchId is int dbid
                    && ctx.BranchNames.TryGetValue(dbid, out var dbn) ? dbn : "",
                EmployeeIds = t.AssignedTo > 0 ? new List<int> { t.AssignedTo } : new(),
                UserIds = userIds.Distinct().ToList(),
                EmployeeName = assignedName,
                EmployeeNames = t.AssignedTo > 0
                    ? new Dictionary<int, string> { [t.AssignedTo] = assignedName } : new(),
                RoleInTask = relation,
                IsCompleted = t.Status == "Completed",
                IsCancelled = t.Status == "Cancelled",
                FollowUpKey = $"general:{t.TaskId}",
                ReferenceLabel = referenceLabel,
                SearchReference = (t.LinkedEntityId ?? t.PartyId ?? t.TaskId).ToString()
            });
        }
    }

    // ------------------------------------------------------------ أدوات

    private static string NormalizePriority(string? priority) => priority?.Trim() switch
    {
        "Urgent" => "Urgent",
        "High" => "High",
        "Low" => "Low",
        "Medium" or "Normal" => "Medium",
        _ => "Medium"
    };

    private static int PriorityRank(string? priority) => NormalizePriority(priority) switch
    {
        "Urgent" => 0,
        "High" => 1,
        "Medium" => 2,
        _ => 3
    };

    private ClaimsPrincipal PrincipalFor(Viewer ctx, UserRow user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new("UserId", user.Id.ToString()),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(user.Role) ? "User" : user.Role)
        };
        if (ctx.PermissionsByUser.TryGetValue(user.Id, out var permissions))
            claims.AddRange(permissions.Select(p => new Claim("Permission", p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "SystemTasks"));
    }

    private bool EmployeeCanOpen(Viewer ctx, int? employeeId, string destination,
        UserRow? onlyUser = null)
    {
        var users = onlyUser != null
            ? new[] { onlyUser }
            : employeeId is int id && ctx.UsersByEmployee.TryGetValue(id, out var linked)
                ? linked.ToArray() : Array.Empty<UserRow>();
        foreach (var user in users)
        {
            if (user.EmployeeId is int empId
                && (!ctx.Employees.TryGetValue(empId, out var employee)
                    || !IsWorkingEmployee(employee)))
                continue;
            var principal = PrincipalFor(ctx, user);
            var probe = new SystemTaskItem { Restriction = destination };
            var probeCtx = new Viewer
            {
                Principal = principal,
                UserId = user.Id,
                Username = user.Username,
                Role = user.Role,
                EmployeeId = user.EmployeeId,
                Permissions = ctx.PermissionsByUser.GetValueOrDefault(user.Id)
                    ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                PurchaseAllowed = MaterialGates.CanViewAllPurchaseRequests(principal)
                    || MaterialGates.CanCreatePurchaseRequest(principal)
            };
            if (CanOpenDestination(probeCtx, probe)) return true;
        }
        return false;
    }

    private void Add(List<SystemTaskItem> all, Viewer ctx,
        string sourceKey, string sourceLabel, string title, string clientName,
        string? detail, DateTime? due, string route, int? branchId,
        int? employeeId = null, List<int>? employeeIds = null, int? userId = null,
        string? roleKey = null, string roleInTask = "", bool approval = false,
        string? unassignedLabel = null, string? restriction = null,
        string? substituteRoleKey = null, string area = "", bool hrOperational = false,
        IEnumerable<string>? audienceRoleKeys = null, string? displayEmployeeName = null,
        IEnumerable<int>? escalationEmployeeIds = null, int? subjectEmployeeId = null,
        int? branchIdOverride = null, string? followUpKey = null,
        string? referenceLabel = null, string? searchReference = null,
        string? priority = null, bool dueIsDeliveryDate = false,
        DateTime? transactionDate = null, IEnumerable<int>? branchIdsOverride = null,
        int? destinationOwnerEmployeeId = null, string? destinationCreator = null,
        IEnumerable<int>? excludeEmployeeIds = null)
    {
        var empIds = (employeeIds ?? new List<int>())
            .Concat(employeeId is int e ? new[] { e } : Array.Empty<int>())
            .Where(id => id > 0).Distinct().ToList();
        var userIds = userId is int u && u > 0 ? new List<int> { u } : new List<int>();
        var audience = (audienceRoleKeys ?? Array.Empty<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // مهمة دور بلا مسؤولين محددين: أصحاب الدور هم المسؤولون
        // المعروضون، حتى يراها مديرهم في فريقه ويراها صاحبها في مهامه.
        if (empIds.Count == 0 && roleKey != null
            && ctx.RoleHolders.TryGetValue(NormalizeRole(roleKey), out var holders))
        {
            empIds = holders.Where(h => h.EmployeeId is > 0)
                .Select(h => h.EmployeeId!.Value).Distinct().ToList();
            userIds.AddRange(holders.Select(h => h.Id));
        }

        var names = empIds
            .Select(id => ctx.Employees.TryGetValue(id, out var emp) ? emp.Name : null)
            .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).ToList();
        var employeeName = !string.IsNullOrWhiteSpace(displayEmployeeName)
            ? displayEmployeeName!
            : names.Count switch
            {
                0 => !string.IsNullOrWhiteSpace(unassignedLabel) ? unassignedLabel! : "غير مسندة بعد",
                1 => names[0],
                2 => string.Join("، ", names),
                _ => $"{names[0]} و{names.Count - 1} آخرون"
            };
        // فرع المسؤول وفرع المستند منفصلان؛ نطاق الفرع يقبل أيًا منهما.
        var branchIds = empIds
            .Select(id => ctx.Employees.TryGetValue(id, out var emp) ? emp.BranchId : null)
            .Where(b => b != null).Select(b => b!.Value).Distinct().ToList();
        if (branchIdsOverride != null)
            branchIds = branchIds.Concat(branchIdsOverride)
                .Where(b => b > 0).Distinct().ToList();
        if (branchIds.Count == 0 && branchIdOverride is int subjectBranch)
            branchIds.Add(subjectBranch);
        var shownDue = dueIsDeliveryDate
            ? DisplayDeliveryDate(ctx, due, transactionDate) : due;
        var effectivePriority = priority ?? (approval || (shownDue.HasValue && shownDue.Value.Date < DateTime.Today)
            ? "High"
            : shownDue.HasValue && shownDue.Value.Date == DateTime.Today ? "Medium" : "Normal");
        var escalation = (escalationEmployeeIds ?? Array.Empty<int>())
            .Where(id => id > 0).Distinct().ToList();
        if (escalation.Count == 0 && area is "hr" or "factory")
        {
            escalation = empIds.ToList();
            if (escalation.Count == 0 && roleKey != null)
                escalation = RoleEmployeeIds(ctx, roleKey);
            if (escalation.Count == 0 && audience.Count > 0)
                escalation = RoleEmployeeIds(ctx, audience.ToArray());
        }

        all.Add(new SystemTaskItem
        {
            SourceKey = sourceKey,
            SourceLabel = sourceLabel,
            Title = title,
            ClientName = string.IsNullOrWhiteSpace(clientName) ? "عميل" : clientName,
            Detail = detail ?? "",
            DueDate = shownDue,
            Route = route,
            BranchId = branchIds.Count == 1 ? branchIds[0] : null,
            BranchIds = branchIds,
            BranchName = string.Join("، ", branchIds
                .Select(id => ctx.BranchNames.TryGetValue(id, out var bn) ? bn : "")
                .Where(n => !string.IsNullOrWhiteSpace(n))),
            DocumentBranchId = branchId,
            DocumentBranchName = branchId is int dbid && ctx.BranchNames.TryGetValue(dbid, out var dbn) ? dbn : "",
            EmployeeIds = empIds,
            UserIds = userIds.Distinct().ToList(),
            RoleKey = roleKey,
            SubstituteRoleKey = substituteRoleKey,
            EmployeeName = employeeName,
            EmployeeNames = empIds.ToDictionary(
                id => id,
                id => ctx.Employees.TryGetValue(id, out var emp) ? emp.Name : "موظف"),
            RoleInTask = roleInTask,
            IsApproval = approval,
            Restriction = restriction,
            Area = area,
            HrOperational = hrOperational,
            AudienceRoleKeys = audience,
            EscalationEmployeeIds = escalation,
            SubjectEmployeeId = subjectEmployeeId,
            SubjectEmployeeName = subjectEmployeeId is int subjectId
                && ctx.Employees.TryGetValue(subjectId, out var subject) ? subject.Name : "",
            FollowUpKey = !string.IsNullOrWhiteSpace(followUpKey)
                ? followUpKey!
                : $"{sourceKey}:{route}:{title}:{string.Join(",", empIds)}:{roleKey}",
            ReferenceLabel = !string.IsNullOrWhiteSpace(referenceLabel)
                ? referenceLabel! : clientName,
            SearchReference = searchReference ?? "",
            Priority = NormalizePriority(effectivePriority),
            PriorityRank = PriorityRank(effectivePriority),
            DestinationOwnerEmployeeId = destinationOwnerEmployeeId,
            DestinationCreator = destinationCreator ?? "",
            ExcludeEmployeeIds = (excludeEmployeeIds ?? Array.Empty<int>())
                .Where(id => id > 0).Distinct().ToList()
        });
    }

    private static string ClientName(Viewer ctx, int partyId)
        => ctx.PartyNames.TryGetValue(partyId, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name : "عميل";

    private static int? EmployeeOfUser(Viewer ctx, int? userId)
        => userId is int id && ctx.UsersById.TryGetValue(id, out var u) ? u.EmployeeId : null;

    private static string NormalizeRole(string? role)
        => (role ?? "").Replace(" ", "").Replace("_", "").Replace("-", "").Trim();

    private static bool RoleIs(string? role, string wanted)
    {
        var actual = NormalizeRole(role);
        var target = NormalizeRole(wanted);
        if (string.Equals(actual, target, StringComparison.OrdinalIgnoreCase)) return true;
        return target.Equals(NormalizeRole(SystemRoles.DesignEngineer), StringComparison.OrdinalIgnoreCase)
                   && actual == "مهندستصميم"
               || target.Equals(NormalizeRole(SystemRoles.ExecutionEngineer), StringComparison.OrdinalIgnoreCase)
                   && actual == "مهندستنفيذ";
    }

    // ---- قراءة خام لجداول غير مربوطة في النموذج ----

    // فحص البنية يُخزَّن 30 ثانية كالسياق؛ جدول/عمود جديد يظهر
    // خلال نصف دقيقة على الأكثر، ولا استعلام فحص لكل مصدر وطلب.
    private async Task<bool> SchemaFlagAsync(db24804Context db, string key,
        Func<Task<int>> query)
    {
        var cacheKey = "systemtasks:schema:" + key;
        if (_cache != null && _cache.TryGetValue(cacheKey, out bool cached))
            return cached;
        var value = await query() == 1;
        _cache?.Set(cacheKey, value, ContextCacheTtl);
        return value;
    }

    private Task<bool> TableExistsAsync(db24804Context db, string table)
        => SchemaFlagAsync(db, "table:" + table, () => ScalarAsync(db,
            "SELECT CASE WHEN OBJECT_ID(@name, 'U') IS NULL THEN 0 ELSE 1 END",
            ("@name", "dbo." + table)));

    private Task<bool> ColumnExistsAsync(db24804Context db, string table, string column)
        => SchemaFlagAsync(db, "column:" + table + "." + column, () => ScalarAsync(db,
            "SELECT CASE WHEN COL_LENGTH(@table, @column) IS NULL THEN 0 ELSE 1 END",
            ("@table", "dbo." + table), ("@column", column)));

    private static async Task<int> ScalarAsync(db24804Context db, string sql,
        params (string Name, object Value)[] args)
    {
        var result = 0;
        await RawAsync(db, sql, r => result = r.IsDBNull(0) ? 0 : Convert.ToInt32(r.GetValue(0)), args);
        return result;
    }

    private static async Task RawInChunksAsync(db24804Context db, List<int> ids,
        Func<string, string> sqlForIds, Action<System.Data.Common.DbDataReader> read)
    {
        foreach (var chunk in ids.Where(id => id > 0).Distinct().Chunk(500))
            await RawAsync(db, sqlForIds(string.Join(",", chunk)), read);
    }

    private static async Task RawAsync(db24804Context db, string sql,
        Action<System.Data.Common.DbDataReader> read, params (string Name, object Value)[] args)
    {
        var conn = db.Database.GetDbConnection();
        var opened = conn.State != System.Data.ConnectionState.Open;
        if (opened) await conn.OpenAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in args)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = name;
                p.Value = value;
                cmd.Parameters.Add(p);
            }
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync()) read(reader);
        }
        finally
        {
            if (opened) await conn.CloseAsync();
        }
    }
}

public enum SystemTaskScope
{
    Mine,
    Team,
    Branch,
    HumanResources,
    FactoryFollowUp,
    All
}

public sealed class SystemTasksView
{
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public SystemTaskScope Scope { get; set; } = SystemTaskScope.Mine;
    public string ScopeName => SystemTasksService.ScopeName(Scope);
    public bool CanTeam { get; set; }
    public bool CanBranch { get; set; }
    public bool CanAll { get; set; }
    /// <summary>الأدمن والمدير العام ومدير الحسابات: يرون المهام العامة كلها ويتصرفون فيها.</summary>
    public bool CanManageGeneral { get; set; }
    public bool CanHumanResources { get; set; }
    public bool CanFactoryFollowUp { get; set; }
    public string EmployeeName { get; set; } = "";
    public int? EmployeeId { get; set; }
    public List<SystemTaskBranch> AllowedBranches { get; set; } = new();
    /// <summary>مصادر تعذر تحميلها في هذا الطلب — القائمة ناقصة ويجب إعلان ذلك.</summary>
    public List<string> SourcesUnavailable { get; set; } = new();
    /// <summary>المصادر المتعذرة مفصولة باسم النطاق الثابت mine/team/branch/hr/factory/all.</summary>
    public Dictionary<string, List<string>> SourcesUnavailableByScope { get; set; } = new();
    public List<SystemTaskItem> Tasks { get; set; } = new();
    public Dictionary<SystemTaskScope, List<SystemTaskItem>> ScopeTasks { get; set; } = new();
}

public sealed record SystemTaskBranch(int Id, string Name);

public sealed class SystemTaskItem
{
    public string Kind { get; set; } = "system";
    public int? GeneralTaskId { get; set; }
    public string GeneralStatus { get; set; } = "";
    public string Priority { get; set; } = "Medium";
    public int PriorityRank { get; set; } = 2;
    public string CreatedByName { get; set; } = "";
    public bool IsCompleted { get; set; }
    public bool IsCancelled { get; set; }
    public string BranchName { get; set; } = "";
    public string SourceKey { get; set; } = "";
    public string SourceLabel { get; set; } = "";
    public string Title { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime? DueDate { get; set; }
    public string Route { get; set; } = "/";
    public int? BranchId { get; set; }
    public List<int> BranchIds { get; set; } = new();
    public int? DocumentBranchId { get; set; }
    public string DocumentBranchName { get; set; } = "";
    public List<int> EmployeeIds { get; set; } = new();
    public List<int> UserIds { get; set; } = new();
    public string? RoleKey { get; set; }
    /// <summary>دور بديل يرى المهمة في «مهامي» دون أن يكون المسؤول المعروض (مسؤول الإنتاج بديل الجودة).</summary>
    public string? SubstituteRoleKey { get; set; }
    public string EmployeeName { get; set; } = "";
    public Dictionary<int, string> EmployeeNames { get; set; } = new();
    public string RoleInTask { get; set; } = "";
    public bool IsApproval { get; set; }
    public string? Restriction { get; set; }
    /// <summary>نطاق متابعة إضافي: hr للموارد البشرية، factory لمتابعة المصنع.</summary>
    public string Area { get; set; } = "";
    /// <summary>مهمة موارد بشرية تشغيلية تراها عمليات الموارد البشرية أيضًا.</summary>
    public bool HrOperational { get; set; }
    public List<string> AudienceRoleKeys { get; set; } = new();
    public List<int> EscalationEmployeeIds { get; set; } = new();
    public int? SubjectEmployeeId { get; set; }
    public string SubjectEmployeeName { get; set; } = "";
    public string FollowUpKey { get; set; } = "";
    public string ReferenceLabel { get; set; } = "";
    public string SearchReference { get; set; } = "";
    public int? DestinationOwnerEmployeeId { get; set; }
    public string DestinationCreator { get; set; } = "";
    public List<int> ExcludeEmployeeIds { get; set; } = new();

    public bool IsOverdue => !IsCompleted && !IsCancelled
        && DueDate.HasValue && DueDate.Value.Date < DateTime.Today;
    public bool IsDueToday => !IsCompleted && !IsCancelled
        && DueDate.HasValue && DueDate.Value.Date == DateTime.Today;
    public string Status => IsCompleted ? "completed"
        : IsCancelled ? "cancelled"
        : IsOverdue ? "overdue"
        : IsDueToday ? "due-today"
        : IsApproval ? "approval"
        : GeneralStatus == "In Progress" ? "in-progress" : "open";
    public string StatusLabel => IsCompleted ? "مكتملة"
        : IsCancelled ? "ملغية"
        : IsOverdue ? "متأخرة"
        : IsDueToday ? "مستحقة اليوم"
        : IsApproval ? "بانتظار الاعتماد"
        : GeneralStatus == "In Progress" ? "جاري التنفيذ" : "مفتوحة";
}
