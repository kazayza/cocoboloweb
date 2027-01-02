using System.Data;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// تنفيذ حلقة صيانة مرتجعات التسليم (القسم 11.3/11.6). كل انتقال يُدقَّق،
/// وإغلاق الردّ النهائي يعيد بناء إسقاط الفاتورة بالدالة المشتركة
/// (DeliveryProjection) لأنه قد يُكملها دون حدث تسليم جديد.
/// تلف المناولة هنا تصنيف وتقارير فقط — لا خصم ولا أرصدة موظفين إطلاقًا (D9).
/// </summary>
public class DeliveryMaintenanceService : IDeliveryMaintenanceService
{
    private const string ActionStatusChanged = "MaintenanceStatusChanged";
    private const string ActionClosed        = "MaintenanceClosed";
    private const string ActionReclassified  = "MaintenanceReclassified";
    private const string TableName           = "DeliveryMaintenanceItems";

    private readonly IDbContextFactory<db24804Context> _factory;
    private readonly IAuditService _audit;
    private readonly NotificationService _notify;
    private readonly ILogger<DeliveryMaintenanceService> _logger;
    private readonly IHttpContextAccessor _http;

    public DeliveryMaintenanceService(
        IDbContextFactory<db24804Context> factory,
        IAuditService audit,
        NotificationService notify,
        ILogger<DeliveryMaintenanceService> logger,
        IHttpContextAccessor http)
    {
        _factory = factory;
        _audit = audit;
        _notify = notify;
        _logger = logger;
        _http = http;
    }

