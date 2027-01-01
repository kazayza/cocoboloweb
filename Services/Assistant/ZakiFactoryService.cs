using System.Data;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using COCOBOLOERPNEW.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using static COCOBOLOERPNEW.Services.Assistant.ZakiInvoiceQueries;

namespace COCOBOLOERPNEW.Services.Assistant;

/// <summary>
/// معرفة المصنع في زكي — قراءة فقط، وبنفس بوابات الشاشات حرفيًا:
/// - خطط/مراحل/عينة: عرض عام لأدوار الشاشة، وغيرهم المسند إليه فقط
///   (مقعد مهندس، مسؤول مرحلة، جودة، مدعو اجتماع).
/// - لا مبلغ بيع في أي أداة هنا، وموعد التسليم بهامش الإخفاء لغير المستثنين.
/// - صيانة: CanViewMaintenance، والتكلفة ومبلغ العميل ببوابتيهما المنفصلتين.
/// - خامات: MaterialGates كما هي — فاتورة الشراء بسعرها لأصحابها فقط،
///   وقيمة المخزون أضيق (بلا factory)، والكميات لمجموعة الأرصدة.
/// كل تنفيذ يعيد فحص الصلاحية والنطاق في الخادم؛ إخفاء التعريف ليس الحماية.
/// </summary>
public class ZakiFactoryService
{
    public const string GetFactoryOverview = "get_factory_overview";
    public const string GetProductionPlans = "get_production_plans";
    public const string GetProductionStages = "get_production_stages";
    public const string GetExecutionSampleStatus = "get_execution_sample_status";
    public const string GetMaintenanceOrders = "get_maintenance_orders";
    public const string GetMaterialStock = "get_material_stock";
    public const string GetMaterialPurchaseRequests = "get_material_purchase_requests";
    public const string GetMaterialPurchaseInvoices = "get_material_purchase_invoices";
    public const string GetMaterialIssues = "get_material_issues";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly ProductionStageScheduleService _schedule;
    private readonly ExecutionSampleService _samples;
    private readonly ILogger<ZakiFactoryService> _logger;
    private readonly int _dateBufferDays;

    public ZakiFactoryService(
        IDbContextFactory<db24804Context> dbFactory,
        ProductionStageScheduleService schedule,
        ExecutionSampleService samples,
        ILogger<ZakiFactoryService> logger,
        IConfiguration config)
    {
        _dbFactory = dbFactory;
        _schedule = schedule;
        _samples = samples;
        _logger = logger;
        _dateBufferDays = config.GetValue<int?>("Delivery:DateBufferDays") is int b && b >= 0 ? b : 4;
    }

    public static bool Handles(string toolName) =>
        toolName is GetFactoryOverview or GetProductionPlans or GetProductionStages
            or GetExecutionSampleStatus or GetMaintenanceOrders or GetMaterialStock
            or GetMaterialPurchaseRequests or GetMaterialPurchaseInvoices or GetMaterialIssues;

    // ── بوابات العرض العام (نفس شاشتي الخطة ومتابعة المراحل) ──
    public static bool CanViewPlansGlobally(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(SystemRoles.Admin) || user.IsInRole(SystemRoles.Factory)
         || user.IsInRole(SystemRoles.FactoryManager) || user.IsInRole(SystemRoles.ProductionManager)
         || user.IsInRole(SystemRoles.PlanningManager) || user.IsInRole(SystemRoles.ProductionOfficer)
         || user.IsInRole(SystemRoles.Sales) || user.IsInRole(SystemRoles.SalesManager)
         || user.IsInRole(SystemRoles.AccountManager) || user.IsInRole(SystemRoles.GeneralManager)
         || user.IsInRole(SystemRoles.HrManager) || user.IsInRole(SystemRoles.HrOperation)
         || ScreenPermissions.Has(user, ScreenPermissions.ProductionPlansView));

    public static bool CanViewStagesGlobally(ClaimsPrincipal user) =>
        CanViewPlansGlobally(user) && !user.IsInRole(SystemRoles.HrOperation)
        || user.IsInRole(SystemRoles.Admin);

    /// <summary>من قد يكون مسندًا إليه عمل مصنع بلا عرض عام (مهندس/مسؤول مرحلة)</summary>
    private static bool MayBeAssigned(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole("User") || user.IsInRole(SystemRoles.DesignEngineer)
         || user.IsInRole(SystemRoles.ExecutionEngineer));

    public IReadOnlyList<AiToolDefinition> DefinitionsFor(ClaimsPrincipal user)
    {
        var list = new List<AiToolDefinition>();
        var plans = CanViewPlansGlobally(user) || MayBeAssigned(user);
        var stages = CanViewStagesGlobally(user) || MayBeAssigned(user);
        var maintenance = DeliveryPermissions.CanViewMaintenance(user) || MayBeAssigned(user);
        var stock = MaterialGates.CanViewStock(user);
        var purchaseRequests = MaterialGates.CanViewAllPurchaseRequests(user)
                               || MaterialGates.CanCreatePurchaseRequest(user);
        var purchaseInvoices = MaterialGates.CanViewPurchaseInvoices(user);
        var issues = MaterialGates.CanViewIssueReport(user) || MayBeAssigned(user);

        if (plans || stages || maintenance || stock || purchaseRequests || purchaseInvoices)
            list.Add(OverviewDefinition());
        if (plans) list.Add(PlansDefinition());
        if (stages) list.Add(StagesDefinition());
        if (plans) list.Add(SamplesDefinition());
        if (maintenance) list.Add(MaintenanceDefinition());
        if (stock) list.Add(MaterialStockDefinition());
        if (purchaseRequests) list.Add(PurchaseRequestsDefinition());
        if (purchaseInvoices) list.Add(PurchaseInvoicesDefinition());
        if (issues) list.Add(IssuesDefinition());
        return list;
    }

