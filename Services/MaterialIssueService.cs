using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// صرف خامات المراحل من مخزن الخامات.
/// التسليم والارتجاع يحرّكان الرصيد وحركات المخزون في عملية قاعدة بيانات
/// واحدة، وخصم الرصيد شرطي ذرّي فلا ينزل الرصيد عن الصفر ولا يُسلَّم
/// الطلب مرتين. الإشعارات للمختصين وأولهم الأدمن، وبلا أي أسعار.
/// </summary>
public class MaterialIssueService : IMaterialIssueService
{
    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;
    private readonly NotificationService _notify;

    public MaterialIssueService(db24804Context db, IHttpContextAccessor http, NotificationService notify)
    {
        _db = db;
        _http = http;
        _notify = notify;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;

    private int CurrentUserId =>
        int.TryParse(CurrentUser?.FindFirst("UserId")?.Value, out var id) ? id : 0;

    private bool IsProductionStaff => CurrentUser?.Identity?.IsAuthenticated == true
        && (CurrentUser.IsInRole(SystemRoles.Admin)
            || CurrentUser.IsInRole(MaterialGates.FactoryRole)
            || CurrentUser.IsInRole(SystemRoles.FactoryManager)
            || CurrentUser.IsInRole(SystemRoles.ProductionManager)
            || CurrentUser.IsInRole(SystemRoles.ProductionOfficer));

    // ==================== خيارات نموذج الطلب ====================

    public async Task<MaterialIssueOptionsDto> GetRequestOptionsAsync(int stageId)
    {
        var options = new MaterialIssueOptionsDto();
        var stage = await _db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return options;
        if (!IsProductionStaff && stage.WorkerUserId != CurrentUserId) return options;

        var plan = await _db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId);
        if (plan == null) return options;

        var meetingIds = await _db.ProductionPlanMeetings.AsNoTracking()
            .Where(m => m.ExecutionOrderId == plan.ExecutionOrderId)
            .Select(m => m.MeetingId)
            .ToListAsync();

        var expected = await _db.ProductionPlanMaterialRequests.AsNoTracking()
            .Where(m => meetingIds.Contains(m.MeetingId)
                        && (m.StageId == stageId || m.StageId == null))
            .OrderBy(m => m.RequestId)
            .ToListAsync();

        var expectedIds = expected.Select(e => e.RequestId).ToList();
        var issued = await IssuedNetByExpectedAsync(expectedIds);
        var materialIds = expected.Where(e => e.MaterialId.HasValue)
            .Select(e => e.MaterialId!.Value).Distinct().ToList();
        var codes = materialIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.Materials.AsNoTracking()
                .Where(m => materialIds.Contains(m.MaterialId))
                .ToDictionaryAsync(m => m.MaterialId, m => m.Code);
        var stageNames = await _db.ProductionStages.AsNoTracking()
            .Where(s => s.PlanId == stage.PlanId)
            .ToDictionaryAsync(s => s.StageId, s => s.StageName);

        options.Expected = expected.Select(e => new MaterialExpectedOptionDto
        {
            ExpectedRequestId = e.RequestId,
            MaterialName = e.MaterialName,
            MaterialId = e.MaterialId,
            MaterialCode = e.MaterialId.HasValue && codes.TryGetValue(e.MaterialId.Value, out var code) ? code : null,
            ExpectedQuantity = e.Quantity,
            Unit = e.Unit,
            StageId = e.StageId,
            StageName = e.StageId.HasValue && stageNames.TryGetValue(e.StageId.Value, out var name) ? name : null,
            IssuedNetQuantity = issued.TryGetValue(e.RequestId, out var net) ? net : 0m
        }).ToList();

        options.Materials = await _db.Materials.AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.Code)
            .Select(m => new MaterialDto
            {
                MaterialId = m.MaterialId,
                Code = m.Code,
                Name = m.Name,
                Unit = m.Unit,
                IsActive = m.IsActive
            })
            .ToListAsync();

        var designatedIds = await _db.MaterialWarehouses.AsNoTracking()
            .Select(w => w.WarehouseId)
            .ToListAsync();
        options.Warehouses = await _db.Warehouses.AsNoTracking()
            .Where(w => designatedIds.Contains(w.WarehouseId))
            .OrderBy(w => w.WarehouseName)
            .Select(w => new MaterialWarehouseDto
            {
                WarehouseId = w.WarehouseId,
                WarehouseName = w.WarehouseName,
                IsDesignated = true
            })
            .ToListAsync();

        options.Stock = await _db.MaterialStockLevels.AsNoTracking()
            .Where(l => designatedIds.Contains(l.WarehouseId))
            .Select(l => new MaterialStockOptionDto
            {
                MaterialId = l.MaterialId,
                WarehouseId = l.WarehouseId,
                Quantity = l.Quantity
            })
            .ToListAsync();

