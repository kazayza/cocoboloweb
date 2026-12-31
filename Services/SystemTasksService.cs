using System.Data.Common;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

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

    public SystemTasksService(IDbContextFactory<db24804Context> dbFactory)
        => _dbFactory = dbFactory;

    // ------------------------------------------------------------ النطاق

    public async Task<SystemTasksView> GetAsync(ClaimsPrincipal user, SystemTaskScope requested)
    {
        var view = new SystemTasksView();
        var username = user?.Identity?.Name?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(username))
        {
            view.Message = "سجّل الدخول أولًا.";
            return view;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var ctx = await LoadContextAsync(db, username);
        if (ctx == null)
        {
            view.Message = "حسابك غير مربوط بموظف. تواصل مع مدير النظام.";
            return view;
        }

        view.CanTeam = ctx.TeamIds.Count > 0;
        view.CanManageGeneral = ctx.CanManageGeneral;
        view.CanHumanResources = ctx.CanHumanResources;
        view.CanFactoryFollowUp = ctx.CanFactoryFollowUp;
        view.CanAll = ctx.IsAdmin || ctx.IsGeneralManager;
        // مدير الفرع يرى فرعه المسجل فقط؛ الأدمن والمدير العام يريان كل الفروع.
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

        var all = new List<SystemTaskItem>();
        await CollectAsync(db, ctx, all, view);

        List<SystemTaskItem> ForScope(SystemTaskScope sc) => all
            .Where(t => Visible(ctx, sc, t))
            .OrderBy(t => t.IsCompleted || t.IsCancelled)
            .ThenByDescending(t => t.IsOverdue)
            .ThenByDescending(t => t.IsDueToday)
            .ThenByDescending(t => t.IsApproval)
            .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
            .ThenBy(t => t.ClientName)
            .ToList();
        view.Tasks = ForScope(scope);
        view.ScopeTasks[SystemTaskScope.Mine] = ForScope(SystemTaskScope.Mine);
        if (view.CanTeam) view.ScopeTasks[SystemTaskScope.Team] = ForScope(SystemTaskScope.Team);
        if (view.CanBranch) view.ScopeTasks[SystemTaskScope.Branch] = ForScope(SystemTaskScope.Branch);
        if (view.CanHumanResources) view.ScopeTasks[SystemTaskScope.HumanResources] = ForScope(SystemTaskScope.HumanResources);
        if (view.CanFactoryFollowUp) view.ScopeTasks[SystemTaskScope.FactoryFollowUp] = ForScope(SystemTaskScope.FactoryFollowUp);
        if (view.CanAll) view.ScopeTasks[SystemTaskScope.All] = ForScope(SystemTaskScope.All);
        view.Ready = true;
        return view;
    }

    private static bool Visible(Viewer ctx, SystemTaskScope scope, SystemTaskItem t)
    {
        if (t.Restriction == "purchase" && !ctx.PurchaseAllowed
            && !(scope == SystemTaskScope.Mine && ctx.EmployeeId is int owner
                 && t.EmployeeIds.Contains(owner)))
            return false;
        if (t.Restriction == "issue" && !ctx.IssueAllowed)
            return false;
        bool Mine() =>
            (t.Kind == "general" && ctx.CanManageGeneral)
            || t.AudienceRoleKeys.Any(role => RoleIs(ctx.Role, role))
            || (t.SubstituteRoleKey != null && RoleIs(ctx.Role, t.SubstituteRoleKey))
            || (ctx.EmployeeId is int me && t.EmployeeIds.Contains(me))
            || (ctx.UserId > 0 && t.UserIds.Contains(ctx.UserId))
            || (t.RoleKey != null && RoleIs(ctx.Role, t.RoleKey))
            // الأدمن يعتمد في مواضع كثيرة، فاعتمادات الأدوار في «مهامي» له.
            || (ctx.IsAdmin && t.IsApproval && t.RoleKey != null);

        return scope switch
        {
            SystemTaskScope.Mine => Mine(),
            SystemTaskScope.Team => t.EmployeeIds.Any(id => ctx.TeamIds.Contains(id)),
            SystemTaskScope.Branch => ctx.IsAdmin || ctx.IsGeneralManager
                || t.EmployeeIds.Any(id => ctx.BranchEmployeeIds.Contains(id))
                || t.BranchIds.Any(b => ctx.ManagedBranchIds.Contains(b)),
            SystemTaskScope.HumanResources => t.Area == "hr"
                && (ctx.IsHrManager || (ctx.IsHrOperation && t.HrOperational)),
            SystemTaskScope.FactoryFollowUp => t.Area == "factory" && ctx.CanFactoryFollowUp,
            SystemTaskScope.All => true,
            _ => Mine()
        };
    }

    // ------------------------------------------------------------ السياق

    private sealed class Viewer
    {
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
        public HashSet<int> TeamIds = new();
        public HashSet<int> ManagedBranchIds = new();
        public HashSet<int> BranchEmployeeIds = new();

        public Dictionary<int, EmployeeRow> Employees = new();
        public Dictionary<int, UserRow> UsersById = new();
        public Dictionary<string, UserRow> UsersByName = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, string> PartyNames = new();
        public Dictionary<int, string> BranchNames = new();
        public Dictionary<string, List<UserRow>> RoleHolders = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, (int? Design, int? Execution)> Seats = new();
        public Dictionary<int, OrderRow> Orders = new();
        public Dictionary<int, TxRow> Transactions = new();
    }

    private sealed record EmployeeRow(int Id, string Name, int? BranchId, int? ManagerId, string? JobTitle,
        string Status, string? Department, bool HasNationalId, bool HasMobile,
        DateTime? HireDate, int? BioCode, bool PermanentlyExempt);
    private sealed record UserRow(int Id, string Username, int? EmployeeId, string Role);
    private sealed record OrderRow(int Id, int TransactionId, string Status, DateTime DueDate, string? PeerStatus, string? PeerBy);
    private sealed record TxRow(int Id, int PartyId, int? BranchId, DateTime? DueDate, int? EmpId,
        int? DeliveryEmployeeId, bool? IsDelivered, string CreatedBy);

    private async Task<Viewer?> LoadContextAsync(db24804Context db, string username)
    {
        var employees = await db.Employees.AsNoTracking()
            .Select(e => new EmployeeRow(e.EmployeeId, e.FullName, e.BranchId, e.DirectManagerId, e.JobTitle,
                e.Status, e.Department,
                e.NationalId != null && e.NationalId.Trim().Length == 14,
                e.MobilePhone != null && e.MobilePhone.Trim() != "",
                e.HireDate, e.BioEmployeeId, e.IsPermanentlyExempt == true))
            .ToListAsync();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null)
            .Select(u => new UserRow(u.UserId, u.Username!, u.EmployeeId, u.Role ?? ""))
            .ToListAsync();

        var me = users.FirstOrDefault(u =>
            string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
        if (me == null) return null;

        var ctx = new Viewer
        {
            UserId = me.Id,
            Username = me.Username,
            Role = me.Role,
            EmployeeId = me.EmployeeId,
            Employees = employees.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First()),
            UsersById = users.GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First()),
            UsersByName = users.GroupBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase),
            PartyNames = (await db.Parties.AsNoTracking()
                    .Select(p => new { p.PartyId, p.PartyName }).ToListAsync())
                .GroupBy(p => p.PartyId).ToDictionary(g => g.Key, g => g.First().PartyName),
            BranchNames = (await db.Branches.AsNoTracking()
                    .Where(b => b.IsActive)
                    .Select(b => new { b.BranchId, BranchName = b.BranchNameAr }).ToListAsync())
                .GroupBy(b => b.BranchId).ToDictionary(g => g.Key, g => g.First().BranchName)
        };
        foreach (var u in users.Where(u => !string.IsNullOrWhiteSpace(u.Role)))
        {
            var key = NormalizeRole(u.Role);
            if (!ctx.RoleHolders.TryGetValue(key, out var list))
                ctx.RoleHolders[key] = list = new List<UserRow>();
            list.Add(u);
        }

        ctx.IsAdmin = RoleIs(ctx.Role, SystemRoles.Admin);
        ctx.IsGeneralManager = RoleIs(ctx.Role, SystemRoles.GeneralManager);
        ctx.IsHrManager = RoleIs(ctx.Role, SystemRoles.HrManager) || RoleIs(ctx.Role, "HRManager");
        ctx.IsHrOperation = RoleIs(ctx.Role, SystemRoles.HrOperation);
        ctx.CanHumanResources = ctx.IsHrManager || ctx.IsHrOperation;
        ctx.CanFactoryFollowUp = ctx.CanHumanResources;
        // التكليفات العامة: الأدمن والمدير العام ومدير الحسابات يرونها كلها
        // في «مهامي» (كما في شاشة التكليفات)، لا المسند إليهم فقط.
        ctx.CanManageGeneral = ctx.IsAdmin || ctx.IsGeneralManager
            || RoleIs(ctx.Role, SystemRoles.AccountManager);
        // قاعدة الخامات: طلبات الشراء للمصنع ومدير الحسابات والأدمن
        // والمحاسب فقط، وصرف الخامات لأمين المخزن معهم. المعرض
        // والمبيعات لا يرونها أبدًا — حتى لو كان الموظف مدير فرع أو
        // مديرًا مباشرًا لعامل في المصنع. الاستثناء الوحيد: مسودة
        // طلب صاحبها نفسه في «مهامي» (مسئول الإنتاج يطلب لنفسه).
        ctx.PurchaseAllowed = ctx.IsAdmin
            || RoleIs(ctx.Role, SystemRoles.AccountManager)
            || RoleIs(ctx.Role, SystemRoles.Account)
            || RoleIs(ctx.Role, "factory");
        ctx.IssueAllowed = ctx.PurchaseAllowed
            || RoleIs(ctx.Role, SystemRoles.MaterialStorekeeper);

        if (ctx.EmployeeId is int myId && ctx.Employees.TryGetValue(myId, out var myEmp))
        {
            ctx.EmployeeName = myEmp.Name;
            ctx.BranchId = myEmp.BranchId;

            // الفريق: المرؤوسون المباشرون ومن تحتهم (بحارس ضد الدورات).
            var frontier = new Queue<int>(new[] { myId });
            var seen = new HashSet<int> { myId };
            while (frontier.Count > 0)
            {
                var manager = frontier.Dequeue();
                foreach (var e in employees.Where(e => e.ManagerId == manager))
                    if (seen.Add(e.Id))
                    {
                        ctx.TeamIds.Add(e.Id);
                        frontier.Enqueue(e.Id);
                    }
            }

            ctx.ManagedBranchIds = (await db.Branches.AsNoTracking()
                    .Where(b => b.ManagerEmployeeId == myId && b.IsActive)
                    .Select(b => b.BranchId).ToListAsync())
                .ToHashSet();
            if (ctx.ManagedBranchIds.Count > 0)
                ctx.BranchEmployeeIds = employees
                    .Where(e => e.BranchId is int b && ctx.ManagedBranchIds.Contains(b))
                    .Select(e => e.Id).ToHashSet();
        }
        else if (ctx.IsAdmin || ctx.IsGeneralManager)
        {
            ctx.EmployeeName = me.Username;
        }
        else
        {
            // مستخدم بلا موظف مربوط: مهام دوره فقط في «مهامي».
            ctx.EmployeeName = me.Username;
        }

        // مقاعد مهندسي الجوب أوردر (جدول خام قد لا يوجد في بيئة قديمة).
        await TryAsync(async () =>
        {
            if (!await TableExistsAsync(db, "JobOrderEngineers")) return;
            await RawAsync(db,
                "SELECT PartyId, DesignEmployeeId, ExecutionEmployeeId FROM dbo.JobOrderEngineers",
                r =>
                {
                    ctx.Seats[r.GetInt32(0)] = (
                        r.IsDBNull(1) ? null : r.GetInt32(1),
                        r.IsDBNull(2) ? null : r.GetInt32(2));
                });
        });

        var orders = await db.ExecutionOrders.AsNoTracking()
            .Select(o => new OrderRow(o.ExecutionOrderId, o.TransactionId, o.Status, o.DueDate,
                o.PeerReviewStatus, o.PeerReviewBy))
            .ToListAsync();
        ctx.Orders = orders.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First());

        return ctx;
    }

    private async Task<TxRow?> TransactionAsync(db24804Context db, Viewer ctx, int id)
    {
        if (ctx.Transactions.TryGetValue(id, out var cached)) return cached;
        var tx = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionId == id)
            .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy))
            .FirstOrDefaultAsync();
        if (tx != null) ctx.Transactions[id] = tx;
        return tx;
    }

    // ------------------------------------------------------------ التجميع

    private async Task CollectAsync(db24804Context db, Viewer ctx,
        List<SystemTaskItem> all, SystemTasksView view)
    {
        await TryAsync(() => JobOrderTasksAsync(db, ctx, all), view, "مراجعة أمر التشغيل");
        await TryAsync(() => StageTasksAsync(db, ctx, all), view, "مراحل الإنتاج");
        await TryAsync(() => SampleTasksAsync(db, ctx, all), view, "العينة");
        await TryAsync(() => PlanInvitationTasksAsync(db, ctx, all), view, "دعوات خطة الإنتاج");
        await TryAsync(() => ComplaintTasksAsync(db, ctx, all), view, "الشكاوى");
        await TryAsync(() => MaintenanceTasksAsync(db, ctx, all), view, "الصيانة");
        await TryAsync(() => DeliveryTasksAsync(db, ctx, all), view, "التسليمات");
        await TryAsync(() => PurchaseRequestTasksAsync(db, ctx, all), view, "طلبات شراء الخامات");
        await TryAsync(() => MaterialIssueTasksAsync(db, ctx, all), view, "صرف الخامات");
        await TryAsync(() => CrmTasksAsync(db, ctx, all), view, "متابعات العملاء");
        await HumanResourcesTasksAsync(db, ctx, all, view);
        await TryAsync(() => GeneralTasksAsync(db, ctx, all), view, "التكليفات العامة");
    }

    /// <summary>
    /// مصدر يتعذر قراءته لا يُسقط الشاشة كلها، لكنه لا يختفي بصمت:
    /// يُسجَّل اسمه ليظهر للمستخدم أن القائمة ناقصة مصدرًا.
    /// </summary>
    private static async Task TryAsync(Func<Task> work,
        SystemTasksView? view = null, string? sourceLabel = null)
    {
        try { await work(); }
        catch
        {
            if (view != null && sourceLabel != null
                && !view.SourcesUnavailable.Contains(sourceLabel))
                view.SourcesUnavailable.Add(sourceLabel);
        }
    }

    // ---- مراجعة أمر التشغيل والصور الناقصة ----

    private async Task JobOrderTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Sale
                        && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                        && t.IsDelivered != true)
            .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy))
            .ToListAsync();
        foreach (var tx in invoices) ctx.Transactions[tx.Id] = tx;
        if (invoices.Count == 0) return;
        var invoiceIds = invoices.Select(i => i.Id).ToList();

        // حالة المراجعة لكل فاتورة (جدول خام).
        var states = new Dictionary<int, (string Phase, string? FactoryClose, string? ProductionClose, int Round)>();
        var clientApproved = new HashSet<int>();
        await TryAsync(async () =>
        {
            if (!await TableExistsAsync(db, "JobOrderReviewStates")) return;
            await RawAsync(db,
                "SELECT TransactionId, Phase, FactoryCloseKind, ProductionCloseKind, RoundNo " +
                "FROM dbo.JobOrderReviewStates WHERE TransactionId IN (" +
                string.Join(",", invoiceIds) + ")",
                r => states[r.GetInt32(0)] = (
                    r.IsDBNull(1) ? JobOrderReviewService.PhaseReviewing : r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.IsDBNull(4) ? 1 : r.GetInt32(4)));
            if (!await TableExistsAsync(db, "JobOrderReviews")) return;
            var lastKind = new Dictionary<int, (int Round, int Id, string Kind)>();
            await RawAsync(db,
                "SELECT TransactionId, RoundNo, ReviewId, Kind FROM dbo.JobOrderReviews " +
                "WHERE Kind IN ('ClientApproved','ClientChange') AND TransactionId IN (" +
                string.Join(",", invoiceIds) + ")",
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
        });

        var approvedInvoices = ctx.Orders.Values
            .Where(o => o.Status == "Approved").Select(o => o.TransactionId).ToHashSet();
        var orderDue = ctx.Orders.Values.GroupBy(o => o.TransactionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Id).First().DueDate);

        // لا نغرق الشاشة بكل فواتير البيع: المراجعة تبدأ بإسناد مهندس
        // أو بوجود حالة مراجعة مسجلة، وتنتهي باعتماد العميل أو الأمر.
        var included = invoices.Where(tx =>
        {
            if (approvedInvoices.Contains(tx.Id) || clientApproved.Contains(tx.Id))
                return false;
            ctx.Seats.TryGetValue(tx.PartyId, out var seat);
            return states.ContainsKey(tx.Id) || seat.Design != null || seat.Execution != null;
        }).ToList();

        // الصور المطلوبة الناقصة، مقسومة تصميمًا (3D) وتنفيذًا (رسم/تصنيع).
        var missing = included.Count == 0
            ? new Dictionary<int, (int Design, int Execution)>()
            : await MissingImagesAsync(db, included.Select(i => i.Id).ToList());

        foreach (var tx in included)
        {
            var hasState = states.TryGetValue(tx.Id, out var state);
            ctx.Seats.TryGetValue(tx.PartyId, out var seat);

            var phase = hasState ? state.Phase : JobOrderReviewService.PhaseReviewing;
            var client = ClientName(ctx, tx.PartyId);
            var due = orderDue.TryGetValue(tx.Id, out var od) ? od : tx.DueDate;
            var route = $"/factory/job-order-review-center/{tx.Id}";
            missing.TryGetValue(tx.Id, out var miss);

            if (phase == JobOrderReviewService.PhaseReviewing)
            {
                // مهندس الخطة المسند وحده؛ بلا إسناد المهمة لمدير
                // المصنع للتعيين، لا لكل مهندسي التنفيذ معًا.
                if (seat.Execution != null)
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "مراجعة أمر التشغيل وإنهاؤها", client,
                        miss.Execution > 0 ? $"صور مطلوبة ناقصة للتنفيذ: {miss.Execution}" : "الصور المطلوبة مكتملة",
                        due, route, tx.BranchId, employeeId: seat.Execution,
                        roleInTask: "مهندس التنفيذ");
                else
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "تعيين مهندس تنفيذ للعميل", client,
                        "لا مهندس تنفيذ مسندًا لهذا العميل بعد",
                        due, route + "?assign=execution", tx.BranchId,
                        roleKey: SystemRoles.FactoryManager,
                        area: "factory", followUpKey: $"job-order:{tx.Id}:execution-assignment",
                        escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                        roleInTask: "مدير المصنع", approval: true);
                if (miss.Design > 0 && seat.Design != null)
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "استكمال صورة 3D للمنتجات", client,
                        $"صور 3D ناقصة: {miss.Design}",
                        due, route, tx.BranchId, employeeId: seat.Design,
                        roleInTask: "مهندس التصميم");
                else if (miss.Design > 0)
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "تعيين مهندس تصميم للعميل", client,
                        $"لا مهندس تصميم مسندًا لهذا العميل بعد، وصور 3D ناقصة: {miss.Design}",
                        due, route, tx.BranchId,
                        roleKey: SystemRoles.FactoryManager,
                        roleInTask: "مدير المصنع", approval: true);
            }
            else if (phase == JobOrderReviewService.PhaseWaiting)
            {
                if (string.IsNullOrWhiteSpace(state.FactoryClose))
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "اعتماد مراجعة أمر التشغيل", client, "بانتظار إغلاق دور مدير المصنع",
                        due, route, tx.BranchId, roleKey: SystemRoles.FactoryManager,
                        roleInTask: "مدير المصنع", approval: true);
                if (string.IsNullOrWhiteSpace(state.ProductionClose))
                    Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                        "اعتماد مراجعة أمر التشغيل", client, "بانتظار إغلاق دور مدير الإنتاج",
                        due, route, tx.BranchId, roleKey: SystemRoles.ProductionManager,
                        roleInTask: "مدير الإنتاج", approval: true);
            }
            else if (phase == JobOrderReviewService.PhaseFollowUp)
            {
                var salesId = tx.EmpId
                    ?? (ctx.UsersByName.TryGetValue(tx.CreatedBy ?? "", out var creator)
                        ? creator.EmployeeId : null);
                var people = new[] { seat.Design, salesId }
                    .Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();
                Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                    "متابعة موافقة العميل على أمر التشغيل", client,
                    "تسجيل موافقة العميل أو طلب تعديله",
                    due, route, tx.BranchId, employeeIds: people,
                    roleKey: people.Count == 0 ? SystemRoles.Sales : null,
                    roleInTask: "مهندس التصميم والمبيعات");
            }
        }
    }

    private async Task<Dictionary<int, (int Design, int Execution)>> MissingImagesAsync(
        db24804Context db, List<int> invoiceIds)
    {
        var result = new Dictionary<int, (int, int)>();
        if (!await TableExistsAsync(db, "JobOrderImages")) return result;

        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => invoiceIds.Contains(d.TransactionId))
            .Select(d => new { d.DetailId, d.TransactionId, d.ProductId })
            .ToListAsync();
        if (details.Count == 0) return result;
        var productIds = details.Select(d => d.ProductId).Distinct().ToList();
        var components = await db.ProductComponents.AsNoTracking()
            .Where(c => productIds.Contains(c.ProductId))
            .Select(c => new { c.ComponentId, c.ProductId })
            .ToListAsync();
        // الخامات ليست قطعًا تُرسم (ComponentKind غير مربوط في النموذج).
        await TryAsync(async () =>
        {
            if (!await ColumnExistsAsync(db, "ProductComponents", "ComponentKind")
                || components.Count == 0) return;
            var materialIds = new HashSet<int>();
            await RawAsync(db,
                "SELECT ComponentID FROM dbo.ProductComponents WHERE ComponentKind = 'Material' " +
                "AND ComponentID IN (" + string.Join(",", components.Select(c => c.ComponentId).Distinct()) + ")",
                r => materialIds.Add(r.GetInt32(0)));
            components = components.Where(c => !materialIds.Contains(c.ComponentId)).ToList();
        });
        var componentsByProduct = components.GroupBy(c => c.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(c => c.ComponentId).ToList());

        var ready = new HashSet<string>();
        await RawAsync(db,
            "SELECT TransactionId, DetailId, ComponentId, ImageKind, Status FROM dbo.JobOrderImages " +
            "WHERE Status <> 'Superseded' AND TransactionId IN (" +
            string.Join(",", invoiceIds) + ")",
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

    private static int StagePenaltyDays(ProductionStage stage)
        => (stage.Penalty1At.HasValue ? 1 : 0)
           + (stage.Penalty2At.HasValue ? 2 : 0)
           + (stage.Penalty4At.HasValue ? 4 : 0);

    private static string StageFollowUpDetail(ProductionStage stage, string baseDetail)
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
        var plans = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.Status == "Saved")
            .Select(p => new { p.PlanId, p.ExecutionOrderId, p.PlanKind, p.MaintenanceId })
            .ToListAsync();
        if (plans.Count == 0) return;
        var planById = plans.ToDictionary(p => p.PlanId);
        var planIds = planById.Keys.ToList();
        var stages = await db.ProductionStages.AsNoTracking()
            .Where(s => planIds.Contains(s.PlanId))
            .ToListAsync();
        var stageById = stages.ToDictionary(s => s.StageId);
        var today = DateTime.Today;

        // عميل كل خطة وفرعها ومسارها.
        var planInfo = new Dictionary<int, (string Client, int? BranchId, string Route, bool Maintenance, int? PartyId, int? InvoiceId)>();
        foreach (var plan in plans)
        {
            var maintenance = plan.PlanKind == MaintenanceStagePlanService.KindMaintenance;
            if (maintenance)
            {
                string client = "صيانة";
                int? branch = null;
                int? partyId = null;
                if (plan.MaintenanceId is int mid)
                {
                    var item = await db.DeliveryMaintenanceItems.AsNoTracking()
                        .Where(m => m.MaintenanceId == mid)
                        .Select(m => new { m.PartyId, m.TransactionId })
                        .FirstOrDefaultAsync();
                    if (item != null)
                    {
                        var tx = await TransactionAsync(db, ctx, item.TransactionId);
                        partyId = item.PartyId ?? tx?.PartyId;
                        branch = tx?.BranchId;
                        if (partyId is int pid) client = ClientName(ctx, pid);
                    }
                }
                planInfo[plan.PlanId] = (client, branch, $"/factory/maintenance-plans/{plan.PlanId}", true, partyId, null);
            }
            else if (ctx.Orders.TryGetValue(plan.ExecutionOrderId, out var order))
            {
                var tx = await TransactionAsync(db, ctx, order.TransactionId);
                planInfo[plan.PlanId] = (
                    tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                    tx?.BranchId,
                    $"/factory/production-plans/{plan.ExecutionOrderId}",
                    false, tx?.PartyId, tx?.Id);
            }
        }

        foreach (var stage in stages)
        {
            if (!planInfo.TryGetValue(stage.PlanId, out var info)) continue;
            var source = info.Maintenance ? "صيانة" : "مراحل الإنتاج";
            var sourceKey = info.Maintenance ? "maintenance" : "stage";

            if (!ProductionStageStatusRules.IsDone(stage))
            {
                // مهمة المسؤول حين يحين وقتها: بدأت، أو تبدأ خلال أسبوع،
                // أو متأخرة. المراحل البعيدة لا تزحم الشاشة، إلا إن كانت
                // متأخرة أو تنتهي اليوم أو بلا مسؤول/جودة فتظهر لمتابعة
                // المصنع عند الموارد البشرية دون تكرار بطاقة ثانية.
                var actionable = ProductionStageStatusRules.StartedRecorded(stage.Status, stage.ActualStart)
                    || (stage.PlannedStart.HasValue && stage.PlannedStart.Value.Date <= today.AddDays(7));
                var followUp = (stage.PlannedEnd.HasValue && stage.PlannedEnd.Value.Date <= today)
                    || stage.WorkerUserId == null || stage.QualityUserId == null
                    || StagePenaltyDays(stage) > 0;
                if (!actionable && !followUp) continue;
                var started = ProductionStageStatusRules.StartedRecorded(stage.Status, stage.ActualStart);
                var workerEmployeeId = EmployeeOfUser(ctx, stage.WorkerUserId);
                var planned = stage.PlannedStart.HasValue
                    ? $"الموعد المخطط: {stage.PlannedStart.Value:yyyy/MM/dd} إلى {stage.PlannedEnd:yyyy/MM/dd}"
                    : "بلا مواعيد مخططة";
                Add(all, ctx, sourceKey, source,
                    started ? $"إنهاء مرحلة {stage.StageName}" : $"بدء مرحلة {stage.StageName}",
                    info.Client,
                    followUp ? StageFollowUpDetail(stage, planned) : planned,
                    stage.PlannedEnd, info.Route, info.BranchId,
                    userId: stage.WorkerUserId,
                    employeeId: workerEmployeeId,
                    audienceRoleKeys: stage.WorkerUserId == null
                        ? new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager } : null,
                    displayEmployeeName: stage.WorkerUserId == null ? "غير مسندة بعد" : null,
                    escalationEmployeeIds: workerEmployeeId is int workerId
                        ? new[] { workerId }
                        : RoleEmployeeIds(ctx, SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                    area: followUp ? "factory" : "",
                    followUpKey: $"stage:{stage.StageId}:work",
                    roleInTask: "مسؤول المرحلة",
                    unassignedLabel: stage.WorkerName);

                // غياب مسؤول الجودة عمل إسناد مستقل لمديري الإنتاج
                // والمصنع، ويظهر في متابعة المصنع دون أن يمنح الموارد
                // البشرية اعتماد الجودة.
                if (stage.QualityUserId == null && (actionable || followUp))
                    Add(all, ctx, sourceKey, source,
                        $"تعيين مسؤول جودة لمرحلة {stage.StageName}", info.Client,
                        StageFollowUpDetail(stage, planned),
                        stage.PlannedEnd, info.Route, info.BranchId,
                        audienceRoleKeys: new[] { SystemRoles.ProductionManager, SystemRoles.FactoryManager },
                        displayEmployeeName: "غير مسندة بعد",
                        escalationEmployeeIds: RoleEmployeeIds(ctx,
                            SystemRoles.ProductionManager, SystemRoles.FactoryManager),
                        area: "factory",
                        followUpKey: $"stage:{stage.StageId}:quality-assignment",
                        roleInTask: "مدير الإنتاج / مدير المصنع", approval: true);
                continue;
            }

            // انتهت: كل اعتماد ناقص بطاقة لصاحبه.
            if (stage.QualityStatus != "Approved")
                Add(all, ctx, sourceKey, source,
                    $"اعتماد جودة مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد الجودة"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    userId: stage.QualityUserId,
                    employeeId: EmployeeOfUser(ctx, stage.QualityUserId),
                    roleInTask: "مسؤول الجودة", approval: true,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:quality-approval",
                    escalationEmployeeIds: EmployeeOfUser(ctx, stage.QualityUserId) is int qualityId
                        ? new[] { qualityId }
                        : RoleEmployeeIds(ctx, SystemRoles.ProductionOfficer, SystemRoles.ProductionManager),
                    substituteRoleKey: SystemRoles.ProductionOfficer,
                    unassignedLabel: stage.QualityUserName);
            if (!stage.ProductionApprovedAt.HasValue)
                Add(all, ctx, sourceKey, source,
                    $"اعتماد مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مدير الإنتاج"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    roleKey: SystemRoles.ProductionManager,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:production-approval",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.ProductionManager),
                    roleInTask: "مدير الإنتاج", approval: true);
            if (!stage.FactoryApprovedAt.HasValue)
                Add(all, ctx, sourceKey, source,
                    $"اعتماد مرحلة {stage.StageName}", info.Client,
                    StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مدير المصنع"),
                    stage.PlannedEnd, info.Route, info.BranchId,
                    roleKey: SystemRoles.FactoryManager,
                    area: "factory", followUpKey: $"stage:{stage.StageId}:factory-approval",
                    escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                    roleInTask: "مدير المصنع", approval: true);
            if (!info.Maintenance && !stage.ExecutionApprovedAt.HasValue)
            {
                int? seat = info.PartyId is int pid && ctx.Seats.TryGetValue(pid, out var s)
                    ? s.Execution : null;
                if (seat != null)
                    Add(all, ctx, sourceKey, source,
                        $"اعتماد مرحلة {stage.StageName}", info.Client,
                        StageFollowUpDetail(stage, "المرحلة انتهت وبانتظار اعتماد مهندس التنفيذ المسند"),
                        stage.PlannedEnd, info.Route, info.BranchId,
                        employeeId: seat,
                        area: "factory", followUpKey: $"stage:{stage.StageId}:execution-approval",
                        escalationEmployeeIds: new[] { seat.Value },
                        roleInTask: "مهندس التنفيذ", approval: true);
                else
                    Add(all, ctx, sourceKey, source,
                        "تعيين مهندس تنفيذ للخطة", info.Client,
                        StageFollowUpDetail(stage, $"مرحلة {stage.StageName} انتهت ولا مهندس تنفيذ مسندًا للخطة"),
                        stage.PlannedEnd,
                        // إسناد مقعد مهندس التنفيذ في مركز المراجعة، لا في
                        // صفحة الخطة؛ المهمة تفتح لوحة الإسناد مباشرة.
                        info.InvoiceId is int assignInvoiceId
                            ? $"/factory/job-order-review-center/{assignInvoiceId}?assign=execution"
                            : info.Route,
                        info.BranchId,
                        roleKey: SystemRoles.FactoryManager,
                        roleInTask: "مدير المصنع", approval: true);
            }
        }

        // طلبات التعذر المعلقة: يغلقها مدير الإنتاج أو الأدمن.
        var excuses = await db.ProductionExcuses.AsNoTracking()
            .Where(e => e.Status == "Pending")
            .ToListAsync();
        foreach (var excuse in excuses)
        {
            if (!stageById.TryGetValue(excuse.StageId, out var stage)
                || !planInfo.TryGetValue(stage.PlanId, out var info)) continue;
            Add(all, ctx, "stage", "مراحل الإنتاج",
                $"طلب تعذر في مرحلة {stage.StageName}", info.Client,
                StageFollowUpDetail(stage, string.IsNullOrWhiteSpace(excuse.Note)
                    ? "طلب تعذر بانتظار قرار مدير الإنتاج" : excuse.Note),
                stage.PlannedEnd, info.Route, info.BranchId,
                roleKey: SystemRoles.ProductionManager,
                area: "factory", followUpKey: $"stage:{stage.StageId}:excuse:{excuse.ExcuseId}",
                escalationEmployeeIds: RoleEmployeeIds(ctx, SystemRoles.ProductionManager),
                roleInTask: "مدير الإنتاج", approval: true);
        }

        // طلبات تعديل تاريخ المرحلة: يقررها الأدمن وحده.
        var dateRequests = await db.ProductionStageDateRequests.AsNoTracking()
            .Where(r => r.Status == "Pending")
            .ToListAsync();
        foreach (var req in dateRequests)
        {
            if (!stageById.TryGetValue(req.StageId, out var stage)
                || !planInfo.TryGetValue(stage.PlanId, out var info)) continue;
            Add(all, ctx, "stage", "مراحل الإنتاج",
                $"طلب تعديل تاريخ مرحلة {stage.StageName}", info.Client,
                $"المطلوب: {req.NewStart:yyyy/MM/dd} إلى {req.NewEnd:yyyy/MM/dd} — {req.Reason}",
                stage.PlannedEnd, info.Route, info.BranchId,
                roleKey: SystemRoles.Admin,
                roleInTask: "مدير النظام", approval: true);
        }

        // مراجعة النظير لأمر التنفيذ.
        foreach (var order in ctx.Orders.Values.Where(o => o.PeerStatus == "Pending"))
        {
            var tx = await TransactionAsync(db, ctx, order.TransactionId);
            var reviewer = !string.IsNullOrWhiteSpace(order.PeerBy)
                && ctx.UsersByName.TryGetValue(order.PeerBy, out var u) ? u : null;
            Add(all, ctx, "job-order", "مراجعة أمر التشغيل",
                "مراجعة أمر تنفيذ زميل", tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                "تأكيد أمر التنفيذ أو إعادته بالأخطاء",
                order.DueDate, $"/factory/production-plans/{order.Id}", tx?.BranchId,
                userId: reviewer?.Id, employeeId: reviewer?.EmployeeId,
                roleKey: reviewer == null ? SystemRoles.FactoryManager : null,
                roleInTask: "مهندس التنفيذ", approval: true);
        }
    }

    // ---- العينة ----

    private async Task SampleTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        // عينة التنفيذ المطلوبة ولم تُسلّم (أعمدة خام على أمر التنفيذ).
        await TryAsync(async () =>
        {
            if (!await ColumnExistsAsync(db, "ExecutionOrders", "SampleRequired")) return;
            var rows = new List<(int OrderId, int TxId, string? Note, DateTime? Due, int? EmployeeId)>();
            await RawAsync(db,
                "SELECT ExecutionOrderId, TransactionId, SampleNote, SampleDueAt, SampleResponsibleEmployeeId " +
                "FROM dbo.ExecutionOrders WHERE SampleRequired = 1 AND SampleDeliveredAt IS NULL " +
                "AND Status <> 'Cancelled'",
                r => rows.Add((r.GetInt32(0), r.GetInt32(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetInt32(4))));
            foreach (var row in rows)
            {
                var tx = await TransactionAsync(db, ctx, row.TxId);
                Add(all, ctx, "sample", "العينة",
                    "تجهيز عينة العميل وتسليمها",
                    tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                    (row.Due.HasValue && row.Due.Value.Date < DateTime.Today
                        ? $"متأخرة {(DateTime.Today - row.Due.Value.Date).Days} يوم — " : "")
                    + (row.Note ?? "عينة مطلوبة للعميل"),
                    row.Due, $"/factory/production-plans/{row.OrderId}", tx?.BranchId,
                    employeeId: row.EmployeeId,
                    roleKey: row.EmployeeId == null ? SystemRoles.FactoryManager : null,
                    area: row.Due.HasValue && row.Due.Value.Date <= DateTime.Today ? "factory" : "",
                    followUpKey: $"sample:{row.OrderId}:prepare",
                    escalationEmployeeIds: row.EmployeeId is int sampleEmployeeId
                        ? new[] { sampleEmployeeId }
                        : RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                    roleInTask: "مهندس التنفيذ");
            }
        });

        // دفعة عينة أُرسلت وتنتظر قرار العميل: متابعتها على من أرسلها.
        var batches = await db.ProductionPlanSampleBatches.AsNoTracking()
            .Where(b => b.Status == "Pending")
            .ToListAsync();
        foreach (var batch in batches)
        {
            if (!ctx.Orders.TryGetValue(batch.ExecutionOrderId, out var order)
                || order.Status == "Cancelled") continue;
            var tx = await TransactionAsync(db, ctx, order.TransactionId);
            var sender = ctx.UsersByName.TryGetValue(batch.SentBy ?? "", out var u) ? u : null;
            Add(all, ctx, "sample", "العينة",
                "متابعة اعتماد العينة لدى العميل",
                tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                (batch.DueAt.Date < DateTime.Today
                    ? $"متأخرة {(DateTime.Today - batch.DueAt.Date).Days} يوم — " : "")
                + $"أُرسلت في {batch.SentAt:yyyy/MM/dd} وتنتظر قرار العميل",
                batch.DueAt, $"/factory/production-plans/{batch.ExecutionOrderId}", tx?.BranchId,
                userId: sender?.Id, employeeId: sender?.EmployeeId,
                roleKey: sender == null ? SystemRoles.FactoryManager : null,
                area: batch.DueAt.Date <= DateTime.Today ? "factory" : "",
                followUpKey: $"sample-batch:{batch.BatchId}:follow-up",
                escalationEmployeeIds: sender?.EmployeeId is int senderEmployeeId
                    ? new[] { senderEmployeeId }
                    : RoleEmployeeIds(ctx, SystemRoles.FactoryManager),
                roleInTask: "مهندس التنفيذ");
        }
    }

    // ---- دعوات اجتماع الخطة ----

    private async Task PlanInvitationTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var attendees = await db.ProductionPlanAttendees.AsNoTracking()
            .Where(a => a.Status == "Invited")
            .ToListAsync();
        if (attendees.Count == 0) return;
        var meetingIds = attendees.Select(a => a.MeetingId).Distinct().ToList();
        var savedOrderIds = (await db.ProductionPlans.AsNoTracking()
                .Where(p => p.Status == "Saved")
                .Select(p => p.ExecutionOrderId).ToListAsync()).ToHashSet();
        var meetings = (await db.ProductionPlanMeetings.AsNoTracking()
                .Where(m => meetingIds.Contains(m.MeetingId))
                .Select(m => new { m.MeetingId, m.ExecutionOrderId, m.MeetingAt })
                .ToListAsync())
            .ToDictionary(m => m.MeetingId);
        foreach (var attendee in attendees)
        {
            if (!meetings.TryGetValue(attendee.MeetingId, out var meeting)
                || !ctx.Orders.TryGetValue(meeting.ExecutionOrderId, out var order)
                || order.Status == "Cancelled"
                || savedOrderIds.Contains(order.Id)) continue;
            var tx = await TransactionAsync(db, ctx, order.TransactionId);
            Add(all, ctx, "stage", "مراحل الإنتاج",
                "دعوة اجتماع خطة الإنتاج",
                tx == null ? "عميل" : ClientName(ctx, tx.PartyId),
                "قبول الدعوة أو طلب تأجيلها قبل نزول المراحل",
                meeting.MeetingAt, $"/factory/production-plans/{order.Id}", tx?.BranchId,
                userId: attendee.UserId,
                employeeId: EmployeeOfUser(ctx, attendee.UserId),
                roleInTask: "مدعو للاجتماع",
                unassignedLabel: attendee.EmployeeName);
        }
    }

    // ---- الشكاوى ----

    private async Task ComplaintTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var complaints = await db.Complaints.AsNoTracking()
            .Where(c => c.Status != ComplaintStatus.Resolved
                        && c.Status != ComplaintStatus.Rejected
                        && c.IsActive != false)
            .Select(c => new
            {
                c.ComplaintId, c.PartyId, c.Subject, c.Status, c.AssignedTo,
                c.EscalationDueAt, c.ComplaintDate
            })
            .ToListAsync();
        foreach (var c in complaints)
        {
            var escalated = c.Status == ComplaintStatus.Escalated;
            Add(all, ctx, "complaint", "الشكاوى",
                escalated ? "شكوى مصعدة تحتاج معالجة" : "متابعة شكوى عميل",
                ClientName(ctx, c.PartyId),
                $"{c.Subject} — الحالة: {ComplaintStatus.ToText(c.Status).Trim(' ', '✅', '❌', '⚠', '️')}",
                c.EscalationDueAt, $"/complaints/{c.ComplaintId}", null,
                employeeId: c.AssignedTo,
                roleKey: c.AssignedTo == null ? "CustomerService" : null,
                roleInTask: "مسؤول الشكوى");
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
        var items = await db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => open.Contains(m.Status) && !m.IsVoided && m.ClientDeliveredAt == null)
            .Select(m => new
            {
                m.MaintenanceId, m.PartyId, m.TransactionId, m.Status, m.IssueDescription,
                m.ResponsibleEmployeeId, m.HandledByEmployeeId, m.DueDate
            })
            .ToListAsync();
        foreach (var m in items)
        {
            var tx = await TransactionAsync(db, ctx, m.TransactionId);
            var partyId = m.PartyId ?? tx?.PartyId;
            var title = m.Status switch
            {
                DeliveryMaintenanceStatuses.ReadyForRedelivery => "تسليم الصيانة الجاهزة للعميل",
                DeliveryMaintenanceStatuses.Unrepairable => "قرار صيانة لا تُصلح",
                DeliveryMaintenanceStatuses.InProgress => "إنهاء صيانة جارية",
                _ => "بدء صيانة مطلوبة"
            };
            var assignee = m.ResponsibleEmployeeId ?? m.HandledByEmployeeId;
            Add(all, ctx, "maintenance", "الصيانة", title,
                partyId is int pid ? ClientName(ctx, pid) : "عميل",
                m.IssueDescription, m.DueDate, $"/delivery-maintenance?maintenanceId={m.MaintenanceId}", tx?.BranchId,
                employeeId: assignee,
                roleKey: assignee == null
                    ? (m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery
                        ? SystemRoles.DeliveryOfficer : SystemRoles.ProductionManager)
                    : null,
                roleInTask: m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery
                    ? "مسؤول التسليم" : "مسؤول الصيانة");
        }
    }

    // ---- التسليمات القريبة والمتأخرة ----

    private async Task DeliveryTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var horizon = DateTime.Today.AddDays(7);
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Sale
                        && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                        && t.IsDelivered != true
                        && t.DueDate != null && t.DueDate <= horizon)
            .Select(t => new TxRow(t.TransactionId, t.PartyId, t.BranchId, t.DueDate, t.EmpId,
                t.DeliveryEmployeeId, t.IsDelivered, t.CreatedBy))
            .ToListAsync();
        foreach (var tx in invoices)
        {
            ctx.Transactions[tx.Id] = tx;
            Add(all, ctx, "delivery", "التسليمات",
                "تسليم طلب العميل", ClientName(ctx, tx.PartyId),
                "موعد التسليم قريب أو متأخر ولم يُسجَّل التسليم",
                tx.DueDate, $"/sales-delivery-status/{tx.Id}", tx.BranchId,
                employeeId: tx.DeliveryEmployeeId,
                roleKey: tx.DeliveryEmployeeId == null ? SystemRoles.DeliveryOfficer : null,
                roleInTask: "مندوب التسليم");
        }
    }

    // ---- طلبات شراء الخامات وصرفها (للمصرح لهم فقط) ----

    private async Task PurchaseRequestTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var requests = await db.MaterialPurchaseRequests.AsNoTracking()
            .Where(r => r.Status == MaterialPurchaseRequestStatuses.Draft
                        || r.Status == MaterialPurchaseRequestStatuses.PendingFactoryReview
                        || r.Status == MaterialPurchaseRequestStatuses.PendingApproval)
            .Select(r => new { r.RequestId, r.Status, r.RequestedBy, r.RequestingDepartment, r.CreatedAt })
            .ToListAsync();
        foreach (var r in requests)
        {
            var route = $"/factory/material-purchase-requests/{r.RequestId}";
            var detail = string.IsNullOrWhiteSpace(r.RequestingDepartment)
                ? $"طلب منذ {r.CreatedAt:yyyy/MM/dd}"
                : $"الجهة الطالبة: {r.RequestingDepartment} — منذ {r.CreatedAt:yyyy/MM/dd}";
            switch (r.Status)
            {
                case MaterialPurchaseRequestStatuses.Draft:
                    var requester = ctx.UsersByName.TryGetValue(r.RequestedBy ?? "", out var u) ? u : null;
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "استكمال طلب شراء خامات وإرساله", "خامات المصنع", detail,
                        null, route, null, userId: requester?.Id,
                        employeeId: requester?.EmployeeId, roleInTask: "طالب الشراء", restriction: "purchase");
                    break;
                case MaterialPurchaseRequestStatuses.PendingFactoryReview:
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "مراجعة طلب شراء خامات", "خامات المصنع", detail,
                        null, route, null, roleKey: "factory",
                        roleInTask: "المصنع", approval: true, restriction: "purchase");
                    break;
                case MaterialPurchaseRequestStatuses.PendingApproval:
                    Add(all, ctx, "purchase", "طلبات شراء الخامات",
                        "اعتماد كميات طلب شراء خامات", "خامات المصنع", detail,
                        null, route, null, roleKey: SystemRoles.AccountManager,
                        roleInTask: "مدير الحسابات", approval: true, restriction: "purchase");
                    break;
            }
        }
    }

    private async Task MaterialIssueTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var requests = await db.MaterialIssueRequests.AsNoTracking()
            .Where(r => r.Status == MaterialIssueRequestStatuses.Pending)
            .Select(r => new { r.IssueRequestId, r.StageId, r.MaterialName })
            .ToListAsync();
        if (requests.Count == 0) return;
        var stageIds = requests.Select(r => r.StageId).Distinct().ToList();
        var stages = (await db.ProductionStages.AsNoTracking()
                .Where(s => stageIds.Contains(s.StageId))
                .Select(s => new { s.StageId, s.StageName, s.PlanId, s.PlannedEnd })
                .ToListAsync())
            .ToDictionary(s => s.StageId);
        var planIds = stages.Values.Select(s => s.PlanId).Distinct().ToList();
        var plans = (await db.ProductionPlans.AsNoTracking()
                .Where(p => planIds.Contains(p.PlanId))
                .Select(p => new { p.PlanId, p.ExecutionOrderId })
                .ToListAsync())
            .ToDictionary(p => p.PlanId);
        foreach (var r in requests)
        {
            var client = "خامات المصنع";
            DateTime? due = null;
            int? branch = null;
            if (stages.TryGetValue(r.StageId, out var stage))
            {
                due = stage.PlannedEnd;
                if (plans.TryGetValue(stage.PlanId, out var plan)
                    && ctx.Orders.TryGetValue(plan.ExecutionOrderId, out var order))
                {
                    var tx = await TransactionAsync(db, ctx, order.TransactionId);
                    if (tx != null)
                    {
                        client = ClientName(ctx, tx.PartyId);
                        branch = tx.BranchId;
                    }
                }
            }
            Add(all, ctx, "purchase", "طلبات شراء الخامات",
                "صرف خامة مطلوبة لمرحلة", client,
                stages.TryGetValue(r.StageId, out var st)
                    ? $"{r.MaterialName} — مرحلة {st.StageName}"
                    : r.MaterialName,
                due, "/factory/material-issues", branch,
                roleKey: SystemRoles.MaterialStorekeeper,
                roleInTask: "أمين مخزن الخامات", restriction: "issue");
        }
    }

    // ---- متابعات CRM ----

    private async Task CrmTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var horizon = DateTime.Today.AddDays(7);

        // تكليفات المتابعة المرتبطة بعميل محتمل أو فرصة أو استرداد.
        // التكليفات العامة مكانها «مهامي» فلا تتكرر هنا.
        var tasks = await db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.Status != "Completed" && t.Status != "Cancelled"
                        && t.TaskScope != "General")
            .Select(t => new
            {
                t.TaskId, t.AssignedTo, t.DueDate, t.TaskDescription,
                t.PartyId, t.LeadId, t.OpportunityId
            })
            .ToListAsync();
        var leadIds = tasks.Where(t => t.LeadId != null).Select(t => t.LeadId!.Value).Distinct().ToList();
        var leadRows = leadIds.Count == 0
            ? new Dictionary<int, (string Name, bool Closed)>()
            : (await db.LeadsCRMs.AsNoTracking()
                    .Where(l => leadIds.Contains(l.LeadId))
                    .Select(l => new { l.LeadId, l.FullName, l.IsConverted, l.LeadStatus }).ToListAsync())
                .ToDictionary(l => l.LeadId,
                    l => (Name: l.FullName, Closed: l.IsConverted || l.LeadStatus == "محول" || l.LeadStatus == "مرفوض"));
        var oppIds = tasks.Where(t => t.OpportunityId != null)
            .Select(t => t.OpportunityId!.Value).Distinct().ToList();
        var oppParties = oppIds.Count == 0
            ? new Dictionary<int, (int PartyId, int? BranchId, bool Closed)>()
            : (await db.SalesOpportunities.AsNoTracking()
                    .Where(o => oppIds.Contains(o.OpportunityId))
                    .Select(o => new { o.OpportunityId, o.PartyId, o.BranchId, o.StageId }).ToListAsync())
                .ToDictionary(o => o.OpportunityId,
                    o => (PartyId: o.PartyId, BranchId: o.BranchId, Closed: CrmStages.IsClosedStage(o.StageId)));
        foreach (var t in tasks)
        {
            // متابعة عميل محتمل حُوّل أو رُفض، أو فرصة أُغلقت، لم تعد مهمة قائمة.
            if (t.LeadId is int closedLead && leadRows.TryGetValue(closedLead, out var lr) && lr.Closed)
                continue;
            if (t.OpportunityId is int closedOpp && oppParties.TryGetValue(closedOpp, out var oc) && oc.Closed)
                continue;
            var client = t.PartyId is int pid ? ClientName(ctx, pid)
                : t.LeadId is int lid && leadRows.TryGetValue(lid, out var ln) ? ln.Name
                : t.OpportunityId is int oid && oppParties.TryGetValue(oid, out var op)
                    ? ClientName(ctx, op.PartyId)
                    : "عميل";
            var route = t.LeadId is int lead ? $"/crm/leads/{lead}"
                : t.OpportunityId is int opp ? $"/crm/opportunities/{opp}"
                : "/crm/tasks";
            Add(all, ctx, "crm", "متابعات العملاء",
                "متابعة عميل", client,
                string.IsNullOrWhiteSpace(t.TaskDescription) ? "متابعة مستحقة" : t.TaskDescription,
                t.DueDate, route,
                t.OpportunityId is int o2 && oppParties.TryGetValue(o2, out var op2) ? op2.BranchId : null,
                employeeId: t.AssignedTo, roleInTask: "مسؤول المتابعة");
        }

        // مواعيد المتابعة القادمة للعملاء المحتملين.
        var interactions = await (from i in db.LeadInteractions.AsNoTracking()
                                  join l in db.LeadsCRMs.AsNoTracking() on i.LeadId equals l.LeadId
                                  where !i.IsCompleted && i.NextFollowUpDate != null
                                        && i.NextFollowUpDate <= horizon
                                        && !l.IsConverted
                                        && l.LeadStatus != "محول" && l.LeadStatus != "مرفوض"
                                  select new
                                  {
                                      i.LeadId, i.EmployeeId, i.NextFollowUpDate, i.Summary,
                                      l.FullName, l.AssignedEmployeeId
                                  }).ToListAsync();
        foreach (var i in interactions)
            Add(all, ctx, "crm", "متابعات العملاء",
                "متابعة عميل محتمل", i.FullName,
                string.IsNullOrWhiteSpace(i.Summary) ? "موعد متابعة مستحق" : i.Summary,
                i.NextFollowUpDate, $"/crm/leads/{i.LeadId}", null,
                employeeId: i.EmployeeId ?? i.AssignedEmployeeId,
                roleKey: (i.EmployeeId ?? i.AssignedEmployeeId) == null ? SystemRoles.Sales : null,
                roleInTask: "مسؤول المتابعة");

        // مواعيد متابعة فرص البيع المفتوحة.
        var opportunities = await db.SalesOpportunities.AsNoTracking()
            .Where(o => o.IsActive && o.NextFollowUpDate != null && o.NextFollowUpDate <= horizon
                        && o.StageId != CrmStages.WonStageId
                        && o.StageId != CrmStages.LostStageId
                        && o.StageId != CrmStages.NotInterestedStageId)
            .Select(o => new { o.OpportunityId, o.PartyId, o.EmployeeId, o.BranchId, o.NextFollowUpDate, o.InterestedProduct })
            .ToListAsync();
        foreach (var o in opportunities)
            Add(all, ctx, "crm", "متابعات العملاء",
                "متابعة فرصة بيع", ClientName(ctx, o.PartyId),
                string.IsNullOrWhiteSpace(o.InterestedProduct)
                    ? "موعد متابعة مستحق" : $"المهتم به: {o.InterestedProduct}",
                o.NextFollowUpDate, $"/crm/opportunities/{o.OpportunityId}", o.BranchId,
                employeeId: o.EmployeeId,
                roleKey: o.EmployeeId == null ? SystemRoles.Sales : null,
                roleInTask: "مسؤول المتابعة");
    }


    // ---- الموارد البشرية: اعتماد ومتابعة من السجلات الأصلية ----

    private static bool IsWorkingEmployee(EmployeeRow e)
        => e.Status == EmployeeStatuses.Active || e.Status == "Active"
           || e.Status == EmployeeStatuses.OnLeave;

    private static string ShortText(string? value, int max = 140)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }

    private async Task HumanResourcesTasksAsync(db24804Context db, Viewer ctx,
        List<SystemTaskItem> all, SystemTasksView view)
    {
        await TryAsync(() => ExemptionApprovalTasksAsync(db, ctx, all), view, "طلبات الأذونات");
        await TryAsync(() => PenaltyApprovalTasksAsync(db, ctx, all), view, "الجزاءات");
        await TryAsync(() => BiometricFollowUpTasksAsync(db, ctx, all), view, "البصمة");
        await TryAsync(() => ShiftFollowUpTasksAsync(db, ctx, all), view, "الشيفتات");
        await TryAsync(() => EmployeeDataTasksAsync(db, ctx, all), view, "بيانات الموظفين");
        await TryAsync(() => MaintenanceCauserTasksAsync(db, ctx, all), view, "متسبب الصيانة");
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
                e.ReasonCode, e.Description, e.IsFullDay, e.Hours, e.Notes, e.CreatedDate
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

            Add(all, ctx, "hr-exemption", "طلبات الأذونات",
                $"اعتماد طلب {request.ReasonCode}", employeeName, detail,
                request.ExemptionDate,
                $"/hr/exemptions?status=Pending&search={Uri.EscapeDataString(employeeName)}",
                employee?.BranchId,
                audienceRoleKeys: new[]
                {
                    SystemRoles.Admin, SystemRoles.GeneralManager,
                    SystemRoles.AccountManager, SystemRoles.HrManager
                },
                displayEmployeeName: "أصحاب الاعتماد",
                escalationEmployeeIds: employee == null
                    ? Array.Empty<int>()
                    : new[] { employee.ManagerId ?? employee.Id },
                subjectEmployeeId: employee?.Id,
                branchIdOverride: employee?.BranchId,
                area: "hr", followUpKey: $"hr-exemption:{request.ExemptionId}",
                roleInTask: "اعتماد الطلب", approval: true);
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

        var directSignUserIds = await (
            from up in db.UserPermissions.AsNoTracking()
            join permission in db.Permissions.AsNoTracking()
                on up.PermissionId equals permission.PermissionId
            where up.CanView && permission.FormName == "frm_EmployeePenaltiesDirectSign"
            select up.UserId).Distinct().ToListAsync();
        var directSignEmployeeIds = directSignUserIds
            .Select(id => EmployeeOfUser(ctx, id))
            .Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();

        foreach (var penalty in penalties)
        {
            ctx.Employees.TryGetValue(penalty.EmployeeId, out var employee);
            var employeeName = employee?.Name ?? "موظف";
            var signers = directSignEmployeeIds.ToList();
            if (employee?.ManagerId is int managerId) signers.Add(managerId);
            var creatorEmployeeId = EmployeeOfUser(ctx, penalty.CreatedBy);
            signers = signers.Where(id => id != creatorEmployeeId).Distinct().ToList();

            DateTime? due = DateTime.TryParseExact(penalty.TargetMonth + "-01", "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var monthStart)
                ? monthStart : penalty.CreatedAt;
            var measure = penalty.PenaltyType == "Days" && penalty.DaysCount.HasValue
                ? $"جزاء {penalty.DaysCount.Value:0.##} يوم"
                : "جزاء بمبلغ ثابت";
            Add(all, ctx, "hr-penalty", "الجزاءات",
                "اعتماد جزاء موظف", employeeName,
                $"{measure} — شهر التطبيق {penalty.TargetMonth} — {ShortText(penalty.Reason)}",
                due,
                $"/hr/penalties?status=Pending&search={Uri.EscapeDataString(employeeName)}",
                employee?.BranchId,
                employeeIds: signers,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation, SystemRoles.Admin },
                displayEmployeeName: "أصحاب التوقيع",
                escalationEmployeeIds: signers,
                subjectEmployeeId: penalty.EmployeeId,
                branchIdOverride: employee?.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-penalty:{penalty.Id}",
                roleInTask: "توقيع / اعتماد الجزاء", approval: true);
        }
    }

    private async Task BiometricFollowUpTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        // نافذة عملية للمتابعة اليومية؛ البصمات الأقدم من ذلك تبقى في
        // شاشة البصمات الخام ولا تغرق «مهامي» بتاريخ كامل.
        var from = DateTime.Today.AddDays(-44);
        var to = DateTime.Today;
        var logs = await db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate >= from && b.LogDate <= to)
            .Select(b => new { b.BiometricCode, Date = b.LogDate.Date, b.LogTime })
            .ToListAsync();
        if (logs.Count == 0) return;

        var ownersByCode = ctx.Employees.Values
            .Where(e => IsWorkingEmployee(e) && e.BioCode.HasValue)
            .GroupBy(e => e.BioCode!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        // أكواد غير مربوطة أو مكررة: بطاقة واحدة لكل كود، لا لكل بصمة.
        foreach (var group in logs.GroupBy(l => l.BiometricCode).OrderBy(g => g.Key))
        {
            ownersByCode.TryGetValue(group.Key, out var owners);
            if (owners is { Count: 1 }) continue;
            var days = group.Select(l => l.Date).Distinct().Count();
            var oldest = group.Min(l => l.Date);
            var newest = group.Max(l => l.Date);
            var reason = owners is { Count: > 1 }
                ? $"الكود مكرر بين {owners.Count} موظفين ولم يُحسم صاحبه"
                : "الكود غير مربوط بموظف نشط";
            Add(all, ctx, "hr-biometric", "البصمة",
                "ربط كود بصمة غير محسوم", $"كود بصمة {group.Key}",
                $"{reason} — {group.Count()} بصمة في {days} يوم، من {oldest:yyyy/MM/dd} إلى {newest:yyyy/MM/dd}",
                oldest,
                $"/attendance/logs?code={group.Key}&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}",
                null,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: RoleEmployeeIds(ctx,
                    ctx.IsHrManager ? SystemRoles.HrOperation : SystemRoles.HrManager),
                area: "hr", hrOperational: true,
                followUpKey: $"hr-biometric-code:{group.Key}",
                roleInTask: "ربط / حسم الكود");
        }

        var linkedCodes = ownersByCode.Where(x => x.Value.Count == 1)
            .Select(x => x.Key).ToList();
        if (linkedCodes.Count == 0) return;
        var attendances = await db.Attendances.AsNoTracking()
            .Where(a => linkedCodes.Contains(a.BiometricCode)
                        && a.LogDate >= from && a.LogDate <= to)
            .Select(a => new { a.BiometricCode, Date = a.LogDate.Date, a.TimeIn, a.TimeOut })
            .ToListAsync();
        var attendanceByKey = attendances
            .GroupBy(a => (a.BiometricCode, a.Date))
            .ToDictionary(g => g.Key, g => g.First());

        // معالجة معلقة: بطاقة واحدة لكل موظف تجمع أيامه غير المعالجة.
        foreach (var codeGroup in logs.Where(l => linkedCodes.Contains(l.BiometricCode))
                     .GroupBy(l => l.BiometricCode))
        {
            var employee = ownersByCode[codeGroup.Key][0];
            if (employee.PermanentlyExempt) continue;
            var pendingDays = new List<(DateTime Date, int Punches)>();
            foreach (var day in codeGroup.GroupBy(l => l.Date).OrderBy(g => g.Key))
            {
                attendanceByKey.TryGetValue((codeGroup.Key, day.Key), out var attendance);
                var punches = day.Count();
                var processed = attendance?.TimeIn.HasValue == true
                                && (punches == 1 || attendance.TimeOut.HasValue);
                if (!processed) pendingDays.Add((day.Key, punches));
            }
            if (pendingDays.Count == 0) continue;

            var oldest = pendingDays.Min(d => d.Date);
            var newest = pendingDays.Max(d => d.Date);
            var multi = pendingDays.Count(d => d.Punches > 1);
            Add(all, ctx, "hr-biometric", "البصمة",
                "مراجعة معالجة بصمة موظف", employee.Name,
                $"{pendingDays.Count} يوم بانتظار المراجعة والتطبيق، من {oldest:yyyy/MM/dd} إلى {newest:yyyy/MM/dd}"
                + (multi > 0 ? $" — منها {multi} يوم بأكثر من بصمة" : ""),
                oldest,
                $"/attendance/logs?code={codeGroup.Key}&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}",
                employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: new[] { employee.ManagerId ?? employee.Id },
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-biometric-employee:{employee.Id}",
                roleInTask: "مراجعة موظفًا موظفًا");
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
        var shifts = await db.EmployeeShifts.AsNoTracking()
            .Where(s => employeeIds.Contains(s.EmployeeId)
                        && (s.EffectiveTo == null || s.EffectiveTo >= today))
            .Select(s => new { s.EmployeeId, s.EffectiveFrom, s.EffectiveTo })
            .ToListAsync();
        var shiftsByEmployee = shifts.GroupBy(s => s.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());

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
            var due = overlaps.Count > 0 && overlaps.Min() > today ? overlaps.Min() : today;
            Add(all, ctx, "hr-shift", "الشيفتات",
                current == 0 ? "تعيين شيفت موظف" : "مراجعة تعارض شيفت موظف",
                employee.Name, string.Join(" — ", problems),
                due, $"/shifts?search={Uri.EscapeDataString(employee.Name)}",
                employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: new[] { employee.ManagerId ?? employee.Id },
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-shift:{employee.Id}",
                roleInTask: "مراجعة الشيفت");
        }
    }

    private Task EmployeeDataTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        foreach (var employee in ctx.Employees.Values
                     .Where(IsWorkingEmployee).OrderBy(e => e.Name))
        {
            var missing = new List<string>();
            if (employee.BranchId == null) missing.Add("الفرع");
            if (string.IsNullOrWhiteSpace(employee.Department)) missing.Add("القسم");
            if (string.IsNullOrWhiteSpace(employee.JobTitle)) missing.Add("المسمى الوظيفي");
            if (employee.ManagerId == null) missing.Add("المدير المباشر");
            if (!employee.HasNationalId) missing.Add("الرقم القومي الصحيح");
            if (!employee.HasMobile) missing.Add("رقم الهاتف");
            if (employee.HireDate == null) missing.Add("تاريخ التعيين");
            if (employee.BioCode == null && !employee.PermanentlyExempt) missing.Add("كود البصمة");
            if (missing.Count == 0) continue;

            Add(all, ctx, "hr-employee-data", "بيانات الموظفين",
                "استكمال بيانات موظف", employee.Name,
                "الناقص: " + string.Join("، ", missing),
                null, $"/employees/profile/{employee.Id}", employee.BranchId,
                audienceRoleKeys: new[] { SystemRoles.HrManager, SystemRoles.HrOperation },
                displayEmployeeName: "الموارد البشرية",
                escalationEmployeeIds: new[] { employee.ManagerId ?? employee.Id },
                subjectEmployeeId: employee.Id,
                branchIdOverride: employee.BranchId,
                area: "hr", hrOperational: true,
                followUpKey: $"hr-employee-data:{employee.Id}",
                roleInTask: "استكمال البيانات");
        }
        return Task.CompletedTask;
    }

    private async Task MaintenanceCauserTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
    {
        var open = new[]
        {
            DeliveryMaintenanceStatuses.Pending, DeliveryMaintenanceStatuses.InProgress,
            DeliveryMaintenanceStatuses.ReadyForRedelivery, DeliveryMaintenanceStatuses.Unrepairable
        };
        var items = await db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => open.Contains(m.Status) && !m.IsVoided
                        && m.ClientDeliveredAt == null
                        && m.CostBearer == MaintenanceVocab.BearerCompany
                        && m.PenaltyDecision == null && m.PenaltyId == null)
            .Select(m => new
            {
                m.MaintenanceId, m.PartyId, m.TransactionId, m.IssueDescription,
                m.ResponsibleEmployeeId, m.DueDate
            })
            .ToListAsync();

        foreach (var item in items)
        {
            var tx = await TransactionAsync(db, ctx, item.TransactionId);
            var partyId = item.PartyId ?? tx?.PartyId;
            var client = partyId is int pid ? ClientName(ctx, pid) : "عميل";
            var causerMissing = item.ResponsibleEmployeeId == null;
            Add(all, ctx, "hr-maintenance-causer", "متسبب الصيانة",
                causerMissing ? "تحديد متسبب صيانة للجزاء" : "حسم جزاء صيانة على الشركة",
                client,
                ShortText(item.IssueDescription)
                + (causerMissing ? " — لم يُحدد المتسبب بعد" : " — المتسبب محدد وبانتظار حسم الجزاء أو الإعفاء"),
                item.DueDate,
                $"/delivery-maintenance?maintenanceId={item.MaintenanceId}",
                tx?.BranchId,
                audienceRoleKeys: causerMissing
                    ? new[]
                    {
                        SystemRoles.Admin, SystemRoles.ProductionManager,
                        SystemRoles.HrManager, SystemRoles.HrOperation
                    }
                    : new[] { SystemRoles.Admin, SystemRoles.ProductionManager, SystemRoles.HrManager },
                displayEmployeeName: causerMissing ? "الإنتاج / الموارد البشرية" : "أصحاب الحسم",
                escalationEmployeeIds: RoleEmployeeIds(ctx,
                    SystemRoles.ProductionManager, SystemRoles.HrOperation),
                subjectEmployeeId: item.ResponsibleEmployeeId,
                branchIdOverride: tx?.BranchId,
                area: "hr", hrOperational: causerMissing,
                followUpKey: $"hr-maintenance-causer:{item.MaintenanceId}",
                roleInTask: causerMissing ? "تحديد المتسبب" : "حسم الجزاء / الإعفاء",
                approval: true);
        }
    }


    // ---- التكليفات العامة (مدمجة في «مهامي») ----

    private async Task GeneralTasksAsync(db24804Context db, Viewer ctx, List<SystemTaskItem> all)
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
            });
        }

        var tasks = await db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General)
            .Select(t => new
            {
                t.TaskId, t.AssignedTo, t.DueDate, t.DueTime, t.TaskDescription,
                t.Status, t.Priority, t.CreatedBy, t.PartyId,
                t.LinkedEntityTitle,
                TypeName = t.TaskType != null ? (t.TaskType.TaskTypeNameAr ?? t.TaskType.TaskTypeName) : null
            }).ToListAsync();

        foreach (var t in tasks)
        {
            var creator = !string.IsNullOrWhiteSpace(t.CreatedBy)
                && ctx.UsersByName.TryGetValue(t.CreatedBy, out var cu) ? cu : null;
            var userIds = new List<int>();
            if (creator != null) userIds.Add(creator.Id);
            var mentioned = mentionedIds.Contains(t.TaskId);
            if (mentioned && ctx.UserId > 0) userIds.Add(ctx.UserId);
            var assignedName = ctx.Employees.TryGetValue(t.AssignedTo, out var emp)
                ? emp.Name : "غير محدد";
            var branchId = emp?.BranchId;
            var relation = ctx.EmployeeId == t.AssignedTo ? "مكلف بالتنفيذ"
                : creator?.Id == ctx.UserId ? "أنشأته"
                : mentioned ? "ذُكرت في تعليق"
                : "تكليف عام";
            var detailParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(t.TypeName)) detailParts.Add(t.TypeName!);
            if (!string.IsNullOrWhiteSpace(t.LinkedEntityTitle)) detailParts.Add(t.LinkedEntityTitle!);
            if (!string.IsNullOrWhiteSpace(t.CreatedBy)) detailParts.Add($"من: {t.CreatedBy}");
            if (mentioned) detailParts.Add("ذُكرت في تعليق");
            all.Add(new SystemTaskItem
            {
                Kind = "general",
                GeneralTaskId = t.TaskId,
                GeneralStatus = t.Status,
                Priority = t.Priority,
                CreatedByName = t.CreatedBy ?? "",
                SourceKey = "general",
                SourceLabel = "تكليف عام",
                Title = string.IsNullOrWhiteSpace(t.TaskDescription) ? "تكليف عام" : t.TaskDescription,
                ClientName = !string.IsNullOrWhiteSpace(t.LinkedEntityTitle) ? t.LinkedEntityTitle!
                    : t.PartyId is int pid ? ClientName(ctx, pid) : "تكليف عام",
                Detail = string.Join(" — ", detailParts),
                DueDate = t.DueTime.HasValue ? t.DueDate.Date.Add(t.DueTime.Value.ToTimeSpan()) : t.DueDate,
                Route = $"/my-tasks?tab=general&taskId={t.TaskId}",
                BranchId = branchId,
                BranchIds = branchId is int b0 ? new List<int> { b0 } : new(),
                BranchName = branchId is int bid && ctx.BranchNames.TryGetValue(bid, out var bn) ? bn : "",
                EmployeeIds = t.AssignedTo > 0 ? new List<int> { t.AssignedTo } : new(),
                UserIds = userIds.Distinct().ToList(),
                EmployeeName = assignedName,
                EmployeeNames = t.AssignedTo > 0
                    ? new Dictionary<int, string> { [t.AssignedTo] = assignedName } : new(),
                RoleInTask = relation,
                IsCompleted = t.Status == "Completed",
                IsCancelled = t.Status == "Cancelled"
            });
        }
    }

    // ------------------------------------------------------------ أدوات

    private static void Add(List<SystemTaskItem> all, Viewer ctx,
        string sourceKey, string sourceLabel, string title, string clientName,
        string? detail, DateTime? due, string route, int? branchId,
        int? employeeId = null, List<int>? employeeIds = null, int? userId = null,
        string? roleKey = null, string roleInTask = "", bool approval = false,
        string? unassignedLabel = null, string? restriction = null,
        string? substituteRoleKey = null, string area = "", bool hrOperational = false,
        IEnumerable<string>? audienceRoleKeys = null, string? displayEmployeeName = null,
        IEnumerable<int>? escalationEmployeeIds = null, int? subjectEmployeeId = null,
        int? branchIdOverride = null, string? followUpKey = null)
    {
        var empIds = (employeeIds ?? new List<int>())
            .Concat(employeeId is int e ? new[] { e } : Array.Empty<int>())
            .Where(id => id > 0).Distinct().ToList();
        var userIds = userId is int u && u > 0 ? new List<int> { u } : new List<int>();

        // مهمة دور: أصحاب الدور هم المسؤولون المعروضون، حتى يراها
        // مديرهم في فريقه ويراها صاحبها في مهامه.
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
        // فرع المهمة هو فرع الموظف المسؤول عنها، لا فرع الفاتورة أو المستند.
        // عند تعدد المسؤولين تُحفظ فروعهم كلها للعرض والفلترة والنطاق.
        var branchIds = empIds
            .Select(id => ctx.Employees.TryGetValue(id, out var emp) ? emp.BranchId : null)
            .Where(b => b != null).Select(b => b!.Value).Distinct().ToList();
        if (branchIds.Count == 0 && branchIdOverride is int subjectBranch)
            branchIds.Add(subjectBranch);
        var branch = branchIds.FirstOrDefault();

        all.Add(new SystemTaskItem
        {
            SourceKey = sourceKey,
            SourceLabel = sourceLabel,
            Title = title,
            ClientName = string.IsNullOrWhiteSpace(clientName) ? "عميل" : clientName,
            Detail = detail ?? "",
            DueDate = due,
            Route = route,
            BranchId = branchIds.Count == 1 ? branch : null,
            BranchIds = branchIds,
            BranchName = string.Join("، ", branchIds
                .Select(id => ctx.BranchNames.TryGetValue(id, out var bn) ? bn : "")
                .Where(n => !string.IsNullOrWhiteSpace(n))),
            DocumentBranchId = branchId,
            DocumentBranchName = branchId is int dbid && ctx.BranchNames.TryGetValue(dbid, out var dbn) ? dbn : "",
            EmployeeIds = empIds,
            UserIds = userIds,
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
            AudienceRoleKeys = (audienceRoleKeys ?? Array.Empty<string>())
                .Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            EscalationEmployeeIds = (escalationEmployeeIds ?? Array.Empty<int>())
                .Where(id => id > 0).Distinct().ToList(),
            SubjectEmployeeId = subjectEmployeeId,
            SubjectEmployeeName = subjectEmployeeId is int subjectId
                && ctx.Employees.TryGetValue(subjectId, out var subject) ? subject.Name : "",
            FollowUpKey = followUpKey ?? ""
        });
    }

    private static string ClientName(Viewer ctx, int partyId)
        => ctx.PartyNames.TryGetValue(partyId, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name : "عميل";

    private static int? EmployeeOfUser(Viewer ctx, int? userId)
        => userId is int id && ctx.UsersById.TryGetValue(id, out var u) ? u.EmployeeId : null;

    private static string NormalizeRole(string? role)
        => (role ?? "").Replace(" ", "").Trim();

    private static bool RoleIs(string? role, string wanted)
        => string.Equals(NormalizeRole(role), NormalizeRole(wanted),
            StringComparison.OrdinalIgnoreCase);

    // ---- قراءة خام لجداول غير مربوطة في النموذج ----

    private static async Task<bool> TableExistsAsync(db24804Context db, string table)
        => await ScalarAsync(db,
            "SELECT CASE WHEN OBJECT_ID(@name, 'U') IS NULL THEN 0 ELSE 1 END",
            ("@name", "dbo." + table)) == 1;

    private static async Task<bool> ColumnExistsAsync(db24804Context db, string table, string column)
        => await ScalarAsync(db,
            "SELECT CASE WHEN COL_LENGTH(@table, @column) IS NULL THEN 0 ELSE 1 END",
            ("@table", "dbo." + table), ("@column", column)) == 1;

    private static async Task<int> ScalarAsync(db24804Context db, string sql,
        params (string Name, object Value)[] args)
    {
        var result = 0;
        await RawAsync(db, sql, r => result = r.IsDBNull(0) ? 0 : Convert.ToInt32(r.GetValue(0)), args);
        return result;
    }

    private static async Task RawAsync(db24804Context db, string sql,
        Action<DbDataReader> read, params (string Name, object Value)[] args)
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
    public bool CanTeam { get; set; }
    public bool CanBranch { get; set; }
    public bool CanAll { get; set; }
    /// <summary>الأدمن والمدير العام ومدير الحسابات: يرون التكليفات العامة كلها ويتصرفون فيها.</summary>
    public bool CanManageGeneral { get; set; }
    public bool CanHumanResources { get; set; }
    public bool CanFactoryFollowUp { get; set; }
    public string EmployeeName { get; set; } = "";
    public int? EmployeeId { get; set; }
    public List<SystemTaskBranch> AllowedBranches { get; set; } = new();
    /// <summary>مصادر تعذر تحميلها في هذا الطلب — القائمة ناقصة ويجب إعلان ذلك.</summary>
    public List<string> SourcesUnavailable { get; set; } = new();
    public List<SystemTaskItem> Tasks { get; set; } = new();
    public Dictionary<SystemTaskScope, List<SystemTaskItem>> ScopeTasks { get; set; } = new();
}

public sealed record SystemTaskBranch(int Id, string Name);

public sealed class SystemTaskItem
{
    public string Kind { get; set; } = "system";
    public int? GeneralTaskId { get; set; }
    public string GeneralStatus { get; set; } = "";
    public string Priority { get; set; } = "";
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

    public bool IsOverdue => !IsCompleted && !IsCancelled
        && DueDate.HasValue && DueDate.Value.Date < DateTime.Today;
    public bool IsDueToday => !IsCompleted && !IsCancelled
        && DueDate.HasValue && DueDate.Value.Date == DateTime.Today;
}