    public async Task<ZakiToolOutcome> ExecuteAsync(
        ClaimsPrincipal user, string name, string argumentsJson, CancellationToken ct = default)
    {
        // إعادة فحص لكل استدعاء — لا اعتماد على أن التعريف كان معروضًا
        var allowed = name switch
        {
            GetProductionPlans or GetExecutionSampleStatus =>
                CanViewPlansGlobally(user) || MayBeAssigned(user),
            GetProductionStages => CanViewStagesGlobally(user) || MayBeAssigned(user),
            GetMaintenanceOrders => DeliveryPermissions.CanViewMaintenance(user) || MayBeAssigned(user),
            GetMaterialStock => MaterialGates.CanViewStock(user),
            GetMaterialPurchaseRequests => MaterialGates.CanViewAllPurchaseRequests(user)
                                           || MaterialGates.CanCreatePurchaseRequest(user),
            GetMaterialPurchaseInvoices => MaterialGates.CanViewPurchaseInvoices(user),
            GetMaterialIssues => MaterialGates.CanViewIssueReport(user) || MayBeAssigned(user),
            GetFactoryOverview => DefinitionsFor(user).Count > 0,
            _ => false
        };
        if (!allowed) return Denied();

        var args = ParseArgs(argumentsJson);
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);
            var actor = await ResolveActorAsync(db, user, ct);
            return name switch
            {
                GetFactoryOverview => await OverviewAsync(db, user, actor, ct),
                GetProductionPlans => await PlansAsync(db, user, actor, args, ct),
                GetProductionStages => await StagesAsync(user, actor, args),
                GetExecutionSampleStatus => await SamplesAsync(db, user, actor, args, ct),
                GetMaintenanceOrders => await MaintenanceAsync(db, user, actor, args, ct),
                GetMaterialStock => await MaterialStockAsync(db, user, args, ct),
                GetMaterialPurchaseRequests => await PurchaseRequestsAsync(db, user, args, ct),
                GetMaterialPurchaseInvoices => await PurchaseInvoicesAsync(db, args, ct),
                GetMaterialIssues => await IssuesAsync(db, user, actor, args, ct),
                _ => Denied()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Zaki factory: query failed ({Tool})", name);
            return Message("ماقدرتش أجيب بيانات المصنع دلوقتي، حاول تاني بعد شوية.");
        }
    }

    // ════════════════════════════════════════════════════════════
    // النطاق: من يسأل، وما المسند إليه
    // ════════════════════════════════════════════════════════════
    private sealed record Actor(
        int UserId, int? EmployeeId, int? BranchId,
        HashSet<int> SeatParties, HashSet<int> AssignedOrderIds, HashSet<int> AssignedMaintenanceIds);

    private async Task<Actor> ResolveActorAsync(db24804Context db, ClaimsPrincipal user, CancellationToken ct)
    {
        var username = user.Identity?.Name ?? "";
        var account = username.Length == 0
            ? null
            : await db.Users.AsNoTracking()
                .Where(u => u.Username == username && u.IsActive != false)
                .Select(u => new { u.UserId, u.EmployeeId, u.DefaultBranchId })
                .FirstOrDefaultAsync(ct);

        int? branchId = account?.DefaultBranchId;
        if (branchId == null && account?.EmployeeId is int empForBranch)
            branchId = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == empForBranch)
                .Select(e => e.BranchId).FirstOrDefaultAsync(ct);

        var seatParties = new HashSet<int>();
        if (account?.EmployeeId is int employeeId)
            seatParties = await SeatPartiesAsync(db, employeeId, ct);

        var assignedOrders = new HashSet<int>();
        var assignedMaintenance = new HashSet<int>();
        if (account != null && !CanViewPlansGlobally(user))
        {
            var stagePlanIds = await db.ProductionStages.AsNoTracking()
                .Where(s => s.WorkerUserId == account.UserId || s.QualityUserId == account.UserId)
                .Select(s => s.PlanId).Distinct().ToListAsync(ct);
            if (stagePlanIds.Count > 0)
            {
                var plans = await db.ProductionPlans.AsNoTracking()
                    .Where(p => stagePlanIds.Contains(p.PlanId))
                    .Select(p => new { p.ExecutionOrderId, p.MaintenanceId, p.PlanKind })
                    .ToListAsync(ct);
                foreach (var p in plans)
                {
                    if (p.PlanKind == MaintenanceStagePlanService.KindMaintenance && p.MaintenanceId.HasValue)
                        assignedMaintenance.Add(p.MaintenanceId.Value);
                    else if (p.ExecutionOrderId > 0)
                        assignedOrders.Add(p.ExecutionOrderId);
                }
            }

            // مدعو اجتماع خطة
            var meetingOrderIds = await (
                from attendee in db.ProductionPlanAttendees.AsNoTracking()
                join meeting in db.ProductionPlanMeetings.AsNoTracking()
                    on attendee.MeetingId equals meeting.MeetingId
                where attendee.UserId == account.UserId
                select meeting.ExecutionOrderId).Distinct().ToListAsync(ct);
            foreach (var id in meetingOrderIds) assignedOrders.Add(id);
        }

        return new Actor(account?.UserId ?? 0, account?.EmployeeId, branchId,
            seatParties, assignedOrders, assignedMaintenance);
    }

    /// <summary>عملاء مقعد المهندس (تصميم/تنفيذ) — جدول خام محروس الوجود، بمعامل لا نص</summary>
    private static async Task<HashSet<int>> SeatPartiesAsync(
        db24804Context db, int employeeId, CancellationToken ct)
    {
        var result = new HashSet<int>();
        var conn = db.Database.GetDbConnection();
        var opened = conn.State != ConnectionState.Open;
        if (opened) await conn.OpenAsync(ct);
        try
        {
            await using var check = conn.CreateCommand();
            check.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.JobOrderEngineers', N'U') IS NULL THEN 0 ELSE 1 END";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) return result;

            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "SELECT PartyId FROM dbo.JobOrderEngineers " +
                "WHERE DesignEmployeeId = @employee OR ExecutionEmployeeId = @employee";
            var param = cmd.CreateParameter();
            param.ParameterName = "@employee";
            param.Value = employeeId;
            cmd.Parameters.Add(param);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (!reader.IsDBNull(0)) result.Add(reader.GetInt32(0));
            return result;
        }
        finally
        {
            if (opened) await conn.CloseAsync();
        }
    }

    /// <summary>موعد التسليم المعروض: الحقيقي للمستثنين، منقوصًا الهامش لغيرهم</summary>
    private DateTime? ShownDue(ClaimsPrincipal user, DateTime? realDue) =>
        realDue == null || DeliveryPermissions.CanSeeRealDeliveryDate(user)
            ? realDue
            : realDue.Value.AddDays(-_dateBufferDays);

    private static string Truncate(string? text, int max)
    {
        var t = (text ?? "").Trim();
        return t.Length <= max ? t : t[..max] + "…";
    }

    private static string Qty(decimal value) => value.ToString("0.###", Culture);

    // ════════════════════════════════════════════════════════════
    // أوامر تنفيذ داخل نطاق السائل (أساس الخطط والعينة)
    // ════════════════════════════════════════════════════════════
    private sealed record OrderRow(
        int OrderId, int TransactionId, string Status, DateTime DueDate,
        int PartyId, string PartyName, string? ReferenceNumber, string TransactionType,
        bool IsDelivered, int? WarehouseBranchId, DateTime TransactionDate);

    private async Task<List<OrderRow>> ScopedOrdersAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor, CancellationToken ct)
    {
        var global = CanViewPlansGlobally(user);
        var query =
            from order in db.ExecutionOrders.AsNoTracking()
            join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
            join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
            where order.Status == "Approved"
                  && (invoice.InvoiceStatus == null || invoice.InvoiceStatus != CancelledStatus)
                  && (invoice.TransactionType == TransactionTypes.Sale
                      || (invoice.TransactionType == TransactionTypes.Purchase
                          && invoice.PartyId == SystemConstants.DefaultSupplierId
                          && invoice.ReferenceType == "PurchaseInvoice"))
            select new
            {
                order.ExecutionOrderId, order.TransactionId, order.Status, order.DueDate,
                invoice.PartyId, party.PartyName, invoice.ReferenceNumber,
                invoice.TransactionType, invoice.IsDelivered, invoice.WarehouseId,
                invoice.TransactionDate
            };

        if (!global)
        {
            var seat = actor.SeatParties.ToList();
            var assigned = actor.AssignedOrderIds.ToList();
            if (seat.Count == 0 && assigned.Count == 0) return new List<OrderRow>();
            query = query.Where(x => seat.Contains(x.PartyId) || assigned.Contains(x.ExecutionOrderId));
        }

        var rows = await query.ToListAsync(ct);

        // فرع المخزن لعزل الطلب الداخلي (شراء من المصنع لفرع طالب)
        var warehouseIds = rows.Select(r => r.WarehouseId).Distinct().ToList();
        var warehouseBranch = warehouseIds.Count == 0
            ? new Dictionary<int, int?>()
            : await db.Warehouses.AsNoTracking()
                .Where(w => warehouseIds.Contains(w.WarehouseId))
                .ToDictionaryAsync(w => w.WarehouseId, w => (int?)w.BranchId, ct);

        var internalGlobal = user.IsInRole(SystemRoles.Admin) || user.IsInRole(SystemRoles.Factory)
                             || user.IsInRole(SystemRoles.FactoryManager)
                             || user.IsInRole(SystemRoles.ProductionManager)
                             || user.IsInRole(SystemRoles.PlanningManager)
                             || user.IsInRole(SystemRoles.ProductionOfficer)
                             || user.IsInRole(SystemRoles.HrManager) || user.IsInRole(SystemRoles.HrOperation)
                             || user.IsInRole(SystemRoles.AccountManager)
                             || user.IsInRole(SystemRoles.GeneralManager);

        return rows
            .Select(r => new OrderRow(
                r.ExecutionOrderId, r.TransactionId, r.Status, r.DueDate, r.PartyId,
                r.PartyName ?? "عميل", r.ReferenceNumber, r.TransactionType,
                r.IsDelivered == true,
                warehouseBranch.GetValueOrDefault(r.WarehouseId), r.TransactionDate))
            .Where(r => r.TransactionType != TransactionTypes.Purchase
                        || internalGlobal
                        || actor.SeatParties.Contains(r.PartyId)
                        || actor.AssignedOrderIds.Contains(r.OrderId)
                        || (actor.BranchId.HasValue && r.WarehouseBranchId == actor.BranchId))
            .ToList();
    }

    // ════════════════════════════════════════════════════════════
    // 1) نظرة عامة على المصنع
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> OverviewAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor, CancellationToken ct)
    {
        var data = new Dictionary<string, object?>();
        var headers = new[] { "البند", "العدد" };
        var rows = new List<IReadOnlyList<string>>();
        void Add(string label, int value)
        {
            data[label] = value;
            rows.Add(new[] { label, value.ToString(Culture) });
        }

        if (CanViewStagesGlobally(user) || MayBeAssigned(user))
        {
            var stages = await ScopedStagesAsync(user, actor);
            Add("مراحل متأخرة", stages.Count(s => s.IsLate));
            Add("مراحل جارية", stages.Count(s => s.IsRunning));
            Add("مراحل بانتظار الجودة", stages.Count(s => s.WaitingQuality));
            Add("مراحل بانتظار الاعتماد", stages.Count(s => s.WaitingManagers));
            Add("مراحل بلا مسؤول", stages.Count(s => !s.IsFullyApproved
                                                     && string.IsNullOrWhiteSpace(s.WorkerName)));
            Add("مراحل بلا جودة", stages.Count(s => !s.IsFullyApproved && s.QualityUnassigned));
        }

        if (CanViewPlansGlobally(user) || MayBeAssigned(user))
        {
            var orders = await ScopedOrdersAsync(db, user, actor, ct);
            var open = orders.Where(o => !o.IsDelivered).ToList();
            Add("أوامر تنفيذ مفتوحة", open.Count);
            var today = DateTime.Today;
            Add("تسليمات متأخرة عن الموعد المعروض",
                open.Count(o => ShownDue(user, o.DueDate) is DateTime d && d.Date < today));
            Add("تسليمات خلال 7 أيام",
                open.Count(o => ShownDue(user, o.DueDate) is DateTime d
                                && d.Date >= today && d.Date < today.AddDays(7)));

            var samples = await _samples.GetByInvoicesAsync(open.Select(o => o.TransactionId));
            var pendingSamples = samples.Values.Where(s => s.Required && !s.DeliveredAt.HasValue).ToList();
            Add("عينات مطلوبة لم تُسلَّم", pendingSamples.Count);
            Add("عينات متأخرة", pendingSamples.Count(s => s.DueAt.HasValue && s.DueAt.Value.Date < today));
        }

        if (DeliveryPermissions.CanViewMaintenance(user) || MayBeAssigned(user))
        {
            var maintenance = await ScopedMaintenanceAsync(db, user, actor, ct);
            var open = maintenance.Where(m => DeliveryMaintenanceStatuses.IsInLoop(m.Status)).ToList();
            Add("أوامر صيانة مفتوحة", open.Count);
            Add("صيانة متأخرة عن موعدها",
                open.Count(m => m.DueDate.HasValue && m.DueDate.Value.Date < DateTime.Today));
            Add("صيانة جاهزة لإعادة التسليم",
                open.Count(m => m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery));
        }

        if (MaterialGates.CanViewStock(user))
        {
            var low = await LowStockCountAsync(db, ct);
            Add("خامات دون الحد الأدنى", low);
            Add("طلبات صرف خامات معلقة",
                await db.MaterialIssueRequests.AsNoTracking()
                    .CountAsync(r => r.Status == MaterialIssueRequestStatuses.Pending, ct));
        }

        if (MaterialGates.CanViewAllPurchaseRequests(user)
            || MaterialGates.CanCreatePurchaseRequest(user))
        {
            var requests = db.MaterialPurchaseRequests.AsNoTracking()
                .Where(r => r.Status == MaterialPurchaseRequestStatuses.PendingFactoryReview
                            || r.Status == MaterialPurchaseRequestStatuses.PendingApproval);
            if (!MaterialGates.CanViewAllPurchaseRequests(user))
            {
                var username = user.Identity?.Name ?? "";
                requests = requests.Where(r => r.RequestedBy == username);
            }
            Add("طلبات شراء خامات بانتظار المراجعة أو الاعتماد", await requests.CountAsync(ct));
        }

        if (MaterialGates.CanViewPurchaseInvoices(user))
        {
            Add("فواتير شراء خامات لم تُستلم",
                await db.MaterialPurchaseInvoices.AsNoTracking()
                    .CountAsync(i => !i.IsReceived && i.Status != "Cancelled", ct));
        }

        if (rows.Count == 0)
            return new ZakiToolOutcome(ToJson(new Dictionary<string, object?>
            {
                ["ملاحظة"] = "لا توجد بيانات مصنع مطابقة في نطاقك حاليًا.",
                ["المصدر"] = "[متابعة مراحل التصنيع](/factory/stage-follow)"
            }), null);

        data["النطاق"] = CanViewPlansGlobally(user) ? "كل المصنع بحسب صلاحيتك" : "المسند إليك فقط";
        data["المصدر"] = "[متابعة مراحل التصنيع](/factory/stage-follow)";
        data["نظرة المصنع"] = ToObjects(headers, rows);
        return new ZakiToolOutcome(ToJson(data),
            new ZakiTable("نظرة عامة على المصنع", headers, rows));
    }

    private async Task<int> LowStockCountAsync(db24804Context db, CancellationToken ct)
    {
        var materials = await db.Materials.AsNoTracking()
            .Where(m => m.IsActive && m.MinLevel.HasValue)
            .Select(m => new { m.MaterialId, Min = m.MinLevel!.Value })
            .ToListAsync(ct);
        if (materials.Count == 0) return 0;
        var ids = materials.Select(m => m.MaterialId).ToList();
        var levels = await db.MaterialStockLevels.AsNoTracking()
            .Where(l => ids.Contains(l.MaterialId))
            .GroupBy(l => l.MaterialId)
            .Select(g => new { MaterialId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.MaterialId, x => x.Qty, ct);
        return materials.Count(m => levels.GetValueOrDefault(m.MaterialId) < m.Min);
    }

    // ════════════════════════════════════════════════════════════
    // 2) خطط الإنتاج
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> PlansAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "open"); // open/late/no_plan/awaiting/all
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 15, 1, 30);
        var today = DateTime.Today;

        var orders = await ScopedOrdersAsync(db, user, actor, ct);
        if (search.Length > 0)
            orders = orders.Where(o =>
                o.PartyName.ContainsArabic(search)
                || $"EXE-{o.OrderId:D5}".ContainsArabic(search)
                || o.OrderId.ToString(Culture).Contains(search)
                || (o.ReferenceNumber ?? "").ContainsArabic(search)).ToList();

        var orderIds = orders.Select(o => o.OrderId).ToList();
        var plans = orderIds.Count == 0
            ? new List<ProductionPlan>()
            : await db.ProductionPlans.AsNoTracking()
                .Where(p => orderIds.Contains(p.ExecutionOrderId)
                            && p.PlanKind != MaintenanceStagePlanService.KindMaintenance)
                .ToListAsync(ct);
        var planByOrder = plans.GroupBy(p => p.ExecutionOrderId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Status == "Saved")
                .ThenByDescending(p => p.PlanId).First());

        var savedPlanIds = plans.Where(p => p.Status == "Saved").Select(p => p.PlanId).ToList();
        var stages = savedPlanIds.Count == 0
            ? new List<ProductionStage>()
            : await db.ProductionStages.AsNoTracking()
                .Where(s => savedPlanIds.Contains(s.PlanId)).ToListAsync(ct);
        var stagesByPlan = stages.GroupBy(s => s.PlanId).ToDictionary(g => g.Key, g => g.ToList());

        var enriched = orders.Select(o =>
        {
            planByOrder.TryGetValue(o.OrderId, out var plan);
            var planStages = plan != null && stagesByPlan.TryGetValue(plan.PlanId, out var list)
                ? list : new List<ProductionStage>();
            var done = planStages.Count(s => ProductionStageStatusRules.IsFullyApproved(
                s.Status, s.QualityStatus, s.ProductionApprovedAt,
                s.FactoryApprovedAt, s.ExecutionApprovedAt, false));
            var current = planStages
                .Where(s => !ProductionStageStatusRules.IsFullyApproved(
                    s.Status, s.QualityStatus, s.ProductionApprovedAt,
                    s.FactoryApprovedAt, s.ExecutionApprovedAt, false))
                .OrderBy(s => s.SortOrder).FirstOrDefault();
            var lateStages = planStages.Count(s => ProductionStageStatusRules.IsLate(s, today));
            var shownDue = ShownDue(user, o.DueDate);
            return new
            {
                Order = o, Plan = plan, Stages = planStages, Done = done,
                Current = current, LateStages = lateStages, ShownDue = shownDue,
                DeliveryLate = !o.IsDelivered && shownDue.HasValue && shownDue.Value.Date < today
            };
        }).ToList();

        var filtered = filter switch
        {
            "late" => enriched.Where(x => !x.Order.IsDelivered
                                          && (x.DeliveryLate || x.LateStages > 0)).ToList(),
            "no_plan" => enriched.Where(x => !x.Order.IsDelivered
                                             && (x.Plan == null || x.Plan.Status != "Saved")).ToList(),
            "awaiting" => enriched.Where(x => x.Stages.Any(s =>
                ProductionStageStatusRules.IsAwaitingQuality(s.Status, s.QualityStatus)
                || (s.Status == "Done" && (s.ProductionApprovedAt == null
                                           || s.FactoryApprovedAt == null
                                           || s.ExecutionApprovedAt == null)))).ToList(),
            "all" => enriched,
            _ => enriched.Where(x => !x.Order.IsDelivered).ToList()
        };

        var total = filtered.Count;
        var shown = filtered
            .OrderByDescending(x => x.DeliveryLate)
            .ThenBy(x => x.ShownDue ?? DateTime.MaxValue)
            .Take(limit).ToList();

        var headers = new[]
        {
            "أمر التنفيذ", "العميل", "موعد التسليم", "الخطة", "تقدم المراحل",
            "المرحلة الحالية", "مسؤولها", "مراحل متأخرة"
        };
        var rows = shown.Select(x => (IReadOnlyList<string>)new[]
        {
            $"EXE-{x.Order.OrderId:D5}",
            x.Order.PartyName,
            Date(x.ShownDue),
            x.Plan == null ? "لا توجد خطة" : x.Plan.Status == "Saved" ? "محفوظة" : "مسودة",
            x.Stages.Count == 0 ? "—" : $"{x.Done}/{x.Stages.Count}",
            x.Current?.StageName ?? (x.Stages.Count > 0 ? "اكتملت الاعتمادات" : "—"),
            string.IsNullOrWhiteSpace(x.Current?.WorkerName) ? "—" : x.Current!.WorkerName!,
            x.LateStages.ToString(Culture)
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي الخطط المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["خطط الإنتاج"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                    {
                        "late" => "لا توجد خطط متأخرة حاليًا في نطاقك.",
                        "no_plan" => "لا توجد أوامر مفتوحة بلا خطة محفوظة حاليًا في نطاقك.",
                        "awaiting" => "لا توجد خطط بانتظار جودة أو اعتماد حاليًا في نطاقك.",
                        "all" => "لا توجد خطط إنتاج في نطاقك.",
                        _ => "لا توجد خطط إنتاج مفتوحة حاليًا في نطاقك."
                    }
                : "التقدم = مراحل اكتملت اعتماداتها من إجمالي مراحل الخطة المحفوظة.",
            ["المصدر"] = "[خطة الإنتاج](/factory/production-plans)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("خطط الإنتاج", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 3) مراحل التصنيع
    // ════════════════════════════════════════════════════════════
    private async Task<List<StageFollowRow>> ScopedStagesAsync(ClaimsPrincipal user, Actor actor)
    {
        var snapshot = await _schedule.LoadFollowAsync();
        if (snapshot.StagesUnavailable) return new List<StageFollowRow>();
        if (CanViewStagesGlobally(user)) return snapshot.AllRows;
        return snapshot.AllRows.Where(r =>
            r.WorkerUserId == actor.UserId || r.QualityUserId == actor.UserId
            || actor.SeatParties.Contains(r.PartyId)
            || actor.AssignedOrderIds.Contains(r.OrderId)
            || (r.MaintenanceId.HasValue && actor.AssignedMaintenanceIds.Contains(r.MaintenanceId.Value)))
            .ToList();
    }

    private async Task<ZakiToolOutcome> StagesAsync(
        ClaimsPrincipal user, Actor actor, System.Text.Json.JsonElement args)
    {
        var filter = ReadString(args, "filter", "attention");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);

        var stages = await ScopedStagesAsync(user, actor);
        if (search.Length > 0)
            stages = stages.Where(s =>
                s.CustomerName.ContainsArabic(search)
                || s.StageName.ContainsArabic(search)
                || (s.WorkerName ?? "").ContainsArabic(search)
                || (s.QualityUserName ?? "").ContainsArabic(search)
                || s.Number.ContainsArabic(search)).ToList();

        var filtered = filter switch
        {
            "late" => stages.Where(s => s.IsLate).ToList(),
            "running" => stages.Where(s => s.IsRunning).ToList(),
            "quality" => stages.Where(s => s.WaitingQuality).ToList(),
            "approvals" => stages.Where(s => s.WaitingManagers).ToList(),
            "unassigned" => stages.Where(s => !s.IsFullyApproved
                                              && (string.IsNullOrWhiteSpace(s.WorkerName)
                                                  || s.QualityUnassigned)).ToList(),
            "mine" => stages.Where(s => s.WorkerUserId == actor.UserId
                                        || s.QualityUserId == actor.UserId).ToList(),
            "all" => stages,
            _ => stages.Where(s => s.NeedsFollow || s.IsRunning).ToList()
        };

        var total = filtered.Count;
        var shown = filtered
            .OrderByDescending(s => s.LateDays)
            .ThenBy(s => s.PlannedEnd ?? DateTime.MaxValue)
            .Take(limit).ToList();

        string MissingApprovals(StageFollowRow s)
        {
            if (s.IsFullyApproved) return "اكتملت";
            var missing = new List<string>();
            if (s.WaitingQuality) missing.Add("الجودة");
            if (s.Status == "Done")
            {
                if (s.ProductionApprovedAt == null) missing.Add("مدير الإنتاج");
                if (s.FactoryApprovedAt == null) missing.Add("مدير المصنع");
                if (!s.IsMaintenance && s.ExecutionApprovedAt == null) missing.Add("مهندس التنفيذ");
            }
            return missing.Count == 0 ? "—" : string.Join("، ", missing);
        }

        var headers = new[]
        {
            "المرجع", "العميل", "المرحلة", "الحالة", "المسؤول", "الجودة",
            "النهاية المخططة", "التأخير", "اعتمادات ناقصة", "موعد التسليم"
        };
        var rows = shown.Select(s => (IReadOnlyList<string>)new[]
        {
            s.Number,
            s.CustomerName,
            s.StageName,
            ProductionStageStatusRules.Text(
                s.Status, s.PlannedStart, s.ActualStart, s.ActualEnd, s.QualityStatus),
            string.IsNullOrWhiteSpace(s.WorkerName) ? "غير مسندة" : s.WorkerName!,
            string.IsNullOrWhiteSpace(s.QualityUserName) ? "غير مسندة" : s.QualityUserName!,
            Date(s.PlannedEnd),
            s.LateDays > 0 ? $"{s.LateDays} يوم" : "—",
            MissingApprovals(s),
            Date(ShownDue(user, s.DueDate))
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي المراحل المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["مراحل التصنيع"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "late" => "لا توجد مراحل متأخرة حاليًا في نطاقك، فلا مسؤول ولا جودة لمراحل متأخرة.",
                    "running" => "لا توجد مراحل جارية حاليًا في نطاقك.",
                    "quality" => "لا توجد مراحل بانتظار الجودة حاليًا في نطاقك.",
                    "approvals" => "لا توجد مراحل بانتظار الاعتماد حاليًا في نطاقك.",
                    "unassigned" => "لا توجد مراحل بلا مسؤول أو جودة حاليًا في نطاقك.",
                    "mine" => "لا توجد مراحل مسندة إليك حاليًا.",
                    "all" => "لا توجد مراحل تصنيع في نطاقك.",
                    _ => "لا توجد مراحل تحتاج متابعة حاليًا في نطاقك."
                }
                : "",
            ["المصدر"] = "[متابعة مراحل التصنيع](/factory/stage-follow)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("مراحل التصنيع", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 4) العينة
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> SamplesAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "pending");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);
        var today = DateTime.Today;

        var orders = (await ScopedOrdersAsync(db, user, actor, ct))
            .Where(o => !o.IsDelivered).ToList();
        if (search.Length > 0)
            orders = orders.Where(o => o.PartyName.ContainsArabic(search)
                                       || $"EXE-{o.OrderId:D5}".ContainsArabic(search)).ToList();

        var snapshots = await _samples.GetByInvoicesAsync(orders.Select(o => o.TransactionId));
        var orderIds = orders.Select(o => o.OrderId).ToList();
        var batches = orderIds.Count == 0
            ? new List<ProductionPlanSampleBatch>()
            : await db.ProductionPlanSampleBatches.AsNoTracking()
                .Where(b => orderIds.Contains(b.ExecutionOrderId))
                .OrderByDescending(b => b.SentAt).ToListAsync(ct);
        var latestBatch = batches.GroupBy(b => b.ExecutionOrderId)
            .ToDictionary(g => g.Key, g => g.First());

        var items = orders.Select(o =>
        {
            snapshots.TryGetValue(o.TransactionId, out var snap);
            latestBatch.TryGetValue(o.OrderId, out var batch);
            var required = snap?.Required == true || batch != null;
            var delivered = snap?.DeliveredAt.HasValue == true
                            || batch?.Status == "Approved";
            var due = snap?.DueAt ?? batch?.DueAt;
            var state = !required ? "غير مطلوبة"
                : delivered ? "سُلّمت / وافق العميل"
                : batch?.Status == "Rejected" ? "رفض العميل"
                : batch?.Status == "Pending" ? "بانتظار قرار العميل"
                : "مطلوبة لم تُسلَّم";
            return new
            {
                Order = o, Snap = snap, Batch = batch, Required = required,
                Delivered = delivered, Due = due, State = state,
                Late = required && !delivered && due.HasValue && due.Value.Date < today
            };
        }).Where(x => x.Required).ToList();

        var filtered = filter switch
        {
            "overdue" => items.Where(x => x.Late).ToList(),
            "due_soon" => items.Where(x => !x.Delivered && x.Due.HasValue
                                           && x.Due.Value.Date >= today
                                           && x.Due.Value.Date <= today.AddDays(2)).ToList(),
            "delivered" => items.Where(x => x.Delivered).ToList(),
            "all" => items,
            _ => items.Where(x => !x.Delivered).ToList()
        };

        var total = filtered.Count;
        var shown = filtered.OrderBy(x => x.Due ?? DateTime.MaxValue).Take(limit).ToList();
        var responsibleNames = await EmployeeNamesAsync(db,
            shown.Where(x => x.Snap?.ResponsibleEmployeeId.HasValue == true)
                .Select(x => x.Snap!.ResponsibleEmployeeId!.Value), ct);

        var headers = new[]
            { "أمر التنفيذ", "العميل", "حالة العينة", "الاستحقاق", "المسؤول", "الوصف" };
        var rows = shown.Select(x => (IReadOnlyList<string>)new[]
        {
            $"EXE-{x.Order.OrderId:D5}",
            x.Order.PartyName,
            x.Late ? x.State + " — متأخرة" : x.State,
            Date(x.Due),
            x.Snap?.ResponsibleEmployeeId is int emp
                ? NameOf(emp, responsibleNames)
                : string.IsNullOrWhiteSpace(x.Batch?.SentBy) ? "—" : x.Batch!.SentBy,
            Truncate(x.Snap?.Note ?? x.Batch?.Note, 160)
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي العينات المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["العينات"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "overdue" => "لا توجد عينات متأخرة حاليًا في نطاقك.",
                    "due_soon" => "لا توجد عينات تستحق خلال يومين في نطاقك.",
                    "delivered" => "لا توجد عينات سُلّمت في نطاقك.",
                    "all" => "لا توجد عينات مطلوبة في نطاقك.",
                    _ => "لا توجد عينات لم تُسلَّم حاليًا في نطاقك."
                }
                : "",
            ["المصدر"] = "[خطة الإنتاج](/factory/production-plans)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("عينات العملاء", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 5) الصيانة
    // ════════════════════════════════════════════════════════════
    private async Task<List<DeliveryMaintenanceItem>> ScopedMaintenanceAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor, CancellationToken ct)
    {
        var query = db.DeliveryMaintenanceItems.AsNoTracking().Where(m => !m.IsVoided);
        if (!DeliveryPermissions.CanViewMaintenance(user))
        {
            var assigned = actor.AssignedMaintenanceIds.ToList();
            if (assigned.Count == 0) return new List<DeliveryMaintenanceItem>();
            query = query.Where(m => assigned.Contains(m.MaintenanceId));
        }
        return await query.OrderBy(m => m.DueDate == null).ThenBy(m => m.DueDate)
            .ThenByDescending(m => m.CreatedAt).Take(300).ToListAsync(ct);
    }

    private async Task<ZakiToolOutcome> MaintenanceAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "open");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);
        var today = DateTime.Today;

        var items = await ScopedMaintenanceAsync(db, user, actor, ct);
        var partyIds = items.Where(m => m.PartyId.HasValue).Select(m => m.PartyId!.Value).ToList();
        var partyNames = await PartyNamesAsync(db, partyIds, ct);

        if (search.Length > 0)
            items = items.Where(m =>
                (m.PartyId.HasValue && NameOf(m.PartyId, partyNames).ContainsArabic(search))
                || m.MaintenanceId.ToString(Culture).Contains(search)
                || m.IssueDescription.ContainsArabic(search)).ToList();

        var filtered = filter switch
        {
            "overdue" => items.Where(m => DeliveryMaintenanceStatuses.IsInLoop(m.Status)
                                          && m.DueDate.HasValue && m.DueDate.Value.Date < today).ToList(),
            "ready" => items.Where(m => m.Status == DeliveryMaintenanceStatuses.ReadyForRedelivery).ToList(),
            "all" => items,
            _ => items.Where(m => DeliveryMaintenanceStatuses.IsInLoop(m.Status)).ToList()
        };

        var total = filtered.Count;
        var shown = filtered.Take(limit).ToList();
        var shownIds = shown.Select(m => m.MaintenanceId).ToList();

        // تقدم خطة مراحل الصيانة
        var maintPlans = shownIds.Count == 0
            ? new List<ProductionPlan>()
            : await db.ProductionPlans.AsNoTracking()
                .Where(p => p.PlanKind == MaintenanceStagePlanService.KindMaintenance
                            && p.MaintenanceId.HasValue && shownIds.Contains(p.MaintenanceId.Value))
                .ToListAsync(ct);
        var planIds = maintPlans.Select(p => p.PlanId).ToList();
        var maintStages = planIds.Count == 0
            ? new List<ProductionStage>()
            : await db.ProductionStages.AsNoTracking()
                .Where(s => planIds.Contains(s.PlanId)).ToListAsync(ct);
        var progress = maintPlans.ToDictionary(
            p => p.MaintenanceId!.Value,
            p =>
            {
                var list = maintStages.Where(s => s.PlanId == p.PlanId).ToList();
                var done = list.Count(s => ProductionStageStatusRules.IsFullyApproved(
                    s.Status, s.QualityStatus, s.ProductionApprovedAt,
                    s.FactoryApprovedAt, s.ExecutionApprovedAt, true));
                var current = list.Where(s => !ProductionStageStatusRules.IsFullyApproved(
                        s.Status, s.QualityStatus, s.ProductionApprovedAt,
                        s.FactoryApprovedAt, s.ExecutionApprovedAt, true))
                    .OrderBy(s => s.SortOrder).FirstOrDefault();
                return (Text: list.Count == 0 ? "—" : $"{done}/{list.Count}",
                    Current: current?.StageName ?? "—",
                    Worker: current?.WorkerName ?? "—");
            });

        var showCost = DeliveryPermissions.CanSeeRepairCost(user);
        var showClientAmount = DeliveryPermissions.CanSeeSalesAmounts(user);

        var headers = new List<string>
        {
            "الصيانة", "العميل", "الحالة", "متحمل التكلفة", "الموعد",
            "تقدم المراحل", "المرحلة الحالية", "مسؤولها", "الوصف"
        };
        if (showCost) headers.Add("تكلفة الإصلاح الداخلية");
        if (showClientAmount) headers.Add("مبلغ العميل");

        var rows = shown.Select(m =>
        {
            progress.TryGetValue(m.MaintenanceId, out var prog);
            var cells = new List<string>
            {
                $"#{m.MaintenanceId}",
                m.PartyId.HasValue ? NameOf(m.PartyId, partyNames) : "—",
                DeliveryMaintenanceStatuses.NameOf(m.Status),
                m.CostBearer == null ? "—" : MaintenanceVocab.Bearers.GetValueOrDefault(m.CostBearer, m.CostBearer),
                Date(m.DueDate),
                prog.Text ?? "لا توجد خطة",
                prog.Current ?? "—",
                prog.Worker ?? "—",
                Truncate(m.IssueDescription, 160)
            };
            if (showCost) cells.Add(m.RepairCost.HasValue ? Money(m.RepairCost.Value) : "—");
            if (showClientAmount) cells.Add(m.QuoteAmount.HasValue ? Money(m.QuoteAmount.Value) : "—");
            return (IReadOnlyList<string>)cells;
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي أوامر الصيانة المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["أوامر الصيانة"] = ToObjects(headers.ToArray(), rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "overdue" => "لا توجد أوامر صيانة متأخرة حاليًا في نطاقك.",
                    "ready" => "لا توجد أوامر صيانة جاهزة لإعادة التسليم حاليًا في نطاقك.",
                    "all" => "لا توجد أوامر صيانة في نطاقك.",
                    _ => "لا توجد أوامر صيانة مفتوحة حاليًا في نطاقك."
                }
                : "",
            ["المصدر"] = "[صيانة التسليمات](/delivery-maintenance)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("أوامر الصيانة", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 6) مخزون الخامات (كميات؛ القيمة ببوابتها الأضيق)
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> MaterialStockAsync(
        db24804Context db, ClaimsPrincipal user,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var search = ReadRawString(args, "search");
        var lowOnly = ReadBool(args, "low_only", false);
        var limit = ReadInt(args, "limit", 20, 1, 40);

        var materialsQuery = db.Materials.AsNoTracking().Where(m => m.IsActive);
        if (search.Length > 0)
            materialsQuery = materialsQuery.Where(
                StringExtensions.NormalizedContains<Material>(x => x.Name,
                        StringExtensions.SearchLikePattern(search))
                    .Or(StringExtensions.NormalizedContains<Material>(x => x.Code,
                        StringExtensions.SearchLikePattern(search))));

        var materials = await materialsQuery.OrderBy(m => m.Name).Take(500)
            .Select(m => new { m.MaterialId, m.Code, m.Name, m.Unit, m.MinLevel })
            .ToListAsync(ct);
        var ids = materials.Select(m => m.MaterialId).ToList();
        var levels = ids.Count == 0
            ? new Dictionary<int, decimal>()
            : await db.MaterialStockLevels.AsNoTracking()
                .Where(l => ids.Contains(l.MaterialId))
                .GroupBy(l => l.MaterialId)
                .Select(g => new { MaterialId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.MaterialId, x => x.Qty, ct);

        var enriched = materials.Select(m => new
            {
                m.Code, m.Name, m.Unit, m.MinLevel,
                Qty = levels.GetValueOrDefault(m.MaterialId),
                Low = m.MinLevel.HasValue && levels.GetValueOrDefault(m.MaterialId) < m.MinLevel.Value
            })
            .Where(x => !lowOnly || x.Low)
            .OrderByDescending(x => x.Low).ThenBy(x => x.Name)
            .ToList();

        var total = enriched.Count;
        var shown = enriched.Take(limit).ToList();
        var headers = new[] { "الكود", "الخامة", "الرصيد", "الوحدة", "الحد الأدنى", "الحالة" };
        var rows = shown.Select(x => (IReadOnlyList<string>)new[]
        {
            x.Code, x.Name, Qty(x.Qty), x.Unit,
            x.MinLevel.HasValue ? Qty(x.MinLevel.Value) : "—",
            x.Low ? "دون الحد الأدنى" : "متاح"
        }).ToList();

        var data = new Dictionary<string, object?>
        {
            ["إجمالي الخامات المطابقة"] = total,
            ["عدد المعروض"] = rows.Count,
            ["منها دون الحد الأدنى"] = enriched.Count(x => x.Low),
            ["مخزون الخامات"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? lowOnly ? "لا توجد خامات دون الحد الأدنى حاليًا." : "لا توجد خامات مطابقة في مخزون الخامات."
                : "",
            ["المصدر"] = "[مخزون الخامات](/factory/material-stock)"
        };

        // قيمة المخزون: Admin/AccountManager/Account فقط — لا factory
        if (MaterialGates.CanSeeStockValue(user))
        {
            // آخر سعر شراء فعلي بأحدث فاتورة — لا أعلى سعر
            var priceRows = await (from l in db.MaterialPurchaseInvoiceLines.AsNoTracking()
                                   join inv in db.MaterialPurchaseInvoices.AsNoTracking()
                                       on l.InvoiceId equals inv.InvoiceId
                                   orderby inv.InvoiceDate descending, inv.InvoiceId descending
                                   select new { l.MaterialId, l.UnitPrice })
                .ToListAsync(ct);
            var lastPrices = new Dictionary<int, decimal>();
            foreach (var row in priceRows)
                lastPrices.TryAdd(row.MaterialId, row.UnitPrice);
            var allLevels = await db.MaterialStockLevels.AsNoTracking()
                .GroupBy(l => l.MaterialId)
                .Select(g => new { MaterialId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToListAsync(ct);
            var value = allLevels.Sum(l => l.Qty * lastPrices.GetValueOrDefault(l.MaterialId));
            data["قيمة مخزون الخامات بآخر سعر شراء"] = Money(value);
        }

        return new ZakiToolOutcome(ToJson(data),
            rows.Count == 0 ? null : new ZakiTable("مخزون الخامات", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 7) طلبات شراء الخامات (كميات فقط؛ الكل أو طلباتي)
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> PurchaseRequestsAsync(
        db24804Context db, ClaimsPrincipal user,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "pending");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);

        var query = db.MaterialPurchaseRequests.AsNoTracking();
        if (!MaterialGates.CanViewAllPurchaseRequests(user))
        {
            var username = user.Identity?.Name ?? "";
            query = query.Where(r => r.RequestedBy == username);
        }
        query = filter switch
        {
            "approved" => query.Where(r => r.Status == MaterialPurchaseRequestStatuses.Approved
                                           || r.Status == MaterialPurchaseRequestStatuses.PartiallyApproved),
            "all" => query,
            _ => query.Where(r => r.Status == MaterialPurchaseRequestStatuses.PendingFactoryReview
                                  || r.Status == MaterialPurchaseRequestStatuses.PendingApproval
                                  || r.Status == MaterialPurchaseRequestStatuses.Draft)
        };
        if (search.Length > 0)
            query = query.Where(r => r.RequestNumber.Contains(search)
                                     || r.RequestingDepartment.Contains(search));

        var total = await query.CountAsync(ct);
        var requests = await query.OrderByDescending(r => r.CreatedAt).Take(limit)
            .Select(r => new
            {
                r.RequestId, r.RequestNumber, r.RequestingDepartment, r.Status,
                r.RequestedBy, r.CreatedAt
            }).ToListAsync(ct);
        var requestIds = requests.Select(r => r.RequestId).ToList();
        var lines = requestIds.Count == 0
            ? new List<MaterialPurchaseRequestLine>()
            : await db.MaterialPurchaseRequestLines.AsNoTracking()
                .Where(l => requestIds.Contains(l.RequestId)).ToListAsync(ct);
        var materialNames = await db.Materials.AsNoTracking()
            .Where(m => lines.Select(l => l.MaterialId).Contains(m.MaterialId))
            .ToDictionaryAsync(m => m.MaterialId, m => m.Name, ct);

        string StatusLabel(string status) => status switch
        {
            MaterialPurchaseRequestStatuses.Draft => "مسودة",
            MaterialPurchaseRequestStatuses.PendingFactoryReview => "بانتظار مراجعة المصنع",
            MaterialPurchaseRequestStatuses.PendingApproval => "بانتظار اعتماد الكميات",
            MaterialPurchaseRequestStatuses.Approved => "معتمد",
            MaterialPurchaseRequestStatuses.PartiallyApproved => "معتمد جزئيًا",
            MaterialPurchaseRequestStatuses.Rejected => "مرفوض",
            MaterialPurchaseRequestStatuses.Cancelled => "ملغي",
            _ => status
        };

        var headers = new[]
            { "الطلب", "الجهة الطالبة", "الحالة", "الطالب", "التاريخ", "البنود (مطلوب/معتمد)" };
        var rows = requests.Select(r =>
        {
            var own = lines.Where(l => l.RequestId == r.RequestId).ToList();
            var summary = string.Join("؛ ", own.Take(5).Select(l =>
                $"{materialNames.GetValueOrDefault(l.MaterialId, "خامة")}: {Qty(l.RequestedQuantity)}/{(l.ApprovedQuantity.HasValue ? Qty(l.ApprovedQuantity.Value) : "—")} {l.Unit}"));
            if (own.Count > 5) summary += $"؛ و{own.Count - 5} بنود أخرى";
            return (IReadOnlyList<string>)new[]
            {
                r.RequestNumber, r.RequestingDepartment, StatusLabel(r.Status),
                r.RequestedBy, Date(r.CreatedAt), summary.Length == 0 ? "—" : summary
            };
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي طلبات شراء الخامات المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["طلبات شراء الخامات"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "approved" => "لا توجد طلبات شراء خامات معتمدة في نطاقك.",
                    "all" => "لا توجد طلبات شراء خامات في نطاقك.",
                    _ => "لا توجد طلبات شراء خامات بانتظار المراجعة أو الاعتماد في نطاقك."
                }
                : "",
            ["المصدر"] = "[طلبات شراء الخامات](/factory/material-purchase-requests)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("طلبات شراء الخامات", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 8) فواتير شراء الخامات — أصحابها فقط، بالأسعار
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> PurchaseInvoicesAsync(
        db24804Context db, System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "open");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);

        var query = db.MaterialPurchaseInvoices.AsNoTracking()
            .Where(i => i.Status != "Cancelled");
        query = filter switch
        {
            "unreceived" => query.Where(i => !i.IsReceived),
            "unpaid" => query.Where(i => i.GrandTotal > i.PaidAmount),
            "all" => query,
            _ => query.Where(i => !i.IsReceived || i.GrandTotal > i.PaidAmount)
        };
        if (search.Length > 0)
            query = query.Where(i => i.InvoiceNumber.Contains(search)
                                     || (i.SupplierInvoiceNumber ?? "").Contains(search));

        var total = await query.CountAsync(ct);
        var invoices = await query.OrderByDescending(i => i.InvoiceDate).Take(limit)
            .Select(i => new
            {
                i.InvoiceId, i.InvoiceNumber, i.PartyId, i.InvoiceDate, i.DueDate,
                i.GrandTotal, i.PaidAmount, i.IsReceived, i.Status
            }).ToListAsync(ct);
        var supplierNames = await PartyNamesAsync(db, invoices.Select(i => i.PartyId), ct);
        var invoiceIds = invoices.Select(i => i.InvoiceId).ToList();
        var lines = invoiceIds.Count == 0
            ? new List<MaterialPurchaseInvoiceLine>()
            : await db.MaterialPurchaseInvoiceLines.AsNoTracking()
                .Where(l => invoiceIds.Contains(l.InvoiceId)).ToListAsync(ct);
        var materialNames = await db.Materials.AsNoTracking()
            .Where(m => lines.Select(l => l.MaterialId).Contains(m.MaterialId))
            .ToDictionaryAsync(m => m.MaterialId, m => m.Name, ct);

        var headers = new[]
        {
            "الفاتورة", "المورد", "التاريخ", "الإجمالي", "المدفوع", "المتبقي",
            "الاستلام", "البنود"
        };
        var rows = invoices.Select(i =>
        {
            var own = lines.Where(l => l.InvoiceId == i.InvoiceId).ToList();
            var summary = string.Join("؛ ", own.Take(5).Select(l =>
                $"{materialNames.GetValueOrDefault(l.MaterialId, "خامة")} {Qty(l.Quantity)} {l.Unit} × {Money(l.UnitPrice)}"));
            if (own.Count > 5) summary += $"؛ و{own.Count - 5} بنود أخرى";
            return (IReadOnlyList<string>)new[]
            {
                i.InvoiceNumber,
                NameOf(i.PartyId, supplierNames),
                Date(i.InvoiceDate),
                Money(i.GrandTotal),
                Money(i.PaidAmount),
                Money(Math.Max(0, i.GrandTotal - i.PaidAmount)),
                i.IsReceived ? "تم الاستلام" : "لم تُستلم",
                summary.Length == 0 ? "—" : summary
            };
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي فواتير شراء الخامات المطابقة"] = total,
            ["عدد المعروض"] = rows.Count,
            ["إجمالي المتبقي على المعروض"] =
                Money(invoices.Sum(i => Math.Max(0, i.GrandTotal - i.PaidAmount))),
            ["فواتير شراء الخامات"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "unreceived" => "لا توجد فواتير شراء خامات لم تُستلم.",
                    "unpaid" => "لا توجد فواتير شراء خامات عليها متبقي.",
                    "all" => "لا توجد فواتير شراء خامات مطابقة.",
                    _ => "لا توجد فواتير شراء خامات مفتوحة (لم تُستلم أو عليها متبقي)."
                }
                : "",
            ["المصدر"] = "[فواتير شراء الخامات](/factory/material-purchases)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("فواتير شراء الخامات", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // 9) طلبات صرف الخامات (كميات فقط)
    // ════════════════════════════════════════════════════════════
    private async Task<ZakiToolOutcome> IssuesAsync(
        db24804Context db, ClaimsPrincipal user, Actor actor,
        System.Text.Json.JsonElement args, CancellationToken ct)
    {
        var filter = ReadString(args, "filter", "pending");
        var search = ReadRawString(args, "search");
        var limit = ReadInt(args, "limit", 20, 1, 40);

        var query = db.MaterialIssueRequests.AsNoTracking();
        if (!MaterialGates.CanViewIssueReport(user))
        {
            // مسؤول مرحلة/طالب الصرف: طلباته وطلبات مراحله فقط
            var myStageIds = await db.ProductionStages.AsNoTracking()
                .Where(s => s.WorkerUserId == actor.UserId || s.QualityUserId == actor.UserId)
                .Select(s => s.StageId).ToListAsync(ct);
            query = query.Where(r => r.RequestedByUserId == actor.UserId
                                     || myStageIds.Contains(r.StageId));
        }
        query = filter switch
        {
            "delivered" => query.Where(r => r.Status == MaterialIssueRequestStatuses.Delivered),
            "all" => query,
            _ => query.Where(r => r.Status == MaterialIssueRequestStatuses.Pending)
        };
        if (search.Length > 0)
            query = query.Where(r => r.MaterialName.Contains(search)
                                     || r.RequestedBy.Contains(search));

        var total = await query.CountAsync(ct);
        var requests = await query.OrderByDescending(r => r.RequestedAt).Take(limit)
            .Select(r => new
            {
                r.IssueRequestId, r.StageId, r.MaterialName, r.Quantity, r.Unit,
                r.Status, r.RequestedBy, r.RequestedAt
            }).ToListAsync(ct);

        var stageIds = requests.Select(r => r.StageId).Distinct().ToList();
        var stageNames = stageIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.ProductionStages.AsNoTracking()
                .Where(s => stageIds.Contains(s.StageId))
                .ToDictionaryAsync(s => s.StageId, s => s.StageName, ct);

        string StatusLabel(string status) => status switch
        {
            MaterialIssueRequestStatuses.Pending => "معلق",
            MaterialIssueRequestStatuses.Delivered => "تم التسليم",
            MaterialIssueRequestStatuses.Rejected => "مرفوض",
            MaterialIssueRequestStatuses.Cancelled => "ملغي",
            _ => status
        };

        var headers = new[]
            { "طلب الصرف", "الخامة", "الكمية", "المرحلة", "الحالة", "الطالب", "التاريخ" };
        var rows = requests.Select(r => (IReadOnlyList<string>)new[]
        {
            $"#{r.IssueRequestId}", r.MaterialName, $"{Qty(r.Quantity)} {r.Unit}",
            stageNames.GetValueOrDefault(r.StageId, "—"), StatusLabel(r.Status),
            r.RequestedBy, Date(r.RequestedAt)
        }).ToList();

        var json = ToJson(new Dictionary<string, object?>
        {
            ["إجمالي طلبات الصرف المطابقة في نطاقك"] = total,
            ["عدد المعروض"] = rows.Count,
            ["طلبات صرف الخامات"] = ToObjects(headers, rows),
            ["ملاحظة"] = total == 0
                ? filter switch
                {
                    "delivered" => "لا توجد طلبات صرف خامات تم تسليمها في نطاقك.",
                    "all" => "لا توجد طلبات صرف خامات في نطاقك.",
                    _ => "لا توجد طلبات صرف خامات معلقة حاليًا في نطاقك."
                }
                : "",
            ["المصدر"] = "[صرف الخامات](/factory/material-issues)"
        });
        return new ZakiToolOutcome(json,
            rows.Count == 0 ? null : new ZakiTable("طلبات صرف الخامات", headers, rows));
    }

    // ════════════════════════════════════════════════════════════
    // تعريفات الأدوات
    // ════════════════════════════════════════════════════════════
    private static object SearchLimitSchema(string searchDescription, int maxLimit = 40) => new
    {
        type = "object",
        properties = new
        {
            search = new { type = "string", description = searchDescription },
            limit = new { type = "integer", minimum = 1, maximum = maxLimit }
        }
    };

    private static AiToolDefinition OverviewDefinition() => new(
        GetFactoryOverview,
        "نظرة عامة على المصنع في نطاق صلاحية السائل: مراحل متأخرة/جارية/بانتظار جودة واعتماد، أوامر تنفيذ وتسليمات قريبة، عينات، صيانة، وخامات إن كان مخولًا. للرد على: حالة المصنع إيه؟ إيه اللي محتاج اهتمام في المصنع؟",
        new { type = "object", properties = new { } });

    private static AiToolDefinition PlansDefinition() => new(
        GetProductionPlans,
        "خطط إنتاج أوامر التنفيذ في نطاق السائل: تقدم المراحل والمرحلة الحالية ومسؤولها وموعد التسليم. بلا أي مبالغ. filter: open المفتوحة، late المتأخرة، no_plan بلا خطة محفوظة، awaiting بانتظار جودة/اعتماد، all الكل. search باسم العميل أو رقم أمر التنفيذ.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "open", "late", "no_plan", "awaiting", "all" } },
                search = new { type = "string", description = "اسم عميل أو رقم أمر تنفيذ (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 30 }
            }
        });

    private static AiToolDefinition StagesDefinition() => new(
        GetProductionStages,
        "مراحل التصنيع في نطاق السائل: الحالة والمسؤول والجودة والنهاية المخططة والتأخير والاعتمادات الناقصة. filter: attention تحتاج إجراء، late متأخرة، running جارية، quality بانتظار الجودة، approvals بانتظار الاعتماد، unassigned بلا مسؤول/جودة، mine مراحلي، all الكل. search بعميل أو مرحلة أو مسؤول.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new
                {
                    type = "string",
                    @enum = new[] { "attention", "late", "running", "quality", "approvals", "unassigned", "mine", "all" }
                },
                search = new { type = "string", description = "عميل أو مرحلة أو مسؤول (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition SamplesDefinition() => new(
        GetExecutionSampleStatus,
        "عينات العملاء المطلوبة في نطاق السائل: الحالة والاستحقاق والمسؤول. filter: pending لم تُسلَّم، overdue متأخرة، due_soon تستحق خلال يومين، delivered سُلّمت، all الكل. search باسم العميل أو رقم أمر التنفيذ.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "pending", "overdue", "due_soon", "delivered", "all" } },
                search = new { type = "string", description = "اسم عميل أو رقم أمر تنفيذ (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition MaintenanceDefinition() => new(
        GetMaintenanceOrders,
        "أوامر الصيانة في نطاق السائل: الحالة ومتحمل التكلفة والموعد وتقدم مراحلها. التكلفة الداخلية ومبلغ العميل لا يظهران إلا لمخوليهما. filter: open مفتوحة، overdue متأخرة، ready جاهزة لإعادة التسليم، all الكل. search بعميل أو رقم أو وصف.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "open", "overdue", "ready", "all" } },
                search = new { type = "string", description = "عميل أو رقم صيانة أو وصف (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition MaterialStockDefinition() => new(
        GetMaterialStock,
        "أرصدة مخزون الخامات بالكميات والحد الأدنى، للمخولين فقط. search باسم الخامة أو كودها، low_only لعرض ما دون الحد الأدنى فقط.",
        new
        {
            type = "object",
            properties = new
            {
                search = new { type = "string", description = "اسم خامة أو كود (اختياري)" },
                low_only = new { type = "boolean", description = "true لما دون الحد الأدنى فقط" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition PurchaseRequestsDefinition() => new(
        GetMaterialPurchaseRequests,
        "طلبات شراء الخامات وكمياتها المطلوبة والمعتمدة في نطاق السائل (الكل للمخولين، أو طلباته فقط). filter: pending بانتظار مراجعة/اعتماد، approved معتمدة، all الكل.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "pending", "approved", "all" } },
                search = new { type = "string", description = "رقم طلب أو جهة طالبة (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition PurchaseInvoicesDefinition() => new(
        GetMaterialPurchaseInvoices,
        "فواتير شراء الخامات ببنودها وأسعارها والمتبقي وحالة الاستلام — للمخولين فقط. filter: open لم تُستلم أو عليها متبقي، unreceived لم تُستلم، unpaid عليها متبقي، all الكل. search برقم الفاتورة.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "open", "unreceived", "unpaid", "all" } },
                search = new { type = "string", description = "رقم فاتورة (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });

    private static AiToolDefinition IssuesDefinition() => new(
        GetMaterialIssues,
        "طلبات صرف الخامات على المراحل بالكميات في نطاق السائل. filter: pending معلقة، delivered تم تسليمها، all الكل. search باسم الخامة أو الطالب.",
        new
        {
            type = "object",
            properties = new
            {
                filter = new { type = "string", @enum = new[] { "pending", "delivered", "all" } },
                search = new { type = "string", description = "اسم خامة أو طالب (اختياري)" },
                limit = new { type = "integer", minimum = 1, maximum = 40 }
            }
        });
}
