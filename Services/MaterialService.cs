using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// بوابات وحدة الخامات — تُفحص داخل الخدمات كما تُفحص في الشاشات (دفاع في العمق)،
/// على نمط فحص خدمة المخزون في StockService.
/// </summary>
public static class MaterialGates
{
    public const string FactoryRole = "factory";

    private static bool In(ClaimsPrincipal? user, params string[] roles)
        => user?.Identity?.IsAuthenticated == true && roles.Any(r => user.IsInRole(r));

    /// <summary>كتالوج الخامات — عرض: الأدمن ومدير الحسابات والمحاسب والمصنع وأمين مخزن الخامات.</summary>
    public static bool CanViewCatalog(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager, SystemRoles.Account, FactoryRole, SystemRoles.MaterialStorekeeper);

    /// <summary>كتالوج الخامات — إضافة وتعديل وإيقاف: الأدمن والمصنع وأمين مخزن الخامات.</summary>
    public static bool CanManageCatalog(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, FactoryRole, SystemRoles.MaterialStorekeeper);

    /// <summary>قسم تعيين مخازن الخامات — عرض: الأدمن ومدير الحسابات.</summary>
    public static bool CanViewDesignation(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager);

    /// <summary>التعيين وإلغاؤه: الأدمن فقط.</summary>
    public static bool IsAdmin(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin);

    /// <summary>فواتير شراء الخامات — عرض بالأسعار والبنود: الأدمن ومدير الحسابات والمحاسب والمصنع.</summary>
    public static bool CanViewPurchaseInvoices(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager, SystemRoles.Account, FactoryRole);

    /// <summary>فواتير شراء الخامات — إنشاء وتعديل وإلغاء: الأدمن والمصنع.</summary>
    public static bool CanWritePurchaseInvoices(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, FactoryRole);

    /// <summary>استلام شراء الخامات: أمين مخزن الخامات والمصنع والأدمن (شاشة كميات بلا أسعار).</summary>
    public static bool CanReceive(ClaimsPrincipal? user)
        => In(user, SystemRoles.MaterialStorekeeper, FactoryRole, SystemRoles.Admin);

    /// <summary>أرصدة الخامات وحركاتها — عرض: الأدمن ومدير الحسابات والمحاسب والمصنع وأمين مخزن الخامات.</summary>
    public static bool CanViewStock(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager, SystemRoles.Account, FactoryRole, SystemRoles.MaterialStorekeeper);

    /// <summary>أسعار الحركات: الأدمن ومدير الحسابات والمحاسب فقط.</summary>
    public static bool CanSeeMovementPrices(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager, SystemRoles.Account);

    /// <summary>قيمة مخزون الخامات الإجمالية: الأدمن ومدير الحسابات والمحاسب فقط.</summary>
    public static bool CanSeeStockValue(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, SystemRoles.AccountManager, SystemRoles.Account);

    /// <summary>تسليم صرف الخامات وارتجاعها: أمين مخزن الخامات والمصنع والأدمن (كميات فقط).</summary>
    public static bool CanDeliverMaterials(ClaimsPrincipal? user) => CanReceive(user);

    /// <summary>تقرير صرف الخامات وقائمة طلباته: مجموعة رؤية الأرصدة نفسها، بلا أسعار.</summary>
    public static bool CanViewIssueReport(ClaimsPrincipal? user) => CanViewStock(user);

    /// <summary>حذف مرفق فاتورة شراء الخامات: الأدمن فقط.</summary>
    public static bool CanDeletePurchaseAttachment(ClaimsPrincipal? user) => IsAdmin(user);

    /// <summary>طلب شراء الخامات — إنشاء: الأدوار التشغيلية للمصنع والخامات حاليًا (قابل للضبط لاحقًا).</summary>
    public static bool CanCreatePurchaseRequest(ClaimsPrincipal? user)
        => In(user, SystemRoles.Admin, FactoryRole, SystemRoles.MaterialStorekeeper,
               SystemRoles.ProductionManager, SystemRoles.FactoryManager, SystemRoles.ProductionOfficer);

