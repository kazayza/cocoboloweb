using System.Data;
using System.Security.Claims;
using ClosedXML.Excel;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// مركز تقارير المصنع (2026-12-17) — لوحة مدير المصنع وسبعة تقارير جديدة.
/// الصلاحيات بوابات داخل الخدمة لا الواجهة: المبالغ والتكلفة والجزاءات
/// وأسعار الخامات لأصحابها فقط وتُحجب من DTO نفسه قبل وصوله للمتصفح أو
/// Excel، وخامات المصنع محجوبة عن المعرض والمبيعات بالكامل ببوابات
/// MaterialGates القائمة بلا أي توسيع، وربح الفاتورة للأدمن ومدير
/// الحسابات فقط كبوابة ربح الفاتورة القائمة في InvoiceService.
/// </summary>
public class FactoryReportsService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;

    public FactoryReportsService(IDbContextFactory<db24804Context> dbFactory)
        => _dbFactory = dbFactory;

    // ── البوابات ──────────────────────────────────────────────
    private static bool In(ClaimsPrincipal? u, params string[] roles)
        => u?.Identity?.IsAuthenticated == true && roles.Any(u.IsInRole);

    /// <summary>تقارير تشغيلية (حالة ومواعيد وتأخير — بلا مبالغ).</summary>
    public static bool CanOperational(ClaimsPrincipal? u) => ScreenPermissions.Has(u, ScreenPermissions.FactoryReportsView) || In(u,
        SystemRoles.Admin, SystemRoles.GeneralManager, SystemRoles.AccountManager,
        SystemRoles.ProductionManager, SystemRoles.FactoryManager,
        SystemRoles.ProductionOfficer, MaterialGates.FactoryRole,
        SystemRoles.PlanningManager, SystemRoles.Sales, SystemRoles.SalesManager,
        SystemRoles.DeliveryOfficer, SystemRoles.HrOperation);

    /// <summary>الصيانة والجزاءات: من يرى الصيانة أصلًا؛ المبالغ تُحجب أدناه.</summary>
    public static bool CanMaintenance(ClaimsPrincipal? u)
        => u != null && (DeliveryPermissions.CanViewMaintenance(u) || In(u, SystemRoles.HrOperation));

    /// <summary>تكلفة الصيانة الداخلية: أصحابها القائمون فقط.</summary>
    public static bool CanMaintenanceCost(ClaimsPrincipal? u)
        => u != null && (DeliveryPermissions.CanSeeRepairCost(u) || In(u, SystemRoles.HrOperation));

    /// <summary>تفاصيل الجزاء والمتسبب: أصحاب التكلفة + مدير الموارد البشرية.</summary>
    public static bool CanPenaltyDetail(ClaimsPrincipal? u)
        => CanMaintenanceCost(u) || In(u, SystemRoles.HrManager, SystemRoles.HrOperation);

    /// <summary>ربح الفاتورة: الأدمن ومدير الحسابات فقط (البوابة القائمة).</summary>
    public static bool CanProfitability(ClaimsPrincipal? u)
        => In(u, SystemRoles.Admin, SystemRoles.AccountManager);

    public static bool CanEnter(ClaimsPrincipal? u)
        => CanOperational(u) || CanMaintenance(u)
           || MaterialGates.CanViewStock(u) || CanProfitability(u);

    // ── النماذج ───────────────────────────────────────────────
    public sealed class Filter
    {
        public DateTime From { get; set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        public DateTime To { get; set; } = DateTime.Today;
        public string? Dept { get; set; }
        public string? Responsible { get; set; }
        public string? Status { get; set; }
        public string? Search { get; set; }
    }

    public sealed class Row
    {
        public List<string> Cells { get; set; } = new();
        public string? Link { get; set; }
    }

    public sealed class Report
    {
        public string Key { get; set; } = "";
        public string Group { get; set; } = "تقارير المصنع";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string Indicator { get; set; } = "";
        public bool Restricted { get; set; }
        public List<string> Columns { get; set; } = new();
        public List<Row> Rows { get; set; } = new();
        public List<string> DeptOptions { get; set; } = new();
        public List<string> ResponsibleOptions { get; set; } = new();
        public List<string> StatusOptions { get; set; } = new();
        // تصوّر مصغّر لبطاقة التقرير (بيانات حقيقية، وبنفس بوابات التقرير)
        public string MiniKind { get; set; } = "none";
        public List<MiniBar> Bars { get; set; } = new();
        public List<MiniSegment> Segments { get; set; } = new();
        public List<MiniStat> StatLines { get; set; } = new();
        public int? GaugePercent { get; set; }
    }

    public sealed class MiniBar
    {
        public string Label { get; set; } = "";
        public double Value { get; set; }
        public string Display { get; set; } = "";
        public string Tone { get; set; } = "teal";
    }

    public sealed class MiniSegment
    {
        public string Label { get; set; } = "";
        public double Percent { get; set; }
        public string Tone { get; set; } = "teal";
    }

    public sealed class MiniStat
    {
        public string Label { get; set; } = "";
        public string Value { get; set; } = "";
        public string Tone { get; set; } = "";
    }

    public sealed class KpiDetail
    {
        public string Chip { get; set; } = "";
        public string Sub { get; set; } = "";
        public List<double> Spark { get; set; } = new();
    }

    public sealed class PulseDay
    {
        public string Label { get; set; } = "";
        public int Started { get; set; }
        public int Completed { get; set; }
        public bool IsToday { get; set; }
    }

    public sealed class HeatRow
    {
        public string Dept { get; set; } = "";
        public List<int> Percents { get; set; } = new();
        public List<int> Counts { get; set; } = new();
    }

    public sealed class GanttRow
    {
        public string Stage { get; set; } = "";
        public string Client { get; set; } = "";
        public string OrderCode { get; set; } = "";
        public double StartPct { get; set; }
        public double WidthPct { get; set; }
        public string Label { get; set; } = "";
        public string Tone { get; set; } = "gold";
        public string? Link { get; set; }
    }

    public sealed class Decision
    {
        public string Title { get; set; } = "";
        public string Detail { get; set; } = "";
        public string Chip { get; set; } = "";
        public string Tone { get; set; } = "warn";
        public string ReportKey { get; set; } = "";
        public string? Status { get; set; }
        public string? Link { get; set; }
    }

    public sealed class Center
    {
        public bool CanEnter { get; set; }
        public bool ShowDashboard { get; set; }
        public int LatePlans { get; set; }
        public int PendingApprovals { get; set; }
        public int DeliveriesThisWeek { get; set; }
        public int LateSamples { get; set; }
        public KpiDetail LateKpi { get; set; } = new();
        public KpiDetail PendingKpi { get; set; } = new();
        public KpiDetail DeliveriesKpi { get; set; } = new();
        public KpiDetail SamplesKpi { get; set; } = new();
        public List<PulseDay> Pulse { get; set; } = new();
        public List<HeatRow> Heat { get; set; } = new();
        public string HeatBusiest { get; set; } = "";
        public List<GanttRow> Gantt { get; set; } = new();
        public List<string> WeekDays { get; set; } = new();
        public double TodayPct { get; set; }
        public string WeekLabel { get; set; } = "";
        public List<Decision> Decisions { get; set; } = new();
        public List<Report> Reports { get; set; } = new();
    }

    // انتهاء الشغل فقط (للإنتاجية والتأخير)؛ «المنجز» المعتمد تعريفه
    // IsFullyApproved في ProductionStageStatusRules.
    private static bool StageDone(ProductionStage s)
        => ProductionStageStatusRules.IsDone(s);

    private static bool StageLate(ProductionStage s, DateTime today)
        => ProductionStageStatusRules.IsLate(s, today)
           || s.ActualEnd.HasValue && s.PlannedEnd.HasValue
              && s.ActualEnd.Value.Date > s.PlannedEnd.Value.Date;

    private static string D(DateTime? d) => d?.ToString("yyyy/MM/dd") ?? "—";
    private static string M(decimal? v) => v.HasValue ? v.Value.ToString("#,##0") : "—";
    private static string Q(decimal v) => v.ToString("#,##0.###");
    private static string StageStatusName(ProductionStage s, bool isMaintenance = false)
        => ProductionStageStatusRules.IsFullyApproved(s, isMaintenance) ? "منتهية معتمدة"
            : ProductionStageStatusRules.IsAwaitingApproval(s, isMaintenance) ? "بانتظار الاعتماد"
            : ProductionStageStatusRules.RunningUnrecorded(
                s.Status, s.PlannedStart, s.ActualStart, s.ActualEnd)
                ? "جارية حسب الخطة"
                : ProductionStageStatusRules.IsRunning(s) ? "قيد التشغيل" : "لم تبدأ";

    private bool InPeriod(DateTime? d, Filter f)
        => d.HasValue && d.Value.Date >= f.From.Date && d.Value.Date <= f.To.Date;

    private static bool Match(string? value, string? filter)
        => string.IsNullOrWhiteSpace(filter)
           || string.Equals(value?.Trim(), filter.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool SearchMatch(Filter f, params string?[] values)
        => string.IsNullOrWhiteSpace(f.Search)
           || values.Any(v => v != null && v.ContainsArabic(f.Search.Trim()));

    public async Task<Center> GetAsync(ClaimsPrincipal? user, Filter filter)
    {
        var center = new Center { CanEnter = CanEnter(user) };
        if (!center.CanEnter) return center;
        var today = DateTime.Today;
        await using var db = await _dbFactory.CreateDbContextAsync();

        // بيانات تشغيلية مشتركة (بلا مبالغ إطلاقًا في هذا الاستعلام)
        var orders = await db.ExecutionOrders.AsNoTracking()
            .Select(o => new { o.ExecutionOrderId, o.TransactionId, o.Status, o.DueDate, o.CreatedAt })
            .ToListAsync();
        var plans = await db.ProductionPlans.AsNoTracking()
            .Select(p => new { p.PlanId, p.ExecutionOrderId, p.Status, p.CreatedAt, p.PlanKind, p.MaintenanceId })
            .ToListAsync();
        var stages = await db.ProductionStages.AsNoTracking().ToListAsync();
        var orderIds = orders.Select(o => o.ExecutionOrderId).ToHashSet();
        var txIds = orders.Select(o => o.TransactionId).Distinct().ToList();
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => txIds.Contains(t.TransactionId))
            .Select(t => new { t.TransactionId, t.PartyId, t.ReferenceNumber, t.TransactionDate, t.EmpId, t.InvoiceStatus })
            .ToListAsync();
        var partyIds = invoices.Select(i => i.PartyId).Distinct().ToList();
        var parties = await db.Parties.AsNoTracking()
            .Where(p => partyIds.Contains(p.PartyId))
            .Select(p => new { p.PartyId, p.PartyName })
            .ToDictionaryAsync(p => p.PartyId, p => p.PartyName);
        var employees = await db.Employees.AsNoTracking()
            .Select(e => new { e.EmployeeId, e.FullName })
            .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);

        // خطط الصيانة: اسم العميل بعلامة «صيانة» حتى لا تظهر مراحلها
        // في العبء والخط الأسبوعي بلا عميل أو برقم أمر وهمي.
        var maintPlanIds = plans.Where(x => x.PlanKind == MaintenanceStagePlanService.KindMaintenance
                && x.MaintenanceId != null)
            .Select(x => x.MaintenanceId!.Value).Distinct().ToList();
        var maintOrders = maintPlanIds.Count == 0
            ? new Dictionary<int, (int? PartyId, DateTime? DueDate)>()
            : (await db.DeliveryMaintenanceItems.AsNoTracking()
                .Where(x => maintPlanIds.Contains(x.MaintenanceId) && !x.IsVoided)
                .Select(x => new { x.MaintenanceId, x.PartyId, x.DueDate }).ToListAsync())
                .ToDictionary(x => x.MaintenanceId, x => (x.PartyId, x.DueDate));
        var maintPartyIds = maintOrders.Values.Where(x => x.PartyId.HasValue)
            .Select(x => x.PartyId!.Value).Where(id => !parties.ContainsKey(id)).Distinct().ToList();
        if (maintPartyIds.Count > 0)
            foreach (var party in await db.Parties.AsNoTracking()
                         .Where(x => maintPartyIds.Contains(x.PartyId))
                         .Select(x => new { x.PartyId, x.PartyName }).ToListAsync())
                parties[party.PartyId] = party.PartyName;
        string ClientOfPlan(int planId)
        {
            var plan = plans.FirstOrDefault(x => x.PlanId == planId);
            if (plan?.PlanKind == MaintenanceStagePlanService.KindMaintenance
                && plan.MaintenanceId is int maintId
                && maintOrders.TryGetValue(maintId, out var mo))
            {
                var name = mo.PartyId.HasValue && parties.TryGetValue(mo.PartyId.Value, out var n)
                    && !string.IsNullOrWhiteSpace(n) ? n : "عميل";
                return $"صيانة — {name}";
            }
            return plan == null ? "—" : ClientOf(plan.ExecutionOrderId);
        }
        string CodeOfPlan(int planId)
        {
            var plan = plans.FirstOrDefault(x => x.PlanId == planId);
            return plan?.PlanKind == MaintenanceStagePlanService.KindMaintenance
                && plan.MaintenanceId is int maintId
                ? $"صيانة #{maintId}"
                : plan == null ? "—" : $"EXE-{plan.ExecutionOrderId:00000}";
        }
        var planByOrder = plans.Where(x => x.PlanKind != MaintenanceStagePlanService.KindMaintenance)
            .GroupBy(p => p.ExecutionOrderId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.PlanId).First());
        var stagesByPlan = stages.GroupBy(s => s.PlanId)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.SortOrder).ToList());
        var invoiceById = invoices.ToDictionary(i => i.TransactionId);

        var internalNames = await InternalBranchOrderService.DisplayNamesAsync(
            db, invoices.Select(i => i.TransactionId).ToList());
        string ClientOf(int orderId)
        {
            var o = orders.FirstOrDefault(x => x.ExecutionOrderId == orderId);
            if (o == null || !invoiceById.TryGetValue(o.TransactionId, out var inv)) return "—";
            // طلب داخلي باسم فرعه الطالب لا باسم «المصنع».
            if (internalNames.TryGetValue(inv.TransactionId, out var internalName))
                return internalName;
            return parties.TryGetValue(inv.PartyId, out var n) ? n : "—";
        }
        string InvoiceRefOf(int orderId)
        {
            var o = orders.FirstOrDefault(x => x.ExecutionOrderId == orderId);
            if (o == null || !invoiceById.TryGetValue(o.TransactionId, out var inv)) return "—";
            return string.IsNullOrWhiteSpace(inv.ReferenceNumber) ? $"#{inv.TransactionId}" : inv.ReferenceNumber!;
        }
        List<ProductionStage> StagesOf(int orderId)
            => planByOrder.TryGetValue(orderId, out var p) && stagesByPlan.TryGetValue(p.PlanId, out var ss)
                ? ss : new List<ProductionStage>();
        bool OrderComplete(int orderId)
        {
            // مكتمل = كل مراحله منتهية ومعتمدة بالكامل، كلوحة التصنيع.
            var ss = StagesOf(orderId);
            return ss.Count > 0 && ss.All(x => ProductionStageStatusRules.IsFullyApproved(x));
        }
        var maintenancePlanIds = plans
            .Where(x => x.PlanKind == MaintenanceStagePlanService.KindMaintenance)
            .Select(x => x.PlanId).ToHashSet();

        var samples = await LoadSamplesAsync(db, orders.Select(o => o.ExecutionOrderId).ToList(), employees);

        if (CanOperational(user))
        {
            center.ShowDashboard = true;
            center.LatePlans = orders.Count(o => !OrderComplete(o.ExecutionOrderId)
                && (o.DueDate.Date < today || StagesOf(o.ExecutionOrderId).Any(s => StageLate(s, today) && !StageDone(s))));
            // «بانتظار اعتماد» = منتهية واعتماداتها لم تكتمل، إنتاجًا وصيانة.
            center.PendingApprovals = stages.Count(s =>
                ProductionStageStatusRules.IsAwaitingApproval(s, maintenancePlanIds.Contains(s.PlanId)));
            center.DeliveriesThisWeek = orders.Count(o => !OrderComplete(o.ExecutionOrderId)
                && o.DueDate.Date >= today && o.DueDate.Date <= today.AddDays(7));
            center.LateSamples = samples.Count(s => s.Late);
            BuildPremium(center, orders.Select(o => (o.ExecutionOrderId, o.DueDate)).ToList(),
                stages, samples, StagesOf, OrderComplete, ClientOf, today, ClientOfPlan, CodeOfPlan,
                maintenancePlanIds);
        }

        if (CanOperational(user))
        {
            center.Reports.Add(await StageProductivityAsync(db, user, stages, filter, today, maintenancePlanIds));
            center.Reports.Add(await ClientDelaysAsync(db, orders, StagesOf, OrderComplete,
                ClientOf, InvoiceRefOf, filter, today));
            center.Reports.Add(DepartmentLoad(stages, ClientOfPlan, filter, today));
            center.Reports.AddRange(await OperationalDailyWeeklyReportsAsync(db, orders, plans, stages,
                stagesByPlan, maintenancePlanIds, ClientOfPlan, CodeOfPlan,
                planId =>
                {
                    var plan = plans.FirstOrDefault(x => x.PlanId == planId);
                    if (plan?.PlanKind == MaintenanceStagePlanService.KindMaintenance
                        && plan.MaintenanceId is int mid && maintOrders.TryGetValue(mid, out var mo))
                        return mo.DueDate;
                    return plan == null ? null : orders.FirstOrDefault(o => o.ExecutionOrderId == plan.ExecutionOrderId)?.DueDate;
                },
                planId =>
                {
                    var plan = plans.FirstOrDefault(x => x.PlanId == planId);
                    if (plan?.PlanKind == MaintenanceStagePlanService.KindMaintenance
                        && plan.MaintenanceId is int mid && maintOrders.TryGetValue(mid, out var mo))
                        return mo.PartyId;
                    var order = plan == null ? null : orders.FirstOrDefault(o => o.ExecutionOrderId == plan.ExecutionOrderId);
                    return order != null && invoiceById.TryGetValue(order.TransactionId, out var inv) ? inv.PartyId : null;
                },
                planId =>
                {
                    var plan = plans.FirstOrDefault(x => x.PlanId == planId);
                    return plan == null || plan.PlanKind == MaintenanceStagePlanService.KindMaintenance
                        ? "—" : InvoiceRefOf(plan.ExecutionOrderId);
                },
                employees, filter, today));
        }
        if (CanMaintenance(user))
            center.Reports.Add(await MaintenanceReportAsync(db, user, filter, parties, employees, today));
        if (MaterialGates.CanViewStock(user))
            center.Reports.Add(await MaterialsReportAsync(db, user, filter, stages, ClientOf, today));
        if (CanOperational(user))
            center.Reports.Add(SamplesReport(samples, ClientOf, InvoiceRefOf, filter, CanPenaltyDetail(user)));
        if (CanProfitability(user))
            center.Reports.Add(await ProfitabilityReportAsync(db, filter, parties, employees, StagesOf));

        return center;
    }


    // ── اللوحة التنفيذية: مؤشرات ونبض وخريطة عبء وخط أسبوعي وقرارات ──
    // بيانات تشغيلية فقط (حالة ومواعيد) — تُبنى فقط لمن يجتاز CanOperational.
    private void BuildPremium(
        Center center, List<(int Id, DateTime Due)> orders,
        List<ProductionStage> stages, List<SampleRow> samples,
        Func<int, List<ProductionStage>> stagesOf, Func<int, bool> complete,
        Func<int, string> clientOf, DateTime today,
        Func<int, string> clientOfPlan, Func<int, string> codeOfPlan,
        HashSet<int> maintenancePlanIds)
    {
        var ar = new System.Globalization.CultureInfo("ar-EG");
        string Weekday(DateTime d) => d.ToString("dddd", ar);
        var days14 = Enumerable.Range(0, 14).Select(i => today.AddDays(i - 13)).ToList();

        center.Pulse = days14.Select(d => new PulseDay
        {
            Label = d == today ? "اليوم" : Weekday(d),
            Started = stages.Count(s => s.ActualStart?.Date == d),
            Completed = stages.Count(s => s.ActualEnd?.Date == d),
            IsToday = d == today
        }).ToList();

        var lateOrders = orders.Where(o => !complete(o.Id)
            && (o.Due.Date < today || stagesOf(o.Id).Any(s => StageLate(s, today) && !StageDone(s))))
            .OrderBy(o => o.Due).ToList();
        var oldestDelay = lateOrders.Count > 0
            ? Math.Max(0, (today - lateOrders[0].Due.Date).Days) : 0;
        center.LateKpi = new KpiDetail
        {
            Chip = lateOrders.Count > 0 ? $"أقدمها {oldestDelay} يومًا" : "لا تأخير",
            Sub = lateOrders.Count > 0
                ? $"أقدمها: {clientOf(lateOrders[0].Id)} — موعد {D(lateOrders[0].Due)}"
                : "كل الخطط في موعدها",
            Spark = days14.Select(d => (double)stages.Count(s =>
                s.PlannedEnd?.Date == d
                && (!s.ActualEnd.HasValue || s.ActualEnd.Value.Date > d))).ToList()
        };

        var pending = stages.Where(s => ProductionStageStatusRules.IsAwaitingApproval(
            s, maintenancePlanIds.Contains(s.PlanId))).ToList();
        var oldestWait = pending.Where(s => s.ActualEnd.HasValue)
            .Select(s => (today - s.ActualEnd!.Value.Date).Days).DefaultIfEmpty(0).Max();
        center.PendingKpi = new KpiDetail
        {
            Chip = pending.Count > 0 ? $"أقدمها منذ {oldestWait} يوم" : "لا انتظار",
            Sub = pending.Count > 0
                ? string.Join("، ", pending.GroupBy(s => s.StageName)
                    .OrderByDescending(g => g.Count()).Take(2)
                    .Select(g => $"{g.Key} ({g.Count()})"))
                : "لا مراحل بانتظار الاعتماد",
            Spark = days14.Select(d => (double)stages.Count(s =>
                s.ActualEnd?.Date == d && s.QualityStatus != "Approved")).ToList()
        };

        var weekOrders = orders.Where(o => !complete(o.Id)
            && o.Due.Date >= today && o.Due.Date <= today.AddDays(7))
            .OrderBy(o => o.Due).ToList();
        var onTimeWeek = weekOrders.Count(o =>
            !stagesOf(o.Id).Any(s => StageLate(s, today) && !StageDone(s)));
        center.DeliveriesKpi = new KpiDetail
        {
            Chip = weekOrders.Count > 0 ? $"{onTimeWeek} على الموعد" : "لا تسليمات",
            Sub = weekOrders.Count > 0
                ? $"أقرب تسليم: {clientOf(weekOrders[0].Id)} — {Weekday(weekOrders[0].Due)} {D(weekOrders[0].Due)}"
                : "لا تسليمات هذا الأسبوع",
            Spark = days14.Select(d => (double)orders.Count(o => o.Due.Date == d)).ToList()
        };

        var lateSamples = samples.Where(s => s.Late).OrderBy(s => s.DueAt).ToList();
        center.SamplesKpi = new KpiDetail
        {
            Chip = lateSamples.Count > 0 ? "جزاء يقترب" : "في الموعد",
            Sub = lateSamples.Count > 0
                ? $"{clientOf(lateSamples[0].OrderId)} — {lateSamples[0].Status}"
                : "لا عينات متأخرة",
            Spark = days14.Select(d => (double)samples.Count(s =>
                s.DueAt?.Date == d && (s.Late
                    || (s.DecidedAt.HasValue && s.DecidedAt.Value.Date > d)))).ToList()
        };

        // خريطة عبء الأقسام: أعلى تزامن يومي في كل أسبوع، والنسبة إلى أعلى خلية
        var heatRaw = new List<(string Dept, List<int> Counts)>();
        foreach (var g in stages.GroupBy(s => s.StageName))
        {
            var upcoming = g.Where(s => !StageDone(s) && s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                && s.PlannedEnd.Value.Date >= today && s.PlannedStart.Value.Date <= today.AddDays(27)).ToList();
            if (upcoming.Count == 0) continue;
            var counts = new List<int>();
            for (var w = 0; w < 4; w++)
            {
                var max = 0;
                for (var d = today.AddDays(w * 7); d <= today.AddDays(w * 7 + 6); d = d.AddDays(1))
                    max = Math.Max(max, upcoming.Count(s =>
                        s.PlannedStart!.Value.Date <= d && s.PlannedEnd!.Value.Date >= d));
                counts.Add(max);
            }
            heatRaw.Add((g.Key, counts));
        }
        var heatMax = heatRaw.SelectMany(h => h.Counts).DefaultIfEmpty(0).Max();
        center.Heat = heatRaw.OrderByDescending(h => h.Counts.Sum()).Take(5)
            .Select(h => new HeatRow
            {
                Dept = h.Dept, Counts = h.Counts,
                Percents = h.Counts.Select(c => heatMax > 0 ? c * 100 / heatMax : 0).ToList()
            }).ToList();
        var busiestHeat = center.Heat.OrderByDescending(h => h.Percents.DefaultIfEmpty(0).Max()).FirstOrDefault();
        center.HeatBusiest = busiestHeat != null && busiestHeat.Percents.Max() > 0
            ? $"الأعلى: {busiestHeat.Dept}" : "";

        // خط الأسبوع (السبت إلى الجمعة) — مراحل جارية أو قادمة هذا الأسبوع
        var weekStart = today.AddDays(-(((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7));
        var weekEnd = weekStart.AddDays(6);
        center.WeekDays = Enumerable.Range(0, 7).Select(i => Weekday(weekStart.AddDays(i))).ToList();
        center.TodayPct = ((today - weekStart).TotalDays + 0.5) * 100 / 7;
        center.WeekLabel = $"{D(weekStart)} — {D(weekEnd)}";
        var ganttStages = stages
            .Where(s => !StageDone(s) && s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                && s.PlannedStart.Value.Date <= weekEnd && s.PlannedEnd.Value.Date >= weekStart)
            .OrderBy(s => s.PlannedEnd).Take(5)
            .Select(s =>
            {
                var orderId = orders.FirstOrDefault(o => stagesOf(o.Id).Any(x => x.StageId == s.StageId)).Id;
                var isMaint = maintenancePlanIds.Contains(s.PlanId);
                var start = Math.Max(0, (s.PlannedStart!.Value.Date - weekStart).TotalDays);
                var end = Math.Min(7, (s.PlannedEnd!.Value.Date - weekStart).TotalDays + 1);
                var lateDays = s.PlannedEnd.Value.Date < today
                    ? (today - s.PlannedEnd.Value.Date).Days : 0;
                return new GanttRow
                {
                    Stage = s.StageName,
                    Client = isMaint ? clientOfPlan(s.PlanId) : orderId > 0 ? clientOf(orderId) : "—",
                    OrderCode = isMaint ? codeOfPlan(s.PlanId) : orderId > 0 ? $"EXE-{orderId:00000}" : "—",
                    StartPct = start * 100 / 7,
                    WidthPct = Math.Max(4, (end - start) * 100 / 7),
                    Label = lateDays > 0 ? $"{s.StageName} — متأخر {lateDays} يوم"
                        : $"{s.StageName} — تنتهي {Weekday(s.PlannedEnd.Value)}",
                    Tone = lateDays > 0 ? "red" : s.Status == "Started" ? "teal" : "gold",
                    Link = isMaint ? $"/factory/maintenance-plans/{s.PlanId}"
                        : orderId > 0 ? $"/factory/production-plans/{orderId}" : "/factory/stage-follow"
                };
            }).ToList();
        // شريط العينة البنفسجي كما في الصورة — عينة معلقة مستحقة هذا الأسبوع أو متأخرة، إن وُجدت
        var weekSample = samples
            .Where(sm => !sm.DecidedAt.HasValue && sm.DueAt.HasValue
                && (sm.Late || (sm.DueAt.Value.Date >= weekStart && sm.DueAt.Value.Date <= weekEnd)))
            .OrderBy(sm => sm.DueAt).FirstOrDefault();
        if (weekSample != null)
        {
            var sStart = Math.Max(0, ((weekSample.SentAt?.Date ?? weekStart) - weekStart).TotalDays);
            var sEnd = Math.Min(7, (weekSample.DueAt!.Value.Date - weekStart).TotalDays + 1);
            if (sEnd <= sStart) sEnd = Math.Min(7, sStart + 1);
            var sampleRow = new GanttRow
            {
                Stage = "عينة",
                Client = clientOf(weekSample.OrderId),
                OrderCode = $"EXE-{weekSample.OrderId:00000}",
                StartPct = sStart * 100 / 7,
                WidthPct = Math.Max(10, (sEnd - sStart) * 100 / 7),
                Label = $"عينة — {weekSample.Status}",
                Tone = "purple",
                Link = $"/factory/production-plans/{weekSample.OrderId}"
            };
            ganttStages.Insert(Math.Min(2, ganttStages.Count), sampleRow);
            ganttStages = ganttStages.Take(5).ToList();
        }
        center.Gantt = ganttStages;

        // يحتاج قرارًا اليوم — أهم ثلاثة تنبيهات من التقارير
        var decisions = new List<Decision>();
        if (lateOrders.Count > 0)
        {
            var o = lateOrders[0];
            var current = stagesOf(o.Id).FirstOrDefault(s => !ProductionStageStatusRules.IsFullyApproved(s));
            decisions.Add(new Decision
            {
                Title = $"خطة تجاوزت التسليم {Math.Max(0, (today - o.Due.Date).Days)} يومًا",
                Detail = $"{clientOf(o.Id)} — {(current?.StageName ?? "لا خطة بعد")}"
                    + (string.IsNullOrWhiteSpace(current?.WorkerName) ? "" : $"، المسؤول {current!.WorkerName}"),
                Chip = "عاجل", Tone = "red", ReportKey = "delays", Status = "متأخر",
                Link = $"/factory/production-plans/{o.Id}"
            });
        }
        if (lateSamples.Count > 0)
        {
            var sm = lateSamples[0];
            var days = sm.DueAt.HasValue ? (today - sm.DueAt.Value.Date).Days : 0;
            decisions.Add(new Decision
            {
                Title = $"عينة متأخرة {days} يومًا — {sm.Status}",
                Detail = $"{clientOf(sm.OrderId)} — المسؤول {sm.Responsible}، والجزاء يقترب إن لم يُحسم",
                Chip = days >= 2 ? "عاجل" : "غدًا", Tone = days >= 2 ? "red" : "warn",
                ReportKey = "samples", Link = $"/factory/production-plans/{sm.OrderId}"
            });
        }
        if (pending.Count > 0)
        {
            var oldest = pending.OrderBy(s => s.ActualEnd).First();
            decisions.Add(new Decision
            {
                Title = $"{pending.Count} مرحلة بانتظار الاعتماد",
                Detail = $"أقدمها {oldest.StageName} منذ {oldestWait} يوم — الاعتماد يفتح ما بعدها",
                Chip = "اليوم", Tone = "warn", ReportKey = "stages", Status = "بانتظار الاعتماد",
                Link = "/factory/stage-follow"
            });
        }
        if (busiestHeat != null && busiestHeat.Percents.Max() >= 70)
            decisions.Add(new Decision
            {
                Title = $"{busiestHeat.Dept} عند {busiestHeat.Percents.Max()}% من أعلى عبء",
                Detail = "أسابيع مزدحمة قادمة — راجع عبء الأقسام قبل قبول مواعيد جديدة",
                Chip = "أسبوعان", Tone = "teal", ReportKey = "load", Link = "/factory/stage-follow"
            });
        // تجاوز متوقع للتسليم ومراحل بلا تواريخ: إنذار قبل حدوث التأخير،
        // لا «كل الخطط في موعدها» بينما مرحلة تنتهي بعد التسليم.
        var forecast = orders.Where(o => !complete(o.Id)
            && ProductionStageStatusRules.ForecastOverrun(stagesOf(o.Id), o.Due))
            .OrderBy(o => o.Due).ToList();
        if (forecast.Count > 0)
        {
            var o = forecast[0];
            var worst = stagesOf(o.Id).Where(s => !StageDone(s) && s.PlannedEnd.HasValue)
                .OrderByDescending(s => s.PlannedEnd).First();
            decisions.Insert(0, new Decision
            {
                Title = $"تجاوز متوقع للتسليم: {worst.StageName} تنتهي {D(worst.PlannedEnd)} والتسليم {D(o.Due)}",
                Detail = $"{clientOf(o.Id)} — {forecast.Count} خطة بمراحل تنتهي بعد تسليمها",
                Chip = "عاجل", Tone = "red", ReportKey = "delays", Status = "متأخر",
                Link = $"/factory/production-plans/{o.Id}"
            });
        }
        var undated = stages.Count(s => !StageDone(s)
            && (!s.PlannedStart.HasValue || !s.PlannedEnd.HasValue));
        if (undated > 0)
            decisions.Add(new Decision
            {
                Title = $"{undated} مرحلة بلا تواريخ",
                Detail = "مراحل غير منتهية بلا بداية أو نهاية مخطط، فلا تظهر في العبء ولا التأخير",
                Chip = "اليوم", Tone = "warn", ReportKey = "stages", Status = "لم تبدأ",
                Link = "/factory/stage-follow"
            });
        var qualityMissing = stages.Count(s => !StageDone(s)
            && string.IsNullOrWhiteSpace(s.QualityUserName));
        if (qualityMissing > 0)
            decisions.Add(new Decision
            {
                Title = $"{qualityMissing} مرحلة بلا مسؤول جودة",
                Detail = "لا اعتماد جودة ممكنًا لهذه المراحل حتى يُسند مسؤولها",
                Chip = "اليوم", Tone = "warn", ReportKey = "stages", Status = "لم تبدأ",
                Link = "/factory/stage-follow"
            });
        center.Decisions = decisions.Take(3).ToList();
    }

    // ── تقارير يومية وأسبوعية شاملة ─────────────────────────
    // قوائم اليوم حالية دائمًا؛ الفترة تحكم زمن الاعتماد وزمن المرحلة
    // وإنجاز المسؤولين فقط، حتى لا يختفي متأخر أو منتظر اعتماد بتغيير الفترة.
    private async Task<List<Report>> OperationalDailyWeeklyReportsAsync(
        db24804Context db, IEnumerable<dynamic> ordersRaw, IEnumerable<dynamic> plansRaw,
        List<ProductionStage> stages, Dictionary<int, List<ProductionStage>> stagesByPlan,
        HashSet<int> maintenancePlanIds, Func<int, string> clientOfPlan, Func<int, string> codeOfPlan,
        Func<int, DateTime?> dueOfPlan, Func<int, int?> partyOfPlan, Func<int, string> invoiceOfPlan,
        Dictionary<int, string> employees, Filter f, DateTime today)
    {
        var orders = ordersRaw.Select(o => (Id: (int)o.ExecutionOrderId, Due: (DateTime)o.DueDate)).ToList();
        var planOrder = plansRaw.ToDictionary(p => (int)p.PlanId, p => (int)p.ExecutionOrderId);
        var dependencies = (await db.ProductionStageDependencies.AsNoTracking().ToListAsync())
            .GroupBy(d => d.StageId).ToDictionary(g => g.Key, g => g.Select(d => d.DependsOnStageId).ToList());

        // مقعد مهندس التنفيذ بالاسم؛ غيابه يظهر «غير مسند» ولا يوزع على الدور.
        var executionByParty = new Dictionary<int, string>();
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var check = conn.CreateCommand();
                check.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.JobOrderEngineers', N'U') IS NULL THEN 0 ELSE 1 END";
                if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 1)
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT PartyId, ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE ExecutionEmployeeId IS NOT NULL";
                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        var employeeId = reader.GetInt32(1);
                        executionByParty[reader.GetInt32(0)] =
                            employees.TryGetValue(employeeId, out var name) && !string.IsNullOrWhiteSpace(name)
                                ? name : "مهندس تنفيذ مسند";
                    }
                }
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { /* المقاعد غير مهيأة: يظهر غير مسند بدل إسقاط التقارير */ }

        string LinkOf(int planId) => maintenancePlanIds.Contains(planId)
            ? $"/factory/maintenance-plans/{planId}"
            : planOrder.TryGetValue(planId, out var oid) && oid > 0
                ? $"/factory/production-plans/{oid}" : "/factory/stage-follow";
        string ExecutionName(int planId)
            => partyOfPlan(planId) is int party && executionByParty.TryGetValue(party, out var name)
                ? name : "غير مسند";
        bool StageFilter(ProductionStage s, string? responsible = null, string? status = null)
            => Match(s.StageName, f.Dept)
               && Match(responsible ?? s.WorkerName, f.Responsible)
               && (string.IsNullOrWhiteSpace(f.Status) || f.Status == status)
               && SearchMatch(f, clientOfPlan(s.PlanId), codeOfPlan(s.PlanId), invoiceOfPlan(s.PlanId),
                   s.StageName, s.WorkerName, s.QualityUserName, ExecutionName(s.PlanId));
        Report Make(string key, string group, string title, string description, string[] columns,
            IEnumerable<string> statuses, IEnumerable<string>? responsibles = null) => new()
            {
                Key = key, Group = group, Title = title, Description = description,
                Columns = columns.ToList(),
                DeptOptions = stages.Select(s => s.StageName).Distinct().OrderBy(x => x).ToList(),
                ResponsibleOptions = (responsibles ?? stages.Select(s => s.WorkerName)
                        .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!))
                    .Distinct().OrderBy(x => x).ToList(),
                StatusOptions = statuses.Distinct().ToList()
            };
        void Finish(Report report, string indicator, params MiniStat[] stats)
        {
            report.Indicator = indicator;
            report.MiniKind = "stats";
            report.StatLines = stats.ToList();
        }
        static string Days(double? days) => days.HasValue ? days.Value.ToString("0.#") : "—";
        static double? SpanDays(DateTime? from, DateTime? to)
            => from.HasValue && to.HasValue ? Math.Max(0, (to.Value - from.Value).TotalDays) : null;

        var reports = new List<Report>();

        // 1) المراحل المتأخرة
        var late = stages.Where(s => !StageDone(s) && s.PlannedEnd.HasValue && s.PlannedEnd.Value.Date < today)
            .OrderByDescending(s => (today - s.PlannedEnd!.Value.Date).Days).ToList();
        var lateReport = Make("daily-late-stages", "التقرير اليومي", "المراحل المتأخرة",
            "الأوردر والعميل والمرحلة ومسؤولها، وكم يومًا تأخرت، وهل بدأت فعلًا.",
            new[] { "العميل", "الأمر", "الفاتورة", "المرحلة", "المسؤول", "مسؤول الجودة",
                "البداية المخطط", "النهاية المخطط", "بدأت فعلًا", "أيام التأخير", "الحالة" },
            new[] { "بدأت ومتأخرة", "لم تبدأ ومتأخرة" });
        foreach (var s in late)
        {
            var started = ProductionStageStatusRules.StartedRecorded(s.Status, s.ActualStart);
            var status = started ? "بدأت ومتأخرة" : "لم تبدأ ومتأخرة";
            if (!StageFilter(s, status: status)) continue;
            lateReport.Rows.Add(new Row { Link = LinkOf(s.PlanId), Cells = new() {
                clientOfPlan(s.PlanId), codeOfPlan(s.PlanId), invoiceOfPlan(s.PlanId), s.StageName,
                s.WorkerName ?? "غير مسند", s.QualityUserName ?? "غير مسند",
                D(s.PlannedStart), D(s.PlannedEnd), started ? $"نعم — {D(s.ActualStart)}" : "لا",
                (today - s.PlannedEnd!.Value.Date).Days.ToString(), status } });
        }
        Finish(lateReport, lateReport.Rows.Count > 0
                ? $"{lateReport.Rows.Count} مرحلة متأخرة — أقدمها {lateReport.Rows[0].Cells[9]} يومًا"
                : "لا مراحل متأخرة",
            new MiniStat { Label = "متأخرة", Value = lateReport.Rows.Count.ToString(), Tone = "red" },
            new MiniStat { Label = "بدأت فعلًا", Value = lateReport.Rows.Count(r => r.Cells[10].StartsWith("نعم") || r.Cells[10] == "بدأت ومتأخرة").ToString() });
        reports.Add(lateReport);

        // 2) الأوردرات الواقفة بين مرحلتين
        var stoppedReport = Make("daily-stopped", "التقرير اليومي", "الأوردرات الواقفة بين مرحلتين",
            "مرحلة خلصت واعتمدت، واللي بعدها لسه مبدأتش، وواقفة كام يوم ومنتظرة مين.",
            new[] { "العميل", "الأمر", "الفاتورة", "المرحلة المنتهية", "انتهت واعتمدت",
                "المرحلة التالية", "مسؤول التالية", "كان مفروض تبدأ", "أيام الوقوف", "منتظرة مين" },
            new[] { "واقفة", "موعدها لم يحن" });
        foreach (var (planId, planStages) in stagesByPlan)
        {
            var isMaint = maintenancePlanIds.Contains(planId);
            foreach (var next in planStages.OrderBy(s => s.SortOrder).ThenBy(s => s.StageId))
            {
                if (StageDone(next) || ProductionStageStatusRules.StartedRecorded(next.Status, next.ActualStart)) continue;
                if (ProductionStageStatusRules.StartBlockers(next, planStages, dependencies, null, isMaint).Count > 0) continue;
                var previous = planStages.Where(s => s.SortOrder < next.SortOrder
                        && ProductionStageStatusRules.IsFullyApproved(s, isMaint))
                    .OrderByDescending(s => s.SortOrder).FirstOrDefault();
                if (previous == null) continue;
                var approvedAt = new[] { previous.QualityAt, previous.ProductionApprovedAt,
                        previous.FactoryApprovedAt, previous.ExecutionApprovedAt }
                    .Where(d => d.HasValue).Select(d => d!.Value).DefaultIfEmpty(previous.ActualEnd ?? today).Max();
                var waitingDays = Math.Max(0, (today - approvedAt.Date).Days);
                var dueStart = next.PlannedStart?.Date;
                var status = dueStart.HasValue && dueStart.Value > today ? "موعدها لم يحن" : "واقفة";
                if (!StageFilter(next, status: status)) continue;
                stoppedReport.Rows.Add(new Row { Link = LinkOf(planId), Cells = new() {
                    clientOfPlan(planId), codeOfPlan(planId), invoiceOfPlan(planId), previous.StageName,
                    D(approvedAt), next.StageName, next.WorkerName ?? "غير مسند", D(next.PlannedStart),
                    waitingDays.ToString(),
                    string.IsNullOrWhiteSpace(next.WorkerName) ? "إسناد مسؤول للمرحلة التالية" : next.WorkerName! } });
            }
        }
        stoppedReport.Rows = stoppedReport.Rows
            .OrderByDescending(r => int.Parse(r.Cells[8])).ToList();
        Finish(stoppedReport, stoppedReport.Rows.Count > 0
                ? $"{stoppedReport.Rows.Count} أوردر واقف بين مرحلتين"
                : "لا أوردرات واقفة بين مرحلتين",
            new MiniStat { Label = "واقفة", Value = stoppedReport.Rows.Count.ToString(), Tone = "red" },
            new MiniStat { Label = "أطول وقوف", Value = stoppedReport.Rows.Count > 0 ? $"{stoppedReport.Rows[0].Cells[8]} يوم" : "—" });
        reports.Add(stoppedReport);

        // 3) زمن الاعتمادات: كل واحد أخذ قد إيه
        var approvalReport = Make("daily-approval-time", "التقرير اليومي", "زمن الاعتمادات",
            "كل واحد أخذ وقت قد إيه عشان يعمل الاعتماد المطلوب منه، من انتهاء المرحلة حتى اعتماده.",
            new[] { "العميل", "الأمر", "المرحلة", "انتهت", "الجودة", "زمن الجودة (يوم)",
                "مدير الإنتاج", "زمنه (يوم)", "مدير المصنع", "زمنه (يوم)",
                "مهندس التنفيذ", "زمنه (يوم)", "اكتمل الاعتماد", "إجمالي الانتظار (يوم)" },
            new[] { "اكتمل", "لم يكتمل" },
            stages.SelectMany(s => new[] { s.QualityUserName, ExecutionName(s.PlanId) })
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!));
        var approvalStages = stages.Where(s => s.Status == "Done" && InPeriod(s.ActualEnd, f))
            .OrderByDescending(s => s.ActualEnd).ToList();
        foreach (var s in approvalStages)
        {
            var isMaint = maintenancePlanIds.Contains(s.PlanId);
            var complete = ProductionStageStatusRules.IsFullyApproved(s, isMaint);
            var status = complete ? "اكتمل" : "لم يكتمل";
            if (!StageFilter(s, status: status)) continue;
            var completedAt = complete
                ? new[] { s.QualityAt, s.ProductionApprovedAt, s.FactoryApprovedAt, s.ExecutionApprovedAt }
                    .Where(d => d.HasValue).Select(d => d!.Value).DefaultIfEmpty().Max()
                : (DateTime?)null;
            approvalReport.Rows.Add(new Row { Link = LinkOf(s.PlanId), Cells = new() {
                clientOfPlan(s.PlanId), codeOfPlan(s.PlanId), s.StageName, D(s.ActualEnd),
                s.QualityUserName ?? "غير مسند", Days(SpanDays(s.ActualEnd, s.QualityAt)),
                s.ProductionApprovedBy ?? "مدير الإنتاج", Days(SpanDays(s.ActualEnd, s.ProductionApprovedAt)),
                s.FactoryApprovedBy ?? "مدير المصنع", Days(SpanDays(s.ActualEnd, s.FactoryApprovedAt)),
                isMaint ? "لا ينطبق — صيانة" : ExecutionName(s.PlanId),
                isMaint ? "—" : Days(SpanDays(s.ActualEnd, s.ExecutionApprovedAt)),
                D(completedAt), Days(SpanDays(s.ActualEnd, completedAt ?? DateTime.Now)) } });
        }
        double AverageCell(int index)
        {
            var values = approvalReport.Rows.Select(r => double.TryParse(r.Cells[index],
                System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : (double?)null)
                .Where(v => v.HasValue).Select(v => v!.Value).ToList();
            return values.Count > 0 ? values.Average() : 0;
        }
        Finish(approvalReport, approvalReport.Rows.Count > 0
                ? $"متوسط اكتمال الاعتماد {AverageCell(13):0.#} يوم"
                : "لا مراحل منتهية في الفترة",
            new MiniStat { Label = "متوسط الجودة", Value = $"{AverageCell(5):0.#} يوم" },
            new MiniStat { Label = "متوسط مهندس التنفيذ", Value = $"{AverageCell(11):0.#} يوم", Tone = "red" });
        reports.Add(approvalReport);

        // 4) بانتظار الاعتماد: إيه اللي مستني كل يوزر يعتمده ومستني من إمتى
        var awaitingReport = Make("daily-awaiting-approval", "التقرير اليومي", "بانتظار الاعتماد",
            "إيه اللي مستني كل مستخدم يعتمده، ومستني من إمتى.",
            new[] { "العميل", "الأمر", "الفاتورة", "المرحلة", "انتهت", "منتظر اعتماد",
                "المسؤول عن الاعتماد", "منتظر منذ (يوم)", "باقي الاعتمادات" },
            new[] { "الجودة", "مدير الإنتاج", "مدير المصنع", "مهندس التنفيذ" },
            stages.SelectMany(s => new[] { s.QualityUserName, ExecutionName(s.PlanId),
                    "مدير الإنتاج", "مدير المصنع" })
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!));
        foreach (var s in stages.Where(s => ProductionStageStatusRules.IsAwaitingApproval(
                     s, maintenancePlanIds.Contains(s.PlanId))).OrderBy(s => s.ActualEnd))
        {
            var isMaint = maintenancePlanIds.Contains(s.PlanId);
            var missing = new List<(string Role, string Person)>();
            if (s.QualityStatus != "Approved") missing.Add(("الجودة", s.QualityUserName ?? "غير مسند"));
            if (!s.ProductionApprovedAt.HasValue) missing.Add(("مدير الإنتاج", "مدير الإنتاج"));
            if (!s.FactoryApprovedAt.HasValue) missing.Add(("مدير المصنع", "مدير المصنع"));
            if (!isMaint && !s.ExecutionApprovedAt.HasValue)
                missing.Add(("مهندس التنفيذ", ExecutionName(s.PlanId)));
            foreach (var item in missing)
            {
                if (!StageFilter(s, item.Person, item.Role)) continue;
                awaitingReport.Rows.Add(new Row { Link = LinkOf(s.PlanId), Cells = new() {
                    clientOfPlan(s.PlanId), codeOfPlan(s.PlanId), invoiceOfPlan(s.PlanId), s.StageName,
                    D(s.ActualEnd), item.Role, item.Person,
                    Days(SpanDays(s.ActualEnd, DateTime.Now)),
                    string.Join("، ", missing.Select(m => m.Role)) } });
            }
        }
        awaitingReport.Rows = awaitingReport.Rows
            .OrderByDescending(r => double.TryParse(r.Cells[7], out var v) ? v : 0).ToList();
        Finish(awaitingReport, awaitingReport.Rows.Count > 0
                ? $"{awaitingReport.Rows.Count} اعتماد منتظر — أقدمه {awaitingReport.Rows[0].Cells[7]} يوم"
                : "لا اعتمادات منتظرة",
            new MiniStat { Label = "اعتمادات منتظرة", Value = awaitingReport.Rows.Count.ToString(), Tone = "red" },
            new MiniStat { Label = "أقدم انتظار", Value = awaitingReport.Rows.Count > 0 ? $"{awaitingReport.Rows[0].Cells[7]} يوم" : "—" });
        reports.Add(awaitingReport);

        // 5) لم تُسجل بدايتها + غير المسندة
        var unstartedReport = Make("daily-unstarted-unassigned", "التقرير اليومي",
            "المراحل التي لم تُسجَّل بدايتها + غير المسندة",
            "مرحلة جارية من غير بداية فعلية، أو من غير مسؤول مرحلة أو جودة.",
            new[] { "العميل", "الأمر", "الفاتورة", "المرحلة", "المسؤول", "مسؤول الجودة",
                "البداية المخطط", "النهاية المخطط", "المشكلة", "متأخرة البدء (يوم)" },
            new[] { "جارية بلا بداية مسجلة", "بلا مسؤول", "بلا مسؤول جودة", "بلا تواريخ" });
        foreach (var s in stages.Where(s => !StageDone(s)).OrderBy(s => s.PlannedStart))
        {
            var problems = new List<string>();
            if (ProductionStageStatusRules.RunningUnrecorded(s.Status, s.PlannedStart, s.ActualStart, s.ActualEnd))
                problems.Add("جارية بلا بداية مسجلة");
            if (string.IsNullOrWhiteSpace(s.WorkerName)) problems.Add("بلا مسؤول");
            if (string.IsNullOrWhiteSpace(s.QualityUserName)) problems.Add("بلا مسؤول جودة");
            if (!s.PlannedStart.HasValue || !s.PlannedEnd.HasValue) problems.Add("بلا تواريخ");
            if (problems.Count == 0) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && !problems.Contains(f.Status)) continue;
            if (!StageFilter(s)) continue;
            unstartedReport.Rows.Add(new Row { Link = LinkOf(s.PlanId), Cells = new() {
                clientOfPlan(s.PlanId), codeOfPlan(s.PlanId), invoiceOfPlan(s.PlanId), s.StageName,
                s.WorkerName ?? "غير مسند", s.QualityUserName ?? "غير مسند",
                D(s.PlannedStart), D(s.PlannedEnd), string.Join("، ", problems),
                s.PlannedStart.HasValue ? Math.Max(0, (today - s.PlannedStart.Value.Date).Days).ToString() : "—" } });
        }
        Finish(unstartedReport, unstartedReport.Rows.Count > 0
                ? $"{unstartedReport.Rows.Count} مرحلة تحتاج تسجيل بداية أو إسنادًا"
                : "كل المراحل الجارية مسجلة ومسندة",
            new MiniStat { Label = "تحتاج إجراء", Value = unstartedReport.Rows.Count.ToString(), Tone = "red" },
            new MiniStat { Label = "بلا مسؤول", Value = unstartedReport.Rows.Count(r => r.Cells[8].Contains("بلا مسؤول") && !r.Cells[8].Contains("جودة")).ToString() });
        reports.Add(unstartedReport);

        // 6) التسليمات القادمة 7 / 14 / 30
        var deliveriesReport = Make("weekly-deliveries", "التقرير الأسبوعي", "التسليمات القادمة",
            "اللي هيتسلم في 7 و14 و30 يوم، ونسبة إنجازه، وهيلحق ولا لا.",
            new[] { "العميل", "الأمر", "الفاتورة", "موعد التسليم", "باقي (يوم)", "النطاق",
                "نسبة الإنجاز", "مراحل منجزة", "المرحلة الحالية", "مسؤولها", "هيلحق؟", "سبب الخطر" },
            new[] { "خلال 7 أيام", "خلال 14 يومًا", "خلال 30 يومًا", "متأخر التسليم" });
        foreach (var order in orders.OrderBy(o => o.Due))
        {
            var plan = plansRaw.FirstOrDefault(p => (int)p.ExecutionOrderId == order.Id
                && (string)p.PlanKind != MaintenanceStagePlanService.KindMaintenance);
            List<ProductionStage> planStages = new();
            int planIdForOrder = plan == null ? 0 : (int)plan.PlanId;
            if (planIdForOrder > 0 && stagesByPlan.TryGetValue(planIdForOrder, out var foundStages))
                planStages = foundStages;
            if (planStages.Count > 0 && planStages.All(s => ProductionStageStatusRules.IsFullyApproved(s))) continue;
            var remaining = (order.Due.Date - today).Days;
            if (remaining > 30) continue;
            var bucket = remaining < 0 ? "متأخر التسليم" : remaining <= 7 ? "خلال 7 أيام"
                : remaining <= 14 ? "خلال 14 يومًا" : "خلال 30 يومًا";
            var current = planStages.OrderBy(s => s.SortOrder)
                .FirstOrDefault(s => !ProductionStageStatusRules.IsFullyApproved(s));
            var doneCount = planStages.Count(s => ProductionStageStatusRules.IsFullyApproved(s));
            var progress = ProductionStageStatusRules.ProgressPercent(doneCount, planStages.Count);
            var forecastLate = planStages.Any(s => !StageDone(s) && s.PlannedEnd.HasValue
                && s.PlannedEnd.Value.Date > order.Due.Date);
            var lateStage = planStages.Any(s => StageLate(s, today) && !StageDone(s));
            var awaiting = planStages.Any(s => ProductionStageStatusRules.IsAwaitingApproval(s));
            var verdict = remaining < 0 ? "لا — تجاوز التسليم"
                : forecastLate ? "لا — مرحلة تنتهي بعد التسليم"
                : lateStage ? "في خطر — مرحلة متأخرة"
                : awaiting ? "في خطر — اعتماد منتظر"
                : planStages.Count == 0 ? "غير مؤكد — لا خطة" : "نعم — على المسار";
            var reason = remaining < 0 ? $"تجاوز التسليم {Math.Abs(remaining)} يوم"
                : forecastLate ? "نهاية مخطط مرحلة بعد موعد التسليم"
                : lateStage ? "مرحلة تجاوزت نهايتها المخطط"
                : awaiting ? "مرحلة منتهية تنتظر الاعتماد"
                : planStages.Count == 0 ? "لا خطة إنتاج بعد" : "—";
            var probe = current ?? new ProductionStage { PlanId = plan != null ? (int)plan.PlanId : 0, StageName = "لا خطة" };
            if (!StageFilter(probe, current?.WorkerName, bucket)) continue;
            deliveriesReport.Rows.Add(new Row {
                Link = $"/factory/production-plans/{order.Id}", Cells = new() {
                plan != null ? clientOfPlan((int)plan.PlanId) : "—", $"EXE-{order.Id:00000}",
                plan != null ? invoiceOfPlan((int)plan.PlanId) : "—", D(order.Due),
                remaining.ToString(), bucket, $"{progress}%", $"{doneCount} من {planStages.Count}",
                current?.StageName ?? "لا خطة بعد", current?.WorkerName ?? "غير مسند", verdict, reason } });
        }
        Finish(deliveriesReport, deliveriesReport.Rows.Count > 0
                ? $"{deliveriesReport.Rows.Count(r => r.Cells[5] == "خلال 7 أيام")} تسليم خلال 7 أيام"
                : "لا تسليمات خلال 30 يومًا",
            new MiniStat { Label = "خلال 7 أيام", Value = deliveriesReport.Rows.Count(r => r.Cells[5] == "خلال 7 أيام").ToString(), Tone = "red" },
            new MiniStat { Label = "في خطر أو لن يلحق", Value = deliveriesReport.Rows.Count(r => !r.Cells[10].StartsWith("نعم")).ToString() });
        reports.Add(deliveriesReport);

        // 7) زمن كل مرحلة مقابل المخطط
        var stageTimeReport = Make("weekly-stage-time", "التقرير الأسبوعي", "زمن كل مرحلة مقابل المخطط",
            "كل مرحلة خدت كام يوم فعلي مقابل المخطط، عشان نعرف أي مرحلة بتاكل الزمن.",
            new[] { "المرحلة", "مراحل منتهية", "متوسط فعلي (يوم)", "متوسط مخطط (يوم)",
                "فرق المتوسط (يوم)", "أطول فعلي (يوم)", "انتهت متأخرة", "الالتزام بالموعد" },
            new[] { "تتجاوز المخطط", "ضمن المخطط" });
        var finished = stages.Where(s => StageDone(s) && s.ActualStart.HasValue && s.ActualEnd.HasValue
                && InPeriod(s.ActualEnd, f) && Match(s.WorkerName, f.Responsible)
                && SearchMatch(f, s.StageName, s.WorkerName, clientOfPlan(s.PlanId)))
            .ToList();
        foreach (var g in finished.GroupBy(s => s.StageName).OrderBy(g => g.Min(s => s.SortOrder)))
        {
            if (!Match(g.Key, f.Dept)) continue;
            var actual = g.Select(s => (s.ActualEnd!.Value.Date - s.ActualStart!.Value.Date).TotalDays + 1).ToList();
            var planned = g.Select(s => s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                ? (s.PlannedEnd.Value.Date - s.PlannedStart.Value.Date).TotalDays + 1
                : Math.Max(1, s.DurationDays)).ToList();
            var status = actual.Average() > planned.Average() ? "تتجاوز المخطط" : "ضمن المخطط";
            if (!string.IsNullOrWhiteSpace(f.Status) && f.Status != status) continue;
            var lateDone = g.Count(s => s.PlannedEnd.HasValue && s.ActualEnd!.Value.Date > s.PlannedEnd.Value.Date);
            stageTimeReport.Rows.Add(new Row { Link = "/factory/stage-follow", Cells = new() {
                g.Key, g.Count().ToString(), actual.Average().ToString("0.#"),
                planned.Average().ToString("0.#"), (actual.Average() - planned.Average()).ToString("+0.#;-0.#;0"),
                actual.Max().ToString("0.#"), lateDone.ToString(),
                $"{(g.Count() - lateDone) * 100 / g.Count()}%" } });
        }
        stageTimeReport.Rows = stageTimeReport.Rows.OrderByDescending(r =>
            double.TryParse(r.Cells[4], out var v) ? v : 0).ToList();
        Finish(stageTimeReport, stageTimeReport.Rows.Count > 0
                ? $"أكبر تجاوز: {stageTimeReport.Rows[0].Cells[0]} ({stageTimeReport.Rows[0].Cells[4]} يوم)"
                : "لا مراحل منتهية في الفترة",
            new MiniStat { Label = "مراحل مقاسة", Value = finished.Count.ToString() },
            new MiniStat { Label = "تتجاوز المخطط", Value = stageTimeReport.Rows.Count(r =>
                double.TryParse(r.Cells[4], out var v) && v > 0).ToString(), Tone = "red" });
        reports.Add(stageTimeReport);

        // 8) إنجاز المسؤولين
        var responsibleReport = Make("weekly-responsible", "التقرير الأسبوعي", "إنجاز المسؤولين",
            "كل مسؤول قسم خلّص كام مرحلة، وكام واحدة متأخرة في ميعادها وكام متأخرة من الإجمالي.",
            new[] { "المسؤول", "القسم / المرحلة", "خلّص في الفترة", "في ميعادها", "متأخرة",
                "نسبة الالتزام", "جارية الآن", "متأخرة الآن", "إجمالي المسند إليه" },
            new[] { "عنده متأخر الآن", "لا متأخر عنده" });
        var responsibleStages = stages.Where(s => !string.IsNullOrWhiteSpace(s.WorkerName)
                && Match(s.StageName, f.Dept) && Match(s.WorkerName, f.Responsible)
                && SearchMatch(f, s.WorkerName, s.StageName, clientOfPlan(s.PlanId)))
            .ToList();
        foreach (var g in responsibleStages.GroupBy(s => (WorkerName: s.WorkerName!, s.StageName))
                     .OrderBy(g => g.Key.WorkerName).ThenBy(g => g.Min(s => s.SortOrder)))
        {
            var donePeriod = g.Where(s => StageDone(s) && InPeriod(s.ActualEnd, f)).ToList();
            var lateDone = donePeriod.Count(s => s.PlannedEnd.HasValue && s.ActualEnd.HasValue
                && s.ActualEnd.Value.Date > s.PlannedEnd.Value.Date);
            var lateNow = g.Count(s => !StageDone(s) && s.PlannedEnd.HasValue && s.PlannedEnd.Value.Date < today);
            var status = lateNow > 0 ? "عنده متأخر الآن" : "لا متأخر عنده";
            if (!string.IsNullOrWhiteSpace(f.Status) && f.Status != status) continue;
            if (donePeriod.Count == 0 && !g.Any(s => !StageDone(s))) continue;
            responsibleReport.Rows.Add(new Row { Link = "/factory/stage-follow", Cells = new() {
                g.Key.WorkerName, g.Key.StageName, donePeriod.Count.ToString(),
                (donePeriod.Count - lateDone).ToString(), lateDone.ToString(),
                donePeriod.Count > 0 ? $"{(donePeriod.Count - lateDone) * 100 / donePeriod.Count}%" : "—",
                g.Count(s => !StageDone(s) && ProductionStageStatusRules.IsRunning(s, today)).ToString(),
                lateNow.ToString(), g.Count().ToString() } });
        }
        responsibleReport.Rows = responsibleReport.Rows
            .OrderByDescending(r => int.Parse(r.Cells[7]))
            .ThenByDescending(r => int.Parse(r.Cells[2])).ToList();
        Finish(responsibleReport, responsibleReport.Rows.Count > 0
                ? $"{responsibleReport.Rows.Sum(r => int.Parse(r.Cells[2]))} مرحلة أُنجزت في الفترة"
                : "لا إنجاز في الفترة",
            new MiniStat { Label = "أُنجزت", Value = responsibleReport.Rows.Sum(r => int.Parse(r.Cells[2])).ToString() },
            new MiniStat { Label = "متأخرة الآن", Value = responsibleReport.Rows.Sum(r => int.Parse(r.Cells[7])).ToString(), Tone = "red" });
        reports.Add(responsibleReport);

        return reports;
    }

    // ── 1) إنتاجية كل مرحلة ───────────────────────────────────
    private async Task<Report> StageProductivityAsync(
        db24804Context db, ClaimsPrincipal? user, List<ProductionStage> stages, Filter f, DateTime today,
        HashSet<int> maintenancePlanIds)
    {
        // الحد الأقصى المخفي للمرحلة للأدمن وحده (هو من يضبطه ويصله تنبيه
        // التجاوز)؛ لغيره لا يُقرأ أصلًا ولا يظهر عموده في التقرير أو Excel.
        var showMax = In(user, SystemRoles.Admin);
        var maxDays = showMax ? await StageMaxDaysAsync(db) : new Dictionary<string, int?>();
        var scoped = stages
            .Where(s => InPeriod(s.ActualEnd ?? s.PlannedEnd, f)
                        || (s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                            && s.PlannedStart.Value.Date <= f.To.Date && s.PlannedEnd.Value.Date >= f.From.Date)
                        // بانتظار الاعتماد قائمة حالية: تظهر دائمًا مهما كانت الفترة
                        || (f.Status == "بانتظار الاعتماد"
                            && ProductionStageStatusRules.IsAwaitingApproval(s, maintenancePlanIds.Contains(s.PlanId))))
            .Where(s => Match(s.StageName, f.Dept) && Match(s.WorkerName, f.Responsible))
            .Where(s => string.IsNullOrWhiteSpace(f.Status)
                        || StageStatusName(s, maintenancePlanIds.Contains(s.PlanId)) == f.Status
                        || (f.Status == "متأخرة" && StageLate(s, today)))
            .ToList();

        var report = new Report
        {
            Key = "stages", Title = "إنتاجية كل مرحلة",
            Description = showMax
                ? "خطط منتهية ومتأخرة، ومتوسط أيام المرحلة مقابل حدها الأقصى."
                : "خطط منتهية ومتأخرة، ومتوسط أيام كل مرحلة والتزامها بالموعد.",
            Columns = showMax
                ? new() { "المرحلة", "الكل", "منتهية", "متأخرة", "قيد التشغيل",
                    "متوسط الأيام الفعلي", "متوسط المخطط", "الحد الأقصى", "الالتزام بالموعد" }
                : new() { "المرحلة", "الكل", "منتهية", "متأخرة", "قيد التشغيل",
                    "متوسط الأيام الفعلي", "متوسط المخطط", "الالتزام بالموعد" },
            DeptOptions = stages.Select(s => s.StageName).Distinct().OrderBy(x => x).ToList(),
            ResponsibleOptions = stages.Select(s => s.WorkerName).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!).Distinct().OrderBy(x => x).ToList(),
            StatusOptions = new() { "لم تبدأ", "قيد التشغيل", "بانتظار الاعتماد", "منتهية معتمدة", "متأخرة" }
        };

        foreach (var g in scoped.GroupBy(s => s.StageName)
                     .OrderBy(g => g.Min(s => s.SortOrder)))
        {
            var done = g.Where(StageDone).ToList();
            var actualDays = done
                .Select(s => s.ActualStart.HasValue && s.ActualEnd.HasValue
                    ? (s.ActualEnd.Value.Date - s.ActualStart.Value.Date).TotalDays + 1
                    : (double)s.DurationDays)
                .Where(d => d > 0).ToList();
            var onTime = done.Count(s => !s.PlannedEnd.HasValue || !s.ActualEnd.HasValue
                                         || s.ActualEnd.Value.Date <= s.PlannedEnd.Value.Date);
            var cells = new List<string>
            {
                g.Key, g.Count().ToString(), done.Count.ToString(),
                g.Count(s => StageLate(s, today)).ToString(),
                g.Count(s => s.Status == "Started").ToString(),
                actualDays.Count > 0 ? actualDays.Average().ToString("0.0") : "—",
                g.Average(s => s.DurationDays).ToString("0.0")
            };
            if (showMax)
                cells.Add(maxDays.TryGetValue(g.Key, out var mx) && mx.HasValue ? mx.Value.ToString() : "—");
            cells.Add(done.Count > 0 ? $"{onTime * 100 / done.Count}%" : "—");
            report.Rows.Add(new Row { Link = "/factory/stage-follow", Cells = cells });
        }
        var worst = report.Rows.OrderByDescending(r => int.Parse(r.Cells[3])).FirstOrDefault();
        report.Indicator = worst != null && int.Parse(worst.Cells[3]) > 0
            ? $"الأكثر تأخيرًا: {worst.Cells[0]} ({worst.Cells[3]})"
            : "لا مراحل متأخرة في الفترة";
        report.MiniKind = "bars";
        report.Bars = report.Rows.Take(7).Select(r => new MiniBar
        {
            Label = r.Cells[0],
            Value = double.TryParse(r.Cells[5], System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var avg) ? avg : 0,
            Display = r.Cells[5] == "—" ? r.Cells[0] : $"{r.Cells[0]} {r.Cells[5]} يوم",
            Tone = int.Parse(r.Cells[3]) > 0 ? "red" : "teal"
        }).ToList();
        return report;
    }

    private static async Task<Dictionary<string, int?>> StageMaxDaysAsync(db24804Context db)
    {
        var result = new Dictionary<string, int?>();
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var check = conn.CreateCommand();
                check.CommandText = "SELECT COL_LENGTH('dbo.ProductionStageNames','StandardDays')";
                if (await check.ExecuteScalarAsync() is null or DBNull) return result;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Name, StandardDays FROM dbo.ProductionStageNames";
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    result[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetInt32(1);
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { /* جدول أسماء المراحل غير مهيأ — التقرير يعمل بلا حد أقصى */ }
        return result;
    }

    // ── 2) تأخير العملاء ──────────────────────────────────────
    private async Task<Report> ClientDelaysAsync(
        db24804Context db,
        IEnumerable<dynamic> ordersRaw,
        Func<int, List<ProductionStage>> stagesOf,
        Func<int, bool> complete,
        Func<int, string> clientOf,
        Func<int, string> invoiceRefOf,
        Filter f, DateTime today)
    {
        var orders = ordersRaw.Select(o => (Id: (int)o.ExecutionOrderId, Due: (DateTime)o.DueDate)).ToList();
        var stageIds = orders.SelectMany(o => stagesOf(o.Id)).Select(s => s.StageId).ToList();
        var excuses = await db.ProductionExcuses.AsNoTracking()
            .Where(e => stageIds.Contains(e.StageId))
            .OrderByDescending(e => e.RequestedAt)
            .Select(e => new { e.StageId, e.Note })
            .ToListAsync();
        var dateRequests = await db.ProductionStageDateRequests.AsNoTracking()
            .Where(r => stageIds.Contains(r.StageId))
            .OrderByDescending(r => r.RequestedAt)
            .Select(r => new { r.StageId, r.Reason })
            .ToListAsync();

        var report = new Report
        {
            Key = "delays", Title = "تأخير العملاء",
            Description = "خطط تجاوزت موعد التسليم بسبب كل تأخير ومسؤوله.",
            Columns = new() { "العميل", "أمر التنفيذ", "الفاتورة", "موعد التسليم",
                "أيام التأخير", "المرحلة الحالية", "المسؤول", "سبب التأخير", "الحالة" },
            StatusOptions = new() { "متأخر", "يستحق خلال أسبوع", "في الموعد" }
        };

        var rows = new List<(int Delay, Row Row)>();
        foreach (var o in orders)
        {
            if (complete(o.Id)) continue;
            var ss = stagesOf(o.Id);
            var current = ss.FirstOrDefault(s => !ProductionStageStatusRules.IsFullyApproved(s));
            var delay = (today - o.Due.Date).Days;
            var status = delay > 0 ? "متأخر" : o.Due.Date <= today.AddDays(7) ? "يستحق خلال أسبوع" : "في الموعد";
            // المتأخر يظهر دائمًا، والمستحق خلال أسبوع عند طلبه صراحة (مؤشر اللوحة)
            if (!InPeriod(o.Due, f) && status != "متأخر"
                && !(status == "يستحق خلال أسبوع" && f.Status == "يستحق خلال أسبوع")) continue;
            if (!Match(current?.StageName, f.Dept) || !Match(current?.WorkerName, f.Responsible)) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && status != f.Status) continue;
            var client = clientOf(o.Id);
            if (!SearchMatch(f, client, invoiceRefOf(o.Id), $"EXE-{o.Id:00000}")) continue;
            var reason = current == null ? "لا خطة بعد"
                : excuses.FirstOrDefault(e => e.StageId == current.StageId)?.Note
                  ?? dateRequests.FirstOrDefault(r => r.StageId == current.StageId)?.Reason
                  ?? current.Note ?? "—";
            rows.Add((delay, new Row
            {
                Link = $"/factory/production-plans/{o.Id}",
                Cells = new()
                {
                    client, $"EXE-{o.Id:00000}", invoiceRefOf(o.Id), D(o.Due),
                    delay > 0 ? delay.ToString() : "0",
                    current?.StageName ?? "لا خطة بعد",
                    current?.WorkerName ?? "—", reason, status
                }
            }));
            if (current?.StageName != null && !report.DeptOptions.Contains(current.StageName))
                report.DeptOptions.Add(current.StageName);
            if (!string.IsNullOrWhiteSpace(current?.WorkerName)
                && !report.ResponsibleOptions.Contains(current.WorkerName!))
                report.ResponsibleOptions.Add(current.WorkerName!);
        }
        report.Rows = rows.OrderByDescending(r => r.Delay).Select(r => r.Row).ToList();
        report.DeptOptions.Sort(); report.ResponsibleOptions.Sort();
        var late = report.Rows.Count(r => r.Cells[8] == "متأخر");
        var oldest = report.Rows.Select(r => int.Parse(r.Cells[4])).DefaultIfEmpty(0).Max();
        report.Indicator = late > 0 ? $"{late} خطط متأخرة — أقدمها {oldest} يومًا" : "لا تأخير عن التسليم";
        report.MiniKind = "stats";
        var lateRows = report.Rows.Where(r => r.Cells[8] == "متأخر").ToList();
        report.StatLines = new()
        {
            new() { Label = "أقدم خطة متأخرة", Value = late > 0 ? $"{oldest} يومًا" : "—",
                Tone = late > 0 ? "red" : "" },
            new() { Label = "متوسط التأخير", Value = lateRows.Count > 0
                ? $"{lateRows.Average(r => int.Parse(r.Cells[4])):0} أيام" : "—" }
        };
        return report;
    }

    // ── 3) عبء الأقسام ────────────────────────────────────────
    private Report DepartmentLoad(
        List<ProductionStage> stages,
        Func<int, string> clientOfPlan,
        Filter f, DateTime today)
    {

        var report = new Report
        {
            Key = "load", Title = "عبء الأقسام",
            Description = "خطة كل قسم عبر العملاء، والازدحام القادم في الأسابيع التالية.",
            Columns = new() { "القسم / المرحلة", "جارية الآن", "تبدأ خلال أسبوع",
                "تبدأ خلال 4 أسابيع", "أعلى ازدحام يومي", "عملاء", "متأخرة", "مسؤولون" },
            DeptOptions = stages.Select(s => s.StageName).Distinct().OrderBy(x => x).ToList(),
            ResponsibleOptions = stages.Select(s => s.WorkerName).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!).Distinct().OrderBy(x => x).ToList(),
            StatusOptions = new() { "مزدحم", "متأخرة فيه مراحل", "هادئ" }
        };

        foreach (var g in stages.GroupBy(s => s.StageName).OrderBy(g => g.Min(s => s.SortOrder)))
        {
            if (!Match(g.Key, f.Dept)) continue;
            var scoped = g.Where(s => Match(s.WorkerName, f.Responsible)).ToList();
            if (scoped.Count == 0) continue;
            var upcoming = scoped.Where(s => !StageDone(s) && s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                && s.PlannedEnd.Value.Date >= today && s.PlannedStart.Value.Date <= today.AddDays(28)).ToList();
            var congestion = 0;
            for (var d = today; d <= today.AddDays(28); d = d.AddDays(1))
                congestion = Math.Max(congestion, upcoming.Count(s =>
                    s.PlannedStart!.Value.Date <= d && s.PlannedEnd!.Value.Date >= d));
            var late = scoped.Count(s => StageLate(s, today) && !StageDone(s));
            var status = congestion >= 4 ? "مزدحم" : late > 0 ? "متأخرة فيه مراحل" : "هادئ";
            if (!string.IsNullOrWhiteSpace(f.Status) && status != f.Status) continue;
            var clients = upcoming.Select(s => clientOfPlan(s.PlanId))
                .Distinct().Count();
            report.Rows.Add(new Row
            {
                Link = "/factory/stage-follow",
                Cells = new()
                {
                    g.Key,
                    scoped.Count(s => s.Status == "Started").ToString(),
                    upcoming.Count(s => s.PlannedStart!.Value.Date <= today.AddDays(7)).ToString(),
                    upcoming.Count.ToString(),
                    congestion.ToString(), clients.ToString(), late.ToString(),
                    scoped.Select(s => s.WorkerName).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Count().ToString()
                }
            });
        }
        var busiest = report.Rows.OrderByDescending(r => int.Parse(r.Cells[4])).FirstOrDefault();
        report.Indicator = busiest != null && int.Parse(busiest.Cells[4]) > 0
            ? $"{busiest.Cells[0]} الأعلى عبئًا ({busiest.Cells[4]} في يوم واحد)"
            : "لا عبء قادم مرصود";
        report.MiniKind = "stack";
        var loadTotal = report.Rows.Sum(r => int.Parse(r.Cells[4]));
        var tones = new[] { "red", "orange", "gold", "teal" };
        report.Segments = report.Rows.OrderByDescending(r => int.Parse(r.Cells[4])).Take(4)
            .Select((r, i) => new MiniSegment
            {
                Label = r.Cells[0], Tone = tones[i],
                Percent = loadTotal > 0 ? int.Parse(r.Cells[4]) * 100.0 / loadTotal : 0
            }).Where(x => x.Percent > 0).ToList();
        return report;
    }

    // ── 4) الصيانة والجزاءات ──────────────────────────────────
    private async Task<Report> MaintenanceReportAsync(
        db24804Context db, ClaimsPrincipal? user, Filter f,
        Dictionary<int, string> parties, Dictionary<int, string> employees, DateTime today)
    {
        var canCost = CanMaintenanceCost(user);
        var canPenalty = CanPenaltyDetail(user);
        var items = await db.DeliveryMaintenanceItems.AsNoTracking()
            .Where(m => !m.IsVoided && m.CreatedAt >= f.From.Date && m.CreatedAt < f.To.Date.AddDays(1))
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();
        var ids = items.Select(m => m.MaintenanceId).ToList();

        // بنود التكلفة لا تُستعلم أصلًا إلا لأصحابها
        var costByItem = new Dictionary<int, decimal>();
        if (canCost && ids.Count > 0)
            costByItem = (await db.MaintenanceCostLines.AsNoTracking()
                    .Where(l => ids.Contains(l.MaintenanceId))
                    .GroupBy(l => l.MaintenanceId)
                    .Select(g => new { g.Key, Sum = g.Sum(l => l.Amount) })
                    .ToListAsync())
                .ToDictionary(x => x.Key, x => x.Sum);

        // الجزاءات لا تُستعلم إلا لأصحاب تفاصيلها
        var penaltyById = new Dictionary<int, EmployeePenalty>();
        if (canPenalty)
        {
            var penaltyIds = items.Where(m => m.PenaltyId.HasValue).Select(m => m.PenaltyId!.Value).Distinct().ToList();
            if (penaltyIds.Count > 0)
                penaltyById = await db.EmployeePenalties.AsNoTracking()
                    .Where(p => penaltyIds.Contains(p.Id))
                    .ToDictionaryAsync(p => p.Id);
        }

        var txIds = items.Select(m => m.TransactionId).Distinct().ToList();
        var tx = await db.Transactions.AsNoTracking()
            .Where(t => txIds.Contains(t.TransactionId))
            .Select(t => new { t.TransactionId, t.PartyId, t.ReferenceNumber })
            .ToDictionaryAsync(t => t.TransactionId);
        foreach (var pid in tx.Values.Select(t => t.PartyId)
                     .Union(items.Where(m => m.PartyId.HasValue).Select(m => m.PartyId!.Value))
                     .Where(pid => !parties.ContainsKey(pid)).ToList())
        {
            var name = await db.Parties.AsNoTracking().Where(x => x.PartyId == pid)
                .Select(x => x.PartyName).FirstOrDefaultAsync();
            if (name != null) parties[pid] = name;
        }
        var productIds = items.Where(m => m.ProductId.HasValue).Select(m => m.ProductId!.Value).Distinct().ToList();
        var products = productIds.Count == 0 ? new Dictionary<int, string>()
            : await db.Products.AsNoTracking().Where(p => productIds.Contains(p.ProductId))
                .Select(p => new { p.ProductId, p.ProductName })
                .ToDictionaryAsync(p => p.ProductId, p => p.ProductName);

        string NameOf(int? employeeId)
            => employeeId.HasValue && employees.TryGetValue(employeeId.Value, out var n) ? n : "—";

        // تقدم مراحل خطة الصيانة (تشغيلي فقط، بلا تكلفة)
        var stageProgress = new Dictionary<int, string>();
        try
        {
            var maintPlans = await db.ProductionPlans.AsNoTracking()
                .Where(p => p.PlanKind == MaintenanceStagePlanService.KindMaintenance
                    && p.MaintenanceId != null && ids.Contains(p.MaintenanceId.Value))
                .Select(p => new { p.PlanId, MaintenanceId = p.MaintenanceId!.Value }).ToListAsync();
            if (maintPlans.Count > 0)
            {
                var planIds = maintPlans.Select(p => p.PlanId).ToList();
                var planStages = await db.ProductionStages.AsNoTracking()
                    .Where(s => planIds.Contains(s.PlanId)).ToListAsync();
                foreach (var mp in maintPlans)
                {
                    var ss = planStages.Where(s => s.PlanId == mp.PlanId).ToList();
                    stageProgress[mp.MaintenanceId] =
                        $"{ProductionStageStatusRules.CompletedCount(ss, isMaintenance: true)} من {ss.Count} منتهية معتمدة";
                }
            }
        }
        catch { /* قبل سكربت خطة الصيانة */ }

        var report = new Report
        {
            Key = "maintenance", Title = "الصيانة والجزاءات", Restricted = true,
            Description = "تكلفة صيانة الشركة شهريًا، وأكثر المتسببين وأسباب الخطأ.",
            Columns = new() { "أمر الصيانة", "العميل", "الفاتورة", "المنتج", "المصدر",
                "متحمّل التكلفة", "الحالة", "مراحل الخطة", "الموعد", "التكلفة", "المتسبب", "الجزاء", "حالة الجزاء" },
            DeptOptions = items.Select(m => DeliveryDispositions.NameOf(m.ReasonClass)).Distinct().OrderBy(x => x).ToList(),
            StatusOptions = DeliveryMaintenanceStatuses.All.Values.ToList()
        };
        if (canPenalty)
            report.ResponsibleOptions = items.Select(m => NameOf(m.ResponsibleEmployeeId))
                .Where(x => x != "—").Distinct().OrderBy(x => x).ToList();

        foreach (var m in items)
        {
            var client = m.PartyId.HasValue && parties.TryGetValue(m.PartyId.Value, out var pn) ? pn
                : tx.TryGetValue(m.TransactionId, out var t) && parties.TryGetValue(t.PartyId, out var pn2) ? pn2 : "—";
            var statusName = DeliveryMaintenanceStatuses.NameOf(m.Status);
            if (!Match(DeliveryDispositions.NameOf(m.ReasonClass), f.Dept)) continue;
            if (canPenalty && !Match(NameOf(m.ResponsibleEmployeeId), f.Responsible)) continue;
            if (!string.IsNullOrWhiteSpace(f.Responsible) && !canPenalty) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && statusName != f.Status) continue;
            if (!SearchMatch(f, client, m.MaintenanceId.ToString())) continue;

            var cost = costByItem.TryGetValue(m.MaintenanceId, out var c) ? c : m.RepairCost;
            EmployeePenalty? penalty = null;
            if (canPenalty && m.PenaltyId.HasValue) penaltyById.TryGetValue(m.PenaltyId.Value, out penalty);
            report.Rows.Add(new Row
            {
                Link = "/delivery-maintenance",
                Cells = new()
                {
                    $"#{m.MaintenanceId}", client,
                    tx.TryGetValue(m.TransactionId, out var tt)
                        ? (string.IsNullOrWhiteSpace(tt.ReferenceNumber) ? $"#{tt.TransactionId}" : tt.ReferenceNumber!)
                        : "—",
                    m.ProductId.HasValue && products.TryGetValue(m.ProductId.Value, out var pr) ? pr : "—",
                    MaintenanceVocab.NameOf(MaintenanceVocab.Sources, m.Source),
                    string.IsNullOrWhiteSpace(m.CostBearer) ? "لم يُحدد"
                        : MaintenanceVocab.NameOf(MaintenanceVocab.Bearers, m.CostBearer),
                    statusName, stageProgress.TryGetValue(m.MaintenanceId, out var sp) ? sp : "لا خطة مراحل", D(m.DueDate),
                    canCost ? M(cost) : "محجوبة",
                    canPenalty ? NameOf(m.ResponsibleEmployeeId) : "محجوب",
                    canPenalty
                        ? m.PenaltyDecision == MaintenanceVocab.PenaltyDecidedWaived ? "إعفاء"
                          : penalty == null ? "لم يُحسم"
                          : penalty.PenaltyType == "Days" ? $"{penalty.DaysCount:0.##} يوم"
                          : M(penalty.ComputedAmount ?? penalty.FixedAmount)
                        : "محجوب",
                    canPenalty ? penalty?.Status ?? (m.PenaltyDecision ?? "—") : "محجوبة"
                }
            });
        }

        if (canCost)
        {
            var company = items.Where(m => m.CostBearer == MaintenanceVocab.BearerCompany).ToList();
            var total = company.Sum(m => costByItem.TryGetValue(m.MaintenanceId, out var c) ? c : m.RepairCost ?? 0m);
            var topCauser = canPenalty
                ? company.Where(m => m.ResponsibleEmployeeId.HasValue)
                    .GroupBy(m => NameOf(m.ResponsibleEmployeeId))
                    .OrderByDescending(g => g.Count()).FirstOrDefault()
                : null;
            report.Indicator = $"على الشركة: {company.Count} أوامر بتكلفة {M(total)} ج.م"
                + (topCauser != null ? $" — الأكثر تسببًا: {topCauser.Key} ({topCauser.Count()})" : "");
        }
        else
        {
            var open = items.Count(m => DeliveryMaintenanceStatuses.IsInLoop(m.Status));
            report.Indicator = $"{items.Count} أوامر في الفترة — {open} مفتوحة (التكلفة محجوبة)";
        }
        report.MiniKind = "stats";
        var awaitingPenalty = items.Count(m => m.CostBearer == MaintenanceVocab.BearerCompany
            && m.PenaltyDecision == null && !m.PenaltyId.HasValue);
        report.StatLines = new()
        {
            new() { Label = "أوامر على الشركة هذا الشهر",
                Value = items.Count(m => m.CostBearer == MaintenanceVocab.BearerCompany).ToString() },
            canPenalty
                ? new() { Label = "بانتظار حسم جزاء", Tone = awaitingPenalty > 0 ? "red" : "",
                    Value = awaitingPenalty.ToString() }
                : new() { Label = "أوامر مفتوحة",
                    Value = items.Count(m => DeliveryMaintenanceStatuses.IsInLoop(m.Status)).ToString() }
        };
        return report;
    }

    // ── 5) خامات المصنع (محجوبة عن المعرض بالكامل) ───────────
    private async Task<Report> MaterialsReportAsync(
        db24804Context db, ClaimsPrincipal? user, Filter f,
        List<ProductionStage> stages,
        Func<int, string> clientOf, DateTime today)
    {
        var canPrices = MaterialGates.CanSeeMovementPrices(user);
        var stageById = stages.ToDictionary(s => s.StageId);
        var meetingOrder = await db.ProductionPlanMeetings.AsNoTracking()
            .Select(m => new { m.MeetingId, m.ExecutionOrderId })
            .ToDictionaryAsync(m => m.MeetingId, m => m.ExecutionOrderId);

        var expected = await db.ProductionPlanMaterialRequests.AsNoTracking()
            .Where(r => r.CreatedAt >= f.From.Date && r.CreatedAt < f.To.Date.AddDays(1))
            .ToListAsync();
        var expectedIds = expected.Select(r => r.RequestId).ToList();
        var issues = expectedIds.Count == 0 ? new List<ProductionMaterialIssue>()
            : await db.ProductionMaterialIssues.AsNoTracking()
                .Where(i => i.ExpectedRequestId.HasValue && expectedIds.Contains(i.ExpectedRequestId.Value))
                .ToListAsync();
        var issueIds = issues.Select(i => i.IssueId).ToList();
        var returns = issueIds.Count == 0 ? new List<MaterialIssueReturn>()
            : await db.MaterialIssueReturns.AsNoTracking()
                .Where(r => issueIds.Contains(r.IssueId)).ToListAsync();
        var returnedByIssue = returns.GroupBy(r => r.IssueId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));
        var issuedByExpected = issues.GroupBy(i => i.ExpectedRequestId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity
                - (returnedByIssue.TryGetValue(i.IssueId, out var rq) ? rq : 0m)));

        var materials = await db.Materials.AsNoTracking()
            .Select(m => new { m.MaterialId, m.Name, m.Unit, m.MinLevel })
            .ToDictionaryAsync(m => m.MaterialId);
        var stock = (await db.MaterialStockLevels.AsNoTracking()
                .GroupBy(s => s.MaterialId)
                .Select(g => new { g.Key, Qty = g.Sum(s => s.Quantity) })
                .ToListAsync())
            .ToDictionary(x => x.Key, x => x.Qty);

        // الأسعار لا تُستعلم إلا لأصحابها
        var lastPrice = new Dictionary<int, decimal>();
        if (canPrices)
        {
            var movements = await db.MaterialStockMovements.AsNoTracking()
                .Where(mv => mv.UnitPrice.HasValue)
                .OrderByDescending(mv => mv.MovementDate)
                .Select(mv => new { mv.MaterialId, mv.UnitPrice })
                .ToListAsync();
            foreach (var mv in movements)
                if (!lastPrice.ContainsKey(mv.MaterialId)) lastPrice[mv.MaterialId] = mv.UnitPrice!.Value;
        }

        var report = new Report
        {
            Key = "materials", Title = "خامات المصنع", Restricted = true,
            Description = "متوقع مقابل مصروف مقابل متبقٍ لكل خطة وقسم، ومخزون الخامات.",
            Columns = new() { "النوع", "العميل / الخطة", "القسم / المرحلة", "الخامة",
                "متوقع", "مصروف", "متبقٍ", "الوحدة", "المخزون الحالي", "آخر سعر", "قيمة المخزون", "الحالة" },
            DeptOptions = stages.Select(s => s.StageName).Distinct().OrderBy(x => x).ToList(),
            ResponsibleOptions = expected.Select(r => r.OwnerName)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList(),
            StatusOptions = new() { "متبقٍ صرفه", "اكتمل الصرف", "مخزون منخفض" }
        };

        decimal totalExpected = 0, totalRemaining = 0, totalIssued = 0;
        foreach (var r in expected.OrderByDescending(r => r.CreatedAt))
        {
            var stageName = r.StageId.HasValue && stageById.TryGetValue(r.StageId.Value, out var st)
                ? st.StageName : "—";
            var issued = issuedByExpected.TryGetValue(r.RequestId, out var iq) ? iq : 0m;
            var remaining = Math.Max(0m, r.Quantity - issued);
            var status = remaining > 0 ? "متبقٍ صرفه" : "اكتمل الصرف";
            if (!Match(stageName, f.Dept) || !Match(r.OwnerName, f.Responsible)) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && status != f.Status) continue;
            var orderId = meetingOrder.TryGetValue(r.MeetingId, out var oid) ? oid : 0;
            var client = orderId > 0 ? clientOf(orderId) : "—";
            if (!SearchMatch(f, client, r.MaterialName)) continue;
            totalExpected += r.Quantity; totalRemaining += remaining; totalIssued += issued;
            var stockQty = r.MaterialId.HasValue && stock.TryGetValue(r.MaterialId.Value, out var sq) ? sq : (decimal?)null;
            var price = canPrices && r.MaterialId.HasValue && lastPrice.TryGetValue(r.MaterialId.Value, out var lp) ? lp : (decimal?)null;
            report.Rows.Add(new Row
            {
                Link = orderId > 0 ? $"/factory/production-plans/{orderId}" : "/factory/material-issues",
                Cells = new()
                {
                    "خطة", client, stageName, r.MaterialName,
                    Q(r.Quantity), Q(issued), Q(remaining), r.Unit ?? "—",
                    stockQty.HasValue ? Q(stockQty.Value) : "—",
                    canPrices ? M(price) : "محجوب",
                    canPrices && price.HasValue && stockQty.HasValue ? M(price.Value * stockQty.Value) : "محجوبة",
                    status
                }
            });
        }

        // صفوف المخزون الحالي (وما دون الحد الأدنى)
        foreach (var kv in stock.OrderBy(kv => materials.TryGetValue(kv.Key, out var mm) ? mm.Name : ""))
        {
            if (!materials.TryGetValue(kv.Key, out var mat)) continue;
            var low = mat.MinLevel.HasValue && kv.Value < mat.MinLevel.Value;
            var status = low ? "مخزون منخفض" : "متوفر";
            if (!string.IsNullOrWhiteSpace(f.Status) && status != f.Status) continue;
            if (!string.IsNullOrWhiteSpace(f.Dept) || !string.IsNullOrWhiteSpace(f.Responsible)) continue;
            if (!SearchMatch(f, mat.Name)) continue;
            var price = canPrices && lastPrice.TryGetValue(kv.Key, out var lp) ? lp : (decimal?)null;
            report.Rows.Add(new Row
            {
                Link = "/factory/material-stock",
                Cells = new()
                {
                    "مخزون", "—", "—", mat.Name, "—", "—", "—", mat.Unit,
                    Q(kv.Value), canPrices ? M(price) : "محجوب",
                    canPrices && price.HasValue ? M(price.Value * kv.Value) : "محجوبة",
                    status
                }
            });
        }

        report.Indicator = totalExpected > 0
            ? $"المتبقي من المتوقع: {totalRemaining * 100 / totalExpected:0}%"
            : "لا خامات متوقعة في الفترة";
        report.MiniKind = "stack";
        var lowStock = stock.Count(kv => materials.TryGetValue(kv.Key, out var mm)
            && mm.MinLevel.HasValue && kv.Value < mm.MinLevel.Value);
        if (totalExpected > 0)
            report.Segments = new()
            {
                new() { Label = $"مصروف {totalIssued * 100 / totalExpected:0}%",
                    Percent = (double)(totalIssued * 100 / totalExpected) * (lowStock > 0 ? 0.88 : 1), Tone = "teal" },
                new() { Label = "متبقٍ",
                    Percent = (double)(totalRemaining * 100 / totalExpected) * (lowStock > 0 ? 0.88 : 1), Tone = "gold" },
                new() { Label = $"منخفض {lowStock}", Percent = lowStock > 0 ? 12 : 0, Tone = "orange" }
            };
        report.StatLines = new()
        {
            new() { Label = "خامات دون الحد الأدنى", Value = lowStock.ToString(),
                Tone = lowStock > 0 ? "red" : "" }
        };
        return report;
    }

    // ── 6) العينات ────────────────────────────────────────────
    private sealed class SampleRow
    {
        public int OrderId; public string Status = ""; public DateTime? SentAt;
        public DateTime? DueAt; public DateTime? DecidedAt; public string Responsible = "—";
        public bool Late; public string Penalty = "—";
    }

    private async Task<List<SampleRow>> LoadSamplesAsync(
        db24804Context db, List<int> orderIds, Dictionary<int, string> employees)
    {
        var rows = new List<SampleRow>();
        try
        {
            var batches = await db.ProductionPlanSampleBatches.AsNoTracking()
                .OrderByDescending(b => b.SentAt).ToListAsync();
            foreach (var b in batches)
                rows.Add(new SampleRow
                {
                    OrderId = b.ExecutionOrderId,
                    Status = b.Status switch
                    {
                        "Pending" => "بانتظار قرار العميل",
                        "Approved" => "وافق العميل",
                        "Rejected" => "رفض العميل",
                        _ => b.Status
                    },
                    SentAt = b.SentAt, DueAt = b.DueAt, DecidedAt = b.DecidedAt,
                    Responsible = string.IsNullOrWhiteSpace(b.SentBy) ? "—" : b.SentBy,
                    Late = b.Status == "Pending" && b.DueAt.Date < DateTime.Today
                });
        }
        catch { /* جدول دفعات العينة غير مهيأ */ }

        // لقطة عينة أمر التنفيذ (أعمدة خام محروسة كما في ExecutionSampleService)
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var check = conn.CreateCommand();
                check.CommandText = "SELECT COL_LENGTH('dbo.ExecutionOrders','SampleDueAt')";
                if (await check.ExecuteScalarAsync() is not (null or DBNull))
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
SELECT ExecutionOrderId, SampleDueAt, SampleDeliveredAt, SampleResponsibleEmployeeId,
       SampleOwnerPenaltyAt, SampleManagerPenaltyAt
FROM dbo.ExecutionOrders WHERE SampleRequired = 1";
                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        var orderId = reader.GetInt32(0);
                        if (rows.Any(r => r.OrderId == orderId)) continue;
                        var due = reader.IsDBNull(1) ? (DateTime?)null : reader.GetDateTime(1);
                        var delivered = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2);
                        var empId = reader.IsDBNull(3) ? (int?)null : reader.GetInt32(3);
                        var ownerPenalty = !reader.IsDBNull(4);
                        var managerPenalty = !reader.IsDBNull(5);
                        rows.Add(new SampleRow
                        {
                            OrderId = orderId,
                            Status = delivered.HasValue ? "سُلّمت للعميل" : "لم تُسلّم بعد",
                            DueAt = due, DecidedAt = delivered,
                            Responsible = empId.HasValue && employees.TryGetValue(empId.Value, out var n) ? n : "—",
                            Late = !delivered.HasValue && due.HasValue && due.Value.Date < DateTime.Today,
                            Penalty = managerPenalty ? "جزاء مسؤول + مديرين"
                                : ownerPenalty ? "جزاء المسؤول" : "—"
                        });
                    }
                }
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { /* أعمدة العينة غير مهيأة */ }
        return rows;
    }

    private Report SamplesReport(
        List<SampleRow> samples, Func<int, string> clientOf,
        Func<int, string> invoiceRefOf, Filter f, bool canPenalty)
    {
        var report = new Report
        {
            Key = "samples", Title = "العينات",
            Description = "عينات متأخرة وجزاءاتها، ومتوسط زمن اعتماد العميل.",
            Columns = new() { "العميل", "أمر التنفيذ", "الفاتورة", "أُرسلت", "الموعد",
                "قرار العميل / التسليم", "أيام التأخير", "المسؤول", "الجزاء", "الحالة" },
            ResponsibleOptions = samples.Select(s => s.Responsible)
                .Where(x => x != "—").Distinct().OrderBy(x => x).ToList(),
            StatusOptions = samples.Select(s => s.Status).Distinct().OrderBy(x => x).ToList()
        };
        foreach (var s in samples.OrderByDescending(s => s.Late).ThenBy(s => s.DueAt))
        {
            if (!InPeriod(s.SentAt ?? s.DueAt, f) && !s.Late) continue;
            if (!Match(s.Responsible, f.Responsible)) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && s.Status != f.Status) continue;
            var client = clientOf(s.OrderId);
            if (!SearchMatch(f, client, invoiceRefOf(s.OrderId))) continue;
            var delay = s.Late && s.DueAt.HasValue ? (DateTime.Today - s.DueAt.Value.Date).Days : 0;
            report.Rows.Add(new Row
            {
                Link = $"/factory/production-plans/{s.OrderId}",
                Cells = new()
                {
                    client, $"EXE-{s.OrderId:00000}", invoiceRefOf(s.OrderId),
                    D(s.SentAt), D(s.DueAt), D(s.DecidedAt),
                    delay > 0 ? delay.ToString() : "0",
                    s.Responsible, canPenalty ? s.Penalty : "محجوب", s.Late ? "متأخرة" : s.Status
                }
            });
        }
        var decided = samples.Where(s => s.SentAt.HasValue && s.DecidedAt.HasValue).ToList();
        var avg = decided.Count > 0
            ? decided.Average(s => (s.DecidedAt!.Value.Date - s.SentAt!.Value.Date).TotalDays) : (double?)null;
        var late = samples.Count(s => s.Late);
        report.Indicator = late > 0
            ? $"{late} عينات متأخرة الآن"
              + (avg.HasValue ? $" — متوسط اعتماد العميل {avg.Value:0.0} يوم" : "")
            : avg.HasValue ? $"متوسط اعتماد العميل {avg.Value:0.0} يوم" : "لا عينات متأخرة";
        report.MiniKind = "gauge";
        var judged = samples.Where(s => s.DueAt.HasValue
            && (s.DecidedAt.HasValue || s.Late)).ToList();
        var inTime = judged.Count(s => s.DecidedAt.HasValue
            && s.DecidedAt.Value.Date <= s.DueAt!.Value.Date);
        report.GaugePercent = judged.Count > 0 ? inTime * 100 / judged.Count : null;
        report.StatLines = new()
        {
            new() { Label = "في المهلة", Value = inTime.ToString() },
            new() { Label = "متأخرة الآن", Value = late.ToString(), Tone = late > 0 ? "red" : "" }
        };
        return report;
    }

    // ── 7) ربحية الفاتورة بعد الصيانة ─────────────────────────
    private async Task<Report> ProfitabilityReportAsync(
        db24804Context db, Filter f,
        Dictionary<int, string> parties, Dictionary<int, string> employees,
        Func<int, List<ProductionStage>> stagesOf)
    {
        var report = new Report
        {
            Key = "profit", Title = "ربحية الفاتورة بعد الصيانة", Restricted = true,
            Description = "ربح كل فاتورة وعميل ومنتج بعد تحميل صيانة الشركة، بمنهجية ربح الفاتورة القائمة.",
            Columns = new() { "العميل", "الفاتورة", "التاريخ", "المنتجات", "صافي البيع",
                "تكلفة البيع", "الربح قبل الصيانة", "صيانة على الشركة", "الربح بعد الصيانة", "الهامش", "الحالة" },
            StatusOptions = InvoiceStatuses.All.Values.ToList()
        };

        var orderTx = await db.ExecutionOrders.AsNoTracking()
            .Select(o => new { o.ExecutionOrderId, o.TransactionId }).ToListAsync();
        var orderByTx = orderTx.GroupBy(o => o.TransactionId)
            .ToDictionary(g => g.Key, g => g.Max(o => o.ExecutionOrderId));

        var maintenanceCost = new Dictionary<int, decimal>();
        try
        {
            maintenanceCost = (await (from l in db.MaintenanceCostLines.AsNoTracking()
                    join m in db.DeliveryMaintenanceItems.AsNoTracking()
                        on l.MaintenanceId equals m.MaintenanceId
                    where !m.IsVoided && m.Status != DeliveryMaintenanceStatuses.Cancelled
                          && m.CostBearer == MaintenanceVocab.BearerCompany
                    group l by m.TransactionId into g
                    select new { g.Key, Sum = g.Sum(l => l.Amount) }).ToListAsync())
                .ToDictionary(x => x.Key, x => x.Sum);
        }
        catch { /* تخزين الصيانة غير مهيأ */ }

        var relevantTx = orderByTx.Keys.Union(maintenanceCost.Keys).ToList();
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Sale
                        && t.InvoiceStatus != InvoiceStatuses.Cancelled
                        && relevantTx.Contains(t.TransactionId)
                        && t.TransactionDate >= f.From.Date
                        && t.TransactionDate < f.To.Date.AddDays(1)
                        && (t.ReferenceType == null || !t.ReferenceType.StartsWith("MaintenanceOf:")))
            .OrderByDescending(t => t.TransactionDate)
            .Select(t => new
            {
                t.TransactionId, t.PartyId, t.ReferenceNumber, t.TransactionDate,
                t.NetTotalAmount, t.TotalAmount, t.EmpId, t.InvoiceStatus
            })
            .ToListAsync();
        var txIds = invoices.Select(i => i.TransactionId).ToList();
        foreach (var pid in invoices.Select(i => i.PartyId).Distinct()
                     .Where(pid => !parties.ContainsKey(pid)).ToList())
        {
            var name = await db.Parties.AsNoTracking().Where(x => x.PartyId == pid)
                .Select(x => x.PartyName).FirstOrDefaultAsync();
            if (name != null) parties[pid] = name;
        }

        var details = await (from d in db.TransactionDetails.AsNoTracking()
                join p in db.Products.AsNoTracking() on d.ProductId equals p.ProductId
                where txIds.Contains(d.TransactionId)
                select new
                {
                    d.TransactionId, d.Quantity, d.PricingTier, d.Notes, d.SelectedAlternativeId,
                    p.ProductName, p.PurchasePrice, p.PurchasePriceCClass, p.PurchasePriceElite,
                    AltC = d.SelectedAlternativeId != null
                        ? db.ProductFactoryAlternatives.Where(a => a.AlternativeId == d.SelectedAlternativeId)
                            .Select(a => a.PurchasePriceCClass).FirstOrDefault() : (decimal?)null,
                    AltP = d.SelectedAlternativeId != null
                        ? db.ProductFactoryAlternatives.Where(a => a.AlternativeId == d.SelectedAlternativeId)
                            .Select(a => a.PurchasePricePremium).FirstOrDefault() : (decimal?)null,
                    AltE = d.SelectedAlternativeId != null
                        ? db.ProductFactoryAlternatives.Where(a => a.AlternativeId == d.SelectedAlternativeId)
                            .Select(a => a.PurchasePriceElite).FirstOrDefault() : (decimal?)null
                }).ToListAsync();

        static string TierOf(string? tier, string? notes)
        {
            if (!string.IsNullOrWhiteSpace(tier)) return tier;
            if (notes?.StartsWith("[CClass]", StringComparison.OrdinalIgnoreCase) == true) return PricingTiers.CClass;
            if (notes?.StartsWith("[Elite]", StringComparison.OrdinalIgnoreCase) == true) return PricingTiers.Elite;
            return PricingTiers.Premium;
        }

        decimal totalBefore = 0, totalMaintenance = 0;
        foreach (var inv in invoices)
        {
            var client = parties.TryGetValue(inv.PartyId, out var pn) ? pn : "—";
            var responsible = inv.EmpId.HasValue && employees.TryGetValue(inv.EmpId.Value, out var en) ? en : "—";
            var dept = orderByTx.TryGetValue(inv.TransactionId, out var oid)
                ? stagesOf(oid).FirstOrDefault(s => !ProductionStageStatusRules.IsFullyApproved(s))?.StageName : null;
            var statusName = inv.InvoiceStatus != null && InvoiceStatuses.All.TryGetValue(inv.InvoiceStatus, out var sn)
                ? sn : inv.InvoiceStatus ?? "—";
            if (dept != null && !report.DeptOptions.Contains(dept)) report.DeptOptions.Add(dept);
            if (responsible != "—" && !report.ResponsibleOptions.Contains(responsible))
                report.ResponsibleOptions.Add(responsible);
            if (!Match(dept, f.Dept) || !Match(responsible, f.Responsible)) continue;
            if (!string.IsNullOrWhiteSpace(f.Status) && statusName != f.Status) continue;
            if (!SearchMatch(f, client, inv.ReferenceNumber)) continue;

            var lines = details.Where(d => d.TransactionId == inv.TransactionId).ToList();
            var cost = lines.Sum(d =>
            {
                var tier = TierOf(d.PricingTier, d.Notes);
                decimal unit = d.SelectedAlternativeId.HasValue
                    ? tier == PricingTiers.CClass ? d.AltC ?? 0m
                      : tier == PricingTiers.Elite ? d.AltE ?? d.AltP ?? 0m
                      : d.AltP ?? 0m
                    : tier == PricingTiers.CClass ? d.PurchasePriceCClass ?? 0m
                      : tier == PricingTiers.Elite ? d.PurchasePriceElite ?? d.PurchasePrice ?? 0m
                      : d.PurchasePrice ?? 0m;
                return Math.Round(d.Quantity * unit, 2);
            });
            var net = inv.NetTotalAmount ?? inv.TotalAmount;
            var maint = maintenanceCost.TryGetValue(inv.TransactionId, out var mc) ? mc : 0m;
            var before = cost > 0 ? net - cost : (decimal?)null;
            var after = before.HasValue ? before.Value - maint : (decimal?)null;
            if (before.HasValue) { totalBefore += before.Value; totalMaintenance += maint; }
            var productNames = string.Join("، ", lines.Select(l => l.ProductName).Distinct().Take(3))
                + (lines.Select(l => l.ProductName).Distinct().Count() > 3 ? "…" : "");
            report.Rows.Add(new Row
            {
                Link = orderByTx.TryGetValue(inv.TransactionId, out var o2)
                    ? $"/factory/production-plans/{o2}" : $"/sales/invoices/{inv.TransactionId}",
                Cells = new()
                {
                    client,
                    string.IsNullOrWhiteSpace(inv.ReferenceNumber) ? $"#{inv.TransactionId}" : inv.ReferenceNumber!,
                    D(inv.TransactionDate), productNames,
                    M(net), cost > 0 ? M(cost) : "غير معلومة",
                    M(before), M(maint), M(after),
                    after.HasValue && net != 0 ? $"{after.Value * 100 / net:0.0}%" : "—",
                    statusName
                }
            });
        }
        report.DeptOptions.Sort(); report.ResponsibleOptions.Sort();
        report.Indicator = totalMaintenance > 0
            ? $"ربح {M(totalBefore)} − صيانة {M(totalMaintenance)} = {M(totalBefore - totalMaintenance)} ج.م"
            : "لا صيانة على الشركة محمّلة في الفترة";
        report.MiniKind = "bars";
        report.Bars = report.Rows
            .Select(r => (Row: r, After: decimal.TryParse(r.Cells[8].Replace(",", ""),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : (decimal?)null))
            .Where(x => x.After.HasValue).Take(5)
            .Select((x, i) => new MiniBar
            {
                Label = x.Row.Cells[1], Value = (double)Math.Abs(x.After!.Value),
                Display = $"{x.Row.Cells[1]}: {x.Row.Cells[8]}",
                Tone = x.After.Value < 0 ? "red" : i == 2 ? "navy" : "gold"
            }).ToList();
        return report;
    }

    // ── Excel: من نفس DTO المحجوب بالصلاحية ───────────────────
    public async Task<byte[]?> ExportExcelAsync(ClaimsPrincipal? user, Filter filter, string key)
    {
        var center = await GetAsync(user, filter);
        var report = center.Reports.FirstOrDefault(r => r.Key == key);
        if (report == null) return null;
        using var wb = new XLWorkbook();
        wb.RightToLeft = true;
        WriteReportSheet(wb, report, filter);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>كل التقارير المتاحة لصلاحية المستخدم في ملف واحد، ورقة لكل تقرير.</summary>
    public async Task<byte[]?> ExportAllExcelAsync(ClaimsPrincipal? user, Filter filter)
    {
        if (!CanEnter(user)) return null;
        var period = new Filter { From = filter.From, To = filter.To };
        var center = await GetAsync(user, period);
        if (center.Reports.Count == 0) return null;
        using var wb = new XLWorkbook();
        wb.RightToLeft = true;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var report in center.Reports)
            WriteReportSheet(wb, report, period, used);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteReportSheet(XLWorkbook wb, Report report, Filter filter,
        HashSet<string>? usedNames = null)
    {
        var baseName = report.Title.Length > 31 ? report.Title[..31] : report.Title;
        var name = baseName;
        if (usedNames != null)
        {
            var suffix = 2;
            while (!usedNames.Add(name))
            {
                var tail = $" {suffix++}";
                name = (baseName.Length + tail.Length > 31 ? baseName[..(31 - tail.Length)] : baseName) + tail;
            }
        }
        var ws = wb.Worksheets.Add(name);
        ws.RightToLeft = true;
        ws.Cell(1, 1).Value = $"{report.Group} — {report.Title}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 16;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#0A1628");
        ws.Cell(2, 1).Value = $"الفترة: {filter.From:yyyy/MM/dd} — {filter.To:yyyy/MM/dd}   |   {report.Indicator}";
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#9A7420");
        if (report.Columns.Count > 1)
        {
            ws.Range(1, 1, 1, report.Columns.Count).Merge();
            ws.Range(2, 1, 2, report.Columns.Count).Merge();
        }
        const int headerRow = 4;
        for (var c = 0; c < report.Columns.Count; c++)
        {
            var cell = ws.Cell(headerRow, c + 1);
            cell.Value = report.Columns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0A1628");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#D4AF37");
            cell.Style.Alignment.WrapText = true;
        }
        for (var r = 0; r < report.Rows.Count; r++)
            for (var c = 0; c < report.Columns.Count && c < report.Rows[r].Cells.Count; c++)
            {
                var cell = ws.Cell(headerRow + 1 + r, c + 1);
                cell.Value = report.Rows[r].Cells[c];
                cell.Style.Alignment.WrapText = true;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                if (r % 2 == 1) cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FAF6ED");
            }
        ws.Columns().AdjustToContents(10, 42);
        ws.SheetView.FreezeRows(headerRow);
        if (report.Rows.Count > 0)
            ws.Range(headerRow, 1, headerRow + report.Rows.Count, report.Columns.Count).SetAutoFilter();
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
    }
}
