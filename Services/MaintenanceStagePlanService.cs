using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// خطة مراحل الصيانة: أمر الصيانة يولّد خطة مرتبطة به في جدول الخطط نفسه
/// (PlanKind = Maintenance) بمراحل مختارة فقط من العشر الثابتة، فتظهر في
/// متابعة المراحل وخطة القسم وتقارير المصنع بعلامة «صيانة» دون فاتورة أو
/// أمر تنفيذ وهمي. الترتيب ملزم: لا تبدأ مرحلة قبل انتهاء سابقتها المختارة واعتمادها بالكامل.
/// لا مبالغ في هذه الخدمة إطلاقًا — التكلفة تبقى لأصحابها في شاشة الصيانة.
/// </summary>
public class MaintenanceStagePlanService
{
    public const string KindMaintenance = "Maintenance";
    public const string KindProduction = "Production";

    public static readonly string[] FixedStages =
    {
        "نجارة", "قشرة", "معادن", "زجاج ورخام", "دهان",
        "تنجيد", "تشطيب", "جوده - بروفا", "تغليف", "تحميل"
    };

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationService _notify;
    private readonly IHttpContextAccessor _http;
    private readonly ProductionStageScheduleService _schedule;

    public MaintenanceStagePlanService(
        IDbContextFactory<db24804Context> dbFactory,
        NotificationService notify,
        IHttpContextAccessor http,
        ProductionStageScheduleService schedule)
    {
        _dbFactory = dbFactory;
        _notify = notify;
        _http = http;
        _schedule = schedule;
    }

    private ClaimsPrincipal? User => _http.HttpContext?.User;

    /// <summary>إنشاء خطة مراحل الصيانة: مدير الإنتاج ومسؤول الإنتاج ومدير المصنع والمدير.</summary>
    public static bool CanCreatePlan(ClaimsPrincipal? u) =>
        u?.Identity?.IsAuthenticated == true &&
        (u.IsInRole("Admin") || u.IsInRole("ProductionManager")
         || u.IsInRole("FactoryManager") || u.IsInRole("ProductionOfficer"));

    /// <summary>رؤية خطة الصيانة ومراحلها: أصحاب المتابعة والمسؤولون عن مراحلها.</summary>
    public static bool CanViewPlan(ClaimsPrincipal? u) =>
        CanCreatePlan(u) || u?.IsInRole("factory") == true
        || (u != null && DeliveryPermissions.CanViewMaintenance(u));

    public sealed class StaffOption
    {
        public int UserId { get; set; }
        public int EmployeeId { get; set; }
        public string Username { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Department { get; set; } = "";
        public string Display => string.IsNullOrWhiteSpace(Department) ? FullName : $"{FullName} — {Department}";
    }

    public sealed class StageSelection
    {
        public string StageName { get; set; } = "";
        public int SortOrder { get; set; }
        public bool Selected { get; set; }
        public int? WorkerUserId { get; set; }
        public int? QualityUserId { get; set; }
        public DateTime? PlannedStart { get; set; }
        public DateTime? PlannedEnd { get; set; }
    }

    public sealed class PlanView
    {
        public ProductionPlan Plan { get; set; } = new();
        public string ClientName { get; set; } = "";
        public string Issue { get; set; } = "";
        public string? CostBearerName { get; set; }
        public DateTime? DueDate { get; set; }
        public List<ProductionStage> Stages { get; set; } = new();
    }

    private async Task<bool> ColumnsReadyAsync(db24804Context db)
    {
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != System.Data.ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT CASE WHEN COL_LENGTH('dbo.ProductionPlans','MaintenanceId') IS NULL THEN 0 ELSE 1 END";
                return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { return false; }
    }