    /// <summary>مراجعة طلب الشراء: صلاحية المصنع فقط (والأدمن).</summary>
    public static bool CanReviewPurchaseRequest(ClaimsPrincipal? user)
        => In(user, FactoryRole, SystemRoles.Admin);

    /// <summary>اعتماد كميات طلب الشراء تفصيليًا: مدير الحسابات أو الأدمن.</summary>
    public static bool CanApprovePurchaseRequest(ClaimsPrincipal? user)
        => In(user, SystemRoles.AccountManager, SystemRoles.Admin);

    /// <summary>رؤية كل طلبات الشراء: المصنع ومدير الحسابات والأدمن؛ الطالب يرى طلبه فقط.</summary>
    public static bool CanViewAllPurchaseRequests(ClaimsPrincipal? user)
        => In(user, FactoryRole, SystemRoles.AccountManager, SystemRoles.Admin);

    /// <summary>رؤية مورّدي الخامات المميّزين: مجموعة رؤية فواتير الشراء نفسها؛ غيرهم (المعرض والمبيعات) لا يراهم في أي قائمة أو بحث.</summary>
    public static bool CanSeeMaterialsSuppliers(ClaimsPrincipal? user) => CanViewPurchaseInvoices(user);

    public const string DeniedMessage = "غير مصرح لك بتنفيذ هذا الإجراء على الخامات.";
}

public class MaterialService : IMaterialService
{
    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;