        return options;
    }

    private async Task<Dictionary<int, decimal>> IssuedNetByExpectedAsync(List<int> expectedIds)
    {
        var result = new Dictionary<int, decimal>();
        if (expectedIds.Count == 0) return result;

        var issues = await _db.ProductionMaterialIssues.AsNoTracking()
            .Where(i => i.ExpectedRequestId.HasValue && expectedIds.Contains(i.ExpectedRequestId.Value))
            .Select(i => new { i.IssueId, ExpectedId = i.ExpectedRequestId!.Value, i.Quantity })
            .ToListAsync();
        if (issues.Count == 0) return result;

        var issueIds = issues.Select(i => i.IssueId).ToList();
        var returns = await _db.MaterialIssueReturns.AsNoTracking()
            .Where(r => issueIds.Contains(r.IssueId))
            .GroupBy(r => r.IssueId)
            .Select(g => new { IssueId = g.Key, Quantity = g.Sum(r => r.Quantity) })
            .ToDictionaryAsync(x => x.IssueId, x => x.Quantity);

        foreach (var issue in issues)
        {
            var net = issue.Quantity - (returns.TryGetValue(issue.IssueId, out var returned) ? returned : 0m);
            result[issue.ExpectedId] = result.GetValueOrDefault(issue.ExpectedId) + net;
        }
        return result;
    }

    // ==================== إنشاء الطلب ====================

    public async Task<(bool Success, string Message, int? IssueRequestId)> CreateRequestAsync(
        int stageId, int? expectedRequestId, int materialId, int warehouseId,
        decimal quantity, string? note, string currentUserName)
    {
        var stage = await _db.ProductionStages
            .FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.", null);
        if (!IsProductionStaff && stage.WorkerUserId != CurrentUserId)
            return (false, "طلب صرف الخامة لصاحب المرحلة أو إدارة الإنتاج فقط.", null);
        if (stage.Status != "Started")
            return (false, "لا يُطلب صرف خامة إلا لمرحلة جارية.", null);
        if (quantity <= 0)
            return (false, "كمية طلب الصرف يجب أن تكون أكبر من صفر.", null);

        var material = await _db.Materials.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MaterialId == materialId);
        if (material == null) return (false, "الخامة غير موجودة في الكتالوج.", null);
        if (!material.IsActive)
            return (false, $"الخامة «{material.Name}» موقوفة ولا تُصرف.", null);

        var designated = await _db.MaterialWarehouses
            .AnyAsync(w => w.WarehouseId == warehouseId);
        if (!designated)
            return (false, "اختر مخزن خامات معيّنًا لطلب الصرف.", null);

        ProductionPlanMaterialRequest? expected = null;
        if (expectedRequestId.HasValue)
        {
            expected = await _db.ProductionPlanMaterialRequests
                .FirstOrDefaultAsync(m => m.RequestId == expectedRequestId.Value);
            if (expected == null)
                return (false, "صف الخامة المتوقعة غير موجود.", null);

            var plan = await _db.ProductionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId);
            var meetingOrderId = await _db.ProductionPlanMeetings.AsNoTracking()
                .Where(m => m.MeetingId == expected.MeetingId)
                .Select(m => (int?)m.ExecutionOrderId)
                .FirstOrDefaultAsync();
            if (plan == null || meetingOrderId != plan.ExecutionOrderId
                || (expected.StageId.HasValue && expected.StageId.Value != stageId))
                return (false, "صف الخامة المتوقعة لا يخص هذه المرحلة.", null);

            if (expected.MaterialId.HasValue && expected.MaterialId.Value != materialId)
                return (false, "هذه الخامة المتوقعة مرتبطة بخامة أخرى في الكتالوج. اطلب الخامة المرتبطة بها.", null);
        }

        var request = new MaterialIssueRequest
        {
            StageId = stageId,
            ExpectedRequestId = expectedRequestId,
            MaterialId = materialId,
            WarehouseId = warehouseId,
            MaterialName = material.Name,
            Quantity = quantity,
            Unit = material.Unit,
            Status = MaterialIssueRequestStatuses.Pending,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            RequestedByUserId = CurrentUserId > 0 ? CurrentUserId : null,
            RequestedBy = currentUserName,
            RequestedAt = DateTime.Now
        };
        _db.MaterialIssueRequests.Add(request);

        // ربط يدوي ضمني: خامة متوقعة بلا ربط تُربط بالخامة المطلوبة أول مرة.
        if (expected != null && !expected.MaterialId.HasValue)
            expected.MaterialId = materialId;

        await _db.SaveChangesAsync();

        await NotifyConcernedAsync(
            "طلب صرف خامة جديد",
            $"طلب {currentUserName} صرف {quantity:0.###} {material.Unit} من «{material.Name}» لمرحلة {stage.StageName}. الطلب بانتظار تسليم أمين مخزن الخامات.",
            currentUserName, stage, request.IssueRequestId, includeStorekeeper: true);

        return (true, "أُرسل طلب الصرف إلى أمين مخزن الخامات.", request.IssueRequestId);
    }

    // ==================== القوائم ====================

    public async Task<List<MaterialIssueRequestDto>> GetRequestsAsync(string? status = null)
    {
        if (!MaterialGates.CanViewIssueReport(CurrentUser))
            return new List<MaterialIssueRequestDto>();

        var query = _db.MaterialIssueRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.Status == status);
        var requests = await query
            .OrderBy(r => r.Status == MaterialIssueRequestStatuses.Pending ? 0 : 1)
            .ThenByDescending(r => r.RequestedAt)
            .Take(300)
            .ToListAsync();
        return await MapRequestsAsync(requests);
    }

    public async Task<List<MaterialIssueRequestDto>> GetStageRequestsAsync(int stageId)
    {
        var stage = await _db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return new List<MaterialIssueRequestDto>();
        if (!MaterialGates.CanViewIssueReport(CurrentUser)
            && !IsProductionStaff
            && stage.WorkerUserId != CurrentUserId)
            return new List<MaterialIssueRequestDto>();

        var requests = await _db.MaterialIssueRequests.AsNoTracking()
            .Where(r => r.StageId == stageId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync();
        return await MapRequestsAsync(requests);
    }

    private async Task<List<MaterialIssueRequestDto>> MapRequestsAsync(List<MaterialIssueRequest> requests)
    {
        if (requests.Count == 0) return new List<MaterialIssueRequestDto>();

        var stageIds = requests.Select(r => r.StageId).Distinct().ToList();
        var stages = await _db.ProductionStages.AsNoTracking()
            .Where(s => stageIds.Contains(s.StageId))
            .Select(s => new { s.StageId, s.StageName, s.PlanId })
            .ToDictionaryAsync(s => s.StageId);
        var planIds = stages.Values.Select(s => s.PlanId).Distinct().ToList();
        var plans = await _db.ProductionPlans.AsNoTracking()
            .Where(p => planIds.Contains(p.PlanId))
            .ToDictionaryAsync(p => p.PlanId, p => p.ExecutionOrderId);
        var orderIds = plans.Values.Distinct().ToList();
        var orders = await OrderLabelsAsync(orderIds);

        var materialIds = requests.Select(r => r.MaterialId).Distinct().ToList();
        var codes = await _db.Materials.AsNoTracking()
            .Where(m => materialIds.Contains(m.MaterialId))
            .ToDictionaryAsync(m => m.MaterialId, m => m.Code);
        var warehouseIds = requests.Select(r => r.WarehouseId).Distinct().ToList();
        var warehouseNames = await _db.Warehouses.AsNoTracking()
            .Where(w => warehouseIds.Contains(w.WarehouseId))
            .ToDictionaryAsync(w => w.WarehouseId, w => w.WarehouseName);
        var stock = await _db.MaterialStockLevels.AsNoTracking()
            .Where(l => materialIds.Contains(l.MaterialId) && warehouseIds.Contains(l.WarehouseId))
            .ToDictionaryAsync(l => (l.MaterialId, l.WarehouseId), l => l.Quantity);

        return requests.Select(r =>
        {
            var orderId = stages.TryGetValue(r.StageId, out var stage)
                          && plans.TryGetValue(stage.PlanId, out var oid) ? oid : (int?)null;
            var label = orderId.HasValue && orders.TryGetValue(orderId.Value, out var o) ? o : (null, null);
            return new MaterialIssueRequestDto
            {
                IssueRequestId = r.IssueRequestId,
                StageId = r.StageId,
                StageName = stage?.StageName,
                ExpectedRequestId = r.ExpectedRequestId,
                MaterialId = r.MaterialId,
                MaterialCode = codes.GetValueOrDefault(r.MaterialId),
                MaterialName = r.MaterialName,
                WarehouseId = r.WarehouseId,
                WarehouseName = warehouseNames.GetValueOrDefault(r.WarehouseId),
                Quantity = r.Quantity,
                Unit = r.Unit,
                Status = r.Status,
                Note = r.Note,
                RequestedBy = r.RequestedBy,
                RequestedAt = r.RequestedAt,
                DecidedBy = r.DecidedBy,
                DecidedAt = r.DecidedAt,
                DecisionNote = r.DecisionNote,
                IssueId = r.IssueId,
                ExecutionOrderId = orderId,
                CustomerName = label.Item1,
                InvoiceNumber = label.Item2,
                AvailableQuantity = stock.GetValueOrDefault((r.MaterialId, r.WarehouseId))
            };
        }).ToList();
    }

    private async Task<Dictionary<int, (string? CustomerName, string? InvoiceNumber)>> OrderLabelsAsync(List<int> orderIds)
    {
        if (orderIds.Count == 0) return new Dictionary<int, (string?, string?)>();
        var rows = await (from o in _db.ExecutionOrders.AsNoTracking()
                          join t in _db.Transactions.AsNoTracking() on o.TransactionId equals t.TransactionId
                          join p in _db.Parties.AsNoTracking() on t.PartyId equals p.PartyId
                          where orderIds.Contains(o.ExecutionOrderId)
                          select new { o.ExecutionOrderId, p.PartyName, t.ReferenceNumber })
            .ToListAsync();
        return rows.ToDictionary(r => r.ExecutionOrderId, r => ((string?)r.PartyName, (string?)r.ReferenceNumber));
    }

    // ==================== التسليم والرفض والإلغاء ====================

    public async Task<(bool Success, string Message)> DeliverRequestAsync(
        int issueRequestId, string currentUserName)
    {
        if (!MaterialGates.CanDeliverMaterials(CurrentUser))
            return (false, "تسليم صرف الخامات لأمين مخزن الخامات والمصنع والأدمن فقط.");

        var request = await _db.MaterialIssueRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.IssueRequestId == issueRequestId);
        if (request == null) return (false, "طلب الصرف غير موجود.");
        if (request.Status != MaterialIssueRequestStatuses.Pending)
            return (false, "طلب الصرف هذا حُسم من قبل ولا يُسلَّم ثانية.");

        var now = DateTime.Now;
        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // حسم الطلب ذرّيًا أولًا: طلب واحد لا يُسلَّم مرتين ولو تزامن أمينان.
            var claimed = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE dbo.MaterialIssueRequests
                SET Status = {MaterialIssueRequestStatuses.Delivered},
                    DecidedBy = {currentUserName}, DecidedAt = {now}
                WHERE IssueRequestId = {issueRequestId}
                  AND Status = {MaterialIssueRequestStatuses.Pending}");
            if (claimed == 0)
            {
                await tx.RollbackAsync();
                return (false, "طلب الصرف هذا حُسم من قبل ولا يُسلَّم ثانية.");
            }

            // خصم شرطي ذرّي: لا خصم إن نقص الرصيد، ولا رصيد سالب أبدًا.
            var deducted = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE dbo.MaterialStockLevels
                SET Quantity = Quantity - {request.Quantity}, LastUpdatedAt = {now}
                WHERE MaterialId = {request.MaterialId}
                  AND WarehouseId = {request.WarehouseId}
                  AND Quantity >= {request.Quantity}");
            if (deducted == 0)
            {
                await tx.RollbackAsync();
                var available = await _db.MaterialStockLevels.AsNoTracking()
                    .Where(l => l.MaterialId == request.MaterialId && l.WarehouseId == request.WarehouseId)
                    .Select(l => (decimal?)l.Quantity)
                    .FirstOrDefaultAsync() ?? 0m;
                return (false, $"رصيد «{request.MaterialName}» في المخزن المختار {available:0.###} {request.Unit} ولا يكفي لصرف {request.Quantity:0.###}. لم يُخصم شيء.");
            }

            var issue = new ProductionMaterialIssue
            {
                StageId = request.StageId,
                MaterialId = request.MaterialId,
                WarehouseId = request.WarehouseId,
                ExpectedRequestId = request.ExpectedRequestId,
                IssueRequestId = request.IssueRequestId,
                MaterialName = request.MaterialName,
                Quantity = request.Quantity,
                Unit = request.Unit,
                Note = request.Note,
                IssuedBy = currentUserName,
                IssuedAt = now
            };
            _db.ProductionMaterialIssues.Add(issue);
            await _db.SaveChangesAsync();

            _db.MaterialStockMovements.Add(new MaterialStockMovement
            {
                MaterialId = request.MaterialId,
                WarehouseId = request.WarehouseId,
                TransactionType = "Out",
                Quantity = request.Quantity,
                MovementDate = now,
                ReferenceId = issue.IssueId,
                ReferenceType = MaterialReferenceTypes.Issue,
                Notes = $"صرف لمرحلة بطلب رقم {request.IssueRequestId}",
                CreatedBy = currentUserName,
                CreatedAt = now
            });
            await _db.SaveChangesAsync();

            await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE dbo.MaterialIssueRequests SET IssueId = {issue.IssueId}
                WHERE IssueRequestId = {issueRequestId}");

            await tx.CommitAsync();

            var stage = await _db.ProductionStages.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StageId == request.StageId);
            await NotifyConcernedAsync(
                "تم تسليم صرف خامة",
                $"سلّم {currentUserName} {request.Quantity:0.###} {request.Unit} من «{request.MaterialName}» لمرحلة {stage?.StageName} وخُصمت من مخزن الخامات.",
                currentUserName, stage, issueRequestId, includeStorekeeper: false);

            return (true, $"تم تسليم {request.Quantity:0.###} {request.Unit} من «{request.MaterialName}» وخصمها من مخزن الخامات.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"تعذر إتمام التسليم: {UserFacingError.Message(ex)}");
        }
    }

    public async Task<(bool Success, string Message)> RejectRequestAsync(
        int issueRequestId, string? note, string currentUserName)
    {
        if (!MaterialGates.CanDeliverMaterials(CurrentUser))
            return (false, "رفض طلب صرف الخامات لأمين مخزن الخامات والمصنع والأدمن فقط.");

        var request = await _db.MaterialIssueRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.IssueRequestId == issueRequestId);
        if (request == null) return (false, "طلب الصرف غير موجود.");
        if (request.Status != MaterialIssueRequestStatuses.Pending)
            return (false, "طلب الصرف هذا حُسم من قبل.");

        var claimed = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE dbo.MaterialIssueRequests
            SET Status = {MaterialIssueRequestStatuses.Rejected},
                DecidedBy = {currentUserName}, DecidedAt = {DateTime.Now},
                DecisionNote = {(string.IsNullOrWhiteSpace(note) ? null : note.Trim())}
            WHERE IssueRequestId = {issueRequestId}
              AND Status = {MaterialIssueRequestStatuses.Pending}");
        if (claimed == 0) return (false, "طلب الصرف هذا حُسم من قبل.");

        var stage = await _db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StageId == request.StageId);
        await NotifyConcernedAsync(
            "رُفض طلب صرف خامة",
            $"رفض {currentUserName} طلب صرف «{request.MaterialName}» لمرحلة {stage?.StageName}.{(string.IsNullOrWhiteSpace(note) ? "" : " السبب: " + note.Trim())}",
            currentUserName, stage, issueRequestId, includeStorekeeper: false);
        return (true, "تم رفض طلب الصرف.");
    }

    public async Task<(bool Success, string Message)> CancelRequestAsync(
        int issueRequestId, string currentUserName)
    {
        var request = await _db.MaterialIssueRequests
            .FirstOrDefaultAsync(r => r.IssueRequestId == issueRequestId);
        if (request == null) return (false, "طلب الصرف غير موجود.");
        if (!MaterialGates.IsAdmin(CurrentUser)
            && request.RequestedByUserId != CurrentUserId
            && !string.Equals(request.RequestedBy, currentUserName, StringComparison.OrdinalIgnoreCase))
            return (false, "إلغاء طلب الصرف لصاحبه أو الأدمن فقط.");
        if (request.Status != MaterialIssueRequestStatuses.Pending)
            return (false, "طلب الصرف هذا حُسم من قبل ولا يُلغى.");

        var claimed = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE dbo.MaterialIssueRequests
            SET Status = {MaterialIssueRequestStatuses.Cancelled},
                DecidedBy = {currentUserName}, DecidedAt = {DateTime.Now}
            WHERE IssueRequestId = {issueRequestId}
              AND Status = {MaterialIssueRequestStatuses.Pending}");
        if (claimed == 0) return (false, "طلب الصرف هذا حُسم من قبل ولا يُلغى.");
        return (true, "تم إلغاء طلب الصرف.");
    }

    // ==================== الارتجاع ====================

    public async Task<(bool Success, string Message)> ReturnIssueAsync(
        int issueId, decimal quantity, string? note, string currentUserName)
    {
        if (!MaterialGates.CanDeliverMaterials(CurrentUser))
            return (false, "ارتجاع الخامات لأمين مخزن الخامات والمصنع والأدمن فقط.");
        if (quantity <= 0)
            return (false, "كمية المرتجع يجب أن تكون أكبر من صفر.");

        var issue = await _db.ProductionMaterialIssues.AsNoTracking()
            .FirstOrDefaultAsync(i => i.IssueId == issueId);
        if (issue == null) return (false, "سجل الصرف غير موجود.");
        if (!issue.MaterialId.HasValue || !issue.WarehouseId.HasValue)
            return (false, "هذا الصرف سابق غير مرتبط بخامة مرمّزة ومخزن، فلا يُرتجع إلى الرصيد.");

        var now = DateTime.Now;
        // معاملة متسلسلة مع قفل صف الصرف: ارتجاعان متزامنان لا يتجاوزان
        // المصروف ولا يضاعفان الرصيد.
        using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE dbo.ProductionMaterialIssues SET Quantity = Quantity
                WHERE IssueId = {issueId}");
            var alreadyReturned = await _db.MaterialIssueReturns
                .Where(r => r.IssueId == issueId)
                .SumAsync(r => (decimal?)r.Quantity) ?? 0m;
            var returnable = issue.Quantity - alreadyReturned;
            if (quantity > returnable)
            {
                await tx.RollbackAsync();
                return (false, $"المرتجع الممكن من هذا الصرف {returnable:0.###} {issue.Unit} فقط.");
            }

            await _db.Database.ExecuteSqlInterpolatedAsync($@"
                MERGE dbo.MaterialStockLevels WITH (HOLDLOCK) AS target
                USING (SELECT {issue.MaterialId.Value} AS MaterialId, {issue.WarehouseId.Value} AS WarehouseId) AS source
                ON target.MaterialId = source.MaterialId AND target.WarehouseId = source.WarehouseId
                WHEN MATCHED THEN
                    UPDATE SET Quantity = target.Quantity + {quantity}, LastUpdatedAt = {now}
                WHEN NOT MATCHED THEN
                    INSERT (MaterialId, WarehouseId, Quantity, LastUpdatedAt, CreatedBy, CreatedAt)
                    VALUES ({issue.MaterialId.Value}, {issue.WarehouseId.Value}, {quantity}, {now}, {currentUserName}, {now});");

            _db.MaterialIssueReturns.Add(new MaterialIssueReturn
            {
                IssueId = issueId,
                Quantity = quantity,
                WarehouseId = issue.WarehouseId.Value,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                ReturnedBy = currentUserName,
                ReturnedAt = now
            });
            _db.MaterialStockMovements.Add(new MaterialStockMovement
            {
                MaterialId = issue.MaterialId.Value,
                WarehouseId = issue.WarehouseId.Value,
                TransactionType = "In",
                Quantity = quantity,
                MovementDate = now,
                ReferenceId = issueId,
                ReferenceType = MaterialReferenceTypes.Return,
                Notes = string.IsNullOrWhiteSpace(note) ? "مرتجع فائض مرحلة" : note.Trim(),
                CreatedBy = currentUserName,
                CreatedAt = now
            });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            var stage = await _db.ProductionStages.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StageId == issue.StageId);
            await NotifyConcernedAsync(
                "ارتجاع خامة إلى المخزن",
                $"أرجع {currentUserName} {quantity:0.###} {issue.Unit} من «{issue.MaterialName}» من مرحلة {stage?.StageName} إلى مخزن الخامات.",
                currentUserName, stage, issueId, includeStorekeeper: false);

            return (true, $"تم ارتجاع {quantity:0.###} {issue.Unit} من «{issue.MaterialName}» إلى مخزن الخامات.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"تعذر إتمام الارتجاع: {UserFacingError.Message(ex)}");
        }
    }

    // ==================== التقرير ====================

    public async Task<List<MaterialIssueReportRowDto>> GetReportAsync(int? executionOrderId = null)
    {
        if (!MaterialGates.CanViewIssueReport(CurrentUser))
            return new List<MaterialIssueReportRowDto>();

        var meetingsQuery = _db.ProductionPlanMeetings.AsNoTracking().AsQueryable();
        if (executionOrderId.HasValue)
            meetingsQuery = meetingsQuery.Where(m => m.ExecutionOrderId == executionOrderId.Value);
        var meetings = await meetingsQuery
            .Select(m => new { m.MeetingId, m.ExecutionOrderId })
            .ToDictionaryAsync(m => m.MeetingId, m => m.ExecutionOrderId);
        if (meetings.Count == 0) return new List<MaterialIssueReportRowDto>();

        var meetingIds = meetings.Keys.ToList();
        var expected = await _db.ProductionPlanMaterialRequests.AsNoTracking()
            .Where(m => meetingIds.Contains(m.MeetingId))
            .OrderBy(m => m.MeetingId).ThenBy(m => m.StageId).ThenBy(m => m.RequestId)
            .ToListAsync();
        if (expected.Count == 0) return new List<MaterialIssueReportRowDto>();

        var expectedIds = expected.Select(e => e.RequestId).ToList();
        var issues = await _db.ProductionMaterialIssues.AsNoTracking()
            .Where(i => i.ExpectedRequestId.HasValue && expectedIds.Contains(i.ExpectedRequestId.Value))
            .Select(i => new { i.IssueId, ExpectedId = i.ExpectedRequestId!.Value, i.Quantity })
            .ToListAsync();
        var issueIds = issues.Select(i => i.IssueId).ToList();
        var returnsByIssue = issueIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await _db.MaterialIssueReturns.AsNoTracking()
                .Where(r => issueIds.Contains(r.IssueId))
                .GroupBy(r => r.IssueId)
                .Select(g => new { IssueId = g.Key, Quantity = g.Sum(r => r.Quantity) })
                .ToDictionaryAsync(x => x.IssueId, x => x.Quantity);
        var pendingByExpected = await _db.MaterialIssueRequests.AsNoTracking()
            .Where(r => r.ExpectedRequestId.HasValue
                        && expectedIds.Contains(r.ExpectedRequestId.Value)
                        && r.Status == MaterialIssueRequestStatuses.Pending)
            .GroupBy(r => r.ExpectedRequestId!.Value)
            .Select(g => new { ExpectedId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ExpectedId, x => x.Count);

        var stageIds = expected.Where(e => e.StageId.HasValue)
            .Select(e => e.StageId!.Value).Distinct().ToList();
        var stageNames = stageIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.ProductionStages.AsNoTracking()
                .Where(s => stageIds.Contains(s.StageId))
                .ToDictionaryAsync(s => s.StageId, s => s.StageName);
        var materialIds = expected.Where(e => e.MaterialId.HasValue)
            .Select(e => e.MaterialId!.Value).Distinct().ToList();
        var catalog = materialIds.Count == 0
            ? new Dictionary<int, (string Code, string Name)>()
            : (await _db.Materials.AsNoTracking()
                .Where(m => materialIds.Contains(m.MaterialId))
                .Select(m => new { m.MaterialId, m.Code, m.Name })
                .ToListAsync())
                .ToDictionary(m => m.MaterialId, m => (m.Code, m.Name));
        var orders = await OrderLabelsAsync(meetings.Values.Distinct().ToList());

        return expected.Select(e =>
        {
            var orderId = meetings.GetValueOrDefault(e.MeetingId);
            var label = orders.TryGetValue(orderId, out var o) ? o : (null, null);
            var rowIssues = issues.Where(i => i.ExpectedId == e.RequestId).ToList();
            return new MaterialIssueReportRowDto
            {
                ExpectedRequestId = e.RequestId,
                ExecutionOrderId = orderId,
                CustomerName = label.Item1,
                InvoiceNumber = label.Item2,
                StageId = e.StageId,
                StageName = e.StageId.HasValue ? stageNames.GetValueOrDefault(e.StageId.Value) : null,
                MaterialName = e.MaterialName,
                MaterialId = e.MaterialId,
                MaterialCode = e.MaterialId.HasValue && catalog.TryGetValue(e.MaterialId.Value, out var c) ? c.Code : null,
                CatalogMaterialName = e.MaterialId.HasValue && catalog.TryGetValue(e.MaterialId.Value, out var c2) ? c2.Name : null,
                ExpectedQuantity = e.Quantity,
                Unit = e.Unit,
                OwnerName = e.OwnerName,
                IssuedQuantity = rowIssues.Sum(i => i.Quantity),
                ReturnedQuantity = rowIssues.Sum(i => returnsByIssue.GetValueOrDefault(i.IssueId)),
                PendingRequestsCount = pendingByExpected.GetValueOrDefault(e.RequestId)
            };
        }).ToList();
    }

    public async Task<List<MaterialDeliveredIssueDto>> GetDeliveredIssuesAsync(int max = 100)
    {
        if (!MaterialGates.CanViewIssueReport(CurrentUser))
            return new List<MaterialDeliveredIssueDto>();

        var issues = await _db.ProductionMaterialIssues.AsNoTracking()
            .Where(i => i.MaterialId.HasValue && i.WarehouseId.HasValue)
            .OrderByDescending(i => i.IssuedAt)
            .Take(max)
            .ToListAsync();
        return await MapIssuesAsync(issues);
    }

    public async Task<List<MaterialLegacyIssueDto>> GetLegacyIssuesAsync(int max = 100)
    {
        if (!MaterialGates.CanViewIssueReport(CurrentUser))
            return new List<MaterialLegacyIssueDto>();

        var issues = await _db.ProductionMaterialIssues.AsNoTracking()
            .Where(i => !i.ExpectedRequestId.HasValue)
            .OrderByDescending(i => i.IssuedAt)
            .Take(max)
            .ToListAsync();
        var mapped = await MapIssuesAsync(issues);
        return mapped.Select(m => new MaterialLegacyIssueDto
        {
            IssueId = m.IssueId,
            StageId = m.StageId,
            StageName = m.StageName,
            MaterialName = m.MaterialName,
            Quantity = m.Quantity,
            Unit = m.Unit,
            IssuedBy = m.IssuedBy,
            IssuedAt = m.IssuedAt,
            CustomerName = m.CustomerName,
            InvoiceNumber = m.InvoiceNumber
        }).ToList();
    }

    private async Task<List<MaterialDeliveredIssueDto>> MapIssuesAsync(List<ProductionMaterialIssue> issues)
    {
        if (issues.Count == 0) return new List<MaterialDeliveredIssueDto>();

        var stageIds = issues.Select(i => i.StageId).Distinct().ToList();
        var stages = await _db.ProductionStages.AsNoTracking()
            .Where(s => stageIds.Contains(s.StageId))
            .Select(s => new { s.StageId, s.StageName, s.PlanId })
            .ToDictionaryAsync(s => s.StageId);
        var planIds = stages.Values.Select(s => s.PlanId).Distinct().ToList();
        var plans = await _db.ProductionPlans.AsNoTracking()
            .Where(p => planIds.Contains(p.PlanId))
            .ToDictionaryAsync(p => p.PlanId, p => p.ExecutionOrderId);
        var orders = await OrderLabelsAsync(plans.Values.Distinct().ToList());
        var warehouseIds = issues.Where(i => i.WarehouseId.HasValue)
            .Select(i => i.WarehouseId!.Value).Distinct().ToList();
        var warehouseNames = warehouseIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.Warehouses.AsNoTracking()
                .Where(w => warehouseIds.Contains(w.WarehouseId))
                .ToDictionaryAsync(w => w.WarehouseId, w => w.WarehouseName);
        var issueIds = issues.Select(i => i.IssueId).ToList();
        var returns = await _db.MaterialIssueReturns.AsNoTracking()
            .Where(r => issueIds.Contains(r.IssueId))
            .GroupBy(r => r.IssueId)
            .Select(g => new { IssueId = g.Key, Quantity = g.Sum(r => r.Quantity) })
            .ToDictionaryAsync(x => x.IssueId, x => x.Quantity);

        return issues.Select(i =>
        {
            var orderId = stages.TryGetValue(i.StageId, out var stage)
                          && plans.TryGetValue(stage.PlanId, out var oid) ? oid : (int?)null;
            var label = orderId.HasValue && orders.TryGetValue(orderId.Value, out var o) ? o : (null, null);
            return new MaterialDeliveredIssueDto
            {
                IssueId = i.IssueId,
                StageId = i.StageId,
                StageName = stage?.StageName,
                MaterialName = i.MaterialName,
                MaterialId = i.MaterialId,
                WarehouseId = i.WarehouseId,
                WarehouseName = i.WarehouseId.HasValue ? warehouseNames.GetValueOrDefault(i.WarehouseId.Value) : null,
                Quantity = i.Quantity,
                Unit = i.Unit,
                ReturnedQuantity = returns.GetValueOrDefault(i.IssueId),
                IssuedBy = i.IssuedBy,
                IssuedAt = i.IssuedAt,
                CustomerName = label.Item1,
                InvoiceNumber = label.Item2
            };
        }).ToList();
    }

    // ==================== الربط اليدوي ====================

    public async Task<(bool Success, string Message)> MapExpectedMaterialAsync(
        int expectedRequestId, int materialId, string currentUserName)
    {
        if (!MaterialGates.CanManageCatalog(CurrentUser) && !IsProductionStaff)
            return (false, MaterialGates.DeniedMessage);

        var expected = await _db.ProductionPlanMaterialRequests
            .FirstOrDefaultAsync(m => m.RequestId == expectedRequestId);
        if (expected == null) return (false, "صف الخامة المتوقعة غير موجود.");

        var material = await _db.Materials.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MaterialId == materialId);
        if (material == null) return (false, "الخامة غير موجودة في الكتالوج.");

        if (expected.MaterialId.HasValue && expected.MaterialId.Value != materialId)
        {
            var hasDelivered = await _db.ProductionMaterialIssues
                .AnyAsync(i => i.ExpectedRequestId == expectedRequestId);
            if (hasDelivered && !MaterialGates.IsAdmin(CurrentUser))
                return (false, "لهذه الخامة المتوقعة صرف مسلَّم، فلا يتغير ربطها إلا بيد الأدمن.");
        }

        expected.MaterialId = materialId;
        await _db.SaveChangesAsync();
        return (true, $"رُبطت «{expected.MaterialName}» بالخامة «{material.Code} — {material.Name}».");
    }

    // ==================== الإشعارات ====================

    /// <summary>المختصون وأولهم الأدمن — بلا أي سعر، ولا إشعار لأي دور بيعي.</summary>
    private async Task NotifyConcernedAsync(
        string title, string message, string actor,
        ProductionStage? stage, int relatedId, bool includeStorekeeper)
    {
        try
        {
            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, actor,
                "factory/material-issues", "MaterialIssueRequests", relatedId);
            if (includeStorekeeper)
                await _notify.NotifyRoleAsync(title, message, SystemRoles.MaterialStorekeeper, actor,
                    "factory/material-issues", "MaterialIssueRequests", relatedId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.FactoryManager, actor,
                "factory/material-issues", "MaterialIssueRequests", relatedId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.ProductionManager, actor,
                "factory/material-issues", "MaterialIssueRequests", relatedId);

            if (stage?.WorkerUserId is int workerId && workerId > 0)
            {
                var username = await _db.Users.AsNoTracking()
                    .Where(u => u.UserId == workerId)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(username)
                    && !string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                    await _notify.AddAsync(title, message, username, actor,
                        "factory/material-issues", "MaterialIssueRequests", relatedId);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MaterialIssueService.Notify] {ex.Message}");
        }
    }
}