    private System.Security.Claims.ClaimsPrincipal? User => _http.HttpContext?.User;
    private static int _schemaEnsured;
    public static async Task EnsureSchemaAsync(db24804Context db)
    {
        if (System.Threading.Interlocked.Exchange(ref _schemaEnsured,1)==1) return;
        try {
            foreach (var sql in new[]{
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecision') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecision NVARCHAR(20) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionReason') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionReason NVARCHAR(500) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionBy') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionBy NVARCHAR(100) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionAt') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionAt DATETIME2 NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CreditAmount') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD CreditAmount DECIMAL(18,2) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CreditInvoiceId') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD CreditInvoiceId INT NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenReason') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenReason NVARCHAR(500) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenedBy') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenedBy NVARCHAR(100) NULL",
              "IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenedAt') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenedAt DATETIME2 NULL"})
                await db.Database.ExecuteSqlRawAsync(sql);
        } catch { System.Threading.Interlocked.Exchange(ref _schemaEnsured,0); throw; }
    }
    private async Task NotifyOrderAsync(string title,string msg,string actor,int maintId,params string[] roles)
    { foreach(var role in roles.Distinct(StringComparer.OrdinalIgnoreCase)) try{ await _notify.NotifyRoleAsync(title,msg,role,actor,"delivery-maintenance",TableName,maintId);}catch(Exception ex){_logger.LogWarning(ex,"notify {Role}",role);} }


    private static bool IsMissingStorageError(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException sql && (sql.Number == 208 || sql.Number == 207))
                return true;
        return false;
    }

    // ════════════════════════════════════════════════════════
    //                        القراءة
    // ════════════════════════════════════════════════════════

    public async Task<List<DeliveryMaintenanceItemDto>> GetQueueAsync(
        string? status, string? reasonClass, string? search, bool includeTerminal)
    {
        var actor = User;
        if (actor != null && !DeliveryPermissions.CanViewMaintenance(actor))
            return new List<DeliveryMaintenanceItemDto>();

        try
        {
            using var db = await _factory.CreateDbContextAsync();
            await EnsureSchemaAsync(db);
            var query = db.DeliveryMaintenanceItems.AsNoTracking()
                .Where(m => !m.IsVoided);

            if (!includeTerminal)
            {
                var inLoop = DeliveryMaintenanceStatuses.InLoop;
                query = query.Where(m => inLoop.Contains(m.Status));
            }
            if (!string.IsNullOrWhiteSpace(status))
                query = query.Where(m => m.Status == status);
            if (!string.IsNullOrWhiteSpace(reasonClass))
                query = query.Where(m => m.ReasonClass == reasonClass);

            var records = await query
                .OrderBy(m => m.CreatedAt)
                .Take(1000)
                .ToListAsync();
            if (records.Count == 0) return new List<DeliveryMaintenanceItemDto>();

            var txIds = records.Select(r => r.TransactionId).Distinct().ToList();
            var txs = await db.Transactions.AsNoTracking()
                .Where(t => txIds.Contains(t.TransactionId))
                .Select(t => new { t.TransactionId, t.ReferenceNumber, t.PartyId, t.TransactionType, t.InvoiceStatus, t.GrandTotal, t.PaidAmount })
                .ToListAsync();
            var txById = txs.ToDictionary(t => t.TransactionId);

            var partyIds = txs.Select(t => t.PartyId).Concat(records.Where(r => r.PartyId.HasValue).Select(r => r.PartyId!.Value)).Distinct().ToList();
            var partyById = await db.Parties.AsNoTracking()
                .Where(p => partyIds.Contains(p.PartyId))
                .Select(p => new { p.PartyId, p.PartyName })
                .ToDictionaryAsync(p => p.PartyId, p => p.PartyName);

            var detailIds = records.Where(r => r.TransactionDetailId.HasValue).Select(r => r.TransactionDetailId!.Value).Distinct().ToList();
            var productByDetail = await db.TransactionDetails.AsNoTracking()
                .Where(d => detailIds.Contains(d.DetailId))
                .Select(d => new { d.DetailId, ProductName = d.Product != null ? d.Product.ProductName : "" })
                .ToDictionaryAsync(d => d.DetailId, d => d.ProductName);

            var chargeIds = records.Where(r => r.AdditionalChargeId.HasValue)
                .Select(r => r.AdditionalChargeId!.Value).Distinct().ToList();
            var chargeById = chargeIds.Count == 0
                ? new Dictionary<int, AdditionalCharge>()
                : await db.AdditionalCharges.AsNoTracking()
                    .Where(c => chargeIds.Contains(c.ChargeId))
                    .ToDictionaryAsync(c => c.ChargeId);

            var empIds = records.Where(r => r.HandledByEmployeeId.HasValue)
                .Select(r => r.HandledByEmployeeId!.Value).Distinct().ToList();
            var empById = empIds.Count == 0
                ? new Dictionary<int, string>()
                : await db.Employees.AsNoTracking()
                    .Where(e => empIds.Contains(e.EmployeeId))
                    .Select(e => new { e.EmployeeId, e.FullName })
                    .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);

            var productIds = records.Where(r => r.ProductId.HasValue)
                .Select(r => r.ProductId!.Value).Distinct().ToList();
            var productNameById = productIds.Count == 0
                ? new Dictionary<int, string>()
                : await db.Products.AsNoTracking()
                    .Where(pr => productIds.Contains(pr.ProductId))
                    .Select(pr => new { pr.ProductId, pr.ProductName })
                    .ToDictionaryAsync(pr => pr.ProductId, pr => pr.ProductName);

            var maintIds = records.Select(r => r.MaintenanceId).ToList();
            var costLines = await db.MaintenanceCostLines.AsNoTracking()
                .Where(l => maintIds.Contains(l.MaintenanceId))
                .OrderBy(l => l.Id)
                .ToListAsync();
            var linesByMaint = costLines.GroupBy(l => l.MaintenanceId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var respIds = records.Where(r => r.ResponsibleEmployeeId.HasValue)
                .Select(r => r.ResponsibleEmployeeId!.Value).Distinct().ToList();
            var respById = respIds.Count == 0
                ? new Dictionary<int, string>()
                : await db.Employees.AsNoTracking()
                    .Where(e => respIds.Contains(e.EmployeeId))
                    .Select(e => new { e.EmployeeId, e.FullName })
                    .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);

            var maintInvoiceIds = records.Where(r => r.MaintenanceInvoiceId.HasValue)
                .Select(r => r.MaintenanceInvoiceId!.Value).Distinct().ToList();
            var maintInvoiceById = maintInvoiceIds.Count == 0
                ? new Dictionary<int, (string? ReferenceNumber, decimal Remaining)>()
                : (await db.Transactions.AsNoTracking()
                    .Where(t => maintInvoiceIds.Contains(t.TransactionId))
                    .Select(t => new { t.TransactionId, t.ReferenceNumber, Remaining = t.GrandTotal - t.PaidAmount })
                    .ToListAsync())
                    .ToDictionary(t => t.TransactionId, t => (t.ReferenceNumber, t.Remaining));

            var canSeeCost = actor != null && DeliveryPermissions.CanSeeRepairCost(actor);
            var canSeeSalesAmounts = actor != null && DeliveryPermissions.CanSeeSalesAmounts(actor);

            var dtos = records.Select(m => new DeliveryMaintenanceItemDto
            {
                MaintenanceId       = m.MaintenanceId,
                DeliveryItemId      = m.DeliveryItemId ?? 0,
                DeliveryId          = m.DeliveryId ?? 0,
                TransactionId       = m.TransactionId,
                TransactionRef      = txById.TryGetValue(m.TransactionId, out var tx) ? tx.ReferenceNumber : null,
                TransactionType     = txById.TryGetValue(m.TransactionId, out var txType) ? txType.TransactionType : null,
                LinkedInvoicePaidInFull = txById.TryGetValue(m.TransactionId, out var txPaid)
                    && txPaid.TransactionType == TransactionTypes.Sale
                    && txPaid.InvoiceStatus != InvoiceStatuses.Cancelled
                    && txPaid.GrandTotal > 0 && txPaid.PaidAmount >= txPaid.GrandTotal,
                PartyName           = txById.TryGetValue(m.TransactionId, out var tx2)
                                      && partyById.TryGetValue(tx2.PartyId, out var pn) ? pn
                                      : (m.PartyId.HasValue && partyById.TryGetValue(m.PartyId.Value, out var pn3) ? pn3 : null),
                TransactionDetailId = m.TransactionDetailId ?? 0,
                ProductName         = m.TransactionDetailId.HasValue && productByDetail.TryGetValue(m.TransactionDetailId.Value, out var pr) ? pr : (m.ProductId.HasValue && productNameById.TryGetValue(m.ProductId.Value, out var pn2) ? pn2 : ""),
                Quantity            = m.Quantity,
                ReasonClass         = m.ReasonClass,
                IssueDescription    = m.IssueDescription,
                Status              = m.Status,
                Billable            = m.Billable,
                AdditionalChargeId  = m.AdditionalChargeId,
                ChargeStatus        = canSeeSalesAmounts && m.AdditionalChargeId.HasValue
                                      && chargeById.TryGetValue(m.AdditionalChargeId.Value, out var ch) ? ch.Status : null,
                ChargeAmount        = canSeeSalesAmounts && m.AdditionalChargeId.HasValue
                                      && chargeById.TryGetValue(m.AdditionalChargeId.Value, out var ch2) ? ch2.ChargeAmount : null,
                RepairCost          = canSeeCost ? m.RepairCost : null,
                RepairCostNotes     = canSeeCost ? m.RepairCostNotes : null,
                HandledByEmployeeId = m.HandledByEmployeeId,
                HandledByEmployeeName = m.HandledByEmployeeId.HasValue
                                      && empById.TryGetValue(m.HandledByEmployeeId.Value, out var en) ? en : null,
                CreatedAt           = m.CreatedAt,
                StartedAt           = m.StartedAt,
                ReadyAt             = m.ReadyAt,
                ClosedAt            = m.ClosedAt,
                StatusBy            = m.StatusBy,
                ResolutionNotes     = m.ResolutionNotes,
                IsVoided            = m.IsVoided,
                Source              = m.Source,
                ComplaintId         = m.ComplaintId,
                ProductId           = m.ProductId,
                CostBearer          = m.CostBearer,
                QuoteAmount         = canSeeSalesAmounts ? m.QuoteAmount : null,
                QuoteStatus         = m.QuoteStatus,
                MaintenanceInvoiceId = m.MaintenanceInvoiceId,
                MaintenanceInvoiceRef = m.MaintenanceInvoiceId.HasValue
                    && maintInvoiceById.TryGetValue(m.MaintenanceInvoiceId.Value, out var mi) ? mi.ReferenceNumber : null,
                MaintenanceInvoiceRemaining = canSeeSalesAmounts && m.MaintenanceInvoiceId.HasValue
                    && maintInvoiceById.TryGetValue(m.MaintenanceInvoiceId.Value, out var mi2) ? mi2.Remaining : null,
                ResponsibleEmployeeId = m.ResponsibleEmployeeId,
                ResponsibleEmployeeName = m.ResponsibleEmployeeId.HasValue
                    && respById.TryGetValue(m.ResponsibleEmployeeId.Value, out var rn) ? rn : null,
                PenaltyId           = m.PenaltyId,
                PenaltyDecision     = m.PenaltyDecision,
                PenaltyDecidedBy    = m.PenaltyDecidedBy,
                PenaltyWaiveReason  = m.PenaltyWaiveReason,
                DueDate             = m.DueDate,
                StagePlanDecision   = m.StagePlanDecision,
                CreditAmount        = canSeeSalesAmounts ? m.CreditAmount : null,
                CreditInvoiceId     = m.CreditInvoiceId,
                ClientDeliveredAt   = m.ClientDeliveredAt,
                CostLines           = canSeeCost && linesByMaint.TryGetValue(m.MaintenanceId, out var ls)
                    ? ls.Select(l => new MaintenanceCostLineDto
                      {
                          Id = l.Id, MaintenanceId = l.MaintenanceId, LineType = l.LineType,
                          Description = l.Description, Amount = l.Amount,
                          CreatedBy = l.CreatedBy, CreatedAt = l.CreatedAt
                      }).ToList()
                    : new List<MaintenanceCostLineDto>()
            }).ToList();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                dtos = dtos.Where(d =>
                    (d.TransactionRef ?? "").ContainsArabic(s)
                    || (d.PartyName ?? "").ContainsArabic(s)
                    || d.ProductName.ContainsArabic(s)
                    || d.TransactionId.ToString() == s).ToList();
            }

            // داخل الحلقة أولًا (الأقدم أولًا — طابور عمل)، ثم المنتهية بالأحدث إغلاقًا
            return dtos
                .OrderBy(d => d.IsTerminal ? 1 : 0)
                .ThenBy(d => d.IsTerminal ? DateTime.MaxValue : d.CreatedAt)
                .ThenByDescending(d => d.ClosedAt ?? DateTime.MinValue)
                .Take(500)
                .ToList();
        }
        catch (Exception ex) when (IsMissingStorageError(ex))
        {
            _logger.LogWarning("Delivery maintenance storage is missing — queue empty until delivery-outcomes.sql runs.");
            return new List<DeliveryMaintenanceItemDto>();
        }
    }

    // ════════════════════════════════════════════════════════
    //                       الانتقالات
    // ════════════════════════════════════════════════════════

    private async Task<(DeliveryMaintenanceItem? Rec, string? Error)> LoadForTransitionAsync(
        db24804Context db, int maintenanceId)
    {
        await EnsureSchemaAsync(db);
        var rec = await db.DeliveryMaintenanceItems
            .FirstOrDefaultAsync(m => m.MaintenanceId == maintenanceId);
        if (rec == null) return (null, "سجل الصيانة غير موجود.");
        if (rec.IsVoided) return (null, "سجل الصيانة ملغي.");
        if (DeliveryMaintenanceStatuses.IsTerminal(rec.Status))
            return (null, $"سجل الصيانة منتهٍ بحالة «{DeliveryMaintenanceStatuses.NameOf(rec.Status)}» — لا انتقالات بعدها.");
        return (rec, null);
    }

    private async Task AuditTransitionAsync(
        DeliveryMaintenanceItem rec, string action, string oldStatus, string userName, object? extra = null)
    {
        try
        {
            await _audit.LogAsync<object>(TableName, action, rec.MaintenanceId.ToString(),
                new { Status = oldStatus },
                new
                {
                    rec.Status, rec.Quantity, rec.ReasonClass, rec.TransactionId,
                    rec.RepairCost, rec.ResolutionNotes, Extra = extra
                }, userName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit failed for maintenance {Id}", rec.MaintenanceId);
        }
    }


    /// <summary>لا جاهزية قبل قرار خطة مسجل واعتماد الجودة والمديرين لكل مرحلة.</summary>
    private async Task<string?> StagePlanBlockAsync(db24804Context db, int maintenanceId)
    {
        var rec = await db.DeliveryMaintenanceItems.AsNoTracking().FirstOrDefaultAsync(m=>m.MaintenanceId==maintenanceId);
        if (rec == null) return "سجل الصيانة غير موجود.";
        var planId = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanKind == MaintenanceStagePlanService.KindMaintenance && p.MaintenanceId == maintenanceId)
            .Select(p => (int?)p.PlanId).FirstOrDefaultAsync();
        if (planId == null)
            return rec.StagePlanDecision == "NoPlan" ? null
                : "احسم قرار خطة المراحل أولًا: خطة مراحل أو لا يحتاج خطة بسبب مسجل.";
        var stages = await db.ProductionStages.AsNoTracking().Where(x=>x.PlanId==planId).OrderBy(x=>x.SortOrder).ToListAsync();
        var bad = stages.FirstOrDefault(x=>x.Status!="Done" || x.QualityStatus!="Approved" || x.ProductionApprovedAt==null || x.FactoryApprovedAt==null);
        return bad==null ? null : $"مرحلة «{bad.StageName}» لم تكتمل باعتماد الجودة ومديري الإنتاج والمصنع بعد.";
    }
    public async Task<(bool Success,string Message)> SetStagePlanDecisionAsync(int maintenanceId,bool needsPlan,string? reason,string userName)
    {
        if (User==null || !DeliveryPermissions.CanTransitionMaintenance(User)) return (false,"قرار خطة المراحل لمدير الإنتاج ومدير المصنع والمدير.");
        if (!needsPlan && string.IsNullOrWhiteSpace(reason)) return (false,"سبب عدم الحاجة لخطة مراحل إلزامي.");
        using var db=await _factory.CreateDbContextAsync();
        var (rec,error)=await LoadForTransitionAsync(db,maintenanceId); if(rec==null) return (false,error!);
        rec.StagePlanDecision=needsPlan?"Plan":"NoPlan"; rec.StagePlanDecisionReason=reason?.Trim(); rec.StagePlanDecisionBy=userName; rec.StagePlanDecisionAt=DateTime.Now; rec.StatusBy=userName;
        await db.SaveChangesAsync(); await AuditTransitionAsync(rec,"MaintenanceStagePlanDecision",rec.Status,userName,new{rec.StagePlanDecision,Reason=reason});
        return (true,needsPlan?"سُجل أن الأمر يحتاج خطة مراحل — أنشئها الآن.":"سُجل أن الأمر لا يحتاج خطة مراحل.");
    }
    public async Task<(bool Success,string Message)> ReopenAsync(int maintenanceId,string reason,string userName)
    {
        if (User==null || !DeliveryPermissions.CanCloseMaintenanceByCredit(User)) return (false,"إعادة فتح الصيانة للمدير ومدير الحسابات فقط.");
        if (string.IsNullOrWhiteSpace(reason)) return (false,"سبب إعادة الفتح إلزامي.");
        using var db=await _factory.CreateDbContextAsync(); await EnsureSchemaAsync(db);
        var rec=await db.DeliveryMaintenanceItems.FirstOrDefaultAsync(m=>m.MaintenanceId==maintenanceId);
        if(rec==null||rec.IsVoided) return (false,"سجل الصيانة غير موجود.");
        if(!DeliveryMaintenanceStatuses.IsTerminal(rec.Status)) return (false,"الأمر مفتوح أصلًا.");
        var old=rec.Status; rec.Status=DeliveryMaintenanceStatuses.Pending; rec.ClosedAt=null; rec.ClientDeliveredAt=null; rec.ReopenReason=reason.Trim(); rec.ReopenedBy=userName; rec.ReopenedAt=DateTime.Now; rec.StatusBy=userName;
        if(rec.ComplaintId.HasValue){var c=await db.Complaints.FirstOrDefaultAsync(x=>x.ComplaintId==rec.ComplaintId.Value); if(c!=null && (c.Status==4||c.Status==5)){c.Status=2;c.SolvedDate=null;}}
        await db.SaveChangesAsync(); await AuditTransitionAsync(rec,"MaintenanceReopened",old,userName,new{Reason=reason.Trim()});
        await NotifyOrderAsync("أُعيد فتح أمر صيانة",$"أمر الصيانة #{rec.MaintenanceId} أُعيد فتحه: {reason.Trim()}",userName,rec.MaintenanceId,SystemRoles.ProductionManager,SystemRoles.FactoryManager,SystemRoles.DeliveryOfficer);
        return (true,"أُعيد فتح أمر الصيانة.");
    }

    public async Task<(bool Success, string Message)> StartAsync(
        int maintenanceId, int? handledByEmployeeId, string userName)
    {
        if (User == null || !DeliveryPermissions.CanTransitionMaintenance(User))
            return (false, "بدء الصيانة متاح لمدير الإنتاج ومدير المصنع والمدير.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.Status != DeliveryMaintenanceStatuses.Pending)
            return (false, "بدء الصيانة من حالة «بانتظار الصيانة» فقط.");
        if (rec.StagePlanDecision == null)
            return (false, "احسم قرار خطة المراحل أولًا: خطة مراحل أو لا يحتاج خطة بسبب مسجل.");

        var old = rec.Status;
        rec.Status = DeliveryMaintenanceStatuses.InProgress;
        rec.StartedAt = DateTime.Now;
        rec.StatusBy = userName;
        if (handledByEmployeeId.HasValue) rec.HandledByEmployeeId = handledByEmployeeId;
        await db.SaveChangesAsync();

        await AuditTransitionAsync(rec, ActionStatusChanged, old, userName);
        return (true, "بدأت صيانة البند.");
    }

    public async Task<(bool Success, string Message)> MarkReadyAsync(
        int maintenanceId, decimal? repairCost, string? repairCostNotes,
        int? handledByEmployeeId, string userName)
    {
        if (User == null || !DeliveryPermissions.CanTransitionMaintenance(User))
            return (false, "تعليم الجاهزية متاح لمدير الإنتاج ومدير المصنع والمدير.");
        if (repairCost.HasValue && !DeliveryPermissions.CanSeeRepairCost(User))
            return (false, "إدخال تكلفة الإصلاح متاح لأدوار الإدارة والحسابات والإنتاج والمصنع فقط.");
        if (repairCost is < 0) return (false, "تكلفة الإصلاح لا يمكن أن تكون سالبة.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.Status != DeliveryMaintenanceStatuses.Pending
            && rec.Status != DeliveryMaintenanceStatuses.InProgress)
            return (false, "الجاهزية من «بانتظار الصيانة» أو «قيد الصيانة» فقط.");
        if (rec.CostBearer == null)
            return (false, "حدّد متحمّل التكلفة أولًا: على الشركة أم على العميل.");
        if (await StagePlanBlockAsync(db, maintenanceId) is string readyBlock)
            return (false, readyBlock);

        var old = rec.Status;
        rec.Status = DeliveryMaintenanceStatuses.ReadyForRedelivery;
        rec.ReadyAt = DateTime.Now;
        rec.StatusBy = userName;
        if (repairCost.HasValue) rec.RepairCost = repairCost;
        if (!string.IsNullOrWhiteSpace(repairCostNotes)) rec.RepairCostNotes = repairCostNotes.Trim();
        if (handledByEmployeeId.HasValue) rec.HandledByEmployeeId = handledByEmployeeId;
        await db.SaveChangesAsync();

        await AuditTransitionAsync(rec, ActionStatusChanged, old, userName);
        await NotifyReadyAsync(db, rec, userName);
        return (true, "البند جاهز لإعادة التسليم — أُشعر البائع ومسؤول التسليمات.");
    }

    public async Task<(bool Success, string Message)> MarkUnrepairableAsync(
        int maintenanceId, string? notes, string userName)
    {
        if (User == null || !DeliveryPermissions.CanTransitionMaintenance(User))
            return (false, "تعليم التعذّر متاح لمدير الإنتاج ومدير المصنع والمدير.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);

        var old = rec.Status;
        rec.Status = DeliveryMaintenanceStatuses.Unrepairable;
        rec.StatusBy = userName;
        if (!string.IsNullOrWhiteSpace(notes)) rec.ResolutionNotes = notes.Trim();
        await db.SaveChangesAsync();

        await AuditTransitionAsync(rec, ActionStatusChanged, old, userName);
        await NotifyOrderAsync("تعذّر إصلاح صيانة",$"أمر الصيانة #{rec.MaintenanceId} تعذّر إصلاحه وبانتظار قرار الرد النهائي.",userName,rec.MaintenanceId,SystemRoles.AccountManager,SystemRoles.ProductionManager,SystemRoles.FactoryManager);
        return (true, "عُلّم البند «تعذّر إصلاحه» — بانتظار قرار الرد النهائي من الإدارة/الحسابات.");
    }

    public async Task<(bool Success, string Message)> CloseByCreditAsync(
        int maintenanceId, string? notes, string userName)
    {
        if (User == null || !DeliveryPermissions.CanCloseMaintenanceByCredit(User))
            return (false, "الإغلاق بردّ نهائي/رصيد متاح للمدير ومدير الحسابات فقط (قرار مالي الأثر).");

        using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
            if (rec == null) return (false, error!);
            if (rec.Status != DeliveryMaintenanceStatuses.Unrepairable)
                return (false, "الإغلاق بردّ نهائي يأتي بعد تعليم «تعذّر إصلاحه» (قرار لكل حالة — D11).");
            if (await StagePlanBlockAsync(db, maintenanceId) is string creditBlock)
                return (false, creditBlock);

            if (rec.CreditInvoiceId == null)
            {
                var inv0 = await db.Transactions.FirstOrDefaultAsync(t=>t.TransactionId==rec.TransactionId);
                if (inv0 == null) return (false,"الفاتورة الأصلية غير موجودة.");
                decimal amount = 0;
                if (rec.TransactionDetailId.HasValue)
                {
                    var d = await db.TransactionDetails.AsNoTracking().FirstOrDefaultAsync(x=>x.DetailId==rec.TransactionDetailId.Value);
                    if (d != null) amount = d.UnitPrice * rec.Quantity;
                }
                if (amount <= 0) amount = inv0.GrandTotal;
                var year=DateTime.Now.Year; var prefix=$"INV-{year}-";
                var lastRef=await db.Transactions.AsNoTracking().Where(t=>t.TransactionType==TransactionTypes.Sale&&t.ReferenceNumber!=null&&t.ReferenceNumber.StartsWith(prefix)).OrderByDescending(t=>t.TransactionId).Select(t=>t.ReferenceNumber).FirstOrDefaultAsync();
                var next=1; if(!string.IsNullOrEmpty(lastRef)){var pp=lastRef.Split('-'); if(pp.Length==3&&int.TryParse(pp[2],out var n)) next=n+1;}
                var credit=new Transaction{TransactionDate=DateTime.Now,PartyId=rec.PartyId??inv0.PartyId,TransactionType=TransactionTypes.Sale,WarehouseId=inv0.WarehouseId,BranchId=inv0.BranchId,ReferenceNumber=$"{prefix}{next:D5}",ReferenceType=$"MaintenanceCreditOf:{rec.MaintenanceId}",EmpId=inv0.EmpId,DueDate=DateTime.Today,TotalAmount=-amount,NetTotalAmount=-amount,PaidAmount=0,TotalChargesAmount=0,GrandTotal=-amount,Notes=$"رصيد عميل — رد نهائي صيانة #{rec.MaintenanceId} على الفاتورة {inv0.ReferenceNumber}",InvoiceStatus=InvoiceStatuses.Open,IsDelivered=true,CreatedBy=userName,CreatedAt=DateTime.Now};
                db.Transactions.Add(credit); await db.SaveChangesAsync();
                rec.CreditAmount=amount; rec.CreditInvoiceId=credit.TransactionId;
            }
            var old = rec.Status;
            rec.Status = DeliveryMaintenanceStatuses.ClosedByCredit;
            rec.ClosedAt = DateTime.Now;
            rec.StatusBy = userName;
            if (!string.IsNullOrWhiteSpace(notes)) rec.ResolutionNotes = notes.Trim();
            await db.SaveChangesAsync();

            // التسوية قد تُكمل الفاتورة دون حدث جديد — إعادة بناء إسقاطها هنا
            var invoice = await db.Transactions
                .FirstOrDefaultAsync(t => t.TransactionId == rec.TransactionId);
            if (invoice != null)
            {
                await DeliveryProjection.RecomputeAsync(db, invoice);
                await db.SaveChangesAsync();
            }
            await tx.CommitAsync();

            await AuditTransitionAsync(rec, ActionClosed, old, userName,
                new { Resolution = "FinalReturnCredit" });
            await NotifyOrderAsync("أُغلق أمر صيانة برد نهائي",$"أمر الصيانة #{rec.MaintenanceId} أُغلق برد نهائي وسُجل حق العميل {rec.CreditAmount:N2} ج.م رصيدًا له.",userName,rec.MaintenanceId,SystemRoles.AccountManager,SystemRoles.Sales,SystemRoles.DeliveryOfficer);
            return (true, $"أُغلق البند بردّ نهائي وسُجل حق العميل {rec.CreditAmount:N2} ج.م رصيدًا له.");
        }
        catch (Exception ex) when (IsMissingStorageError(ex))
        {
            return (false, "إغلاق بند الصيانة غير متاح حاليًا. تواصل مع مدير النظام.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CloseByCredit failed for maintenance {Id}", maintenanceId);
            return (false, $"حدث خطأ أثناء الإغلاق: {UserFacingError.Message(ex)}");
        }
    }

    public async Task<(bool Success, string Message)> CancelAsync(
        int maintenanceId, string reason, string userName)
    {
        if (User == null || !DeliveryPermissions.CanCloseMaintenanceByCredit(User))
            return (false, "إلغاء طلب الصيانة متاح للمدير ومدير الحسابات.");
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "سبب الإلغاء إلزامي.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);

        var old = rec.Status;
        rec.Status = DeliveryMaintenanceStatuses.Cancelled;
        rec.ClosedAt = DateTime.Now;
        rec.StatusBy = userName;
        rec.ResolutionNotes = reason.Trim();
        await db.SaveChangesAsync();

        await AuditTransitionAsync(rec, ActionStatusChanged, old, userName,
            new { Cancelled = true, Reason = reason.Trim() });
        await NotifyOrderAsync("أُلغي أمر صيانة",$"أمر الصيانة #{rec.MaintenanceId} أُلغي: {reason.Trim()}",userName,rec.MaintenanceId,SystemRoles.ProductionManager,SystemRoles.FactoryManager,SystemRoles.DeliveryOfficer);
        return (true, "أُلغي طلب الصيانة — كمية البند عادت «بانتظار التسليم» كما هي.");
    }

    public async Task<(bool Success, string Message)> ReclassifyAsync(
        int maintenanceId, string newClass, string reason, string userName)
    {
        if (User == null || !DeliveryPermissions.CanReclassifyMaintenance(User))
            return (false, "إعادة تصنيف العيب متاحة للمدير ومدير الحسابات ومدير الإنتاج فقط (D12).");
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "سبب إعادة التصنيف إلزامي — التصنيف يوزّع المسؤولية بين المصنع وعمالة التسليم.");
        if (newClass != DeliveryDispositions.ManufacturingDefect
            && newClass != DeliveryDispositions.HandlingDamage
            && newClass != DeliveryDispositions.CustomerModification)
            return (false, "تصنيف غير معروف.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.ReasonClass == newClass)
            return (false, "السجل مصنّف بهذا التصنيف أصلًا.");

        var oldClass = rec.ReasonClass;
        rec.ReasonClass = newClass;
        rec.Billable = newClass == DeliveryDispositions.CustomerModification;
        rec.StatusBy = userName;
        await db.SaveChangesAsync();

        try
        {
            await _audit.LogAsync<object>(TableName, ActionReclassified, rec.MaintenanceId.ToString(),
                new { ReasonClass = oldClass },
                new { ReasonClass = newClass, Reason = reason.Trim(), rec.TransactionId, rec.Quantity },
                userName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit failed for reclassified maintenance {Id}", maintenanceId);
        }

        return (true, $"أُعيد تصنيف الرجوع من «{DeliveryDispositions.NameOf(oldClass)}» إلى «{DeliveryDispositions.NameOf(newClass)}» ووثّق السبب في التدقيق.");
    }

    // ════════════════════════════════════════════════════════
    //   نظام الصيانة 2026-12-16 — أوامر من شكوى/مباشر
    // ════════════════════════════════════════════════════════

    /// <summary>موعد الحل/التسليم: ما اختاره المستخدم، والفارغ = اليوم + 7 أيام تلقائيًا</summary>
    public static DateTime ResolveDueDate(DateTime? dueDate) =>
        (dueDate ?? DateTime.Today.AddDays(7)).Date;

    private async Task NotifyMaintenanceAsync(string title, string message, string actorUserName,
        int transactionId, params string[] roles)
    {
        foreach (var role in roles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await _notify.NotifyRoleAsync(title, message, role, actorUserName,
                    "delivery-maintenance", TableName, transactionId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Maintenance notification failed for role {Role}", role);
            }
        }
    }

    // إنشاء أمر الصيانة: مهمتان منفصلتان بلا تكرار — التكلفة لمدير الحسابات
    // والمصنع، والمتسبب للجزاء لمدير الإنتاج وعمليات الموارد البشرية.
    // مسؤول التسليمات وحده يتلقى الإشعار التشغيلي العام كما كان.
    private async Task NotifyMaintenanceCreatedAsync(
        db24804Context db, DeliveryMaintenanceItem rec, Transaction invoice, string actorUserName)
    {
        var partyId = rec.PartyId ?? invoice.PartyId;
        var clientName = await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId)
            .Select(p => p.PartyName)
            .FirstOrDefaultAsync() ?? "غير محدد";
        var reference = invoice.ReferenceNumber ?? $"#{invoice.TransactionId}";
        var due = rec.DueDate.HasValue ? $" — موعد الحل {rec.DueDate:yyyy/MM/dd}" : "";
        var subject = $"أمر صيانة #{rec.MaintenanceId} للعميل {clientName} على الفاتورة {reference}{due}.";

        var notices = new[]
        {
            ("تحديد تكلفة أمر صيانة",
                $"{subject} حدّد بنود تكلفة الصيانة ومتحمّلها من شاشة متابعة الصيانة.",
                new[] { SystemRoles.AccountManager, "factory", SystemRoles.FactoryManager }),
            ("تحديد متسبب أمر صيانة للجزاء",
                $"{subject} حدّد المتسبب حتى يُحسم جزاؤه أو إعفاؤه.",
                new[] { SystemRoles.ProductionManager, SystemRoles.HrOperation }),
            ("أمر صيانة جديد",
                subject,
                new[] { SystemRoles.DeliveryOfficer })
        };

        foreach (var (title, message, roles) in notices)
        foreach (var role in roles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await _notify.NotifyRoleAsync(title, message, role, actorUserName,
                    "delivery-maintenance", TableName, rec.MaintenanceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Maintenance-created notification failed for role {Role}, order {Id}",
                    role, rec.MaintenanceId);
            }
        }
    }

    public async Task<(bool Success, string Message, int? MaintenanceId)> CreateFromComplaintAsync(
        int complaintId, string? issue, DateTime? dueDate, string userName)
    {
        if (User == null || !DeliveryPermissions.CanCreateMaintenanceOrder(User))
            return (false, "إنشاء أمر صيانة غير متاح لدورك.", null);

        using var db = await _factory.CreateDbContextAsync();
        var complaint = await db.Complaints.FirstOrDefaultAsync(c => c.ComplaintId == complaintId);
        if (complaint == null) return (false, "الشكوى غير موجودة.", null);
        if (complaint.TransactionId == null)
            return (false, "الشكوى غير مرتبطة بفاتورة بيع — اربطها بفاتورة أولًا حتى يُحمَّل الأمر عليها.", null);

        var existing = await db.DeliveryMaintenanceItems.AsNoTracking()
            .AnyAsync(m => m.ComplaintId == complaintId && !m.IsVoided
                           && !DeliveryMaintenanceStatuses.Terminal.Contains(m.Status));
        if (existing) return (false, "يوجد أمر صيانة مفتوح لهذه الشكوى أصلًا.", null);

        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == complaint.TransactionId.Value);
        if (invoice == null) return (false, "فاتورة الشكوى غير موجودة.", null);

        var rec = new DeliveryMaintenanceItem
        {
            Source = MaintenanceVocab.SourceComplaint,
            ComplaintId = complaintId,
            PartyId = complaint.PartyId,
            ProductId = complaint.ProductId,
            TransactionId = invoice.TransactionId,
            Quantity = 1,
            ReasonClass = DeliveryDispositions.ManufacturingDefect,
            IssueDescription = string.IsNullOrWhiteSpace(issue)
                ? complaint.Subject : issue.Trim(),
            Status = DeliveryMaintenanceStatuses.Pending,
            DueDate = ResolveDueDate(dueDate),
            CreatedBy = userName,
            CreatedAt = DateTime.Now,
            StatusBy = userName
        };
        db.DeliveryMaintenanceItems.Add(rec);
        complaint.Status = 2; // قيد الحل
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenanceOrderCreated", "", userName,
            new { Source = rec.Source, ComplaintId = complaintId, rec.DueDate });
        await NotifyMaintenanceCreatedAsync(db, rec, invoice, userName);
        return (true, $"أُنشئ أمر الصيانة #{rec.MaintenanceId} من الشكوى.", rec.MaintenanceId);
    }

    public async Task<(bool Success, string Message, int? MaintenanceId)> CreateDirectAsync(
        string invoiceRefOrId, string? issue, DateTime? dueDate, string userName)
    {
        if (User == null || !DeliveryPermissions.CanCreateMaintenanceOrder(User))
            return (false, "إنشاء أمر صيانة غير متاح لدورك.", null);
        if (string.IsNullOrWhiteSpace(invoiceRefOrId))
            return (false, "اكتب رقم فاتورة البيع.", null);
        if (string.IsNullOrWhiteSpace(issue))
            return (false, "اكتب وصف العيب.", null);

        using var db = await _factory.CreateDbContextAsync();
        var key = invoiceRefOrId.Trim();
        var invoice = int.TryParse(key, out var id)
            ? await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.TransactionId == id)
            : await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.ReferenceNumber == key);
        if (invoice == null) return (false, "فاتورة البيع غير موجودة بهذا الرقم.", null);
        if (invoice.TransactionType != TransactionTypes.Sale)
            return (false, "أمر الصيانة يُنشأ على فاتورة بيع فقط.", null);

        var rec = new DeliveryMaintenanceItem
        {
            Source = MaintenanceVocab.SourceDirect,
            PartyId = invoice.PartyId,
            TransactionId = invoice.TransactionId,
            Quantity = 1,
            ReasonClass = DeliveryDispositions.ManufacturingDefect,
            IssueDescription = issue.Trim(),
            Status = DeliveryMaintenanceStatuses.Pending,
            DueDate = ResolveDueDate(dueDate),
            CreatedBy = userName,
            CreatedAt = DateTime.Now,
            StatusBy = userName
        };
        db.DeliveryMaintenanceItems.Add(rec);
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenanceOrderCreated", "", userName,
            new { Source = rec.Source });
        await NotifyMaintenanceCreatedAsync(db, rec, invoice, userName);
        return (true, $"أُنشئ أمر الصيانة #{rec.MaintenanceId}.", rec.MaintenanceId);
    }

    public async Task<List<MaintenanceClientOptionDto>> SearchMaintenanceClientsAsync(string term)
    {
        if (User == null || !DeliveryPermissions.CanCreateMaintenanceOrder(User))
            return new List<MaintenanceClientOptionDto>();
        term = (term ?? "").Trim();
        if (term.Length < 2) return new List<MaintenanceClientOptionDto>();

        using var db = await _factory.CreateDbContextAsync();
        // عملاء لهم فاتورة بيع واحدة على الأقل — البحث بالاسم أو الهاتفين
        var rows = await db.Parties.AsNoTracking()
            .Where(p => db.Transactions.Any(t => t.PartyId == p.PartyId
                                                    && t.TransactionType == TransactionTypes.Sale))
            .Where(StringExtensions.NormalizedContains<Party>(x => x.PartyName, StringExtensions.SearchLikePattern(term))
                    .Or(StringExtensions.PhoneContains<Party>(x => x.Phone, term.PhoneDigits()))
                    .Or(StringExtensions.PhoneContains<Party>(x => x.Phone2, term.PhoneDigits())))
            .OrderBy(p => p.PartyName)
            .Take(20)
            .Select(p => new MaintenanceClientOptionDto
            {
                PartyId = p.PartyId,
                PartyName = p.PartyName,
                Phone = p.Phone ?? p.Phone2,
                SaleInvoicesCount = db.Transactions.Count(t => t.PartyId == p.PartyId
                                                                && t.TransactionType == TransactionTypes.Sale)
            })
            .ToListAsync();
        return rows;
    }

    public async Task<List<MaintenanceInvoiceOptionDto>> GetClientSaleInvoicesAsync(int partyId)
    {
        if (User == null || !DeliveryPermissions.CanCreateMaintenanceOrder(User))
            return new List<MaintenanceInvoiceOptionDto>();

        using var db = await _factory.CreateDbContextAsync();
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.PartyId == partyId && t.TransactionType == TransactionTypes.Sale)
            .OrderByDescending(t => t.TransactionDate)
            .Take(50)
            .Select(t => new MaintenanceInvoiceOptionDto
            {
                TransactionId = t.TransactionId,
                ReferenceNumber = t.ReferenceNumber ?? ("#" + t.TransactionId),
                TransactionDate = t.TransactionDate
            })
            .ToListAsync();
        if (invoices.Count == 0) return invoices;

        var ids = invoices.Select(i => i.TransactionId).ToList();
        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => ids.Contains(d.TransactionId))
            .Select(d => new
            {
                d.TransactionId,
                d.DetailId,
                d.ProductId,
                ProductName = d.Product.ProductName,
                d.Quantity
            })
            .ToListAsync();
        foreach (var inv in invoices)
            inv.Products = details.Where(d => d.TransactionId == inv.TransactionId)
                .Select(d => new MaintenanceProductOptionDto
                {
                    DetailId = d.DetailId,
                    ProductId = d.ProductId,
                    ProductName = d.ProductName,
                    Quantity = d.Quantity
                }).ToList();
        return invoices;
    }

    public async Task<(bool Success, string Message, int? MaintenanceId)> CreateDirectBySelectionAsync(
        int transactionId, int? transactionDetailId, string? issue, DateTime? dueDate, string userName)
    {
        if (User == null || !DeliveryPermissions.CanCreateMaintenanceOrder(User))
            return (false, "إنشاء أمر صيانة غير متاح لدورك.", null);
        if (string.IsNullOrWhiteSpace(issue))
            return (false, "اكتب وصف العيب.", null);

        using var db = await _factory.CreateDbContextAsync();
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (invoice == null) return (false, "فاتورة البيع غير موجودة.", null);
        if (invoice.TransactionType != TransactionTypes.Sale)
            return (false, "أمر الصيانة يُنشأ على فاتورة بيع فقط.", null);

        int? productId = null;
        if (transactionDetailId.HasValue)
        {
            var detail = await db.TransactionDetails.AsNoTracking()
                .FirstOrDefaultAsync(d => d.DetailId == transactionDetailId.Value
                                          && d.TransactionId == transactionId);
            if (detail == null) return (false, "المنتج المختار لا ينتمي لهذه الفاتورة.", null);
            productId = detail.ProductId;
        }

        var rec = new DeliveryMaintenanceItem
        {
            Source = MaintenanceVocab.SourceDirect,
            PartyId = invoice.PartyId,
            ProductId = productId,
            TransactionId = invoice.TransactionId,
            TransactionDetailId = transactionDetailId,
            Quantity = 1,
            ReasonClass = DeliveryDispositions.ManufacturingDefect,
            IssueDescription = issue.Trim(),
            Status = DeliveryMaintenanceStatuses.Pending,
            DueDate = ResolveDueDate(dueDate),
            CreatedBy = userName,
            CreatedAt = DateTime.Now,
            StatusBy = userName
        };
        db.DeliveryMaintenanceItems.Add(rec);
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenanceOrderCreated", "", userName,
            new { Source = rec.Source, rec.TransactionDetailId, rec.DueDate });
        await NotifyMaintenanceCreatedAsync(db, rec, invoice, userName);
        return (true, $"أُنشئ أمر الصيانة #{rec.MaintenanceId} — موعد الحل {rec.DueDate:yyyy/MM/dd}.", rec.MaintenanceId);
    }

    public async Task<(bool Success, string Message)> SetCostBearerAsync(
        int maintenanceId, string bearer, int? responsibleEmployeeId, string userName)
    {
        if (User == null || !DeliveryPermissions.CanSetMaintenanceBearer(User))
            return (false, "تحديد متحمّل التكلفة للحسابات والإدارة فقط.");
        if (bearer != MaintenanceVocab.BearerCompany && bearer != MaintenanceVocab.BearerClient)
            return (false, "متحمّل تكلفة غير معروف.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.MaintenanceInvoiceId.HasValue || rec.PenaltyId.HasValue || rec.AdditionalChargeId.HasValue)
            return (false, "لا يتغير متحمّل التكلفة بعد إصدار فاتورة الصيانة أو حسم جزاء.");

        rec.CostBearer = bearer;
        rec.Billable = bearer == MaintenanceVocab.BearerClient;
        rec.StatusBy = userName;
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenanceBearerSet", rec.Status, userName,
            new { Bearer = bearer, ResponsibleEmployeeId = rec.ResponsibleEmployeeId });
        return (true, bearer == MaintenanceVocab.BearerCompany
            ? "التكلفة على الشركة — مستند داخلي يُحمَّل على فاتورة البيع في قائمة الدخل."
            : "التكلفة على العميل.");
    }

    public async Task<(bool Success, string Message)> SetResponsibleEmployeeAsync(
        int maintenanceId, int? responsibleEmployeeId, string userName)
    {
        if (User == null || !DeliveryPermissions.CanSetMaintenanceCauser(User))
            return (false, "تحديد المتسبب متاح لمدير الإنتاج وعمليات الموارد البشرية والمدير.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.PenaltyId.HasValue || rec.PenaltyDecision != null)
            return (false, "لا يتغير المتسبب بعد حسم الجزاء أو الإعفاء.");
        if (responsibleEmployeeId.HasValue
            && !await db.Employees.AsNoTracking().AnyAsync(e => e.EmployeeId == responsibleEmployeeId.Value))
            return (false, "الموظف المختار غير موجود.");

        rec.ResponsibleEmployeeId = responsibleEmployeeId;
        rec.StatusBy = userName;
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenanceCauserSet", rec.Status, userName,
            new { ResponsibleEmployeeId = rec.ResponsibleEmployeeId });
        return (true, responsibleEmployeeId.HasValue
            ? "حُدد المتسبب عن أمر الصيانة."
            : "أُلغي تحديد المتسبب عن أمر الصيانة.");
    }

    private async Task RecomputeRepairCostAsync(db24804Context db, DeliveryMaintenanceItem rec)
    {
        var total = await db.MaintenanceCostLines
            .Where(l => l.MaintenanceId == rec.MaintenanceId)
            .SumAsync(l => (decimal?)l.Amount) ?? 0m;
        rec.RepairCost = total > 0 ? total : null;
    }

    public async Task<(bool Success, string Message)> AddCostLineAsync(
        int maintenanceId, string lineType, string? description, decimal amount, string userName)
    {
        if (User == null || !DeliveryPermissions.CanEditMaintenanceCost(User))
            return (false, "بنود التكلفة متاحة لأصحاب رؤية التكلفة الداخلية فقط.");
        if (!MaintenanceVocab.CostLineTypes.ContainsKey(lineType))
            return (false, "نوع بند تكلفة غير معروف.");
        if (amount <= 0) return (false, "مبلغ بند التكلفة يجب أن يكون أكبر من صفر.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);

        db.MaintenanceCostLines.Add(new MaintenanceCostLine
        {
            MaintenanceId = maintenanceId,
            LineType = lineType,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Amount = amount,
            CreatedBy = userName,
            CreatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
        await RecomputeRepairCostAsync(db, rec);
        await db.SaveChangesAsync();
        return (true, "أُضيف بند التكلفة.");
    }

    public async Task<(bool Success, string Message)> DeleteCostLineAsync(int costLineId, string userName)
    {
        if (User == null || !DeliveryPermissions.CanEditMaintenanceCost(User))
            return (false, "بنود التكلفة متاحة لأصحاب رؤية التكلفة الداخلية فقط.");

        using var db = await _factory.CreateDbContextAsync();
        var line = await db.MaintenanceCostLines.FirstOrDefaultAsync(l => l.Id == costLineId);
        if (line == null) return (false, "بند التكلفة غير موجود.");
        var (rec, error) = await LoadForTransitionAsync(db, line.MaintenanceId);
        if (rec == null) return (false, error!);

        db.MaintenanceCostLines.Remove(line);
        await db.SaveChangesAsync();
        await RecomputeRepairCostAsync(db, rec);
        await db.SaveChangesAsync();
        return (true, "حُذف بند التكلفة.");
    }

    /// <summary>فاتورة صيانة واحدة مباشرة بلا عرض سعر؛ تمنع الازدواج مع رسم تعديل قائم.</summary>
    public async Task<(bool Success, string Message)> IssueMaintenanceInvoiceAsync(int maintenanceId, decimal amount, string userName)
    {
        if (User == null || !DeliveryPermissions.CanIssueMaintenanceInvoice(User))
            return (false, "إصدار فاتورة الصيانة للحسابات والإدارة فقط.");
        if (amount <= 0) return (false, "مبلغ فاتورة الصيانة يجب أن يكون أكبر من صفر.");
        using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try {
            var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
            if (rec == null) return (false, error!);
            if (rec.CostBearer != MaintenanceVocab.BearerClient)
                return (false, "فاتورة الصيانة لأمر على العميل فقط — حدّد متحمّل التكلفة أولًا.");
            if (rec.MaintenanceInvoiceId.HasValue) return (false, "فاتورة الصيانة صادرة أصلًا — لا تكرار.");
            if (rec.AdditionalChargeId.HasValue) return (false, "يوجد مستند مالي قائم لهذا الأمر — لا مستند ثانٍ.");
            var original = await db.Transactions.FirstOrDefaultAsync(t => t.TransactionId == rec.TransactionId);
            if (original == null) return (false, "الفاتورة الأصلية غير موجودة.");
            var productId = rec.ProductId; var tier = "Premium";
            if (rec.TransactionDetailId.HasValue) {
                var detail = await db.TransactionDetails.AsNoTracking().FirstOrDefaultAsync(d => d.DetailId == rec.TransactionDetailId.Value);
                if (detail != null) { productId ??= detail.ProductId; if (!string.IsNullOrWhiteSpace(detail.PricingTier)) tier = detail.PricingTier; }
            }
            productId ??= await db.TransactionDetails.AsNoTracking().Where(d => d.TransactionId == original.TransactionId).Select(d => (int?)d.ProductId).FirstOrDefaultAsync();
            if (productId == null) return (false, "لا منتج مرتبط بالأمر أو الفاتورة لإصدار فاتورة الصيانة.");
            var year = DateTime.Now.Year; var prefix = $"INV-{year}-";
            var lastRef = await db.Transactions.AsNoTracking().Where(t => t.TransactionType == TransactionTypes.Sale && t.ReferenceNumber != null && t.ReferenceNumber.StartsWith(prefix)).OrderByDescending(t => t.TransactionId).Select(t => t.ReferenceNumber).FirstOrDefaultAsync();
            var next = 1; if (!string.IsNullOrEmpty(lastRef)) { var pp = lastRef.Split('-'); if (pp.Length == 3 && int.TryParse(pp[2], out var n)) next = n + 1; }
            var invoice = new Transaction { TransactionDate=DateTime.Now, PartyId=rec.PartyId??original.PartyId, TransactionType=TransactionTypes.Sale, WarehouseId=original.WarehouseId, BranchId=original.BranchId, ReferenceNumber=$"{prefix}{next:D5}", ReferenceType=$"MaintenanceOf:{rec.MaintenanceId}", EmpId=original.EmpId, DueDate=DateTime.Today, TotalAmount=amount, NetTotalAmount=amount, PaidAmount=0, TotalChargesAmount=0, GrandTotal=amount, Notes=$"فاتورة صيانة — أمر #{rec.MaintenanceId} على الفاتورة {original.ReferenceNumber ?? $"#{original.TransactionId}"}", InvoiceStatus=InvoiceStatuses.Open, IsDelivered=true, CreatedBy=userName, CreatedAt=DateTime.Now };
            db.Transactions.Add(invoice); await db.SaveChangesAsync();
            db.TransactionDetails.Add(new TransactionDetail { TransactionId=invoice.TransactionId, ProductId=productId.Value, Quantity=1, UnitPrice=amount, TotalAmount=amount, Notes=$"صيانة: {rec.IssueDescription}", PricingTier=tier });
            rec.MaintenanceInvoiceId = invoice.TransactionId; rec.QuoteAmount = amount; rec.StatusBy = userName;
            await db.SaveChangesAsync(); await tx.CommitAsync();
            await AuditTransitionAsync(rec, "MaintenanceInvoiceIssued", rec.Status, userName, new { Amount=amount, rec.MaintenanceInvoiceId });
            await NotifyOrderAsync("صدرت فاتورة صيانة", $"أمر الصيانة #{rec.MaintenanceId}: صدرت فاتورة الصيانة {invoice.ReferenceNumber} بمبلغ {amount:N2} ج.م.", userName, rec.MaintenanceId, SystemRoles.ProductionManager, SystemRoles.FactoryManager, SystemRoles.Sales);
            return (true, $"صدرت فاتورة الصيانة {invoice.ReferenceNumber} — الشغل لا ينتظر الدفع.");
        } catch (Exception ex) { _logger.LogError(ex,"IssueMaintenanceInvoice failed {Id}",maintenanceId); return (false,$"حدث خطأ: {UserFacingError.Message(ex)}"); }
    }

    public async Task<(bool Success, string Message)> DecidePenaltyAsync(
        int maintenanceId, bool waive, decimal? amount, string? reason, string userName)
    {
        if (User == null || !DeliveryPermissions.CanDecideMaintenancePenalty(User))
            return (false, "حسم جزاء الصيانة لمدير الموارد البشرية أو مدير الإنتاج.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.CostBearer != MaintenanceVocab.BearerCompany)
            return (false, "الجزاء لأمر صيانة على الشركة فقط.");
        if (rec.PenaltyDecision != null)
            return (false, "حُسم جزاء هذا الأمر أصلًا.");

        rec.PenaltyDecidedBy = userName;
        rec.PenaltyDecidedAt = DateTime.Now;
        rec.StatusBy = userName;

        if (waive)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return (false, "سبب الإعفاء إلزامي.");
            rec.PenaltyDecision = MaintenanceVocab.PenaltyDecidedWaived;
            rec.PenaltyWaiveReason = reason.Trim();
            await db.SaveChangesAsync();
            await AuditTransitionAsync(rec, "MaintenancePenaltyWaived", rec.Status, userName,
                new { Reason = reason.Trim() });
            await NotifyOrderAsync("إعفاء من جزاء صيانة",$"أمر الصيانة #{rec.MaintenanceId}: سُجل الإعفاء من الجزاء.",userName,rec.MaintenanceId,SystemRoles.HrManager,SystemRoles.ProductionManager);
            return (true, "سُجّل الإعفاء من الجزاء بسبب مكتوب.");
        }

        if (rec.ResponsibleEmployeeId == null)
            return (false, "حدّد المتسبب أولًا قبل توقيع الجزاء.");
        if (amount == null || amount <= 0)
            return (false, "اكتب مبلغ الجزاء.");

        var actor = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == userName);
        if (actor == null) return (false, "المستخدم الحالي غير معروف.");

        var penalty = new EmployeePenalty
        {
            EmployeeId = rec.ResponsibleEmployeeId.Value,
            PenaltyType = "Amount",
            FixedAmount = amount.Value,
            ComputedAmount = amount.Value,
            TargetMonth = (DateTime.Now.Day >= 25 ? DateTime.Now.AddMonths(1) : DateTime.Now).ToString("yyyy-MM"),
            Reason = $"جزاء صيانة على الشركة — أمر #{rec.MaintenanceId}: {rec.IssueDescription}"
                     + (string.IsNullOrWhiteSpace(reason) ? "" : $" — {reason.Trim()}"),
            Status = "Pending",
            CreatedBy = actor.UserId,
            CreatedAt = DateTime.Now
        };
        db.EmployeePenalties.Add(penalty);
        await db.SaveChangesAsync();

        rec.PenaltyId = penalty.Id;
        rec.PenaltyDecision = MaintenanceVocab.PenaltyDecidedPenalty;
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, "MaintenancePenaltyDecided", rec.Status, userName,
            new { PenaltyId = penalty.Id, Amount = amount.Value, rec.ResponsibleEmployeeId });
        await NotifyMaintenanceAsync("جزاء صيانة بانتظار الاعتماد",
            $"أمر الصيانة #{rec.MaintenanceId}: سُجّل جزاء {amount.Value:N2} ج.م على المتسبب وبانتظار اعتماد صاحب التوقيع.",
            userName, rec.MaintenanceId, SystemRoles.HrManager, SystemRoles.ProductionManager);
        return (true, "سُجّل الجزاء مرتبطًا بأمر الصيانة وبانتظار اعتماد صاحب التوقيع في شاشة الجزاءات.");
    }

    public async Task<(bool Success, string Message)> CloseOrderAsync(
        int maintenanceId, bool paymentOverride, string? notes, string userName)
    {
        if (User == null || !DeliveryPermissions.CanTransitionMaintenance(User))
            return (false, "إغلاق أمر الصيانة متاح لمدير الإنتاج ومدير المصنع والمدير.");

        using var db = await _factory.CreateDbContextAsync();
        var (rec, error) = await LoadForTransitionAsync(db, maintenanceId);
        if (rec == null) return (false, error!);
        if (rec.Source == MaintenanceVocab.SourceDeliveryReturn)
            return (false, "مرتجع التسليم يُغلق بإعادة التسليم من حدث تسليم، لا من هنا.");
        if (rec.Status != DeliveryMaintenanceStatuses.ReadyForRedelivery)
            return (false, "الإغلاق بعد «جاهز لإعادة التسليم» فقط.");
        if (rec.CostBearer == null)
            return (false, "حدّد متحمّل التكلفة أولًا.");

        if (rec.CostBearer == MaintenanceVocab.BearerCompany)
        {
            if (rec.PenaltyDecision == null)
                return (false, "الصيانة على الشركة لا تُغلق قبل حسم الجزاء أو الإعفاء.");
            var costTotal = await db.MaintenanceCostLines.Where(l=>l.MaintenanceId==rec.MaintenanceId).SumAsync(l=>(decimal?)l.Amount) ?? 0m;
            if (costTotal <= 0) return (false, "سجّل بنود تكلفة الصيانة على المصنع أولًا حتى تظهر في الأرباح والخسائر.");
        }

        if (rec.CostBearer == MaintenanceVocab.BearerClient)
        {
            if (!rec.MaintenanceInvoiceId.HasValue && !rec.AdditionalChargeId.HasValue)
                return (false, "أصدر فاتورة الصيانة الواحدة أولًا — لا إغلاق بلا مستند.");
            var invoice = rec.MaintenanceInvoiceId.HasValue
                ? await db.Transactions.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.TransactionId == rec.MaintenanceInvoiceId.Value)
                : null;
            var remaining = invoice == null ? 0 : invoice.GrandTotal - invoice.PaidAmount;
            if (remaining > 0)
            {
                if (!paymentOverride)
                    return (false, $"فاتورة الصيانة عليها متبقٍّ {remaining:N2} ج.م — التسليم بعد السداد أو بموافقة مدير الحسابات.");
                if (!DeliveryPermissions.CanOverrideMaintenancePayment(User))
                    return (false, "تجاوز شرط السداد بموافقة مدير الحسابات أو المدير فقط.");
                rec.DeliveryOverrideBy = userName;
            }
        }

        var old = rec.Status;
        rec.Status = DeliveryMaintenanceStatuses.Redelivered;
        rec.ClientDeliveredAt = DateTime.Now;
        rec.ClosedAt = DateTime.Now;
        rec.StatusBy = userName;
        if (!string.IsNullOrWhiteSpace(notes)) rec.ResolutionNotes = notes.Trim();
        if (rec.ComplaintId.HasValue) { var c=await db.Complaints.FirstOrDefaultAsync(x=>x.ComplaintId==rec.ComplaintId.Value); if(c!=null){c.Status=4;c.SolvedDate=DateTime.Now;c.Solution ??= "أُغلق أمر الصيانة وسُلّم للعميل.";} }
        await db.SaveChangesAsync();
        await AuditTransitionAsync(rec, ActionClosed, old, userName,
            new { rec.CostBearer, rec.PenaltyDecision, rec.MaintenanceInvoiceId, rec.DeliveryOverrideBy });
        await NotifyOrderAsync("سُلّمت الصيانة للعميل وأُغلق الأمر",
            $"أمر الصيانة #{rec.MaintenanceId} سُلّم للعميل وأُغلق.",
            userName, rec.MaintenanceId, SystemRoles.AccountManager, SystemRoles.Sales, SystemRoles.DeliveryOfficer);
        return (true, "سُلّمت الصيانة للعميل وأُغلق الأمر.");
    }

    public async Task<List<(int EmployeeId, string FullName)>> GetEmployeeOptionsAsync()
    {
        if (User == null || !DeliveryPermissions.CanViewMaintenance(User))
            return new List<(int, string)>();
        using var db = await _factory.CreateDbContextAsync();
        var rows = await db.Employees.AsNoTracking()
            .OrderBy(e => e.FullName)
            .Select(e => new { e.EmployeeId, e.FullName })
            .Take(1000)
            .ToListAsync();
        return rows.Select(e => (e.EmployeeId, e.FullName)).ToList();
    }

    public async Task<DeliveryMaintenanceItemDto?> GetOrderAsync(int maintenanceId)
    {
        var all = await GetQueueAsync(null, null, null, includeTerminal: true);
        return all.FirstOrDefault(d => d.MaintenanceId == maintenanceId);
    }

    /// <summary>إشعار «جاهز لإعادة التسليم» (11.6): بائع الفاتورة + دور مسؤول التسليمات.</summary>
    private async Task NotifyReadyAsync(db24804Context db, DeliveryMaintenanceItem rec, string actorUserName)
    {
        try
        {
            var info = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == rec.TransactionId)
                .Select(t => new { t.ReferenceNumber, t.PartyId, t.EmpId })
                .FirstOrDefaultAsync();
            var partyName = info == null ? "غير محدد" : await db.Parties.AsNoTracking()
                .Where(p => p.PartyId == info.PartyId)
                .Select(pA => pA.PartyName)
                .FirstOrDefaultAsync() ?? "غير محدد";
            var productName = await db.TransactionDetails.AsNoTracking()
                .Where(d => rec.TransactionDetailId.HasValue && d.DetailId == rec.TransactionDetailId.Value)
                .Select(d => d.Product != null ? d.Product.ProductName : "")
                .FirstOrDefaultAsync() ?? "";

            var message = $"الفاتورة {info?.ReferenceNumber ?? $"#{rec.TransactionId}"} — العميل {partyName}: " +
                          $"بند «{productName}» × {rec.Quantity:0.###} ({DeliveryDispositions.NameOf(rec.ReasonClass)}) أصبح جاهزًا لإعادة التسليم.";

            await _notify.NotifyRoleAsync("بند جاهز لإعادة التسليم", message, SystemRoles.DeliveryOfficer,
                actorUserName, "delivery-maintenance", "Transactions", rec.TransactionId);

            if (info?.EmpId != null)
            {
                var sellerUser = await db.Users.AsNoTracking()
                    .Where(u => u.EmployeeId == info.EmpId.Value && u.IsActive == true)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(sellerUser))
                    await _notify.AddAsync("بند جاهز لإعادة التسليم", message, sellerUser!, actorUserName,
                        "sales-delivery-status", "Transactions", rec.TransactionId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send maintenance-ready notification for {Id}", rec.MaintenanceId);
        }
    }
}