    /// <summary>العاملون القابلون للإسناد: حساب مربوط بموظف نشط/إجازة؛ فرع المصنع، ومديرو الإنتاج والمصنع ومسؤول الإنتاج من أي فرع.</summary>
    public async Task<List<StaffOption>> StaffAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive)
            .Select(b => new { b.BranchId, b.BranchCode, b.BranchNameAr }).ToListAsync();
        var factory = branches.FirstOrDefault(b => (b.BranchCode ?? "").Trim() == "3")
            ?? branches.FirstOrDefault(b => b.BranchId == 3)
            ?? branches.FirstOrDefault(b => (b.BranchNameAr ?? "").Contains("مصنع"));
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.EmployeeId != null)
            .Select(u => new { u.UserId, u.Username, u.EmployeeId, u.Role }).ToListAsync();
        var ids = users.Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking()
            .Where(e => ids.Contains(e.EmployeeId)
                && (e.Status == EmployeeStatuses.Active || e.Status == EmployeeStatuses.OnLeave))
            .Select(e => new { e.EmployeeId, e.FullName, e.Department, e.BranchId })
            .ToDictionaryAsync(e => e.EmployeeId);
        return users
            .Where(u => employees.TryGetValue(u.EmployeeId!.Value, out var e)
                && (factory == null || e.BranchId == factory.BranchId
                    || u.Role is "ProductionManager" or "FactoryManager" or "ProductionOfficer"))
            .Select(u => new StaffOption
            {
                UserId = u.UserId,
                EmployeeId = u.EmployeeId!.Value,
                Username = u.Username,
                FullName = employees[u.EmployeeId.Value].FullName,
                Department = employees[u.EmployeeId.Value].Department ?? ""
            })
            .OrderBy(s => s.FullName).ToList();
    }

    /// <summary>اختيارات المراحل العشر بالافتراضيات من إدارة المراحل إن وُجدت.</summary>
    public async Task<List<StageSelection>> DefaultSelectionsAsync()
    {
        var list = FixedStages.Select((name, i) => new StageSelection
        {
            StageName = name, SortOrder = i + 1
        }).ToList();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var staff = await StaffAsync();
            var byEmployee = staff.GroupBy(s => s.EmployeeId).ToDictionary(g => g.Key, g => g.First());
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != System.Data.ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    "SELECT Name, DefaultResponsibleEmployeeId, DefaultQualityEmployeeId FROM dbo.ProductionStageNames";
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var sel = list.FirstOrDefault(s => s.StageName == reader.GetString(0));
                    if (sel == null) continue;
                    if (!reader.IsDBNull(1) && byEmployee.TryGetValue(reader.GetInt32(1), out var w))
                        sel.WorkerUserId = w.UserId;
                    if (!reader.IsDBNull(2) && byEmployee.TryGetValue(reader.GetInt32(2), out var q))
                        sel.QualityUserId = q.UserId;
                }
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { /* الافتراضيات تحسين فقط */ }
        return list;
    }

    public async Task<int?> PlanIdForMaintenanceAsync(int maintenanceId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db)) return null;
        return await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanKind == KindMaintenance && p.MaintenanceId == maintenanceId)
            .Select(p => (int?)p.PlanId).FirstOrDefaultAsync();
    }

    public async Task<(bool Ok, string Message, int? PlanId)> CreatePlanAsync(
        int maintenanceId, List<StageSelection> selections, string username)
    {
        if (!CanCreatePlan(User))
            return (false, "إنشاء خطة مراحل الصيانة لمدير الإنتاج ومسؤول الإنتاج ومدير المصنع والمدير.", null);
        var chosen = selections.Where(s => s.Selected)
            .OrderBy(s => s.SortOrder).ToList();
        if (chosen.Count == 0)
            return (false, "اختر مرحلة واحدة على الأقل من المراحل العشر.", null);
        foreach (var s in chosen)
        {
            if (!FixedStages.Contains(s.StageName))
                return (false, $"مرحلة غير معروفة: {s.StageName}.", null);
            if (s.WorkerUserId == null)
                return (false, $"مرحلة «{s.StageName}»: حدّد مسؤول المرحلة.", null);
            if (s.QualityUserId == null)
                return (false, $"مرحلة «{s.StageName}»: حدّد مسؤول الجودة.", null);
            if (s.WorkerUserId == s.QualityUserId)
                return (false, $"مرحلة «{s.StageName}»: مسؤول الجودة لا يكون مسؤول المرحلة نفسه.", null);
            if (s.PlannedStart.HasValue != s.PlannedEnd.HasValue)
                return (false, $"مرحلة «{s.StageName}»: حدّد تاريخي البدء والانتهاء معًا.", null);
            if (s.PlannedStart.HasValue && s.PlannedEnd!.Value.Date < s.PlannedStart.Value.Date)
                return (false, $"مرحلة «{s.StageName}»: تاريخ الانتهاء قبل تاريخ البدء.", null);
        }
        // الترتيب ملزم في المواعيد أيضًا: بداية كل مرحلة بعد نهاية سابقتها المختارة.
        for (var i = 1; i < chosen.Count; i++)
        {
            if (chosen[i].PlannedStart.HasValue && chosen[i - 1].PlannedEnd.HasValue
                && chosen[i].PlannedStart!.Value.Date <= chosen[i - 1].PlannedEnd!.Value.Date)
                return (false,
                    $"مرحلة «{chosen[i].StageName}» تبدأ قبل انتهاء «{chosen[i - 1].StageName}» — الترتيب ملزم، لا تبدأ مرحلة قبل انتهاء التي قبلها.", null);
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db))
            return (false, "خطة مراحل الصيانة غير متاحة حاليًا. تواصل مع مدير النظام.", null);
        var order = await db.DeliveryMaintenanceItems
            .FirstOrDefaultAsync(m => m.MaintenanceId == maintenanceId && !m.IsVoided);
        if (order == null) return (false, "أمر الصيانة غير موجود.", null);
        if (DeliveryMaintenanceStatuses.IsTerminal(order.Status))
            return (false, "أمر الصيانة منتهٍ — لا خطة مراحل له.", null);
        // لا عرض سعر شرطًا لدخول الصيانة مراحل الإنتاج (قرار المالك).
        var existing = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanKind == KindMaintenance && p.MaintenanceId == maintenanceId);
        if (existing != null)
            return (false, "لأمر الصيانة خطة مراحل موجودة بالفعل.", existing.PlanId);

        var staff = await StaffAsync();
        var byUser = staff.ToDictionary(s => s.UserId);
        foreach (var s in chosen)
        {
            if (!byUser.ContainsKey(s.WorkerUserId!.Value) || !byUser.ContainsKey(s.QualityUserId!.Value))
                return (false, $"مرحلة «{s.StageName}»: المسؤول أو مسؤول الجودة غير قابل للإسناد.", null);
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        ProductionPlan plan;
        try
        {
        plan = new ProductionPlan
        {
            ExecutionOrderId = 0,
            PlanKind = KindMaintenance,
            MaintenanceId = maintenanceId,
            Status = "Saved",
            CreatedBy = username,
            CreatedAt = DateTime.Now,
            SavedBy = username,
            SavedAt = DateTime.Now
        };
        db.ProductionPlans.Add(plan);
        await db.SaveChangesAsync();
        foreach (var s in chosen)
        {
            db.ProductionStages.Add(new ProductionStage
            {
                PlanId = plan.PlanId,
                StageName = s.StageName,
                SortOrder = s.SortOrder,
                DurationDays = s.PlannedStart.HasValue
                    ? (s.PlannedEnd!.Value.Date - s.PlannedStart.Value.Date).Days + 1 : 0,
                PlannedStart = s.PlannedStart?.Date,
                PlannedEnd = s.PlannedEnd?.Date,
                Status = "Pending",
                QualityStatus = "Pending",
                WorkerUserId = s.WorkerUserId,
                WorkerName = byUser[s.WorkerUserId!.Value].FullName,
                QualityUserId = s.QualityUserId,
                QualityUserName = byUser[s.QualityUserId!.Value].FullName,
                Instructions = $"صيانة #{maintenanceId}: {order.IssueDescription}",
                DatesSetBy = username,
                DatesSetAt = DateTime.Now
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            return (false, "تعذر حفظ خطة الصيانة: " + (ex.InnerException?.Message ?? ex.Message), null);
        }

        var client = order.PartyId.HasValue
            ? await db.Parties.AsNoTracking().Where(p => p.PartyId == order.PartyId)
                .Select(p => p.PartyName).FirstOrDefaultAsync() ?? "عميل"
            : "عميل";
        await _notify.NotifyRoleAsync("خطة مراحل صيانة",
            $"أُنشئت خطة مراحل صيانة للعميل {client} (أمر صيانة #{maintenanceId}) بعدد {chosen.Count} مرحلة.",
            SystemRoles.HrOperation, username,
            "factory/maintenance-plans", "ProductionPlans", plan.PlanId);
        foreach (var s in chosen)
        {
            await _notify.AddAsync("خطة مراحل صيانة",
                $"أُنشئت خطة صيانة للعميل {client}، ومرحلة «{s.StageName}» مسندة إليك.",
                byUser[s.WorkerUserId!.Value].Username, username,
                "factory/maintenance-plans", "ProductionPlans", plan.PlanId);
        }
        return (true, "أُنشئت خطة مراحل الصيانة ودخلت متابعة المراحل.", plan.PlanId);
    }

    public async Task<PlanView?> LoadPlanAsync(int planId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!CanViewPlan(User))
        {
            var userId = int.TryParse(User?.FindFirst("UserId")?.Value, out var id) ? id : 0;
            var assigned = userId > 0 && await db.ProductionStages.AsNoTracking()
                .AnyAsync(s => s.PlanId == planId && (s.WorkerUserId == userId || s.QualityUserId == userId));
            if (!assigned) return null;
        }
        if (!await ColumnsReadyAsync(db)) return null;
        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == planId && p.PlanKind == KindMaintenance);
        if (plan?.MaintenanceId == null) return null;
        var order = await db.DeliveryMaintenanceItems.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MaintenanceId == plan.MaintenanceId);
        if (order == null) return null;
        var client = order.PartyId.HasValue
            ? await db.Parties.AsNoTracking().Where(p => p.PartyId == order.PartyId)
                .Select(p => p.PartyName).FirstOrDefaultAsync() ?? "عميل"
            : "عميل";
        return new PlanView
        {
            Plan = plan,
            ClientName = client,
            Issue = order.IssueDescription,
            CostBearerName = order.CostBearer == null ? null
                : MaintenanceVocab.NameOf(MaintenanceVocab.Bearers, order.CostBearer),
            DueDate = order.DueDate,
            Stages = await db.ProductionStages.AsNoTracking()
                .Where(s => s.PlanId == planId).OrderBy(s => s.SortOrder).ToListAsync()
        };
    }

    private bool IsManager => User?.IsInRole("Admin") == true
        || User?.IsInRole("ProductionManager") == true
        || User?.IsInRole("FactoryManager") == true;

    // متابعة الموارد البشرية للعرض والتصعيد فقط؛ لا تمنح بدء مرحلة
    // صيانة أو إنهاءها أو اعتمادها حتى لو كان الحساب مسندًا عليها.
    private async Task<bool> IsHrFollowUpOnlyAsync(db24804Context db, int userId, string username)
    {
        var role = await db.Users.AsNoTracking()
            .Where(u => u.UserId == userId || u.Username == username)
            .Select(u => u.Role).FirstOrDefaultAsync();
        return (role == "HrManager" || role == "HRManager" || role == "HrOperation")
               && !IsManager;
    }

    public async Task<(bool Ok, string Message)> StartStageAsync(int stageId, int userId, string username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.");
        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId && p.PlanKind == KindMaintenance);
        if (plan == null) return (false, "ليست مرحلة صيانة.");
        if (await IsHrFollowUpOnlyAsync(db, userId, username))
            return (false, "متابعة الموارد البشرية للعرض والتصعيد فقط.");
        if (stage.WorkerUserId != userId && !IsManager)
            return (false, "بدء المرحلة لمسؤولها أو مدير الإنتاج أو مدير المصنع.");
        if (stage.Status != "Pending") return (false, "المرحلة ليست بانتظار البدء.");
        if (!stage.PlannedStart.HasValue || !stage.PlannedEnd.HasValue)
            return (false, "حدّد تاريخي بداية المرحلة ونهايتها قبل البدء.");
        if (stage.QualityUserId == null)
            return (false, "حدّد مسؤول الجودة قبل البدء.");
        // بوابة التسلسل الموحدة: كل مرحلة مختارة قبلها يجب أن تنتهي
        // وتُعتمد بالكامل (الجودة ومدير الإنتاج ومدير المصنع) قبل البدء.
        var planStages = await db.ProductionStages.AsNoTracking()
            .Where(s => s.PlanId == stage.PlanId).ToListAsync();
        var blockReason = ProductionStageStatusRules.StartBlockReason(
            stage, planStages, isMaintenance: true);
        if (blockReason != null)
            return (false, blockReason);
        stage.Status = "Started";
        stage.ActualStart = DateTime.Now;
        await db.SaveChangesAsync();
        return (true, $"بدأت مرحلة «{stage.StageName}».");
    }

    public async Task<(bool Ok, string Message)> FinishStageAsync(int stageId, int userId, string username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.");
        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId && p.PlanKind == KindMaintenance);
        if (plan == null) return (false, "ليست مرحلة صيانة.");
        if (await IsHrFollowUpOnlyAsync(db, userId, username))
            return (false, "متابعة الموارد البشرية للعرض والتصعيد فقط.");
        if (stage.WorkerUserId != userId && !IsManager)
            return (false, "إنهاء المرحلة لمسؤولها أو مدير الإنتاج أو مدير المصنع.");
        if (stage.Status != "Started") return (false, "المرحلة ليست جارية.");
        if (stage.QualityUserId == null)
            return (false, "لا إنهاء بلا مسؤول جودة.");
        stage.Status = "Done";
        stage.ActualEnd = DateTime.Now;
        await db.SaveChangesAsync();
        if (stage.QualityUserId is int qualityId)
        {
            var qualityUsername = await db.Users.AsNoTracking()
                .Where(u => u.UserId == qualityId).Select(u => u.Username).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(qualityUsername))
                await _notify.AddAsync("بانتظار اعتماد الجودة",
                    $"مرحلة صيانة «{stage.StageName}» انتهت وبانتظار اعتماد الجودة والمديرين.",
                    qualityUsername, username, "factory/maintenance-plans", "ProductionPlans", stage.PlanId);
        }
        await _notify.NotifyRoleAsync("بانتظار الاعتماد",
            $"مرحلة صيانة «{stage.StageName}» انتهت وبانتظار اعتماد الجودة والمديرين.",
            "ProductionManager", username, "factory/maintenance-plans", "ProductionPlans", stage.PlanId);
        await _notify.NotifyRoleAsync("بانتظار الاعتماد",
            $"مرحلة صيانة «{stage.StageName}» انتهت وبانتظار اعتماد الجودة والمديرين.",
            "FactoryManager", username, "factory/maintenance-plans", "ProductionPlans", stage.PlanId);
        return (true, $"انتهت مرحلة «{stage.StageName}» وبانتظار الاعتماد.");
    }

    /// <summary>اعتمادات الصيانة المخففة: الجودة للمسند إليه، ثم مدير الإنتاج ومدير المصنع.</summary>
    public async Task<(bool Ok, string Message)> ApproveStageAsync(
        int stageId, string kind, int userId, string username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.");
        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId && p.PlanKind == KindMaintenance);
        if (plan == null) return (false, "ليست مرحلة صيانة.");
        if (await IsHrFollowUpOnlyAsync(db, userId, username))
            return (false, "متابعة الموارد البشرية للعرض والتصعيد فقط.");
        if (stage.Status != "Done") return (false, "الاعتماد بعد إنهاء المرحلة.");
        switch (kind)
        {
            case "quality":
                if (stage.QualityUserId != userId
                    && User?.IsInRole("ProductionOfficer") != true
                    && User?.IsInRole("FactoryManager") != true)
                    return (false, "اعتماد الجودة لمسؤول الجودة المعيّن، وبديله مسؤول الإنتاج أو مدير المصنع.");
                if (stage.QualityStatus == "Approved") return (false, "الجودة معتمدة بالفعل.");
                stage.QualityStatus = "Approved";
                stage.QualityBy = username;
                stage.QualityAt = DateTime.Now;
                break;
            case "production":
                if (User?.IsInRole("ProductionManager") != true && User?.IsInRole("Admin") != true)
                    return (false, "اعتماد مدير الإنتاج لمدير الإنتاج.");
                if (stage.ProductionApprovedAt.HasValue) return (false, "اعتماد مدير الإنتاج مسجل بالفعل.");
                stage.ProductionApprovedBy = username;
                stage.ProductionApprovedAt = DateTime.Now;
                break;
            case "factory":
                if (User?.IsInRole("FactoryManager") != true && User?.IsInRole("Admin") != true)
                    return (false, "اعتماد مدير المصنع لمدير المصنع.");
                if (stage.FactoryApprovedAt.HasValue) return (false, "اعتماد مدير المصنع مسجل بالفعل.");
                stage.FactoryApprovedBy = username;
                stage.FactoryApprovedAt = DateTime.Now;
                break;
            default:
                return (false, "اعتماد غير معروف.");
        }
        await db.SaveChangesAsync();
        await _schedule.NotifyNextStageResponsibleAsync(stageId, username, isMaintenance: true);
        return (true, "سُجّل الاعتماد.");
    }

    public static bool FullyApproved(ProductionStage s) =>
        ProductionStageStatusRules.IsFullyApproved(s, isMaintenance: true);
}