    public MaterialService(db24804Context db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;

    // فرع المصنع — على نمط FactoryBranchIdAsync القائم:
    // كود الفرع "3" أولًا، ثم الرقم 3، ثم اسم يحمل «مصنع».
    private async Task<int?> FactoryBranchIdAsync()
    {
        var branches = await _db.Branches.AsNoTracking()
            .Where(b => b.IsActive)
            .Select(b => new { b.BranchId, b.BranchCode, b.BranchNameAr })
            .ToListAsync();
        var byCode = branches.FirstOrDefault(b => string.Equals((b.BranchCode ?? "").Trim(), "3", StringComparison.OrdinalIgnoreCase));
        if (byCode != null) return byCode.BranchId;
        var byId = branches.FirstOrDefault(b => b.BranchId == 3);
        if (byId != null) return byId.BranchId;
        return branches.FirstOrDefault(b => (b.BranchNameAr ?? "").Contains("مصنع"))?.BranchId;
    }

    // ==================== الكتالوج ====================

    public async Task<List<MaterialDto>> GetMaterialsAsync(string? search = null)
    {
        if (!MaterialGates.CanViewCatalog(CurrentUser)) return new List<MaterialDto>();

        var query = _db.Materials.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(StringExtensions.NormalizedContains<Material>(x => x.Code, StringExtensions.SearchLikePattern(s))
                    .Or(StringExtensions.NormalizedContains<Material>(x => x.Name, StringExtensions.SearchLikePattern(s))));
        }

        return await query
            .OrderBy(m => m.Code)
            .Select(m => new MaterialDto
            {
                MaterialId = m.MaterialId,
                Code = m.Code,
                Name = m.Name,
                Unit = m.Unit,
                MinLevel = m.MinLevel,
                IsActive = m.IsActive,
                Notes = m.Notes,
                CreatedBy = m.CreatedBy,
                CreatedAt = m.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<List<MaterialDto>> GetActiveMaterialsAsync()
    {
        // منتقِي بنود الفواتير والاستلام — يُستدعى من خدمة المشتريات بعد فحص بوابتها،
        // وهنا يكفي أن يكون المستخدم ممن يرون الكتالوج أو يستلمون.
        if (!MaterialGates.CanViewCatalog(CurrentUser) && !MaterialGates.CanReceive(CurrentUser))
            return new List<MaterialDto>();

        return await _db.Materials.AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.Code)
            .Select(m => new MaterialDto
            {
                MaterialId = m.MaterialId,
                Code = m.Code,
                Name = m.Name,
                Unit = m.Unit,
                MinLevel = m.MinLevel,
                IsActive = m.IsActive,
                Notes = m.Notes,
                CreatedBy = m.CreatedBy,
                CreatedAt = m.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<(bool Success, string Message, int? MaterialId)> SaveMaterialAsync(MaterialDto dto, string currentUserName)
    {
        if (!MaterialGates.CanManageCatalog(CurrentUser))
            return (false, MaterialGates.DeniedMessage, null);

        var name = (dto.Name ?? "").Trim();
        var unit = (dto.Unit ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "اسم الخامة مطلوب.", null);
        if (string.IsNullOrWhiteSpace(unit)) return (false, "وحدة الخامة مطلوبة.", null);
        if (dto.MinLevel.HasValue && dto.MinLevel.Value < 0)
            return (false, "الحد الأدنى لا يمكن أن يكون سالبًا.", null);

        if (dto.MaterialId == 0)
        {
            // كود الخامة يُولّد تلقائيًا في الخادم عند الإنشاء، ولا يُقبل من الشاشة.
            var material = new Material
            {
                Code = await GenerateMaterialCodeAsync(),
                Name = name,
                Unit = unit,
                MinLevel = dto.MinLevel,
                IsActive = dto.IsActive,
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };
            _db.Materials.Add(material);
            await _db.SaveChangesAsync();
            return (true, "تمت إضافة الخامة بنجاح.", material.MaterialId);
        }

        var code = (dto.Code ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "كود الخامة مطلوب.", null);

        var duplicate = await _db.Materials
            .AnyAsync(m => m.Code == code && m.MaterialId != dto.MaterialId);
        if (duplicate) return (false, "كود الخامة مستخدم من قبل. اختر كودًا آخر.", null);

        var existing = await _db.Materials.FirstOrDefaultAsync(m => m.MaterialId == dto.MaterialId);
        if (existing == null) return (false, "الخامة غير موجودة.", null);

        existing.Code = code;
        existing.Name = name;
        existing.Unit = unit;
        existing.MinLevel = dto.MinLevel;
        existing.IsActive = dto.IsActive;
        existing.Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim();
        await _db.SaveChangesAsync();
        return (true, "تم حفظ تعديلات الخامة بنجاح.", existing.MaterialId);
    }

    /// <summary>توليد كود الخامة التالي: «M-» + تسلسل رقمي بأربعة أرقام (M-0001، M-0002، …) = أكبر لاحقة رقمية قائمة + 1.</summary>
    private async Task<string> GenerateMaterialCodeAsync()
    {
        var codes = await _db.Materials.AsNoTracking()
            .Where(m => m.Code.StartsWith("M-"))
            .Select(m => m.Code)
            .ToListAsync();

        var max = 0;
        foreach (var existingCode in codes)
        {
            if (existingCode.Length > 2
                && int.TryParse(existingCode.AsSpan(2), out var suffix)
                && suffix > max)
            {
                max = suffix;
            }
        }

        return $"M-{max + 1:D4}";
    }

    // ==================== تعيين مخازن الخامات ====================

    public async Task<List<MaterialWarehouseDto>> GetFactoryWarehousesAsync()
    {
        if (!MaterialGates.CanViewDesignation(CurrentUser)) return new List<MaterialWarehouseDto>();

        var factoryBranchId = await FactoryBranchIdAsync();
        if (factoryBranchId == null) return new List<MaterialWarehouseDto>();

        var designated = await _db.MaterialWarehouses.AsNoTracking()
            .ToDictionaryAsync(w => w.WarehouseId);

        var warehouses = await _db.Warehouses.AsNoTracking()
            .Where(w => w.BranchId == factoryBranchId)
            .OrderBy(w => w.WarehouseName)
            .ToListAsync();

        return warehouses.Select(w => new MaterialWarehouseDto
        {
            WarehouseId = w.WarehouseId,
            WarehouseName = w.WarehouseName,
            Location = w.Location,
            IsActive = w.IsActive == true,
            IsDesignated = designated.ContainsKey(w.WarehouseId),
            DesignatedBy = designated.TryGetValue(w.WarehouseId, out var d) ? d.CreatedBy : null,
            DesignatedAt = designated.TryGetValue(w.WarehouseId, out var d2) ? d2.CreatedAt : null
        }).ToList();
    }

    public async Task<List<MaterialWarehouseDto>> GetDesignatedWarehousesAsync()
    {
        if (!MaterialGates.CanViewCatalog(CurrentUser)
            && !MaterialGates.CanReceive(CurrentUser)
            && !MaterialGates.CanWritePurchaseInvoices(CurrentUser))
            return new List<MaterialWarehouseDto>();

        var designatedIds = await _db.MaterialWarehouses.AsNoTracking()
            .Select(w => w.WarehouseId)
            .ToListAsync();

        return await _db.Warehouses.AsNoTracking()
            .Where(w => designatedIds.Contains(w.WarehouseId))
            .OrderBy(w => w.WarehouseName)
            .Select(w => new MaterialWarehouseDto
            {
                WarehouseId = w.WarehouseId,
                WarehouseName = w.WarehouseName,
                Location = w.Location,
                IsActive = w.IsActive == true,
                IsDesignated = true
            })
            .ToListAsync();
    }

    public async Task<(bool Success, string Message)> DesignateWarehouseAsync(int warehouseId, string currentUserName)
    {
        if (!MaterialGates.IsAdmin(CurrentUser))
            return (false, MaterialGates.DeniedMessage);

        var warehouse = await _db.Warehouses.AsNoTracking()
            .FirstOrDefaultAsync(w => w.WarehouseId == warehouseId);
        if (warehouse == null) return (false, "المخزن غير موجود.");

        var factoryBranchId = await FactoryBranchIdAsync();
        if (factoryBranchId == null || warehouse.BranchId != factoryBranchId)
            return (false, "لا يجوز تعيين إلا مخزنًا على فرع المصنع.");

        var exists = await _db.MaterialWarehouses.AnyAsync(w => w.WarehouseId == warehouseId);
        if (exists) return (false, "هذا المخزن معيّن مخزن خامات من قبل.");

        _db.MaterialWarehouses.Add(new MaterialWarehouse
        {
            WarehouseId = warehouseId,
            CreatedBy = currentUserName,
            CreatedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
        return (true, "تم تعيين المخزن مخزن خامات بنجاح.");
    }

    public async Task<(bool Success, string Message)> UndesignateWarehouseAsync(int warehouseId, string currentUserName)
    {
        if (!MaterialGates.IsAdmin(CurrentUser))
            return (false, MaterialGates.DeniedMessage);

        var row = await _db.MaterialWarehouses.FirstOrDefaultAsync(w => w.WarehouseId == warehouseId);
        if (row == null) return (false, "هذا المخزن غير معيّن مخزن خامات.");

        var hasNonZeroBalance = await _db.MaterialStockLevels
            .AnyAsync(l => l.WarehouseId == warehouseId && l.Quantity != 0);
        if (hasNonZeroBalance)
            return (false, "لا يجوز إلغاء تعيين مخزن له رصيد خامات غير صفري.");

        var hasMovements = await _db.MaterialStockMovements.AnyAsync(m => m.WarehouseId == warehouseId);
        if (hasMovements)
            return (false, "لا يجوز إلغاء تعيين مخزن له حركات خامات.");

        _db.MaterialWarehouses.Remove(row);
        await _db.SaveChangesAsync();
        return (true, "تم إلغاء تعيين المخزن بنجاح.");
    }

    // ==================== الأرصدة والحركات ====================

    public async Task<List<MaterialStockLevelDto>> GetStockLevelsAsync(int warehouseId)
    {
        if (!MaterialGates.CanViewStock(CurrentUser)) return new List<MaterialStockLevelDto>();

        return await (from l in _db.MaterialStockLevels.AsNoTracking()
                      join m in _db.Materials.AsNoTracking() on l.MaterialId equals m.MaterialId
                      where l.WarehouseId == warehouseId
                      orderby m.Code
                      select new MaterialStockLevelDto
                      {
                          MaterialId = m.MaterialId,
                          MaterialCode = m.Code,
                          MaterialName = m.Name,
                          Unit = m.Unit,
                          WarehouseId = l.WarehouseId,
                          Quantity = l.Quantity,
                          MinLevel = m.MinLevel,
                          LastUpdatedAt = l.LastUpdatedAt
                      }).ToListAsync();
    }

    /// <summary>
    /// قيمة مخزون الخامات الإجمالية بآخر سعر شراء — تُحسب في الخادم ولا تخرج إلا
    /// للأدمن ومدير الحسابات والمحاسب؛ لغيرهم ترجع لا شيء فلا تُرسم البلاطة أصلًا.
    /// الأساس: رصيد كل خامة في مخازن الخامات المعيّنة × آخر سعر شراء لها،
    /// والخامة بلا أي شراء سابق قيمتها صفر.
    /// </summary>
    public async Task<decimal?> GetTotalStockValueAsync()
    {
        if (!MaterialGates.CanSeeStockValue(CurrentUser)) return null;

        var designatedIds = await _db.MaterialWarehouses.AsNoTracking()
            .Select(w => w.WarehouseId)
            .ToListAsync();
        if (designatedIds.Count == 0) return 0m;

        var balances = await _db.MaterialStockLevels.AsNoTracking()
            .Where(l => designatedIds.Contains(l.WarehouseId))
            .Select(l => new { l.MaterialId, l.Quantity })
            .ToListAsync();
        if (balances.Count == 0) return 0m;

        var prices = await MaterialPriceLookup.GetLastPurchasePricesAsync(
            _db, balances.Select(b => b.MaterialId));

        var total = 0m;
        foreach (var balance in balances)
        {
            if (prices.TryGetValue(balance.MaterialId, out var price))
                total += balance.Quantity * price;
        }
        return total;
    }

    public async Task<List<MaterialStockMovementDto>> GetStockMovementsAsync(int warehouseId)
    {
        if (!MaterialGates.CanViewStock(CurrentUser)) return new List<MaterialStockMovementDto>();

        var canSeePrices = MaterialGates.CanSeeMovementPrices(CurrentUser);

        var rows = await (from mv in _db.MaterialStockMovements.AsNoTracking()
                          join m in _db.Materials.AsNoTracking() on mv.MaterialId equals m.MaterialId
                          where mv.WarehouseId == warehouseId
                          orderby mv.MovementDate descending, mv.MovementId descending
                          select new MaterialStockMovementDto
                          {
                              MovementId = mv.MovementId,
                              MaterialId = m.MaterialId,
                              MaterialCode = m.Code,
                              MaterialName = m.Name,
                              Unit = m.Unit,
                              WarehouseId = mv.WarehouseId,
                              TransactionType = mv.TransactionType,
                              Quantity = mv.Quantity,
                              MovementDate = mv.MovementDate,
                              ReferenceId = mv.ReferenceId,
                              ReferenceType = mv.ReferenceType,
                              UnitPrice = mv.UnitPrice,
                              TotalAmount = mv.TotalAmount,
                              Notes = mv.Notes,
                              CreatedBy = mv.CreatedBy
                          }).ToListAsync();

        if (!canSeePrices)
        {
            // دفاع في العمق: الأسعار لا تغادر الخدمة أصلًا لمن لا يحق له رؤيتها.
            foreach (var row in rows)
            {
                row.UnitPrice = null;
                row.TotalAmount = null;
            }
        }

        return rows;
    }
}
