using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class MaterialPurchaseRequestService : IMaterialPurchaseRequestService
{
    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;
    private readonly NotificationService _notify;

    public MaterialPurchaseRequestService(db24804Context db, IHttpContextAccessor http, NotificationService notify)
    {
        _db = db;
        _http = http;
        _notify = notify;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;
    private string CurrentUserName => CurrentUser?.Identity?.Name ?? "";

    private bool CanSee(MaterialPurchaseRequest r)
        => MaterialGates.CanViewAllPurchaseRequests(CurrentUser)
           || (MaterialGates.CanCreatePurchaseRequest(CurrentUser)
               && string.Equals(r.RequestedBy, CurrentUserName, StringComparison.OrdinalIgnoreCase));

    // ==================== القائمة والتفاصيل ====================

    public async Task<List<MaterialPurchaseRequestListDto>> GetRequestsAsync(string? status = null)
    {
        if (!MaterialGates.CanCreatePurchaseRequest(CurrentUser)
            && !MaterialGates.CanViewAllPurchaseRequests(CurrentUser))
            return new List<MaterialPurchaseRequestListDto>();

        var query = _db.MaterialPurchaseRequests.AsNoTracking().AsQueryable();
        if (!MaterialGates.CanViewAllPurchaseRequests(CurrentUser))
            query = query.Where(r => r.RequestedBy == CurrentUserName);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.Status == status);

        var rows = await query.OrderByDescending(r => r.RequestId).ToListAsync();
        var ids = rows.Select(r => r.RequestId).ToList();
        var lines = await _db.MaterialPurchaseRequestLines.AsNoTracking()
            .Where(l => ids.Contains(l.RequestId)).ToListAsync();
        // المتبقي القابل للشراء لكل طلب: المعتمد ناقص فواتيره غير الملغاة.
        var invoicedByRequest = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                                       join l in _db.MaterialPurchaseInvoiceLines.AsNoTracking() on i.InvoiceId equals l.InvoiceId
                                       where i.PurchaseRequestId.HasValue && ids.Contains(i.PurchaseRequestId.Value)
                                             && i.Status != "Cancelled"
                                       group l by i.PurchaseRequestId!.Value into g
                                       select new { RequestId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.RequestId, x => x.Qty);
        var warehouseIds = rows.Where(r => r.WarehouseId.HasValue).Select(r => r.WarehouseId!.Value).Distinct().ToList();
        var warehouseNames = await _db.Warehouses.AsNoTracking()
            .Where(w => warehouseIds.Contains(w.WarehouseId))
            .ToDictionaryAsync(w => w.WarehouseId, w => w.WarehouseName);

        return rows.Select(r => new MaterialPurchaseRequestListDto
        {
            RequestId = r.RequestId,
            RequestNumber = r.RequestNumber,
            RequestingDepartment = r.RequestingDepartment,
            Status = r.Status,
            RequestedBy = r.RequestedBy,
            CreatedAt = r.CreatedAt,
            LinesCount = lines.Count(l => l.RequestId == r.RequestId),
            RequestedTotal = lines.Where(l => l.RequestId == r.RequestId).Sum(l => l.RequestedQuantity),
            ApprovedTotal = lines.Where(l => l.RequestId == r.RequestId).Sum(l => l.ApprovedQuantity ?? 0),
            RemainingApprovedTotal = Math.Max(0,
                lines.Where(l => l.RequestId == r.RequestId).Sum(l => l.ApprovedQuantity ?? 0)
                - invoicedByRequest.GetValueOrDefault(r.RequestId)),
            WarehouseId = r.WarehouseId,
            WarehouseName = r.WarehouseId.HasValue && warehouseNames.TryGetValue(r.WarehouseId.Value, out var wn) ? wn : null
        }).ToList();
    }

    public async Task<MaterialPurchaseRequestDto?> GetRequestAsync(int requestId)
    {
        var r = await _db.MaterialPurchaseRequests.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r == null || !CanSee(r)) return null;

        var dto = new MaterialPurchaseRequestDto
        {
            RequestId = r.RequestId,
            RequestNumber = r.RequestNumber,
            RequestingDepartment = r.RequestingDepartment,
            Reason = r.Reason,
            WarehouseId = r.WarehouseId,
            Status = r.Status,
            RequestedBy = r.RequestedBy,
            CreatedAt = r.CreatedAt,
            SubmittedAt = r.SubmittedAt,
            FactoryReviewedBy = r.FactoryReviewedBy,
            FactoryReviewedAt = r.FactoryReviewedAt,
            FactoryReviewNote = r.FactoryReviewNote,
            ApprovedBy = r.ApprovedBy,
            ApprovedAt = r.ApprovedAt,
            RejectionReason = r.RejectionReason
        };
        if (r.WarehouseId.HasValue)
            dto.WarehouseName = await _db.Warehouses.AsNoTracking()
                .Where(w => w.WarehouseId == r.WarehouseId.Value)
                .Select(w => w.WarehouseName).FirstOrDefaultAsync();

        var lines = await (from l in _db.MaterialPurchaseRequestLines.AsNoTracking()
                           join m in _db.Materials.AsNoTracking() on l.MaterialId equals m.MaterialId
                           where l.RequestId == requestId
                           orderby l.RequestLineId
                           select new MaterialPurchaseRequestLineDto
                           {
                               RequestLineId = l.RequestLineId,
                               MaterialId = l.MaterialId,
                               MaterialCode = m.Code,
                               MaterialName = m.Name,
                               RequestedQuantity = l.RequestedQuantity,
                               ApprovedQuantity = l.ApprovedQuantity,
                               Unit = l.Unit,
                               Notes = l.Notes,
                               RejectionReason = l.RejectionReason
                           }).ToListAsync();

        var lineIds = lines.Select(l => l.RequestLineId).ToList();
        var allocations = await _db.MaterialPurchaseRequestAllocations.AsNoTracking()
            .Where(a => lineIds.Contains(a.RequestLineId)).ToListAsync();
        var jobOrders = await JobOrderLookupAsync(
            allocations.Where(a => a.ExecutionOrderId.HasValue).Select(a => a.ExecutionOrderId!.Value).Distinct().ToList());

        // المشترى فعليًا من المعتمد: بنود فواتير غير ملغاة مرتبطة بالطلب.
        var invoiced = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                              join l in _db.MaterialPurchaseInvoiceLines.AsNoTracking() on i.InvoiceId equals l.InvoiceId
                              where i.PurchaseRequestId == requestId && i.Status != "Cancelled"
                              group l by l.MaterialId into g
                              select new { MaterialId = g.Key, Qty = g.Sum(x => x.Quantity) }).ToListAsync();

        var invoicedByAllocation = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                                          join l in _db.MaterialPurchaseInvoiceLines.AsNoTracking() on i.InvoiceId equals l.InvoiceId
                                          where i.PurchaseRequestId == requestId && i.Status != "Cancelled"
                                                && l.PurchaseRequestAllocationId.HasValue
                                          group l by l.PurchaseRequestAllocationId!.Value into g
                                          select new { AllocationId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.AllocationId, x => x.Qty);

        foreach (var line in lines)
        {
            line.InvoicedQuantity = invoiced.Where(x => x.MaterialId == line.MaterialId).Sum(x => x.Qty);
            line.Allocations = allocations.Where(a => a.RequestLineId == line.RequestLineId)
                .OrderBy(a => a.AllocationId)
                .Select(a => new MaterialPurchaseRequestAllocationDto
                {
                    AllocationId = a.AllocationId,
                    ExecutionOrderId = a.ExecutionOrderId,
                    CustomerName = a.ExecutionOrderId.HasValue && jobOrders.TryGetValue(a.ExecutionOrderId.Value, out var jo) ? jo.CustomerName : null,
                    InvoiceNumber = a.ExecutionOrderId.HasValue && jobOrders.TryGetValue(a.ExecutionOrderId.Value, out var jo2) ? jo2.InvoiceNumber : null,
                    RequestedQuantity = a.RequestedQuantity,
                    ApprovedQuantity = a.ApprovedQuantity,
                    InvoicedQuantity = invoicedByAllocation.GetValueOrDefault(a.AllocationId)
                }).ToList();
        }
        dto.Lines = lines;
        dto.LinkedInvoiceIds = await _db.MaterialPurchaseInvoices.AsNoTracking()
            .Where(i => i.PurchaseRequestId == requestId && i.Status != "Cancelled")
            .Select(i => i.InvoiceId).ToListAsync();
        return dto;
    }

    private async Task<Dictionary<int, MaterialJobOrderOptionDto>> JobOrderLookupAsync(List<int> ids)
    {
        if (ids.Count == 0) return new();
        var rows = await (from e in _db.ExecutionOrders.AsNoTracking()
                          join t in _db.Transactions.AsNoTracking() on e.TransactionId equals t.TransactionId
                          join p in _db.Parties.AsNoTracking() on t.PartyId equals p.PartyId
                          where ids.Contains(e.ExecutionOrderId)
                          select new MaterialJobOrderOptionDto
                          {
                              ExecutionOrderId = e.ExecutionOrderId,
                              CustomerName = p.PartyName,
                              InvoiceNumber = t.ReferenceNumber
                          }).ToListAsync();
        return rows.ToDictionary(x => x.ExecutionOrderId);
    }

    public async Task<MaterialPurchaseRequestOptionsDto> GetOptionsAsync()
    {
        var options = new MaterialPurchaseRequestOptionsDto();
        if (!MaterialGates.CanCreatePurchaseRequest(CurrentUser)
            && !MaterialGates.CanViewAllPurchaseRequests(CurrentUser))
            return options;

        options.Materials = await _db.Materials.AsNoTracking()
            .Where(m => m.IsActive).OrderBy(m => m.Name)
            .Select(m => new MaterialDto { MaterialId = m.MaterialId, Code = m.Code, Name = m.Name, Unit = m.Unit })
            .ToListAsync();
        options.Warehouses = await (from mw in _db.MaterialWarehouses.AsNoTracking()
                                    join w in _db.Warehouses.AsNoTracking() on mw.WarehouseId equals w.WarehouseId
                                    select new MaterialWarehouseDto { WarehouseId = w.WarehouseId, WarehouseName = w.WarehouseName, IsDesignated = true })
            .ToListAsync();
        options.JobOrders = await (from e in _db.ExecutionOrders.AsNoTracking()
                                   join t in _db.Transactions.AsNoTracking() on e.TransactionId equals t.TransactionId
                                   join p in _db.Parties.AsNoTracking() on t.PartyId equals p.PartyId
                                   orderby e.ExecutionOrderId descending
                                   select new MaterialJobOrderOptionDto
                                   {
                                       ExecutionOrderId = e.ExecutionOrderId,
                                       CustomerName = p.PartyName,
                                       InvoiceNumber = t.ReferenceNumber
                                   }).Take(300).ToListAsync();
        return options;
    }

    // ==================== الإنشاء والتعديل ====================

    private async Task<string> GenerateNextNumberAsync()
    {
        var year = DateTime.Now.Year;
        var prefix = $"PR-{year}-";
        var last = await _db.MaterialPurchaseRequests
            .Where(r => r.RequestNumber.StartsWith(prefix))
            .OrderByDescending(r => r.RequestId)
            .Select(r => r.RequestNumber).FirstOrDefaultAsync();
        var next = 1;
        if (!string.IsNullOrEmpty(last))
        {
            var parts = last.Split('-');
            if (parts.Length == 3 && int.TryParse(parts[2], out var n)) next = n + 1;
        }
        return $"{prefix}{next:D4}";
    }

    private async Task<string?> ValidateLinesAsync(MaterialPurchaseRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.RequestingDepartment)) return "اكتب الجهة الطالبة.";
        if (dto.Lines == null || dto.Lines.Count == 0) return "لا يمكن حفظ طلب دون بند واحد على الأقل.";
        if (dto.WarehouseId.HasValue
            && !await _db.MaterialWarehouses.AnyAsync(w => w.WarehouseId == dto.WarehouseId.Value))
            return "مخزن الوجهة ليس مخزن خامات معيّنًا.";

        var materialIds = dto.Lines.Select(l => l.MaterialId).Distinct().ToList();
        var materials = await _db.Materials.AsNoTracking()
            .Where(m => materialIds.Contains(m.MaterialId)).ToDictionaryAsync(m => m.MaterialId);
        var jobOrderIds = dto.Lines.SelectMany(l => l.Allocations)
            .Where(a => a.ExecutionOrderId.HasValue).Select(a => a.ExecutionOrderId!.Value).Distinct().ToList();
        var existingJobs = await _db.ExecutionOrders.AsNoTracking()
            .Where(e => jobOrderIds.Contains(e.ExecutionOrderId)).Select(e => e.ExecutionOrderId).ToListAsync();

        foreach (var line in dto.Lines)
        {
            if (!materials.TryGetValue(line.MaterialId, out var material))
                return "إحدى الخامات في البنود غير موجودة.";
            if (!material.IsActive) return $"الخامة «{material.Name}» موقوفة ولا تُطلب.";
            if (line.RequestedQuantity <= 0)
                return $"كمية الخامة «{material.Name}» يجب أن تكون أكبر من صفر.";
            if (string.IsNullOrWhiteSpace(line.Unit)) line.Unit = material.Unit;

            // بلا توزيع = مخزون عام بكامل الكمية.
            if (line.Allocations.Count == 0)
                line.Allocations.Add(new MaterialPurchaseRequestAllocationDto { RequestedQuantity = line.RequestedQuantity });

            foreach (var alloc in line.Allocations)
            {
                if (alloc.RequestedQuantity <= 0)
                    return $"كمية توزيع الخامة «{material.Name}» يجب أن تكون أكبر من صفر.";
                if (alloc.ExecutionOrderId.HasValue && !existingJobs.Contains(alloc.ExecutionOrderId.Value))
                    return "أحد الجوب أوردرات الموزع عليها غير موجود.";
            }
            var allocated = line.Allocations.Sum(a => a.RequestedQuantity);
            if (allocated != line.RequestedQuantity)
                return $"توزيع الخامة «{material.Name}» ({allocated:N3}) لا يساوي الكمية المطلوبة ({line.RequestedQuantity:N3}).";
        }
        return null;
    }

    public async Task<(bool Success, string Message, int? RequestId)> SaveAsync(
        MaterialPurchaseRequestDto dto, string currentUserName)
    {
        MaterialPurchaseRequest? existing = null;
        if (dto.RequestId > 0)
        {
            existing = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(r => r.RequestId == dto.RequestId);
            if (existing == null) return (false, "طلب الشراء غير موجود.", null);

            var ownerDraft = existing.Status == MaterialPurchaseRequestStatuses.Draft
                && string.Equals(existing.RequestedBy, currentUserName, StringComparison.OrdinalIgnoreCase)
                && MaterialGates.CanCreatePurchaseRequest(CurrentUser);
            var factoryReview = existing.Status == MaterialPurchaseRequestStatuses.PendingFactoryReview
                && MaterialGates.CanReviewPurchaseRequest(CurrentUser);
            if (!ownerDraft && !factoryReview)
                return (false, "لا يمكن تعديل الطلب في حالته الحالية أو بصلاحيتك.", null);
        }
        else if (!MaterialGates.CanCreatePurchaseRequest(CurrentUser))
        {
            return (false, MaterialGates.DeniedMessage, null);
        }

        var error = await ValidateLinesAsync(dto);
        if (error != null) return (false, error, null);

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            if (existing == null)
            {
                existing = new MaterialPurchaseRequest
                {
                    RequestNumber = await GenerateNextNumberAsync(),
                    Status = MaterialPurchaseRequestStatuses.Draft,
                    RequestedBy = currentUserName,
                    CreatedAt = DateTime.Now
                };
                _db.MaterialPurchaseRequests.Add(existing);
            }
            existing.RequestingDepartment = dto.RequestingDepartment.Trim();
            existing.Reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim();
            existing.WarehouseId = dto.WarehouseId;
            existing.EditBy = currentUserName;
            existing.EditAt = DateTime.Now;
            await _db.SaveChangesAsync();

            var oldLines = await _db.MaterialPurchaseRequestLines
                .Where(l => l.RequestId == existing.RequestId).ToListAsync();
            var oldLineIds = oldLines.Select(l => l.RequestLineId).ToList();
            var oldAllocations = await _db.MaterialPurchaseRequestAllocations
                .Where(a => oldLineIds.Contains(a.RequestLineId)).ToListAsync();
            _db.MaterialPurchaseRequestAllocations.RemoveRange(oldAllocations);
            _db.MaterialPurchaseRequestLines.RemoveRange(oldLines);
            await _db.SaveChangesAsync();

            foreach (var line in dto.Lines)
            {
                var entity = new MaterialPurchaseRequestLine
                {
                    RequestId = existing.RequestId,
                    MaterialId = line.MaterialId,
                    RequestedQuantity = line.RequestedQuantity,
                    Unit = line.Unit,
                    Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim()
                };
                _db.MaterialPurchaseRequestLines.Add(entity);
                await _db.SaveChangesAsync();
                foreach (var alloc in line.Allocations)
                {
                    _db.MaterialPurchaseRequestAllocations.Add(new MaterialPurchaseRequestAllocation
                    {
                        RequestLineId = entity.RequestLineId,
                        ExecutionOrderId = alloc.ExecutionOrderId,
                        RequestedQuantity = alloc.RequestedQuantity
                    });
                }
            }
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, $"تم حفظ طلب شراء الخامات {existing.RequestNumber}.", existing.RequestId);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"تعذر حفظ الطلب: {UserFacingError.Message(ex)}", null);
        }
    }

    public async Task<(bool Success, string Message)> SubmitAsync(int requestId, string currentUserName)
    {
        var r = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r == null) return (false, "طلب الشراء غير موجود.");
        if (!MaterialGates.CanCreatePurchaseRequest(CurrentUser)
            || !string.Equals(r.RequestedBy, currentUserName, StringComparison.OrdinalIgnoreCase))
            return (false, MaterialGates.DeniedMessage);
        if (r.Status != MaterialPurchaseRequestStatuses.Draft)
            return (false, "الطلب مرسل من قبل أو ليس مسودة.");
        if (!await _db.MaterialPurchaseRequestLines.AnyAsync(l => l.RequestId == requestId))
            return (false, "لا يمكن إرسال طلب دون بنود.");

        r.Status = MaterialPurchaseRequestStatuses.PendingFactoryReview;
        r.SubmittedAt = DateTime.Now;
        await _db.SaveChangesAsync();

        await NotifyAsync("طلب شراء خامات بانتظار مراجعة المصنع",
            $"أرسلت «{r.RequestingDepartment}» طلب شراء خامات {r.RequestNumber} لمراجعة صلاحية المصنع.",
            currentUserName, r, MaterialGates.FactoryRole);
        return (true, $"أُرسل الطلب {r.RequestNumber} إلى صلاحية المصنع للمراجعة.");
    }

    // ==================== مراجعة المصنع ====================

    public async Task<(bool Success, string Message)> FactoryReviewAsync(
        int requestId, bool pass, string? note, string currentUserName)
    {
        if (!MaterialGates.CanReviewPurchaseRequest(CurrentUser))
            return (false, MaterialGates.DeniedMessage);
        var r = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r == null) return (false, "طلب الشراء غير موجود.");
        if (r.Status != MaterialPurchaseRequestStatuses.PendingFactoryReview)
            return (false, "الطلب ليس بانتظار مراجعة المصنع.");
        if (!pass && string.IsNullOrWhiteSpace(note))
            return (false, "اكتب سبب رفض المصنع للطلب.");

        r.FactoryReviewedBy = currentUserName;
        r.FactoryReviewedAt = DateTime.Now;
        r.FactoryReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (pass)
        {
            r.Status = MaterialPurchaseRequestStatuses.PendingApproval;
            await _db.SaveChangesAsync();
            await NotifyAsync("طلب شراء خامات بانتظار اعتماد الكميات",
                $"راجع المصنع طلب شراء الخامات {r.RequestNumber} ومرّره لاعتماد الكميات تفصيليًا.",
                currentUserName, r, SystemRoles.AccountManager, SystemRoles.Admin);
            await NotifyRequesterAsync("راجع المصنع طلب شراء الخامات",
                $"راجع المصنع طلبك {r.RequestNumber} ومرّره لاعتماد مدير الحسابات.", currentUserName, r);
            return (true, $"مُرّر الطلب {r.RequestNumber} لاعتماد مدير الحسابات.");
        }

        r.Status = MaterialPurchaseRequestStatuses.Rejected;
        r.RejectionReason = note!.Trim();
        await _db.SaveChangesAsync();
        await NotifyRequesterAsync("رفض المصنع طلب شراء الخامات",
            $"رفض المصنع طلبك {r.RequestNumber}: {r.RejectionReason}", currentUserName, r);
        return (true, $"رُفض الطلب {r.RequestNumber} بسبب مكتوب.");
    }

    // ==================== اعتماد الكميات ====================

    public async Task<(bool Success, string Message)> ApproveAsync(
        MaterialPurchaseRequestDto dto, string currentUserName)
    {
        if (!MaterialGates.CanApprovePurchaseRequest(CurrentUser))
            return (false, MaterialGates.DeniedMessage);
        var r = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(x => x.RequestId == dto.RequestId);
        if (r == null) return (false, "طلب الشراء غير موجود.");
        if (r.Status != MaterialPurchaseRequestStatuses.PendingApproval)
            return (false, "الطلب ليس بانتظار اعتماد الكميات.");

        var lines = await _db.MaterialPurchaseRequestLines
            .Where(l => l.RequestId == r.RequestId).ToListAsync();
        var lineIds = lines.Select(l => l.RequestLineId).ToList();
        var allocations = await _db.MaterialPurchaseRequestAllocations
            .Where(a => lineIds.Contains(a.RequestLineId)).ToListAsync();
        var materialNames = await _db.Materials.AsNoTracking()
            .Where(m => lines.Select(l => l.MaterialId).Contains(m.MaterialId))
            .ToDictionaryAsync(m => m.MaterialId, m => m.Name);

        foreach (var line in lines)
        {
            var dtoLine = dto.Lines.FirstOrDefault(l => l.RequestLineId == line.RequestLineId);
            if (dtoLine == null) return (false, "بيانات الاعتماد ناقصة — حدّث الصفحة وحاول مجددًا.");
            var name = materialNames.GetValueOrDefault(line.MaterialId, "الخامة");
            decimal approvedTotal = 0;
            foreach (var alloc in allocations.Where(a => a.RequestLineId == line.RequestLineId))
            {
                var dtoAlloc = dtoLine.Allocations.FirstOrDefault(a => a.AllocationId == alloc.AllocationId);
                if (dtoAlloc == null) return (false, "بيانات الاعتماد ناقصة — حدّث الصفحة وحاول مجددًا.");
                var approved = dtoAlloc.ApprovedQuantity ?? alloc.RequestedQuantity;
                if (approved < 0 || approved > alloc.RequestedQuantity)
                    return (false, $"المعتمد من «{name}» يجب أن يكون بين صفر والمطلوب ({alloc.RequestedQuantity:N3}).");
                alloc.ApprovedQuantity = approved;
                approvedTotal += approved;
            }
            if (approvedTotal == 0 && string.IsNullOrWhiteSpace(dtoLine.RejectionReason))
                return (false, $"اكتب سبب رفض بند «{name}» لأن معتمده صفر.");
            line.ApprovedQuantity = approvedTotal;
            line.RejectionReason = approvedTotal == 0 ? dtoLine.RejectionReason!.Trim() : null;
        }

        var anyApproved = lines.Any(l => (l.ApprovedQuantity ?? 0) > 0);
        var fullyApproved = lines.All(l => (l.ApprovedQuantity ?? 0) == l.RequestedQuantity);
        r.Status = !anyApproved ? MaterialPurchaseRequestStatuses.Rejected
            : fullyApproved ? MaterialPurchaseRequestStatuses.Approved
            : MaterialPurchaseRequestStatuses.PartiallyApproved;
        r.ApprovedBy = currentUserName;
        r.ApprovedAt = DateTime.Now;
        if (!anyApproved)
            r.RejectionReason = string.Join("؛ ", lines.Select(l => l.RejectionReason).Where(x => !string.IsNullOrWhiteSpace(x)));
        await _db.SaveChangesAsync();

        var title = r.Status == MaterialPurchaseRequestStatuses.Rejected
            ? "رُفضت كميات طلب شراء الخامات"
            : "اعتُمدت كميات طلب شراء الخامات";
        await NotifyRequesterAsync(title,
            $"حسم {currentUserName} اعتماد كميات طلبك {r.RequestNumber}. راجع المعتمد تفصيليًا في الطلب.",
            currentUserName, r);
        await NotifyAsync(title,
            $"حُسم اعتماد كميات طلب شراء الخامات {r.RequestNumber} — يمكن إنشاء فاتورة الشراء بسقف المعتمد.",
            currentUserName, r, MaterialGates.FactoryRole);
        return (true, r.Status == MaterialPurchaseRequestStatuses.Rejected
            ? $"رُفضت كل بنود الطلب {r.RequestNumber} بأسباب مكتوبة."
            : $"اعتُمدت كميات الطلب {r.RequestNumber} تفصيليًا.");
    }

    public async Task<(bool Success, string Message)> RejectAsync(
        int requestId, string reason, string currentUserName)
    {
        if (!MaterialGates.CanApprovePurchaseRequest(CurrentUser))
            return (false, MaterialGates.DeniedMessage);
        if (string.IsNullOrWhiteSpace(reason)) return (false, "اكتب سبب رفض الطلب.");
        var r = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r == null) return (false, "طلب الشراء غير موجود.");
        if (r.Status != MaterialPurchaseRequestStatuses.PendingApproval)
            return (false, "الطلب ليس بانتظار اعتماد الكميات.");

        var lines = await _db.MaterialPurchaseRequestLines.Where(l => l.RequestId == requestId).ToListAsync();
        var lineIds = lines.Select(l => l.RequestLineId).ToList();
        foreach (var alloc in await _db.MaterialPurchaseRequestAllocations
                     .Where(a => lineIds.Contains(a.RequestLineId)).ToListAsync())
            alloc.ApprovedQuantity = 0;
        foreach (var line in lines)
        {
            line.ApprovedQuantity = 0;
            line.RejectionReason = reason.Trim();
        }
        r.Status = MaterialPurchaseRequestStatuses.Rejected;
        r.RejectionReason = reason.Trim();
        r.ApprovedBy = currentUserName;
        r.ApprovedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await NotifyRequesterAsync("رُفض طلب شراء الخامات",
            $"رُفض طلبك {r.RequestNumber}: {r.RejectionReason}", currentUserName, r);
        return (true, $"رُفض الطلب {r.RequestNumber} بسبب مكتوب.");
    }

    public async Task<(bool Success, string Message)> CancelAsync(int requestId, string currentUserName)
    {
        var r = await _db.MaterialPurchaseRequests.FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r == null) return (false, "طلب الشراء غير موجود.");
        var owner = string.Equals(r.RequestedBy, currentUserName, StringComparison.OrdinalIgnoreCase);
        if (!owner && !MaterialGates.IsAdmin(CurrentUser)) return (false, MaterialGates.DeniedMessage);
        if (r.Status is MaterialPurchaseRequestStatuses.Approved
            or MaterialPurchaseRequestStatuses.PartiallyApproved
            or MaterialPurchaseRequestStatuses.Rejected
            or MaterialPurchaseRequestStatuses.Cancelled)
            return (false, "لا يمكن إلغاء الطلب في حالته الحالية.");
        r.Status = MaterialPurchaseRequestStatuses.Cancelled;
        await _db.SaveChangesAsync();
        return (true, $"أُلغي الطلب {r.RequestNumber}.");
    }

    // ==================== الإشعارات (بلا أسعار أبدًا) ====================

    private async Task NotifyAsync(string title, string message, string actor,
        MaterialPurchaseRequest r, params string[] roles)
    {
        try
        {
            foreach (var role in roles)
                await _notify.NotifyRoleAsync(title, message, role, actor,
                    $"factory/material-purchase-requests/{r.RequestId}",
                    "MaterialPurchaseRequests", r.RequestId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MaterialPurchaseRequestService.Notify] {ex.Message}");
        }
    }

    private async Task NotifyRequesterAsync(string title, string message, string actor, MaterialPurchaseRequest r)
    {
        try
        {
            if (!string.Equals(r.RequestedBy, actor, StringComparison.OrdinalIgnoreCase))
                await _notify.AddAsync(title, message, r.RequestedBy, actor,
                    $"factory/material-purchase-requests/{r.RequestId}",
                    "MaterialPurchaseRequests", r.RequestId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MaterialPurchaseRequestService.NotifyRequester] {ex.Message}");
        }
    }
}
