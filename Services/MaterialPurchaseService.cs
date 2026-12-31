using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class MaterialPurchaseService : IMaterialPurchaseService
{
    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;
    private readonly NotificationService _notify;

    public MaterialPurchaseService(db24804Context db, IHttpContextAccessor http, NotificationService notify)
    {
        _db = db;
        _http = http;
        _notify = notify;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;

    // ==================== آخر سعر شراء ====================

    /// <summary>
    /// آخر سعر شراء للخامة (تلميح قراءة فقط في شاشة الفاتورة).
    /// بوابة العرض نفسها: من لا يرى فواتير الشراء يرجع له لا شيء — السعر لا يغادر الخدمة.
    /// </summary>
    public async Task<decimal?> GetLastPurchasePriceAsync(int materialId)
    {
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser)) return null;
        return await MaterialPriceLookup.GetLastPurchasePriceAsync(_db, materialId);
    }

    // ==================== منتقِيات مساعدة ====================

    private async Task<List<int>> SupplierTypeIdsAsync()
        => (await _db.PartyTypes.AsNoTracking().ToListAsync())
            .Where(t => (t.PartyTypeName ?? "").Contains("مورد")
                     || (t.PartyTypeName ?? "").Contains("Supplier", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.PartyTypeId)
            .ToList();

    /// <summary>
    /// إضافة مورد سريع من شاشة فاتورة شراء الخامات: الاسم والهاتف والعنوان
    /// والرقم الضريبي والرصيد الافتتاحي ونوعه. بوابته بوابة كتابة الفاتورة
    /// نفسها (الأدمن والمصنع فقط) مفروضة هنا في الخدمة لا في الزر، ويُنشأ
    /// بنوع «مورد» تلقائيًا فيظهر في المنتقي فورًا. تكرار الهاتف مرفوض.
    /// </summary>
    public async Task<(bool Success, string Message, PartyLookupDto? Supplier)> CreateQuickSupplierAsync(
        QuickMaterialSupplierDto dto, string currentUserName)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser))
            return (false, MaterialGates.DeniedMessage, null);

        var name = (dto.PartyName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
            return (false, "اكتب اسم المورّد أولًا.", null);
        var phone = string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim();
        if (phone != null)
        {
            var duplicate = await _db.Parties.AsNoTracking()
                .Where(p => p.Phone == phone || p.Phone2 == phone)
                .Select(p => p.PartyName).FirstOrDefaultAsync();
            if (duplicate != null)
                return (false, $"رقم الهاتف مسجل أصلًا باسم «{duplicate}» — اختره من البحث بدل إنشاء مورد مكرر.", null);
        }
        if (dto.OpeningBalance.HasValue && dto.OpeningBalance.Value < 0)
            return (false, "الرصيد الافتتاحي لا يكون سالبًا — حدّد نوعه مدينًا أو دائنًا.", null);

        var supplierTypeIds = await SupplierTypeIdsAsync();
        if (supplierTypeIds.Count == 0)
            return (false, "لا يوجد نوع طرف «مورد» معرف في النظام — عرّفه أولًا من البيانات الأساسية.", null);

        var party = new Party
        {
            PartyName = name,
            PartyType = supplierTypeIds[0],
            Phone = phone,
            Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim(),
            TaxNumber = string.IsNullOrWhiteSpace(dto.TaxNumber) ? null : dto.TaxNumber.Trim(),
            OpeningBalance = dto.OpeningBalance,
            BalanceType = dto.OpeningBalance.HasValue && dto.OpeningBalance.Value != 0
                ? (dto.BalanceType == "D" ? "D" : "C") : null,
            IsActive = true,
            IsMaterialsSupplier = true,
            CreatedBy = currentUserName,
            CreatedAt = DateTime.Now
        };
        _db.Parties.Add(party);
        await _db.SaveChangesAsync();

        return (true, $"أُضيف المورّد «{name}» واختير في الفاتورة.",
            new PartyLookupDto { PartyId = party.PartyId, PartyName = party.PartyName, Phone = party.Phone });
    }

    public async Task<List<PartyLookupDto>> SearchSuppliersAsync(string? search, int max = 30)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser)) return new List<PartyLookupDto>();

        // البحث عن المورّدين فقط: أنواع الأطراف التي تحمل «مورد» أو "Supplier" في اسمها،
        // تُحسم وقت التشغيل من جدول الأنواع. إن لم يوجد نوع مورّد فالقائمة فارغة — لا رجوع لكل الأطراف.
        var supplierTypeIds = await SupplierTypeIdsAsync();
        if (supplierTypeIds.Count == 0) return new List<PartyLookupDto>();

        var list = await _db.Parties.AsNoTracking()
            .Where(p => p.IsActive == true && p.PartyId != 11 && supplierTypeIds.Contains(p.PartyType))
            .OrderBy(p => p.PartyName)
            .Select(p => new PartyLookupDto
            {
                PartyId = p.PartyId,
                PartyName = p.PartyName,
                Phone = p.Phone,
                Phone2 = p.Phone2,
                City = p.City
            })
            .ToListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(p =>
                    (p.PartyName ?? "").ContainsArabic(s) ||
                    (p.Phone ?? "").ContainsArabic(s) ||
                    (p.Phone2 ?? "").ContainsArabic(s))
                .ToList();
        }

        return list.Take(max).ToList();
    }

    // ==================== القائمة والتفاصيل ====================

    public async Task<List<MaterialPurchaseInvoiceListDto>> GetInvoicesAsync(
        DateTime? from = null, DateTime? to = null, int? partyId = null, bool? isReceived = null)
    {
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser))
            return new List<MaterialPurchaseInvoiceListDto>();

        var query = _db.MaterialPurchaseInvoices.AsNoTracking().AsQueryable();
        if (from.HasValue) query = query.Where(i => i.InvoiceDate >= from.Value.Date);
        if (to.HasValue) query = query.Where(i => i.InvoiceDate < to.Value.Date.AddDays(1));
        if (partyId.HasValue) query = query.Where(i => i.PartyId == partyId.Value);
        if (isReceived.HasValue) query = query.Where(i => i.IsReceived == isReceived.Value);

        return await (from i in query
                      join p in _db.Parties.AsNoTracking() on i.PartyId equals p.PartyId
                      join w in _db.Warehouses.AsNoTracking() on i.WarehouseId equals w.WarehouseId
                      orderby i.InvoiceDate descending, i.InvoiceId descending
                      select new MaterialPurchaseInvoiceListDto
                      {
                          InvoiceId = i.InvoiceId,
                          InvoiceNumber = i.InvoiceNumber,
                          PartyId = i.PartyId,
                          PartyName = p.PartyName,
                          WarehouseId = i.WarehouseId,
                          WarehouseName = w.WarehouseName,
                          InvoiceDate = i.InvoiceDate,
                          GrandTotal = i.GrandTotal,
                          Status = i.Status,
                          IsReceived = i.IsReceived,
                          ReceivedAt = i.ReceivedAt,
                          PurchaseRequestNumber = _db.MaterialPurchaseRequests
                              .Where(r => r.RequestId == i.PurchaseRequestId)
                              .Select(r => r.RequestNumber).FirstOrDefault(),
                          LinesCount = _db.MaterialPurchaseInvoiceLines.Count(l => l.InvoiceId == i.InvoiceId),
                          AttachmentsCount = _db.MaterialPurchaseInvoiceAttachments.Count(a => a.InvoiceId == i.InvoiceId),
                          IsAccountingPosted = i.AccountingPostedAt != null
                      }).ToListAsync();
    }

    public async Task<MaterialPurchaseInvoiceDto?> GetInvoiceAsync(int invoiceId)
    {
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser)) return null;

        var dto = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                         join p in _db.Parties.AsNoTracking() on i.PartyId equals p.PartyId
                         join w in _db.Warehouses.AsNoTracking() on i.WarehouseId equals w.WarehouseId
                         where i.InvoiceId == invoiceId
                         select new MaterialPurchaseInvoiceDto
                         {
                             InvoiceId = i.InvoiceId,
                             InvoiceNumber = i.InvoiceNumber,
                             PartyId = i.PartyId,
                             PartyName = p.PartyName,
                             WarehouseId = i.WarehouseId,
                             WarehouseName = w.WarehouseName,
                             InvoiceDate = i.InvoiceDate,
                             SupplierInvoiceNumber = i.SupplierInvoiceNumber,
                             DueDate = i.DueDate,
                             DiscountAmount = i.DiscountAmount,
                             TotalAmount = i.TotalAmount,
                             GrandTotal = i.GrandTotal,
                             Status = i.Status,
                             IsReceived = i.IsReceived,
                             ReceivedAt = i.ReceivedAt,
                             ReceivedBy = i.ReceivedBy,
                             ReceivedNotes = i.ReceivedNotes,
                             Notes = i.Notes,
                             CreatedBy = i.CreatedBy,
                             CreatedAt = i.CreatedAt,
                             AccountingBranchId = i.AccountingBranchId,
                             AccountingPostedAt = i.AccountingPostedAt,
                             AccountingPostedBy = i.AccountingPostedBy,
                             PurchaseRequestId = i.PurchaseRequestId,
                             PurchaseRequestNumber = _db.MaterialPurchaseRequests
                                 .Where(r => r.RequestId == i.PurchaseRequestId)
                                 .Select(r => r.RequestNumber).FirstOrDefault()
                         }).FirstOrDefaultAsync();

        if (dto == null) return null;

        if (dto.AccountingBranchId.HasValue)
            dto.AccountingBranchName = await _db.Branches.AsNoTracking()
                .Where(b => b.BranchId == dto.AccountingBranchId.Value)
                .Select(b => b.BranchNameAr)
                .FirstOrDefaultAsync();

        dto.Lines = await (from l in _db.MaterialPurchaseInvoiceLines.AsNoTracking()
                           join m in _db.Materials.AsNoTracking() on l.MaterialId equals m.MaterialId
                           where l.InvoiceId == invoiceId
                           orderby l.LineId
                           select new MaterialPurchaseLineDto
                           {
                               LineId = l.LineId,
                               MaterialId = l.MaterialId,
                               MaterialCode = m.Code,
                               MaterialName = m.Name,
                               Quantity = l.Quantity,
                               Unit = l.Unit,
                               UnitPrice = l.UnitPrice,
                               LineTotal = l.LineTotal,
                               Notes = l.Notes,
                               PurchaseRequestAllocationId = l.PurchaseRequestAllocationId
                           }).ToListAsync();

        // تسمية التوزيع وسقفه المتبقي للعرض في نموذج الفاتورة.
        var allocIds = dto.Lines.Where(l => l.PurchaseRequestAllocationId.HasValue)
            .Select(l => l.PurchaseRequestAllocationId!.Value).Distinct().ToList();
        if (allocIds.Count > 0)
        {
            var allocs = await _db.MaterialPurchaseRequestAllocations.AsNoTracking()
                .Where(a => allocIds.Contains(a.AllocationId)).ToListAsync();
            var orderIds = allocs.Where(a => a.ExecutionOrderId.HasValue)
                .Select(a => a.ExecutionOrderId!.Value).Distinct().ToList();
            var customers = await (from e in _db.ExecutionOrders.AsNoTracking()
                                   join t in _db.Transactions.AsNoTracking() on e.TransactionId equals t.TransactionId
                                   join pt in _db.Parties.AsNoTracking() on t.PartyId equals pt.PartyId
                                   where orderIds.Contains(e.ExecutionOrderId)
                                   select new { e.ExecutionOrderId, pt.PartyName })
                .ToDictionaryAsync(x => x.ExecutionOrderId, x => x.PartyName);
            var invoicedElsewhere = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                                           join l in _db.MaterialPurchaseInvoiceLines.AsNoTracking() on i.InvoiceId equals l.InvoiceId
                                           where i.Status != "Cancelled" && i.InvoiceId != invoiceId
                                                 && l.PurchaseRequestAllocationId.HasValue
                                                 && allocIds.Contains(l.PurchaseRequestAllocationId.Value)
                                           group l by l.PurchaseRequestAllocationId!.Value into g
                                           select new { AllocationId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.AllocationId, x => x.Qty);
            foreach (var line in dto.Lines.Where(l => l.PurchaseRequestAllocationId.HasValue))
            {
                var alloc = allocs.FirstOrDefault(a => a.AllocationId == line.PurchaseRequestAllocationId!.Value);
                if (alloc == null) continue;
                line.AllocationLabel = alloc.ExecutionOrderId.HasValue
                    ? $"EXE-{alloc.ExecutionOrderId.Value:D5} — {customers.GetValueOrDefault(alloc.ExecutionOrderId.Value, "")}"
                    : "مخزون عام";
                line.AllocationRemainingCap = Math.Max(0,
                    (alloc.ApprovedQuantity ?? 0) - invoicedElsewhere.GetValueOrDefault(alloc.AllocationId));
            }
        }

        return dto;
    }

    // ==================== الإنشاء والتعديل والإلغاء ====================

    public async Task<string> GenerateNextNumberAsync()
    {
        // على نمط GenerateNextInvoiceNumberAsync — بادئة MAT وسنة ومسلسل من خمس خانات.
        var year = DateTime.Now.Year;
        var prefix = $"MAT-{year}-";

        var lastNumber = await _db.MaterialPurchaseInvoices
            .Where(i => i.InvoiceNumber != null && i.InvoiceNumber.StartsWith(prefix))
            .OrderByDescending(i => i.InvoiceId)
            .Select(i => i.InvoiceNumber)
            .FirstOrDefaultAsync();

        int next = 1;
        if (!string.IsNullOrEmpty(lastNumber))
        {
            var parts = lastNumber.Split('-');
            if (parts.Length == 3 && int.TryParse(parts[2], out var n))
                next = n + 1;
        }

        return $"{prefix}{next:D5}";
    }

    public async Task<(bool Success, string Message, int? InvoiceId)> SaveInvoiceAsync(
        MaterialPurchaseInvoiceDto dto, string currentUserName)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser))
            return (false, MaterialGates.DeniedMessage, null);

        if (dto.PartyId <= 0) return (false, "اختر المورّد أولًا.", null);
        if (dto.WarehouseId <= 0) return (false, "اختر مخزن الخامات الوجهة أولًا.", null);
        if (dto.Lines == null || dto.Lines.Count == 0)
            return (false, "لا يمكن حفظ فاتورة دون بند واحد على الأقل.", null);

        // المورّد يجب أن يكون موردًا نشطًا فعلًا — لا Party 11 (المصنع نفسه
        // مورد المرايا) ولا طرفًا من نوع آخر، والفحص هنا في الخدمة لا في المنتقي فقط.
        var supplierTypeIds = await SupplierTypeIdsAsync();
        var partyExists = dto.PartyId != 11 && await _db.Parties.AnyAsync(
            p => p.PartyId == dto.PartyId && p.IsActive == true && supplierTypeIds.Contains(p.PartyType));
        if (!partyExists) return (false, "المورّد غير موجود أو غير نشط أو ليس من نوع مورد.", null);

        var warehouseDesignated = await _db.MaterialWarehouses
            .AnyAsync(w => w.WarehouseId == dto.WarehouseId);
        if (!warehouseDesignated)
            return (false, "مخزن الوجهة ليس مخزن خامات معيّنًا.", null);

        var materialIds = dto.Lines.Select(l => l.MaterialId).Distinct().ToList();
        var materials = await _db.Materials.AsNoTracking()
            .Where(m => materialIds.Contains(m.MaterialId))
            .ToDictionaryAsync(m => m.MaterialId);
        foreach (var line in dto.Lines)
        {
            if (!materials.TryGetValue(line.MaterialId, out var material))
                return (false, "إحدى الخامات في البنود غير موجودة.", null);
            if (!material.IsActive)
                return (false, $"الخامة «{material.Name}» موقوفة ولا تُشترى.", null);
            if (line.Quantity <= 0)
                return (false, $"كمية الخامة «{material.Name}» يجب أن تكون أكبر من صفر.", null);
            if (line.UnitPrice < 0)
                return (false, $"سعر الخامة «{material.Name}» لا يمكن أن يكون سالبًا.", null);
        }

        // سقف طلب الشراء المعتمد: فاتورة مرتبطة بطلب لا تتجاوز المعتمد
        // تفصيليًا لكل توزيع (جوب أوردر أو مخزون عام) ولا إجمالي الخامة،
        // محسوبًا مع فواتير الطلب الأخرى غير الملغاة، ومخزنها مخزن الطلب.
        if (dto.PurchaseRequestId.HasValue)
        {
            var request = await _db.MaterialPurchaseRequests.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RequestId == dto.PurchaseRequestId.Value);
            if (request == null) return (false, "طلب شراء الخامات المرتبط غير موجود.", null);
            if (request.Status != MaterialPurchaseRequestStatuses.Approved
                && request.Status != MaterialPurchaseRequestStatuses.PartiallyApproved)
                return (false, $"طلب الشراء {request.RequestNumber} غير معتمد الكميات بعد، فلا تُنشأ منه فاتورة.", null);
            if (request.WarehouseId.HasValue && dto.WarehouseId != request.WarehouseId.Value)
            {
                var reqWarehouse = await _db.Warehouses.AsNoTracking()
                    .Where(w => w.WarehouseId == request.WarehouseId.Value)
                    .Select(w => w.WarehouseName).FirstOrDefaultAsync();
                return (false, $"مخزن الفاتورة يجب أن يكون مخزن طلب الشراء {request.RequestNumber} نفسه («{reqWarehouse}»).", null);
            }

            var requestLines = await _db.MaterialPurchaseRequestLines.AsNoTracking()
                .Where(l => l.RequestId == request.RequestId).ToListAsync();
            var lineById = requestLines.ToDictionary(l => l.RequestLineId);
            var allocations = await _db.MaterialPurchaseRequestAllocations.AsNoTracking()
                .Where(a => lineById.Keys.Contains(a.RequestLineId)).ToListAsync();
            var allocationById = allocations.ToDictionary(a => a.AllocationId);

            var approvedByMaterial = requestLines.GroupBy(l => l.MaterialId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.ApprovedQuantity ?? 0));
            var priorLines = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                                    join l in _db.MaterialPurchaseInvoiceLines.AsNoTracking() on i.InvoiceId equals l.InvoiceId
                                    where i.PurchaseRequestId == request.RequestId
                                          && i.Status != "Cancelled" && i.InvoiceId != dto.InvoiceId
                                    select new { l.MaterialId, l.Quantity, l.PurchaseRequestAllocationId }).ToListAsync();
            var alreadyByMaterial = priorLines.GroupBy(x => x.MaterialId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            var alreadyByAllocation = priorLines.Where(x => x.PurchaseRequestAllocationId.HasValue)
                .GroupBy(x => x.PurchaseRequestAllocationId!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            foreach (var line in dto.Lines)
            {
                var name = materials[line.MaterialId].Name;
                if (line.PurchaseRequestAllocationId.HasValue)
                {
                    if (!allocationById.TryGetValue(line.PurchaseRequestAllocationId.Value, out var alloc)
                        || lineById[alloc.RequestLineId].MaterialId != line.MaterialId)
                        return (false, $"توزيع الخامة «{name}» لا يخص طلب الشراء {request.RequestNumber}.", null);
                }
                else if (dto.InvoiceId == 0)
                {
                    // فاتورة جديدة من طلب: كل بند مربوط بتوزيعه المعتمد.
                    // (بنود فواتير سابقة بلا توزيع تُحسم بسقف الخامة الإجمالي أدناه.)
                    return (false, $"بند «{name}» في فاتورة مرتبطة بطلب {request.RequestNumber} يجب أن يرتبط بتوزيع معتمد (جوب أوردر أو مخزون عام) — اختره من «اختيار من طلب شراء معتمد».", null);
                }
            }

            foreach (var group in dto.Lines.Where(l => l.PurchaseRequestAllocationId.HasValue)
                         .GroupBy(l => l.PurchaseRequestAllocationId!.Value))
            {
                var alloc = allocationById[group.Key];
                var name = materials[lineById[alloc.RequestLineId].MaterialId].Name;
                var remaining = (alloc.ApprovedQuantity ?? 0) - alreadyByAllocation.GetValueOrDefault(group.Key);
                var requested = group.Sum(l => l.Quantity);
                if (requested > remaining)
                    return (false, $"كمية «{name}» لهذا التوزيع ({requested:N3}) تتجاوز المتبقي المعتمد له من طلب {request.RequestNumber} ({Math.Max(0, remaining):N3}).", null);
            }

            foreach (var group in dto.Lines.GroupBy(l => l.MaterialId))
            {
                var name = materials[group.Key].Name;
                if (!approvedByMaterial.TryGetValue(group.Key, out var approved) || approved <= 0)
                    return (false, $"الخامة «{name}» غير معتمدة في طلب الشراء {request.RequestNumber} فلا تدخل فاتورته.", null);
                var remaining = approved - alreadyByMaterial.GetValueOrDefault(group.Key);
                var requested = group.Sum(l => l.Quantity);
                if (requested > remaining)
                    return (false, $"كمية «{name}» ({requested:N3}) تتجاوز المتبقي المعتمد من طلب {request.RequestNumber} ({Math.Max(0, remaining):N3}).", null);
            }
        }
        else
        {
            // شراء مباشر دون طلب: مسموح، لكن بلا ربط توزيع يتيم.
            foreach (var line in dto.Lines) line.PurchaseRequestAllocationId = null;
        }

        // حساب الإجماليات في الخدمة — لا تُقبل من الشاشة كما هي.
        foreach (var line in dto.Lines)
        {
            line.LineTotal = Math.Round(line.Quantity * line.UnitPrice, 2);
            if (string.IsNullOrWhiteSpace(line.Unit))
                line.Unit = materials[line.MaterialId].Unit;
        }
        var totalAmount = dto.Lines.Sum(l => l.LineTotal);
        if (dto.DiscountAmount < 0 || dto.DiscountAmount > totalAmount)
            return (false, "قيمة الخصم غير صحيحة.", null);
        var grandTotal = totalAmount - dto.DiscountAmount;

        if (dto.InvoiceId == 0)
        {
            var invoice = new MaterialPurchaseInvoice
            {
                InvoiceNumber = await GenerateNextNumberAsync(),
                PartyId = dto.PartyId,
                WarehouseId = dto.WarehouseId,
                InvoiceDate = dto.InvoiceDate,
                SupplierInvoiceNumber = string.IsNullOrWhiteSpace(dto.SupplierInvoiceNumber) ? null : dto.SupplierInvoiceNumber.Trim(),
                DueDate = dto.DueDate,
                TotalAmount = totalAmount,
                DiscountAmount = dto.DiscountAmount,
                GrandTotal = grandTotal,
                PaidAmount = 0,
                Status = "Open",
                IsReceived = false,
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                PurchaseRequestId = dto.PurchaseRequestId,
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };
            using var tx = await _db.Database.BeginTransactionAsync();
            _db.MaterialPurchaseInvoices.Add(invoice);
            await _db.SaveChangesAsync();

            foreach (var line in dto.Lines)
            {
                _db.MaterialPurchaseInvoiceLines.Add(new MaterialPurchaseInvoiceLine
                {
                    InvoiceId = invoice.InvoiceId,
                    MaterialId = line.MaterialId,
                    Quantity = line.Quantity,
                    Unit = line.Unit,
                    UnitPrice = line.UnitPrice,
                    LineTotal = line.LineTotal,
                    Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim(),
                    PurchaseRequestAllocationId = line.PurchaseRequestAllocationId
                });
            }
            await MarkMaterialsSupplierAsync(dto.PartyId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyInvoiceCreatedAsync(invoice, currentUserName);
            return (true, $"تم إنشاء فاتورة شراء الخامات {invoice.InvoiceNumber} بنجاح.", invoice.InvoiceId);
        }

        var existing = await _db.MaterialPurchaseInvoices
            .FirstOrDefaultAsync(i => i.InvoiceId == dto.InvoiceId);
        if (existing == null) return (false, "الفاتورة غير موجودة.", null);
        if (existing.IsReceived) return (false, "لا يمكن تعديل فاتورة مستلَمة.", null);
        if (existing.Status == "Cancelled") return (false, "لا يمكن تعديل فاتورة ملغاة.", null);

        existing.PartyId = dto.PartyId;
        existing.WarehouseId = dto.WarehouseId;
        existing.InvoiceDate = dto.InvoiceDate;
        existing.SupplierInvoiceNumber = string.IsNullOrWhiteSpace(dto.SupplierInvoiceNumber) ? null : dto.SupplierInvoiceNumber.Trim();
        existing.DueDate = dto.DueDate;
        existing.TotalAmount = totalAmount;
        existing.DiscountAmount = dto.DiscountAmount;
        existing.GrandTotal = grandTotal;
        existing.Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim();
        if (dto.PurchaseRequestId.HasValue) existing.PurchaseRequestId = dto.PurchaseRequestId;
        existing.EditBy = currentUserName;
        existing.EditAt = DateTime.Now;

        var oldLines = await _db.MaterialPurchaseInvoiceLines
            .Where(l => l.InvoiceId == dto.InvoiceId)
            .ToListAsync();
        _db.MaterialPurchaseInvoiceLines.RemoveRange(oldLines);
        foreach (var line in dto.Lines)
        {
            _db.MaterialPurchaseInvoiceLines.Add(new MaterialPurchaseInvoiceLine
            {
                InvoiceId = dto.InvoiceId,
                MaterialId = line.MaterialId,
                Quantity = line.Quantity,
                Unit = line.Unit,
                UnitPrice = line.UnitPrice,
                LineTotal = line.LineTotal,
                Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim(),
                PurchaseRequestAllocationId = line.PurchaseRequestAllocationId
            });
        }
        await MarkMaterialsSupplierAsync(dto.PartyId);
        await _db.SaveChangesAsync();
        return (true, $"تم حفظ تعديلات الفاتورة {existing.InvoiceNumber} بنجاح.", existing.InvoiceId);
    }

    // من اشترينا منه خامات يصير مورّد خامات مميّزًا فيختفي عن المعرض والمبيعات.
    private async Task MarkMaterialsSupplierAsync(int partyId)
    {
        if (partyId == 11) return;
        var party = await _db.Parties.FirstOrDefaultAsync(p => p.PartyId == partyId);
        if (party != null && !party.IsMaterialsSupplier) party.IsMaterialsSupplier = true;
    }

    public async Task<(bool Success, string Message)> CancelInvoiceAsync(int invoiceId, string currentUserName)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser))
            return (false, MaterialGates.DeniedMessage);

        var invoice = await _db.MaterialPurchaseInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == invoiceId);
        if (invoice == null) return (false, "الفاتورة غير موجودة.");
        if (invoice.IsReceived) return (false, "لا يمكن إلغاء فاتورة مستلَمة.");
        if (invoice.Status == "Cancelled") return (false, "هذه الفاتورة ملغاة من قبل.");

        // إلغاء شرطي ذرّي: لا إلغاء لفاتورة استُلمت في اللحظة نفسها.
        var claimed = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE dbo.MaterialPurchaseInvoices
            SET Status = N'Cancelled', EditBy = {currentUserName}, EditAt = {DateTime.Now}
            WHERE InvoiceId = {invoiceId} AND IsReceived = 0 AND Status <> N'Cancelled'");
        if (claimed == 0) return (false, "حُسمت هذه الفاتورة من قبل ولا تُلغى الآن.");
        return (true, $"تم إلغاء الفاتورة {invoice.InvoiceNumber}.");
    }

    // ==================== الاستلام (كميات فقط — بلا أسعار) ====================

    public async Task<List<MaterialReceiptDto>> GetPendingReceiptsAsync()
    {
        if (!MaterialGates.CanReceive(CurrentUser)) return new List<MaterialReceiptDto>();

        return await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                      join p in _db.Parties.AsNoTracking() on i.PartyId equals p.PartyId
                      join w in _db.Warehouses.AsNoTracking() on i.WarehouseId equals w.WarehouseId
                      where !i.IsReceived && i.Status != "Cancelled"
                      orderby i.InvoiceDate, i.InvoiceId
                      select new MaterialReceiptDto
                      {
                          InvoiceId = i.InvoiceId,
                          InvoiceNumber = i.InvoiceNumber,
                          PartyName = p.PartyName,
                          WarehouseId = i.WarehouseId,
                          WarehouseName = w.WarehouseName,
                          InvoiceDate = i.InvoiceDate,
                          LinesCount = _db.MaterialPurchaseInvoiceLines.Count(l => l.InvoiceId == i.InvoiceId)
                      }).ToListAsync();
    }

    public async Task<MaterialReceiptDto?> GetReceiptAsync(int invoiceId)
    {
        if (!MaterialGates.CanReceive(CurrentUser)) return null;

        var dto = await (from i in _db.MaterialPurchaseInvoices.AsNoTracking()
                         join p in _db.Parties.AsNoTracking() on i.PartyId equals p.PartyId
                         join w in _db.Warehouses.AsNoTracking() on i.WarehouseId equals w.WarehouseId
                         where i.InvoiceId == invoiceId && !i.IsReceived && i.Status != "Cancelled"
                         select new MaterialReceiptDto
                         {
                             InvoiceId = i.InvoiceId,
                             InvoiceNumber = i.InvoiceNumber,
                             PartyName = p.PartyName,
                             WarehouseId = i.WarehouseId,
                             WarehouseName = w.WarehouseName,
                             InvoiceDate = i.InvoiceDate
                         }).FirstOrDefaultAsync();

        if (dto == null) return null;

        dto.Lines = await (from l in _db.MaterialPurchaseInvoiceLines.AsNoTracking()
                           join m in _db.Materials.AsNoTracking() on l.MaterialId equals m.MaterialId
                           where l.InvoiceId == invoiceId
                           orderby l.LineId
                           select new MaterialReceiptLineDto
                           {
                               MaterialId = l.MaterialId,
                               MaterialCode = m.Code,
                               MaterialName = m.Name,
                               Quantity = l.Quantity,
                               Unit = l.Unit
                           }).ToListAsync();
        dto.LinesCount = dto.Lines.Count;
        return dto;
    }

    public async Task<(bool Success, string Message)> ReceiveInvoiceAsync(
        int invoiceId, string currentUserName, string? notes = null)
    {
        if (!MaterialGates.CanReceive(CurrentUser))
            return (false, MaterialGates.DeniedMessage);

        var invoice = await _db.MaterialPurchaseInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.InvoiceId == invoiceId);
        if (invoice == null) return (false, "فاتورة شراء الخامات غير موجودة.");
        if (invoice.Status == "Cancelled") return (false, "لا يمكن استلام فاتورة ملغاة.");
        if (invoice.IsReceived) return (false, "تم استلام هذه الفاتورة بالفعل.");

        var lines = await _db.MaterialPurchaseInvoiceLines.AsNoTracking()
            .Where(l => l.InvoiceId == invoiceId).ToListAsync();
        if (lines.Count == 0) return (false, "هذه الفاتورة بلا بنود ولا يمكن استلامها.");

        var now = DateTime.Now;
        var receivedNotes = string.IsNullOrWhiteSpace(notes)
            ? "تم الاستلام وإدخال الخامات إلى المخزن" : notes.Trim();
        // الترحيل المحاسبي عند الاستلام مرة واحدة على فرع مخزن الخامات
        // (فرع المصنع) — بلا صف في Transactions حتى لا تظهر في أي سطح بيعي.
        var branchId = invoice.AccountingBranchId ?? await _db.Warehouses.AsNoTracking()
            .Where(w => w.WarehouseId == invoice.WarehouseId)
            .Select(w => w.BranchId).FirstOrDefaultAsync();

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // مطالبة ذرّية أولًا: فاتورة واحدة لا تُستلم مرتين ولو تزامن أمينان،
            // فلا تتضاعف الحركات ولا الأرصدة أبدًا.
            var claimed = invoice.AccountingPostedAt == null
                ? await _db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE dbo.MaterialPurchaseInvoices
                    SET IsReceived = 1, ReceivedAt = {now}, ReceivedBy = {currentUserName},
                        ReceivedNotes = {receivedNotes}, AccountingBranchId = {branchId},
                        AccountingPostedAt = {now}, AccountingPostedBy = {currentUserName}
                    WHERE InvoiceId = {invoiceId} AND IsReceived = 0 AND Status <> N'Cancelled'")
                : await _db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE dbo.MaterialPurchaseInvoices
                    SET IsReceived = 1, ReceivedAt = {now}, ReceivedBy = {currentUserName},
                        ReceivedNotes = {receivedNotes}
                    WHERE InvoiceId = {invoiceId} AND IsReceived = 0 AND Status <> N'Cancelled'");
            if (claimed == 0)
            {
                await tx.RollbackAsync();
                return (false, "تم استلام هذه الفاتورة بالفعل أو أُلغيت.");
            }

            foreach (var line in lines)
            {
                _db.MaterialStockMovements.Add(new MaterialStockMovement
                {
                    MaterialId = line.MaterialId,
                    WarehouseId = invoice.WarehouseId,
                    TransactionType = "In",
                    Quantity = line.Quantity,
                    MovementDate = now,
                    ReferenceId = invoice.InvoiceId,
                    ReferenceType = MaterialReferenceTypes.PurchaseReceipt,
                    UnitPrice = line.UnitPrice,
                    TotalAmount = line.LineTotal,
                    Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                    CreatedBy = currentUserName,
                    CreatedAt = now
                });

                // رفع الرصيد ذرّيًا (تحديث أو إنشاء) بلا سباق على الصف نفسه.
                await _db.Database.ExecuteSqlInterpolatedAsync($@"
                    MERGE dbo.MaterialStockLevels WITH (HOLDLOCK) AS target
                    USING (SELECT {line.MaterialId} AS MaterialId, {invoice.WarehouseId} AS WarehouseId) AS source
                    ON target.MaterialId = source.MaterialId AND target.WarehouseId = source.WarehouseId
                    WHEN MATCHED THEN
                        UPDATE SET Quantity = target.Quantity + {line.Quantity}, LastUpdatedAt = {now}
                    WHEN NOT MATCHED THEN
                        INSERT (MaterialId, WarehouseId, Quantity, LastUpdatedAt, CreatedBy, CreatedAt)
                        VALUES ({line.MaterialId}, {invoice.WarehouseId}, {line.Quantity}, {now}, {currentUserName}, {now});");
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyInvoiceReceivedAsync(invoice, currentUserName);
            return (true, $"تم استلام الفاتورة {invoice.InvoiceNumber} وإدخال الخامات إلى المخزن بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"تعذر إتمام الاستلام: {UserFacingError.Message(ex)}");
        }
    }

    // ==================== الإشعارات (مستقبِلون مقيدون بقاعدة الرؤية) ====================

    private async Task NotifyInvoiceCreatedAsync(MaterialPurchaseInvoice invoice, string actor)
    {
        try
        {
            var warehouseName = await _db.Warehouses.AsNoTracking()
                .Where(w => w.WarehouseId == invoice.WarehouseId)
                .Select(w => w.WarehouseName)
                .FirstOrDefaultAsync();

            // بلا أي إجمالي أو سعر في نص الإشعار.
            var title = "فاتورة شراء خامات بانتظار الاستلام";
            var message = $"صدرت فاتورة شراء خامات {invoice.InvoiceNumber} إلى مخزن «{warehouseName}» بواسطة {actor}. الفاتورة بانتظار الاستلام من شاشة استلام شراء الخامات.";

            await _notify.NotifyRoleAsync(title, message, MaterialGates.FactoryRole, actor,
                "factory/material-receipts", "MaterialPurchaseInvoices", invoice.InvoiceId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.MaterialStorekeeper, actor,
                "factory/material-receipts", "MaterialPurchaseInvoices", invoice.InvoiceId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MaterialPurchaseService.NotifyCreated] {ex.Message}");
        }
    }

    private async Task NotifyInvoiceReceivedAsync(MaterialPurchaseInvoice invoice, string actor)
    {
        try
        {
            var title = "تم استلام فاتورة شراء خامات";
            var message = $"تم استلام فاتورة شراء الخامات {invoice.InvoiceNumber} وإدخال بنودها إلى المخزن بواسطة {actor}.";

            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, actor,
                "factory/material-purchases", "MaterialPurchaseInvoices", invoice.InvoiceId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.AccountManager, actor,
                "factory/material-purchases", "MaterialPurchaseInvoices", invoice.InvoiceId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MaterialPurchaseService.NotifyReceived] {ex.Message}");
        }
    }
}
