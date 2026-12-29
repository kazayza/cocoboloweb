using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// نبض التصنيع في لوحة القيادة التنفيذية (2026-12-29): مؤشرات تشغيلية
/// خفيفة من خطط الإنتاج ومراحلها، بلا بناء تقارير المصنع كلها.
/// البوابات: التشغيلي ببوابة تقارير المصنع القائمة، وأعداد الخامات
/// لأصحاب رؤية مخزون الخامات فقط (بلا أسعار)، وقيمة تحت التشغيل
/// للإدارة والحسابات فقط. الفاتورة الملغية مستبعدة من كل حساب.
/// </summary>
public class ManufacturingDashboardService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    public ManufacturingDashboardService(IDbContextFactory<db24804Context> dbFactory)
        => _dbFactory = dbFactory;

    public sealed class PipelineStage
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
        public int Late { get; set; }
    }

    public sealed class AtRisk
    {
        public int PlanId { get; set; }
        public int ExecutionOrderId { get; set; }
        public string Client { get; set; } = "";
        public string Stage { get; set; } = "";
        public string Responsible { get; set; } = "";
        public string Reason { get; set; } = "";
        public int Days { get; set; }
        public DateTime? DueDate { get; set; }
    }

    public sealed class Pulse
    {
        public bool Show { get; set; }
        public int TotalPlans { get; set; }
        public int RunningPlans { get; set; }
        public int LatePlans { get; set; }
        public int PendingApprovals { get; set; } // مراحل
        public int PendingApprovalPlans { get; set; }
        public string BlockedStage { get; set; } = "";
        public string BlockedResponsible { get; set; } = "";
        public int DeliveriesThisWeek { get; set; }
        public bool ShowWip { get; set; }
        public decimal WipValue { get; set; }
        public int WipOrders { get; set; }
        public List<PipelineStage> Pipeline { get; set; } = new();
        public List<AtRisk> AtRiskOrders { get; set; } = new();
        public bool ShowMaterials { get; set; }
        public int BelowMinLevel { get; set; }
        public int PendingIssueRequests { get; set; }
        public int QualityReturns30 { get; set; }
        public int AwaitingQuality { get; set; }
        public int MaintenanceLatePlans { get; set; }
    }

    private static bool In(ClaimsPrincipal? u, params string[] roles)
        => u?.Identity?.IsAuthenticated == true && roles.Any(u.IsInRole);

    public async Task<Pulse> GetAsync(ClaimsPrincipal? user, int? branchId = null)
    {
        var pulse = new Pulse();
        if (!FactoryReportsService.CanOperational(user)) return pulse;
        pulse.Show = true;
        pulse.ShowWip = In(user, SystemRoles.Admin, SystemRoles.GeneralManager,
            SystemRoles.AccountManager);
        pulse.ShowMaterials = MaterialGates.CanViewStock(user);

        var today = DateTime.Today;
        await using var db = await _dbFactory.CreateDbContextAsync();

        var plans = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanKind != "Maintenance")
            .ToListAsync();
        var planIds = plans.Select(p => p.PlanId).ToHashSet();
        var stages = await db.ProductionStages.AsNoTracking()
            .Where(s => planIds.Contains(s.PlanId))
            .ToListAsync();
        var byPlan = stages.GroupBy(s => s.PlanId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // نطاق الفرع: فاتورة أمر التنفيذ بفرعها المباشر، أو مخزنها عند غيابه.
        {
            var allOrderIds = plans.Select(p => p.ExecutionOrderId).Distinct().ToList();
            var scopedOrders = await db.ExecutionOrders.AsNoTracking()
                .Where(o => allOrderIds.Contains(o.ExecutionOrderId)).ToListAsync();
            var scopedTxIds = scopedOrders.Select(o => o.TransactionId).Distinct().ToList();
            var branchWarehouseIds = await db.Warehouses.AsNoTracking()
                .Where(w => branchId.HasValue && w.BranchId == branchId.Value).Select(w => w.WarehouseId).ToListAsync();
            var scopedTx = await db.Transactions.AsNoTracking()
                .Where(t => scopedTxIds.Contains(t.TransactionId)
                    && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                    && (!branchId.HasValue || t.BranchId == branchId.Value
                        || (t.BranchId == null && branchWarehouseIds.Contains(t.WarehouseId))))
                .Select(t => t.TransactionId).ToListAsync();
            var allowedOrders = scopedOrders.Where(o => scopedTx.Contains(o.TransactionId))
                .Select(o => o.ExecutionOrderId).ToHashSet();
            plans = plans.Where(p => allowedOrders.Contains(p.ExecutionOrderId)).ToList();
            planIds = plans.Select(p => p.PlanId).ToHashSet();
            stages = stages.Where(s => planIds.Contains(s.PlanId)).ToList();
            byPlan = stages.GroupBy(s => s.PlanId).ToDictionary(g => g.Key, g => g.ToList());
        }

        bool PlanComplete(ProductionPlan p)
            => byPlan.TryGetValue(p.PlanId, out var ss) && ss.Count > 0
               && ss.All(s => ProductionStageStatusRules.IsFullyApproved(s));
        bool PlanLate(ProductionPlan p)
            => byPlan.TryGetValue(p.PlanId, out var ss)
               && ss.Any(s => ProductionStageStatusRules.IsLate(s, today));

        var open = plans.Where(p => !PlanComplete(p)).ToList();
        pulse.TotalPlans = plans.Count;
        pulse.RunningPlans = open.Count;
        pulse.LatePlans = open.Count(PlanLate);
        pulse.PendingApprovals = stages.Count(s =>
            ProductionStageStatusRules.IsAwaitingApproval(s));
        pulse.PendingApprovalPlans = stages
            .Where(s => ProductionStageStatusRules.IsAwaitingApproval(s))
            .Select(s => s.PlanId).Distinct().Count();
        pulse.AwaitingQuality = stages.Count(s =>
            ProductionStageStatusRules.IsAwaitingQuality(s));

        // مسار المراحل: المراحل الجارية أو المتأخرة مجمعة باسم المرحلة
        // بترتيبها الثابت، والمرحلة المعطلة هي الأعلى عددًا وتأخيرًا.
        var activeStages = stages
            .Where(s => ProductionStageStatusRules.IsRunning(s, today)
                        || ProductionStageStatusRules.IsLate(s, today)
                        || ProductionStageStatusRules.IsAwaitingApproval(s))
            .ToList();
        pulse.Pipeline = MaintenanceStagePlanService.FixedStages
            .Select(name => new PipelineStage
            {
                Name = name,
                Count = activeStages.Count(s => s.StageName == name),
                Late = activeStages.Count(s => s.StageName == name
                    && ProductionStageStatusRules.IsLate(s, today))
            })
            .ToList();
        // أي اسم مرحلة خارج العشر الثابتة يظهر بعدها حتى لا يختفي عدد
        pulse.Pipeline.AddRange(activeStages
            .Where(s => !MaintenanceStagePlanService.FixedStages.Contains(s.StageName))
            .GroupBy(s => s.StageName)
            .Select(g => new PipelineStage
            {
                Name = g.Key,
                Count = g.Count(),
                Late = g.Count(s => ProductionStageStatusRules.IsLate(s, today))
            }));

        // أوامر التنفيذ وفواتيرها للخطط المفتوحة: التسليم هذا الأسبوع،
        // وقيمة تحت التشغيل، والأوردرات المهددة بتجاوز التسليم.
        var orderIds = open.Select(p => p.ExecutionOrderId).Distinct().ToList();
        var orders = await db.ExecutionOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.ExecutionOrderId))
            .ToListAsync();
        var orderById = orders.ToDictionary(o => o.ExecutionOrderId);
        var txIds = orders.Select(o => o.TransactionId).Distinct().ToList();
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => txIds.Contains(t.TransactionId)
                        && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled))
            .Select(t => new { t.TransactionId, t.PartyId, t.GrandTotal, t.IsDelivered })
            .ToListAsync();
        var invoiceByTx = invoices.ToDictionary(t => t.TransactionId);
        var partyIds = invoices.Select(t => t.PartyId).Distinct().ToList();
        var parties = await db.Parties.AsNoTracking()
            .Where(p => partyIds.Contains(p.PartyId))
            .Select(p => new { p.PartyId, p.PartyName })
            .ToDictionaryAsync(p => p.PartyId, p => p.PartyName);
        // طلب داخلي باسم فرعه الطالب لا باسم «المصنع».
        var internalNames = await InternalBranchOrderService.DisplayNamesAsync(db, txIds);

        pulse.DeliveriesThisWeek = orders.Count(o =>
            o.DueDate.Date >= today && o.DueDate.Date < today.AddDays(7)
            && invoiceByTx.TryGetValue(o.TransactionId, out var inv) && inv.IsDelivered != true);

        if (pulse.ShowWip)
        {
            var wipInvoices = orders
                .Where(o => invoiceByTx.ContainsKey(o.TransactionId))
                .Select(o => invoiceByTx[o.TransactionId])
                .GroupBy(t => t.TransactionId).Select(g => g.First()).ToList();
            pulse.WipOrders = wipInvoices.Count;
            pulse.WipValue = wipInvoices.Sum(t => t.GrandTotal);
        }

        foreach (var plan in open)
        {
            if (!orderById.TryGetValue(plan.ExecutionOrderId, out var order)) continue;
            if (!invoiceByTx.TryGetValue(order.TransactionId, out var invoice)) continue;
            if (!byPlan.TryGetValue(plan.PlanId, out var ss)) continue;
            var forecastEnd = ss.Where(s => !ProductionStageStatusRules.IsDone(s)
                                            && s.PlannedEnd.HasValue)
                .Select(s => s.PlannedEnd!.Value.Date)
                .DefaultIfEmpty(DateTime.MinValue).Max();
            var overrun = forecastEnd == DateTime.MinValue
                ? 0 : (forecastEnd - order.DueDate.Date).Days;
            var lateDays = ss.Where(s => ProductionStageStatusRules.IsLate(s, today))
                .Select(s => ProductionStageStatusRules.LateDays(s.PlannedEnd, today))
                .DefaultIfEmpty(0).Max();
            var awaiting = ss.Any(s => ProductionStageStatusRules.IsAwaitingApproval(s));
            if (overrun <= 0 && lateDays <= 0 && !awaiting) continue;
            var current = ss.Where(s => ProductionStageStatusRules.IsAwaitingApproval(s))
                    .OrderBy(s => s.SortOrder).FirstOrDefault()
                ?? ss.Where(s => ProductionStageStatusRules.IsLate(s, today))
                    .OrderBy(s => s.SortOrder).FirstOrDefault()
                ?? ss.Where(s => !ProductionStageStatusRules.IsFullyApproved(s))
                    .OrderBy(s => s.SortOrder).FirstOrDefault();
            string MissingApprover(ProductionStage? st)
            {
                if (st == null) return "غير مسند";
                if (ProductionStageStatusRules.IsAwaitingApproval(st))
                {
                    var missing = new List<string>();
                    if (st.QualityStatus != "Approved") missing.Add("الجودة: " + (st.QualityUserName ?? "غير مسند"));
                    if (!st.ProductionApprovedAt.HasValue) missing.Add("مدير الإنتاج");
                    if (!st.FactoryApprovedAt.HasValue) missing.Add("مدير المصنع");
                    if (!st.ExecutionApprovedAt.HasValue) missing.Add("مهندس التنفيذ المسند");
                    return string.Join("، ", missing);
                }
                return string.IsNullOrWhiteSpace(st.WorkerName) ? "غير مسند" : st.WorkerName!;
            }
            pulse.AtRiskOrders.Add(new AtRisk
            {
                PlanId = plan.PlanId,
                ExecutionOrderId = plan.ExecutionOrderId,
                Client = internalNames.TryGetValue(invoice.TransactionId, out var internalName)
                    ? internalName
                    : parties.TryGetValue(invoice.PartyId, out var name) ? name : "—",
                Stage = current?.StageName ?? "—",
                Responsible = MissingApprover(current),
                Days = Math.Max(overrun, lateDays),
                DueDate = order.DueDate,
                Reason = overrun > 0 ? $"تجاوز متوقع {overrun} يوم عن التسليم"
                    : lateDays > 0 ? $"مرحلة متأخرة {lateDays} يوم"
                     : "بانتظار اعتماد: " + MissingApprover(current)
            });
        }
        pulse.AtRiskOrders = pulse.AtRiskOrders
            .OrderByDescending(a => a.Days).Take(5).ToList();

        var blockedStage = pulse.Pipeline.OrderByDescending(x => x.Late)
            .ThenByDescending(x => x.Count).FirstOrDefault();
        if (blockedStage != null && blockedStage.Late > 0)
        {
            pulse.BlockedStage = blockedStage.Name;
            var firstRisk = pulse.AtRiskOrders.FirstOrDefault(a => a.Stage == blockedStage.Name)
                ?? pulse.AtRiskOrders.FirstOrDefault();
            pulse.BlockedResponsible = firstRisk?.Responsible ?? "مسؤول المرحلة";
        }

        var maintenancePlanIds = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanKind == "Maintenance")
            .Select(p => p.PlanId).ToListAsync();
        var maintenanceStages = await db.ProductionStages.AsNoTracking()
            .Where(s => maintenancePlanIds.Contains(s.PlanId)).ToListAsync();
        pulse.MaintenanceLatePlans = branchId.HasValue ? 0 : maintenanceStages
            .Where(s => ProductionStageStatusRules.IsLate(s, today))
            .Select(s => s.PlanId).Distinct().Count();

        // الجودة: مرتجعات آخر 30 يومًا (عدد فقط)
        var stageIds = stages.Select(s => s.StageId).ToHashSet();
        pulse.QualityReturns30 = await db.ProductionStageReturns.AsNoTracking()
            .CountAsync(r => stageIds.Contains(r.StageId)
                             && r.ReturnedAt >= today.AddDays(-30));

        if (pulse.ShowMaterials)
        {
            var levelQuery = db.MaterialStockLevels.AsNoTracking().AsQueryable();
            if (branchId.HasValue)
            {
                var whIds = await db.Warehouses.AsNoTracking()
                    .Where(w => w.BranchId == branchId.Value).Select(w => w.WarehouseId).ToListAsync();
                levelQuery = levelQuery.Where(l => whIds.Contains(l.WarehouseId));
            }
            var levels = await levelQuery
                .GroupBy(l => l.MaterialId)
                .Select(g => new { MaterialId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToListAsync();
            var levelById = levels.ToDictionary(l => l.MaterialId, l => l.Qty);
            var materials = await db.Materials.AsNoTracking()
                .Where(m => m.IsActive && m.MinLevel.HasValue)
                .Select(m => new { m.MaterialId, m.MinLevel })
                .ToListAsync();
            pulse.BelowMinLevel = materials.Count(m =>
                (levelById.TryGetValue(m.MaterialId, out var q) ? q : 0m) < m.MinLevel!.Value);
            pulse.PendingIssueRequests = await db.MaterialIssueRequests.AsNoTracking()
                .CountAsync(r => r.Status == MaterialIssueRequestStatuses.Pending);
        }

        return pulse;
    }
}
