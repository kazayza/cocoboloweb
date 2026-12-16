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

    public async Task<List<PartyLookupDto>> SearchSuppliersAsync(string? search, int max = 30)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser)) return new List<PartyLookupDto>();

        // البحث عن المورّدين فقط: أنواع الأطراف التي تحمل «مورد» أو "Supplier" في اسمها،
        // تُحسم وقت التشغيل من جدول الأنواع. إن لم يوجد نوع مورّد فالقائمة فارغة — لا رجوع لكل الأطراف.
        var supplierTypeIds = (await _db.PartyTypes.AsNoTracking().ToListAsync())
            .Where(t => (t.PartyTypeName ?? "").Contains("مورد")
                     || (t.PartyTypeName ?? "").Contains("Supplier", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.PartyTypeId)
            .ToList();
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
                             AccountingPostedBy = i.AccountingPostedBy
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
                               Notes = l.Notes
                           }).ToListAsync();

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

        var partyExists = await _db.Parties.AnyAsync(p => p.PartyId == dto.PartyId && p.IsActive == true);
        if (!partyExists) return (false, "المورّد غير موجود أو غير نشط.", null);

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
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };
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
                    Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim()
                });
            }
            await _db.SaveChangesAsync();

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
                Notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim()
            });
        }
        await _db.SaveChangesAsync();
        return (true, $"تم حفظ تعديلات الفاتورة {existing.InvoiceNumber} بنجاح.", existing.InvoiceId);
    }

    public async Task<(bool Success, string Message)> CancelInvoiceAsync(int invoiceId, string currentUserName)
    {
        if (!MaterialGates.CanWritePurchaseInvoices(CurrentUser))
            return (false, MaterialGates.DeniedMessage);

        var invoice = await _db.MaterialPurchaseInvoices.FirstOrDefaultAsync(i => i.InvoiceId == invoiceId);
        if (invoice == null) return (false, "الفاتورة غير موجودة.");
        if (invoice.IsReceived) return (false, "لا يمكن إلغاء فاتورة مستلَمة.");
        if (invoice.Status == "Cancelled") return (false, "هذه الفاتورة ملغاة من قبل.");

        invoice.Status = "Cancelled";
        invoice.EditBy = currentUserName;
        invoice.EditAt = DateTime.Now;
        await _db.SaveChangesAsync();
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

        // على نمط ReceivePurchaseInvoiceAsync: الاستلام إجراء واحد صريح،
        // وفي عملية قاعدة بيانات واحدة (حركات + أرصدة + تعليم الفاتورة).
        var invoice = await _db.MaterialPurchaseInvoices
            .FirstOrDefaultAsync(i => i.InvoiceId == invoiceId);

        if (invoice == null) return (false, "فاتورة شراء الخامات غير موجودة.");
        if (invoice.Status == "Cancelled") return (false, "لا يمكن استلام فاتورة ملغاة.");
        if (invoice.IsReceived) return (false, "تم استلام هذه الفاتورة بالفعل.");

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var lines = await _db.MaterialPurchaseInvoiceLines
                .Where(l => l.InvoiceId == invoiceId)
                .ToListAsync();
            if (lines.Count == 0) return (false, "هذه الفاتورة بلا بنود ولا يمكن استلامها.");

            var now = DateTime.Now;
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

                var level = await _db.MaterialStockLevels
                    .FirstOrDefaultAsync(l => l.MaterialId == line.MaterialId && l.WarehouseId == invoice.WarehouseId);
                if (level == null)
                {
                    _db.MaterialStockLevels.Add(new MaterialStockLevel
                    {
                        MaterialId = line.MaterialId,
                        WarehouseId = invoice.WarehouseId,
                        Quantity = line.Quantity,
                        LastUpdatedAt = now,
                        CreatedBy = currentUserName,
                        CreatedAt = now
                    });
                }
                else
                {
                    level.Quantity += line.Quantity;
                    level.LastUpdatedAt = now;
                }
            }

            invoice.IsReceived = true;
            invoice.ReceivedAt = now;
            invoice.ReceivedBy = currentUserName;

            // الترحيل المحاسبي عند الاستلام مرة واحدة: أصل مخزون الخامات
            // (الأرصدة التي دخلت أعلاه) ومستحقات المورّد، وكلاهما على فرع
            // مخزن الخامات (فرع المصنع) في قائمة المركز المالي. لا صف في
            // Transactions حتى لا تظهر الفاتورة في أي سطح بيعي، والختم
            // يمنع الترحيل مرتين لو أُعيد الاستلام أو شُغّل السكربت.
            if (invoice.AccountingPostedAt == null)
            {
                invoice.AccountingBranchId = await _db.Warehouses.AsNoTracking()
                    .Where(w => w.WarehouseId == invoice.WarehouseId)
                    .Select(w => w.BranchId)
                    .FirstOrDefaultAsync();
                invoice.AccountingPostedAt = now;
                invoice.AccountingPostedBy = currentUserName;
            }
            invoice.ReceivedNotes = string.IsNullOrWhiteSpace(notes)
                ? "تم الاستلام وإدخال الخامات إلى المخزن"
                : notes.Trim();

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyInvoiceReceivedAsync(invoice, currentUserName);
            return (true, $"تم استلام الفاتورة {invoice.InvoiceNumber} وإدخال الخامات إلى المخزن بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"تعذر إتمام الاستلام: {ex.Message}");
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
