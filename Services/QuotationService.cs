using System.Data;
using System.Data.Common;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using static COCOBOLOERPNEW.Services.StringExtensions;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// ╔══════════════════════════════════════════════════════════════╗
/// ║  Quotation Service - v5 FINAL                                ║
/// ║  Generated: 2026-05-22 21:35                                 ║
/// ║  🎯 الإصلاح النهائي: شلنا كل الـ JOINs                       ║
/// ╚══════════════════════════════════════════════════════════════╝
/// 
/// 🆕 إصلاحات v5 (الأهم):
///   ✅ شلنا كل الـ JOINs المعقدة (دي كانت سبب Data is Null)
///   ✅ نستخدم Batch Queries - استعلام بسيط منفصل لكل جدول
///   ✅ كل جدول له dictionary lookup في الذاكرة
///   ✅ مفيش Entity materialization على جداول فيها أعمدة null
///   ✅ Try/Catch مفصل لو حصلت مشكلة، يقولك بالظبط في أي خطوة
/// 
/// كل التحسينات السابقة محفوظة (Transactions, Permissions, إلخ).
/// </summary>
public class QuotationService : IQuotationService
{
    private readonly db24804Context _db;
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IAuditService _audit;
    private readonly NotificationService _notify;
    private readonly IInvoiceService _invoiceService;
    private readonly IHttpContextAccessor _httpContext;
    private readonly ILogger<QuotationService> _logger;
    private readonly JobOrderEngineerService _engineers;

    private static readonly Dictionary<string, string[]> AllowedTransitions = new()
    {
        [QuotationStatuses.Draft] = new[] { QuotationStatuses.Sent, QuotationStatuses.Accepted, QuotationStatuses.Rejected, QuotationStatuses.Expired },
        [QuotationStatuses.Sent] = new[] { QuotationStatuses.Accepted, QuotationStatuses.Rejected, QuotationStatuses.Expired },
        [QuotationStatuses.Accepted] = new[] { QuotationStatuses.Converted, QuotationStatuses.Rejected, QuotationStatuses.Expired },
        [QuotationStatuses.Rejected] = new[] { QuotationStatuses.Draft },
        [QuotationStatuses.Expired] = new[] { QuotationStatuses.Draft },
        [QuotationStatuses.Converted] = Array.Empty<string>()
    };

    private const int ClosedDealStageId = 3;

    public QuotationService(
        db24804Context db, IDbContextFactory<db24804Context> dbFactory, IAuditService audit, NotificationService notify,
        IInvoiceService invoiceService, IHttpContextAccessor httpContext,
        ILogger<QuotationService> logger, JobOrderEngineerService engineers)
    {
        _db = db;
        _dbFactory = dbFactory;
        _audit = audit;
        _notify = notify;
        _invoiceService = invoiceService;
        _httpContext = httpContext;
        _logger = logger;
        _engineers = engineers;
    }

    private ClaimsPrincipal? CurrentUser => _httpContext.HttpContext?.User;
    private bool HasPermission(string permission)
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole("Admin")) return true;
        return user.HasClaim("Permission", $"frmQuotationsList:{permission}");
    }
    private const string FactoryRoleName = "factory";

    /// <summary>
    /// ⭐ مشاهدو التكلفة المقيدون (ProductionManager / factory):
    /// يرون التكلفة فقط ولا يجوز مطلقًا رؤية أو تعديل أسعار البيع أو الخصومات.
    /// </summary>
    private bool IsRestrictedCostViewer()
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;

        return user.IsInRole(SystemRoles.ProductionManager)
            || user.IsInRole(FactoryRoleName);
    }

    /// <summary>⭐ من يحق له حفظ تعديلات التكلفة من شاشة عروض الأسعار (دور المصنع فقط)</summary>
    private bool CanEditQuotationCost()
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;

        return user.IsInRole(FactoryRoleName) && !user.IsInRole(SystemRoles.Admin);
    }

    private bool CanViewQuotationCost()
{
    var user = CurrentUser;
    if (user?.Identity?.IsAuthenticated != true) return false;

    if (IsRestrictedCostViewer()) return true;

    return user.IsInRole(SystemRoles.Admin)
        || user.IsInRole(SystemRoles.AccountManager);
}

    /// <summary>التسعير التجاري ونسبته: الأدمن ومدير الحسابات فقط (لا تظهر لغيرهما).</summary>
    private bool IsCommercialPricingUser()
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.IsInRole(SystemRoles.Admin) || user.IsInRole(SystemRoles.AccountManager);
    }

    // ============================================================
    //  ⭐ قائمة عروض الأسعار - بدون JOINs (الحل النهائي v5)
    // ============================================================
    public async Task<PagedResult<QuotationListDto>> GetQuotationsAsync(QuotationFilterDto filter)
    {
        if (!HasPermission("View") && !IsRestrictedCostViewer())
            return new PagedResult<QuotationListDto> { Items = new(), TotalCount = 0 };

        // ✅ Step 1: استعلام أساسي على Quotations فقط، بـ nullable casts
        var step = "Step 1: Build base query";
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();

            var baseQuery = await ApplyQuotationFiltersAsync(
                db,
                db.Quotations.AsNoTracking().AsQueryable(),
                filter);

            // ⭐ سكوب تاريخ الاطلاع — من Users.CrmAccessFromDate عبر الـ Claim (Admin معفي تلقائياً)
            var accessFrom = _httpContext.GetCrmAccessFrom();
            if (accessFrom.HasValue)
                baseQuery = baseQuery.Where(q => q.QuotationDate >= accessFrom.Value);

            // ⭐ حماية عروض مديري الحسابات: لا تظهر إلا لـ Admin/AccountManager/Account
            // ⭐ مشاهدو التكلفة المقيّدون (ProductionManager/factory) موظفون داخليون → يرون كل العروض لكن بتكلفة فقط
            var protectedCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_httpContext.HttpContext?.User)
                || IsRestrictedCostViewer()
                ? new List<string>()
                : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(db);
            baseQuery = baseQuery.ExcludeProtectedQuotations(protectedCreators);

            // ⭐ مشاهدو التكلفة المقيّدون (مدير الإنتاج / المصنع): يرون العروض الجارية فقط
            // — العروض المحوّلة لفواتير انتهى دورها ولا علاقة لهم بها
            if (IsRestrictedCostViewer())
                baseQuery = baseQuery.Where(q => q.InvoiceId == null);

            step = "Step 2: Count total";
            var totalCount = await baseQuery.CountAsync();

            // ترتيب بسيط آمن
            step = "Step 3: Apply sorting";
            baseQuery = filter.SortBy switch
            {
                "GrandTotal" => filter.SortDescending
                    ? baseQuery.OrderByDescending(q => q.GrandTotal ?? q.TotalAmount)
                    : baseQuery.OrderBy(q => q.GrandTotal ?? q.TotalAmount),
                _ => filter.SortDescending
                    ? baseQuery.OrderByDescending(q => q.QuotationDate).ThenByDescending(q => q.QuotationId)
                    : baseQuery.OrderBy(q => q.QuotationDate).ThenBy(q => q.QuotationId)
            };

            // ✅ Step 4: نجيب بيانات Quotations فقط بـ FULL NULLABLE CASTS
            step = "Step 4: Fetch quotations (nullable projection)";
            var rawQuotes = await baseQuery
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(q => new
                {
                    QId = (int?)q.QuotationId,
                    QDate = (DateTime?)q.QuotationDate,
                    PId = (int?)q.PartyId,
                    WId = q.WarehouseId,
                    OId = q.OpportunityId,
                    EId = q.EmpId,
                    PType = q.PricingType,
                    Total = (decimal?)q.TotalAmount,
                    Discount = q.DiscountAmount,
                    Grand = q.GrandTotal,
                    Stat = q.Status,
                    InvId = q.InvoiceId,
                    Valid = q.ValidUntil,
                    CBy = q.CreatedBy,
                    CAt = (DateTime?)q.CreatedAt,
                    RejectionReason = q.RejectionReason
                })
                .ToListAsync();

            if (!rawQuotes.Any())
            {
                return new PagedResult<QuotationListDto>
                {
                    Items = new(),
                    TotalCount = totalCount,
                    PageNumber = filter.PageNumber,
                    PageSize = filter.PageSize
                };
            }

            // ✅ Step 5: نجمع الـ IDs اللي محتاجين نجيب بياناتهم
            step = "Step 5: Collect related IDs";
            var partyIds = rawQuotes.Where(q => q.PId.HasValue).Select(q => q.PId!.Value).Distinct().ToList();
            var warehouseIds = rawQuotes.Where(q => q.WId.HasValue).Select(q => q.WId!.Value).Distinct().ToList();
            var empIds = rawQuotes.Where(q => q.EId.HasValue).Select(q => q.EId!.Value).Distinct().ToList();
            var invoiceIds = rawQuotes.Where(q => q.InvId.HasValue).Select(q => q.InvId!.Value).Distinct().ToList();
            var quoteIds = rawQuotes.Where(q => q.QId.HasValue).Select(q => q.QId!.Value).Distinct().ToList();

            // ✅ Step 6: نجيب بيانات كل جدول لوحده بـ projection آمن
            step = "Step 6a: Fetch parties";
            var partiesDict = new Dictionary<int, (string Name, string? Phone)>();
            if (partyIds.Any())
            {
                var partyRows = await db.Parties.AsNoTracking()
                    .Where(p => partyIds.Contains(p.PartyId))
                    .Select(p => new { p.PartyId, Name = p.PartyName, p.Phone })
                    .ToListAsync();
                foreach (var p in partyRows)
                    partiesDict[p.PartyId] = (p.Name ?? "", p.Phone);
            }

            step = "Step 6b: Fetch warehouses";
            var warehousesDict = new Dictionary<int, string>();
            if (warehouseIds.Any())
            {
                var whRows = await db.Warehouses.AsNoTracking()
                    .Where(w => warehouseIds.Contains(w.WarehouseId))
                    .Select(w => new { w.WarehouseId, Name = w.WarehouseName })
                    .ToListAsync();
                foreach (var w in whRows)
                    warehousesDict[w.WarehouseId] = w.Name ?? "";
            }

            step = "Step 6c: Fetch employees";
            var empsDict = new Dictionary<int, string>();
            if (empIds.Any())
            {
                var empRows = await db.Employees.AsNoTracking()
                    .Where(e => empIds.Contains(e.EmployeeId))
                    .Select(e => new { e.EmployeeId, Name = e.FullName })
                    .ToListAsync();
                foreach (var e in empRows)
                    empsDict[e.EmployeeId] = e.Name ?? "";
            }

            step = "Step 6d: Fetch invoices";
            var invoicesDict = new Dictionary<int, string>();
            if (invoiceIds.Any())
            {
                var invRows = await db.Transactions.AsNoTracking()
                    .Where(t => invoiceIds.Contains(t.TransactionId))
                    .Select(t => new { t.TransactionId, Ref = t.ReferenceNumber })
                    .ToListAsync();
                foreach (var i in invRows)
                    invoicesDict[i.TransactionId] = i.Ref ?? "";
            }

            step = "Step 6e: Fetch items count";
            var itemsCountDict = new Dictionary<int, int>();
            if (quoteIds.Any())
            {
                var counts = await db.QuotationDetails.AsNoTracking()
                    .Where(d => quoteIds.Contains(d.QuotationId))
                    .GroupBy(d => d.QuotationId)
                    .Select(g => new { Id = g.Key, Cnt = g.Count() })
                    .ToListAsync();
                foreach (var c in counts)
                    itemsCountDict[c.Id] = c.Cnt;
            }

            // ⭐ حساب أعلى مدة تصنيع (أيام) لكل عرض من القائمة —
            //    القاعدة نفس قاعدة فتح العرض: المواصفة البديلة المختارة أولاً ثم المنتج الأصلي.
            step = "Step 6e2: Fetch max manufacturing days";
            var maxMfgDict = new Dictionary<int, int>();
            if (quoteIds.Any())
            {
                var mfgDetailRows = await db.QuotationDetails.AsNoTracking()
                    .Where(d => quoteIds.Contains(d.QuotationId))
                    .Select(d => new { d.QuotationId, d.ProductId, d.SelectedAlternativeId })
                    .ToListAsync();

                var mfgProdIds = mfgDetailRows.Select(d => d.ProductId).Distinct().ToList();
                var mfgAltIds = mfgDetailRows
                    .Where(d => d.SelectedAlternativeId.HasValue)
                    .Select(d => d.SelectedAlternativeId!.Value)
                    .Distinct()
                    .ToList();

                var mfgProdPeriods = mfgProdIds.Any()
                    ? await db.Products.AsNoTracking()
                        .Where(p => mfgProdIds.Contains(p.ProductId))
                        .Select(p => new { p.ProductId, p.Period })
                        .ToDictionaryAsync(p => p.ProductId, p => p.Period)
                    : new Dictionary<int, int?>();

                var mfgAltPeriods = mfgAltIds.Any()
                    ? await db.ProductFactoryAlternatives.AsNoTracking()
                        .Where(a => mfgAltIds.Contains(a.AlternativeId))
                        .Select(a => new { a.AlternativeId, a.Period })
                        .ToDictionaryAsync(a => a.AlternativeId, a => a.Period)
                    : new Dictionary<int, int?>();

                foreach (var g in mfgDetailRows.GroupBy(d => d.QuotationId))
                {
                    var maxDays = g
                        .Select(d =>
                        {
                            if (d.SelectedAlternativeId.HasValue
                                && mfgAltPeriods.TryGetValue(d.SelectedAlternativeId.Value, out var altP))
                                return altP ?? (mfgProdPeriods.TryGetValue(d.ProductId, out var pp) ? pp : null);
                            return mfgProdPeriods.TryGetValue(d.ProductId, out var pPer) ? pPer : null;
                        })
                        .Where(v => v.HasValue && v.Value > 0)
                        .Select(v => v!.Value)
                        .DefaultIfEmpty(0)
                        .Max();
                    maxMfgDict[g.Key] = maxDays;
                }
            }
            // ✅ Step 6f: حساب تكلفة عروض الأسعار حسب صلاحية المستخدم
step = "Step 6f: Calculate quotation costs";

var canViewCost = CanViewQuotationCost();
var costDict = new Dictionary<int, decimal>();

if (canViewCost && quoteIds.Any())
{
    // 1) هات تفاصيل عروض الأسعار
    var costDetailRows = await db.QuotationDetails.AsNoTracking()
        .Where(d => quoteIds.Contains(d.QuotationId))
        .Select(d => new
        {
            d.QuotationId,
            d.ProductId,
            d.Quantity,
            d.Notes,
            d.PricingTier
        })
        .ToListAsync();

    var costProductIds = costDetailRows
        .Select(d => d.ProductId)
        .Distinct()
        .ToList();

    // 2) هات تكلفة المنتجات الحالية من جدول Products
    var productCostsDict = new Dictionary<int, (decimal? CClassCost, decimal? PremiumCost, decimal? EliteCost)>();

    if (costProductIds.Any())
    {
        var productCosts = await db.Products.AsNoTracking()
            .Where(p => costProductIds.Contains(p.ProductId))
            .Select(p => new
            {
                p.ProductId,
                p.PurchasePriceCClass,
                p.PurchasePrice,
                p.PurchasePriceElite
            })
            .ToListAsync();

        foreach (var p in productCosts)
        {
            productCostsDict[p.ProductId] = (p.PurchasePriceCClass, p.PurchasePrice, p.PurchasePriceElite);
        }
    }

    // 3) احسب إجمالي تكلفة كل عرض سعر
    costDict = costDetailRows
        .GroupBy(d => d.QuotationId)
        .ToDictionary(
            g => g.Key,
            g => g.Sum(d =>
            {
                if (!productCostsDict.TryGetValue(d.ProductId, out var productCost))
                    return 0m;

                var tier = string.IsNullOrWhiteSpace(d.PricingTier)
                    ? ExtractTier(d.Notes)
                    : d.PricingTier;

                var unitCost = tier switch
                {
                    var t when t == PricingTiers.CClass => productCost.CClassCost ?? 0m,
                    var t when t == PricingTiers.Elite => productCost.EliteCost ?? productCost.PremiumCost ?? 0m,
                    _ => productCost.PremiumCost ?? 0m
                };

                return Math.Round(d.Quantity * unitCost, 2);
            })
        );
}

            // ✅ Step 7: نركّب الـ DTO النهائي في الذاكرة
            step = "Step 7: Compose final DTOs";
            var items = rawQuotes.Select(r =>
            {
                var qid = r.QId ?? 0;
                var date = r.QDate ?? DateTime.Today;
                var total = r.Total ?? 0m;
                var pid = r.PId ?? 0;

                partiesDict.TryGetValue(pid, out var partyInfo);
                string? wname = r.WId.HasValue && warehousesDict.TryGetValue(r.WId.Value, out var w) ? w : null;
                string? ename = r.EId.HasValue && empsDict.TryGetValue(r.EId.Value, out var e) ? e : null;
                string? invRef = r.InvId.HasValue && invoicesDict.TryGetValue(r.InvId.Value, out var iv) ? iv : null;
                int icnt = itemsCountDict.TryGetValue(qid, out var ic) ? ic : 0;

                return new QuotationListDto
                {
                    QuotationId = qid,
                    ReferenceNumber = $"QT-{date.Year}-{qid:D5}",
                    QuotationDate = date,
                    PartyId = pid,
                    PartyName = partyInfo.Name ?? "",
                    PartyPhone = partyInfo.Phone,
                    WarehouseId = r.WId,
                    WarehouseName = wname,
                    OpportunityId = r.OId,
                    EmpId = r.EId,
                    EmpName = ename,
                    PricingType = r.PType ?? PricingTiers.Premium,
                    TotalAmount = total,
                    DiscountAmount = r.Discount,
                    GrandTotal = r.Grand ?? total,
                    TotalCost = canViewCost && costDict.TryGetValue(qid, out var qCost) ? qCost : null,
                    ItemsCount = icnt,
                    MaxManufacturingDays = maxMfgDict.TryGetValue(qid, out var md) && md > 0 ? md : null,
                    Status = string.IsNullOrWhiteSpace(r.Stat) ? QuotationStatuses.Draft : r.Stat,
                    InvoiceId = r.InvId,
                    InvoiceReference = invRef,
                    ValidUntil = r.Valid,
                    CreatedBy = r.CBy ?? "",
                    CreatedAt = r.CAt ?? DateTime.Today,
                    RejectionReason = r.RejectionReason
                };
            }).ToList();

            var result = new PagedResult<QuotationListDto>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = filter.PageNumber,
                PageSize = filter.PageSize
            };

            // ⭐ قناع أسعار البيع لمشاهدي التكلفة المقيّدين (التكلفة تبقى ظاهرة)
            if (IsRestrictedCostViewer())
            {
                foreach (var row in result.Items)
                {
                    row.PricesMasked = true;
                    row.TotalAmount = 0;
                    row.DiscountAmount = null;
                    row.GrandTotal = 0;
                }
            }

            return result;
        }
        catch (Exception ex)
        {
            // ✅ Logging مفصل يقولنا بالظبط أي خطوة فشلت
            _logger.LogError(ex,
                "❌ GetQuotationsAsync FAILED at [{Step}]. Inner: {Inner}",
                step, ex.InnerException?.Message ?? "none");

            // نرمي الخطأ بـ context واضح
            throw new InvalidOperationException(
                $"فشل تحميل القائمة في الخطوة: {step}. التفاصيل: {UserFacingError.Message(ex)}",
                ex);
        }
    }

    private async Task<IQueryable<Quotation>> ApplyQuotationFiltersAsync(
        db24804Context db,
        IQueryable<Quotation> baseQuery,
        QuotationFilterDto filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var s = filter.SearchText.Trim();

            // نفس نمط الفواتير: ترشيح داخل قاعدة البيانات بالتوحيد العربي
            // وحالة الحروف قبل التحقق في الذاكرة، فلا يُستبعد «أحمد» عند
            // بحث «احمد» ولا «Ahmed» عند بحث ahmed.
            var pattern = SearchLikePattern(s);
            var digits = s.PhoneDigits();
            var prefiltered = await db.Parties.AsNoTracking()
                .Where(NormalizedContains<Party>(x => x.PartyName, pattern)
                    .Or(PhoneContains<Party>(x => x.Phone, digits))
                    .Or(PhoneContains<Party>(x => x.Phone2, digits)))
                .Select(p => new { p.PartyId, p.PartyName, p.Phone, p.Phone2 })
                .ToListAsync();

            var matchingPartyIds = prefiltered
                .Where(p => (p.PartyName ?? "").ContainsArabic(s)
                         || (digits != "" && ((p.Phone ?? "").PhoneDigits().Contains(digits)
                                           || (p.Phone2 ?? "").PhoneDigits().Contains(digits))))
                .Select(p => p.PartyId)
                .ToList();

            baseQuery = baseQuery.Where(
                NormalizedContains<Quotation>(x => x.Notes, pattern)
                    .Or(NormalizedContains<Quotation>(x => x.ReferenceNumber, pattern))
                    .Or(x => x.QuotationId.ToString() == s)
                    .Or(x => matchingPartyIds.Contains(x.PartyId)));
        }

        if (filter.PartyId.HasValue)
            baseQuery = baseQuery.Where(q => q.PartyId == filter.PartyId.Value);

        if (filter.EmpId.HasValue)
            baseQuery = baseQuery.Where(q => q.EmpId == filter.EmpId.Value);

        if (filter.DateFrom.HasValue)
            baseQuery = baseQuery.Where(q => q.QuotationDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
        {
            var endOfDay = filter.DateTo.Value.Date.AddDays(1).AddTicks(-1);
            baseQuery = baseQuery.Where(q => q.QuotationDate <= endOfDay);
        }

        if (filter.PendingOnly == true)
        {
            baseQuery = baseQuery.Where(q =>
                q.InvoiceId == null &&
                (
                    string.IsNullOrEmpty(q.Status) ||
                    q.Status == QuotationStatuses.Draft ||
                    q.Status == QuotationStatuses.Sent
                ));
        }
        else if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            baseQuery = baseQuery.Where(q => q.Status == filter.Status);
        }

        if (filter.IsConverted.HasValue)
        {
            baseQuery = filter.IsConverted.Value
                ? baseQuery.Where(q => q.InvoiceId != null)
                : baseQuery.Where(q => q.InvoiceId == null);
        }

        if (filter.IsExpired.GetValueOrDefault())
        {
            var today = DateTime.Today;
            baseQuery = baseQuery.Where(q => q.ValidUntil.HasValue
                                          && q.ValidUntil.Value < today
                                          && q.InvoiceId == null
                                          && (string.IsNullOrEmpty(q.Status)
                                              || q.Status == QuotationStatuses.Draft
                                              || q.Status == QuotationStatuses.Sent));
        }

        return baseQuery;
    }

    // ============================================================
    //  جلب عرض السعر للتعديل (نفس الطريقة - بدون JOINs)
    // ============================================================
    public async Task<QuotationFormDto?> GetQuotationForEditAsync(int quotationId)
    {
        if (!HasPermission("View") && !IsRestrictedCostViewer()) return null;

        // Step 1: Quotation الأساسي
        var rawData = await _db.Quotations.AsNoTracking()
            .Where(x => x.QuotationId == quotationId)
            .Select(x => new
            {
                QId = (int?)x.QuotationId,
                QDate = (DateTime?)x.QuotationDate,
                x.ValidUntil,
                PId = (int?)x.PartyId,
                x.WarehouseId,
                x.EmpId,
                x.OpportunityId,
                x.PricingType,
                Total = (decimal?)x.TotalAmount,
                x.DiscountAmount,
                x.GrandTotal,
                x.InvoiceId,
                x.Notes,
                x.Status,
                x.CreatedBy,
                CAt = (DateTime?)x.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (rawData == null) return null;

        var qid = rawData.QId ?? 0;
        var pid = rawData.PId ?? 0;
        var qdate = rawData.QDate ?? DateTime.Today;
        var total = rawData.Total ?? 0m;

        // Step 2: العميل
        var party = await _db.Parties.AsNoTracking()
            .Where(p => p.PartyId == pid)
            .Select(p => new { p.PartyName, p.Phone })
            .FirstOrDefaultAsync();

        // Step 3: الموظف
        string? empName = null;
        if (rawData.EmpId.HasValue)
        {
            empName = await _db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == rawData.EmpId.Value)
                .Select(e => e.FullName)
                .FirstOrDefaultAsync();
        }

        // Step 4: الأصناف (بدون JOIN مع Products - نجيب Products منفصلة)
        var detailRows = await _db.QuotationDetails.AsNoTracking()
            .Where(d => d.QuotationId == qid)
                .Select(d => new
                {
                    DId = (int?)d.QuotationDetailId,
                    PrId = (int?)d.ProductId,
                    Qty = (decimal?)d.Quantity,
                    Price = (decimal?)d.UnitPrice,
                    d.Notes,
                    d.PricingTier,
                    d.SelectedAlternativeId
                })
            .ToListAsync();

        var productIds = detailRows.Where(d => d.PrId.HasValue).Select(d => d.PrId!.Value).Distinct().ToList();
        var selectedAlternativeIds = detailRows.Where(d => d.SelectedAlternativeId.HasValue).Select(d => d.SelectedAlternativeId!.Value).Distinct().ToList();
        var productsDict = new Dictionary<int, (string? Name, string? Desc, decimal? SaleC, decimal? SaleP, decimal? SaleE, decimal? PurchC, decimal? PurchP, decimal? PurchE, int? Period)>();
        if (productIds.Any())
        {
            var prods = await _db.Products.AsNoTracking()
                .Where(p => productIds.Contains(p.ProductId))
                .Select(p => new
                {
                    p.ProductId,
                    p.ProductName,
                    p.ProductDescription,
                    p.SuggestedSalePriceCClass,
                    p.SuggestedSalePrice,
                    p.SuggestedSalePriceElite,
                    p.PurchasePriceCClass,
                    p.PurchasePrice,
                    p.PurchasePriceElite,
                    p.Period
                })
                .ToListAsync();
            foreach (var p in prods)
                productsDict[p.ProductId] = (p.ProductName, p.ProductDescription,
                    p.SuggestedSalePriceCClass, p.SuggestedSalePrice, p.SuggestedSalePriceElite,
                    p.PurchasePriceCClass, p.PurchasePrice, p.PurchasePriceElite, p.Period);
        }

        var alternativesDict = new Dictionary<int, ProductFactoryAlternative>();
        if (selectedAlternativeIds.Any())
        {
            alternativesDict = await _db.ProductFactoryAlternatives.AsNoTracking()
                .Where(a => selectedAlternativeIds.Contains(a.AlternativeId))
                .ToDictionaryAsync(a => a.AlternativeId);
        }

        var items = detailRows.Select(d =>
        {
            productsDict.TryGetValue(d.PrId ?? 0, out var p);
            alternativesDict.TryGetValue(d.SelectedAlternativeId ?? 0, out var alt);
            var effectiveTier = NormalizePricingTier(d.PricingTier, d.Notes);
            return new QuotationItemDto
            {
                QuotationDetailId = d.DId ?? 0,
                ProductId = d.PrId ?? 0,
                ProductName = p.Name,
                ProductDescription = alt?.SpecificationSummary ?? p.Desc,
                Quantity = d.Qty ?? 0,
                UnitPrice = d.Price ?? 0,
                Notes = StripTierTag(d.Notes),
                SelectedAlternativeId = d.SelectedAlternativeId,
                SelectedAlternativeName = alt?.AlternativeName,
                SelectedAlternativeSummary = alt?.SpecificationSummary,
                PricingTier = effectiveTier,
                SalePriceCClass = p.SaleC,
                SalePricePremium = p.SaleP,
                SalePriceElite = p.SaleE,
                PurchasePriceCClass = p.PurchC,
                PurchasePricePremium = p.PurchP,
                PurchasePriceElite = p.PurchE,
                Period = alt?.Period ?? p.Period,
                AlternativeSalePriceCClass = alt?.SuggestedSalePriceCClass,
                AlternativeSalePricePremium = alt?.SuggestedSalePricePremium,
                AlternativeSalePriceElite = alt?.SuggestedSalePriceElite,
                AlternativePurchasePriceCClass = alt?.PurchasePriceCClass,
                AlternativePurchasePricePremium = alt?.PurchasePricePremium,
                AlternativePurchasePriceElite = alt?.PurchasePriceElite,
                AlternativePeriod = alt?.Period
            };
        }).ToList();

        // Step 5: مرجع الفاتورة
        string? invoiceRef = null;
        if (rawData.InvoiceId.HasValue)
        {
            invoiceRef = await _db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == rawData.InvoiceId.Value)
                .Select(t => t.ReferenceNumber)
                .FirstOrDefaultAsync();
        }

        // حساب الخصم %
        decimal? discountPct = null;
        if (rawData.DiscountAmount.HasValue && rawData.DiscountAmount.Value > 0 && total > 0)
            discountPct = Math.Round((rawData.DiscountAmount.Value / total) * 100, 2);

        var netTotal = total - (rawData.DiscountAmount ?? 0);

        var dto = new QuotationFormDto
        {
            QuotationId = qid,
            ReferenceNumber = $"QT-{qdate.Year}-{qid:D5}",
            QuotationDate = qdate,
            ValidUntil = rawData.ValidUntil,
            PartyId = pid,
            PartyName = party?.PartyName,
            PartyPhone = party?.Phone,
            WarehouseId = rawData.WarehouseId,
            OpportunityId = rawData.OpportunityId,
            EmpId = rawData.EmpId,
            EmpName = empName,
            PricingType = ResolveQuotationPricingType(items.Select(i => i.PricingTier), rawData.PricingType),
            TotalAmount = total,
            DiscountAmount = rawData.DiscountAmount,
            DiscountPercentage = discountPct,
            NetTotalAmount = netTotal,
            GrandTotal = rawData.GrandTotal ?? total,
            Notes = rawData.Notes,
            Status = string.IsNullOrWhiteSpace(rawData.Status) ? QuotationStatuses.Draft : rawData.Status,
            InvoiceId = rawData.InvoiceId,
            InvoiceReference = invoiceRef,
            CreatedBy = rawData.CreatedBy,
            CreatedAt = rawData.CAt ?? DateTime.Today,
            Items = items
        };

        // ⭐ نسبة التسعير التجاري المحفوظة على عرض السعر نفسه (لا على المنتج):
        //    تظهر عند إعادة الفتح للأدمن ومدير الحسابات فقط، وتُحجب عن غيرهما
        //    حتى لا تتسرب نسبة الربح ولا يرفض الحفظ من مستخدم آخر.
        dto.CommercialPricingPercent = IsCommercialPricingUser()
            ? await ReadCommercialPricingPercentAsync(qid)
            : null;

        if (!CanViewQuotationCost())
        {
            foreach (var item in dto.Items)
            {
                item.PurchasePriceCClass = null;
                item.PurchasePricePremium = null;
                item.PurchasePriceElite = null;
                item.AlternativePurchasePriceCClass = null;
                item.AlternativePurchasePricePremium = null;
                item.AlternativePurchasePriceElite = null;
            }
        }

        // ⭐ قناع أسعار البيع لمشاهد التكلفة المقيّد (يبقى يرى التكاليف في الأصناف فقط)
        if (IsRestrictedCostViewer())
        {
            dto.PricesMasked = true;
            dto.TotalAmount = 0;
            dto.DiscountAmount = null;
            dto.DiscountPercentage = null;
            dto.NetTotalAmount = 0;
            dto.GrandTotal = 0;
        }

        return dto;
    }

    // ============================================================
    //  للطباعة
    // ============================================================
    public async Task<QuotationPrintDto?> GetQuotationForPrintAsync(int quotationId)
    {
        // ⭐ مشاهدو التكلفة المقيّدون لا تُعرض لهم صفحة الطباعة (تحتوي أسعار البيع)
        if (IsRestrictedCostViewer()) return null;

        var form = await GetQuotationForEditAsync(quotationId);
        if (form == null) return null;

        var party = await _db.Parties.AsNoTracking()
            .Where(p => p.PartyId == form.PartyId)
            .Select(p => new { p.Address, p.Email, p.Phone, p.City })
            .FirstOrDefaultAsync();

        var dto = new QuotationPrintDto
        {
            Quotation = form,
            CustomerAddress = party?.Address,
            CustomerEmail = party?.Email,
            CustomerPhone = party?.Phone,
            CustomerCity = party?.City,
            CompanyName = "COCOBOLO"
        };

        try
        {
            var company = await _db.CompanyInfos.AsNoTracking().FirstOrDefaultAsync();
            if (company != null)
            {
                dto.CompanyName = GetStringProperty(company, "CompanyName")
                    ?? GetStringProperty(company, "Name") ?? "COCOBOLO";
                dto.CompanyPhone = GetStringProperty(company, "Phone");
                dto.CompanyAddress = GetStringProperty(company, "Address");
                dto.CompanyTaxNumber = GetStringProperty(company, "TaxNumber");
                dto.CompanyLogo = GetStringProperty(company, "LogoPath");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CompanyInfo read failed - using defaults");
        }

        return dto;
    }

    // ============================================================
    //  للطباعة العامة (روابط التوكن) — بدون فحص صلاحية مستخدم
    //  ⭐ دفعة 1: مصدر البيانات هو التحميل العام المخصص (بدون أسعار شراء)
    // ============================================================
    public async Task<QuotationPrintDto?> GetQuotationForPrintPublicAsync(int quotationId)
    {
        var form = await GetQuotationPublicAsync(quotationId);
        if (form == null) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var party = await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == form.PartyId)
            .Select(p => new { p.Address, p.Email, p.Phone, p.City })
            .FirstOrDefaultAsync();

        var dto = new QuotationPrintDto
        {
            Quotation = form,
            CustomerAddress = party?.Address,
            CustomerEmail = party?.Email,
            CustomerPhone = party?.Phone,
            CustomerCity = party?.City,
            CompanyName = "COCOBOLO"
        };

        try
        {
            var company = await db.CompanyInfos.AsNoTracking().FirstOrDefaultAsync();
            if (company != null)
            {
                dto.CompanyName = GetStringProperty(company, "CompanyName")
                    ?? GetStringProperty(company, "Name") ?? "COCOBOLO";
                dto.CompanyPhone = GetStringProperty(company, "Phone");
                dto.CompanyAddress = GetStringProperty(company, "Address");
                dto.CompanyTaxNumber = GetStringProperty(company, "TaxNumber");
                dto.CompanyLogo = GetStringProperty(company, "LogoPath");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CompanyInfo read failed - using defaults");
        }

        return dto;
    }

    // ============================================================
    //  الإحصائيات (تحترم الفلاتر الحالية بالكامل)
    // ============================================================
    public async Task<QuotationStatsDto> GetStatsAsync(DateTime? from = null, DateTime? to = null)
    {
        return await GetStatsAsync(new QuotationFilterDto
        {
            DateFrom = from,
            DateTo = to
        });
    }

    public async Task<QuotationStatsDto> GetStatsAsync(QuotationFilterDto filter)
    {
        if (!HasPermission("View") && !IsRestrictedCostViewer()) return new QuotationStatsDto();

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();

            var query = await ApplyQuotationFiltersAsync(
                db,
                db.Quotations.AsNoTracking().AsQueryable(),
                filter);

            // ⭐ نفس قيود القائمة: سكوب التاريخ + حماية عروض مديري الحسابات
            var accessFrom = _httpContext.GetCrmAccessFrom();
            if (accessFrom.HasValue)
                query = query.Where(q => q.QuotationDate >= accessFrom.Value);
            var protectedCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_httpContext.HttpContext?.User)
                ? new List<string>()
                : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(db);
            query = query.ExcludeProtectedQuotations(protectedCreators);

            var today = DateTime.Today;

            // ✅ نجيب البيانات الخام بـ nullable casts
            // ⚡ تجميع داخل قاعدة البيانات بدل تحميل كل العروض المطابقة
            // وحساب الإحصائيات في الذاكرة — شروط كل رقم مطابقة لما كانت.
            var agg = await query
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Total = g.Count(),
                    Converted = g.Count(q => q.InvoiceId != null),
                    TotalValue = g.Sum(q => q.GrandTotal ?? (decimal?)q.TotalAmount ?? 0m),
                    ConvertedValue = g.Sum(q => q.InvoiceId != null ? (q.GrandTotal ?? (decimal?)q.TotalAmount ?? 0m) : 0m),
                    Draft = g.Count(q => q.Status == null || q.Status == "" || q.Status == QuotationStatuses.Draft),
                    Sent = g.Count(q => q.Status == QuotationStatuses.Sent),
                    Accepted = g.Count(q => q.Status == QuotationStatuses.Accepted),
                    Rejected = g.Count(q => q.Status == QuotationStatuses.Rejected),
                    SentBase = g.Count(q => q.InvoiceId != null
                        || (q.Status != null && q.Status != "" && q.Status != QuotationStatuses.Draft)),
                    Expired = g.Count(q => q.ValidUntil.HasValue && q.ValidUntil.Value < today && q.InvoiceId == null
                        && (q.Status == null || q.Status == "" || q.Status == QuotationStatuses.Draft || q.Status == QuotationStatuses.Sent))
                })
                .FirstOrDefaultAsync();

            var total = agg?.Total ?? 0;
            var converted = agg?.Converted ?? 0;
            var totalValue = agg?.TotalValue ?? 0m;
            var convertedValue = agg?.ConvertedValue ?? 0m;

            // ⭐ العملاء المميزون — عدّ مميز داخل قاعدة البيانات أيضًا
            var distinctCustomers = await query.Select(q => q.PartyId).Distinct().CountAsync();
            // ⭐ 12-ح5: تحويل العملاء — العميل مبيتكررش (5 فواتير = عميل واحد)
            var convertedCustomers = await query.Where(q => q.InvoiceId != null).Select(q => q.PartyId).Distinct().CountAsync();
            // الفرص «المرسلة» = كل العروض عدا مسودة لم تُحوّل (مسودة اتحولت = فرصة حقيقية حصلت)
            var sentBase = agg?.SentBase ?? 0;

            var stats = new QuotationStatsDto
            {
                TotalCount = total,
                DistinctCustomersCount = distinctCustomers,
                TotalValue = totalValue,
                DraftCount = agg?.Draft ?? 0,
                SentCount = agg?.Sent ?? 0,
                AcceptedCount = agg?.Accepted ?? 0,
                RejectedCount = agg?.Rejected ?? 0,
                ConvertedCount = converted,
                ConvertedValue = convertedValue,
                ExpiredCount = agg?.Expired ?? 0,
                ConversionRate = total == 0 ? 0 : Math.Round(((decimal)converted / total) * 100, 1),
                ConvertedCustomersCount = convertedCustomers,
                CustomerConversionRate = distinctCustomers == 0 ? 0 : Math.Round((decimal)convertedCustomers / distinctCustomers * 100, 1),
                SentConversionRate = sentBase == 0 ? 0 : Math.Round((decimal)converted / sentBase * 100, 1),
                AvgConvertedCustomerValue = convertedCustomers == 0 ? 0 : Math.Round(convertedValue / convertedCustomers, 2)
            };

            // ⭐ قناع الأرقام المالية عن مشاهدي التكلفة المقيّدين
            if (IsRestrictedCostViewer())
            {
                stats.TotalValue = 0;
                stats.ConvertedValue = 0;
                stats.AvgConvertedCustomerValue = 0;   // ⭐ مبلغ — يُقيد مع باقي القيم (الأعداد والنسب تفضل ظاهرة)
            }

            return stats;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetStatsAsync failed");
            return new QuotationStatsDto();
        }
    }

    // ============================================================
    //  رقم العرض التالي
    // ============================================================
    public async Task<string> GenerateNextQuotationNumberAsync()
    {
        var year = DateTime.Now.Year;
        var countThisYear = await _db.Quotations.CountAsync(q => q.QuotationDate.Year == year);
        return $"QT-{year}-{(countThisYear + 1):D5}";
    }

    // ============================================================
    //  إنشاء عرض سعر
    // ============================================================
    public async Task<(bool Success, string Message, int? QuotationId)> CreateQuotationAsync(
    QuotationFormDto dto, string currentUserName)
{
    if (!HasPermission("Add") || IsRestrictedCostViewer())
        return (false, "ليس لديك صلاحية إنشاء عروض الأسعار.", null);

    var validation = ValidateQuotation(dto);
    if (!validation.IsValid) return (false, validation.Message, null);

    var alternativeValidation = await ValidateSelectedAlternativesAsync(dto.Items);
    if (!alternativeValidation.IsValid) return (false, alternativeValidation.Message, null);

    // ⭐ (دفعة 2 — 2-5) أسعار القاعدة من قاعدة البيانات قبل حساب سقف الخصم
    await RefreshBasePricesFromDbAsync(dto);

    var commercialValidation = await ApplyCommercialPricingAsync(dto);
    if (!commercialValidation.IsValid) return (false, commercialValidation.Message, null);

    if (!dto.CommercialPricingPercent.HasValue)
    {
        var alternativePriceValidation = ValidateSelectedAlternativeSalePrices(dto.Items);
        if (!alternativePriceValidation.IsValid) return (false, alternativePriceValidation.Message, null);
    }

    var discountValidation = ValidateDiscountPermission(dto);
    if (!discountValidation.IsValid) return (false, discountValidation.Message, null);

    if (IsRestrictedCostViewer())
        return (false, "ليس لديك صلاحية إنشاء أو تعديل عروض الأسعار.", null);

    await using var tx = await _db.Database.BeginTransactionAsync();
    try
    {
        CalculateTotals(dto);

        if (dto.EmpId is null or 0)
            dto.EmpId = await _invoiceService.GetEmployeeIdByUserNameAsync(currentUserName);

        // ✅ توليد الرقم وحفظه في قاعدة البيانات بدلاً من الـ DTO
        var refNumber = await GenerateNextQuotationNumberAsync();

        var quotationPricingType = ResolveQuotationPricingType(dto.Items.Select(i => i.PricingTier), dto.PricingType);

        var quotation = new Quotation
        {
            ReferenceNumber = refNumber, // تأكد من إضافة هذا الحقل في موديل Quotation
            QuotationDate = dto.QuotationDate,
            ValidUntil = dto.ValidUntil,
            PartyId = dto.PartyId!.Value,
            WarehouseId = dto.WarehouseId,
            BranchId = await WorkingBranch.ResolveAsync(_db, dto.EmpId, currentUserName, dto.WarehouseId),
            OpportunityId = dto.OpportunityId,
            EmpId = dto.EmpId,
            PricingType = quotationPricingType,
            TotalAmount = dto.TotalAmount,
            DiscountAmount = dto.DiscountAmount ?? 0,
            GrandTotal = dto.GrandTotal,
            Notes = dto.Notes,
            Status = string.IsNullOrEmpty(dto.Status) ? QuotationStatuses.Draft : dto.Status,
            CreatedBy = currentUserName,
            CreatedAt = DateTime.Now
        };

        _db.Quotations.Add(quotation);
        await _db.SaveChangesAsync();

        foreach (var item in dto.Items)
        {
            var effectiveTier = NormalizePricingTier(item.PricingTier, item.Notes);

            _db.QuotationDetails.Add(new QuotationDetail
            {
                QuotationId = quotation.QuotationId,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalAmount = item.TotalAmount,
                SelectedAlternativeId = item.SelectedAlternativeId,
                PricingTier = effectiveTier,
                Notes = BuildDetailNotes(effectiveTier, item.Notes)
            });
        }

        await _db.SaveChangesAsync();

        if (dto.OpportunityId.HasValue)
        {
            var opportunity = await _db.SalesOpportunities.FirstOrDefaultAsync(o => o.OpportunityId == dto.OpportunityId.Value);
            if (opportunity != null && !opportunity.QuotationId.HasValue)
            {
                opportunity.QuotationId = quotation.QuotationId;
                await _db.SaveChangesAsync();
            }
        }

        // ⭐ حفظ نسبة التسعير التجاري على عرض السعر فقط — جدول المنتجات لا يُمس.
        await PersistCommercialPricingPercentAsync(quotation.QuotationId, dto.CommercialPricingPercent);

        await tx.CommitAsync();

        // ⭐ (12-ح8) snapshot بدل الكيان كامل — أساسيات + عدد البنود
        await _audit.LogAsync<object>("Quotations", "Insert",
            quotation.QuotationId.ToString(), null,
            new
            {
                quotation.QuotationId,
                quotation.ReferenceNumber,
                quotation.QuotationDate,
                quotation.PartyId,
                quotation.WarehouseId,
                quotation.PricingType,
                quotation.TotalAmount,
                quotation.DiscountAmount,
                quotation.GrandTotal,
                quotation.OpportunityId,
                quotation.Status,
                quotation.ValidUntil,
                quotation.EmpId,
                ItemsCount = quotation.QuotationDetails?.Count ?? 0
            },
            currentUserName);

        await SendQuotationNotificationAsync(quotation, currentUserName, "تم إنشاء عرض سعر جديد");

        return (true, "تم إنشاء عرض السعر بنجاح.", quotation.QuotationId);
    }
    catch (Exception ex)
    {
        await tx.RollbackAsync();
        _logger.LogError(ex, "Error creating quotation");
        return (false, "تعذّر حفظ عرض السعر.", null);
    }
}

    // ============================================================
    //  تعديل
    // ============================================================
    public async Task<(bool Success, string Message)> UpdateQuotationAsync(
        QuotationFormDto dto, string currentUserName)
    {
        if (!HasPermission("Edit") || IsRestrictedCostViewer())
            return (false, "ليس لديك صلاحية تعديل عروض الأسعار.");

        var quotation = await _db.Quotations
            .FirstOrDefaultAsync(q => q.QuotationId == dto.QuotationId);

        if (quotation == null) return (false, "عرض السعر غير موجود.");
        if (quotation.InvoiceId != null)
            return (false, "لا يمكن تعديل عرض سعر تم تحويله لفاتورة.");

        // ⭐ (دفعة 2 — 2-3) الحالة المخزنة + لقطة البنود المخزنة: أساس كشف
        //    «التعديل المالي على عرض مقبول» بعد التحقق من الخصم أدناه.
        var storedStatus = string.IsNullOrWhiteSpace(quotation.Status)
            ? QuotationStatuses.Draft : quotation.Status;
        var storedDetailSignatures = await _db.QuotationDetails.AsNoTracking()
            .Where(d => d.QuotationId == quotation.QuotationId)
            .Select(d => new { d.ProductId, d.Quantity, d.UnitPrice, d.SelectedAlternativeId, d.PricingTier })
            .ToListAsync();

        var validation = ValidateQuotation(dto);
        if (!validation.IsValid) return (false, validation.Message);

        var alternativeValidation = await ValidateSelectedAlternativesAsync(dto.Items);
        if (!alternativeValidation.IsValid) return (false, alternativeValidation.Message);

        var existingDiscountAmount = quotation.DiscountAmount ?? 0m;
        var oldTotalAmount = quotation.TotalAmount;
        var oldOpportunityId = quotation.OpportunityId;
        // ⭐ (دفعة 2 — 2-5) أسعار القاعدة من قاعدة البيانات قبل حساب سقف الخصم
        await RefreshBasePricesFromDbAsync(dto);

        var commercialValidation = await ApplyCommercialPricingAsync(dto);
        if (!commercialValidation.IsValid) return (false, commercialValidation.Message);

        if (!dto.CommercialPricingPercent.HasValue)
        {
            var alternativePriceValidation = ValidateSelectedAlternativeSalePrices(dto.Items);
            if (!alternativePriceValidation.IsValid) return (false, alternativePriceValidation.Message);
        }

        var discountValidation = ValidateDiscountPermission(dto, existingDiscountAmount, oldTotalAmount);
        if (!discountValidation.IsValid) return (false, discountValidation.Message);

        // ⭐ (دفعة 2 — 2-3) كشف التعديل المالي على عرض «مقبول»: أي تغيير في البنود
        //    (منتج/كمية/سعر وحدة/بديل/باقة) أو الخصم أو الإجمالي يجعل قبول العميل
        //    السابق على أرقام لم تعد موجودة ⇒ يُبطل القبول عند الحفظ (أدناه).
        //    التعديلات غير المالية (الملاحظات/الصلاحية/المخزن/الموظف) لا تُبطل القبول.
        var acceptanceVoided = false;
        if (storedStatus == QuotationStatuses.Accepted)
        {
            var incomingSignatures = dto.Items
                .Select(i => (i.ProductId, i.Quantity, UnitPrice: Math.Round(i.UnitPrice, 2),
                    Alt: i.SelectedAlternativeId ?? 0, Tier: NormalizePricingTier(i.PricingTier, i.Notes)))
                .OrderBy(x => x.ProductId).ThenBy(x => x.Alt).ThenBy(x => x.UnitPrice)
                .ThenBy(x => x.Quantity).ThenBy(x => x.Tier)
                .ToList();
            var storedSignatures = storedDetailSignatures
                .Select(d => (d.ProductId, d.Quantity, UnitPrice: Math.Round(d.UnitPrice, 2),
                    Alt: d.SelectedAlternativeId ?? 0, Tier: NormalizePricingTier(d.PricingTier)))
                .OrderBy(x => x.ProductId).ThenBy(x => x.Alt).ThenBy(x => x.UnitPrice)
                .ThenBy(x => x.Quantity).ThenBy(x => x.Tier)
                .ToList();

            var itemsChanged = !incomingSignatures.SequenceEqual(storedSignatures);
            var requestedDiscount = ResolveRequestedDiscountAmount(dto);
            var discountChanged = Math.Round(requestedDiscount, 2) != Math.Round(existingDiscountAmount, 2);
            var totalChanged = Math.Round(dto.TotalAmount, 2) != Math.Round(oldTotalAmount, 2);
            acceptanceVoided = itemsChanged || discountChanged || totalChanged;
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            CalculateTotals(dto);

            var quotationPricingType = ResolveQuotationPricingType(dto.Items.Select(i => i.PricingTier), dto.PricingType);

            quotation.QuotationDate = dto.QuotationDate;
            quotation.ValidUntil = dto.ValidUntil;
            quotation.PartyId = dto.PartyId!.Value;
            quotation.WarehouseId = dto.WarehouseId;
            quotation.OpportunityId = dto.OpportunityId;
            var oldEmpId = quotation.EmpId;
            quotation.EmpId = dto.EmpId;
            if (quotation.BranchId is not > 0 || oldEmpId != quotation.EmpId)
                quotation.BranchId = await WorkingBranch.ResolveAsync(_db, quotation.EmpId, currentUserName, quotation.WarehouseId);
            quotation.PricingType = quotationPricingType;
            quotation.TotalAmount = dto.TotalAmount;
            quotation.DiscountAmount = dto.DiscountAmount ?? 0;
            quotation.GrandTotal = dto.GrandTotal;
            quotation.Notes = dto.Notes;
            quotation.Status = string.IsNullOrWhiteSpace(dto.Status) ? QuotationStatuses.Draft : dto.Status;

            // ⭐ (دفعة 2 — 2-3) تعديل مالي على عرض مقبول ⇒ إبطال القبول: إعادة
            //    للحالة «مسودة» ومسح بيانات القبول/الرفض، ولا يُقبل الحفظ على أنه
            //    ما زال مقبولًا بالأرقام الجديدة. إعادة الإرسال وقبول جديد لازمة
            //    قبل أي تحويل لفاتورة (بوابة 2-1).
            if (acceptanceVoided)
            {
                quotation.Status = QuotationStatuses.Draft;
                quotation.AcceptedAt = null;
                quotation.AcceptedBy = null;
                quotation.RejectedAt = null;
                quotation.RejectedBy = null;
                quotation.RejectionReason = null;
            }

            var existing = await _db.QuotationDetails
                .Where(d => d.QuotationId == quotation.QuotationId)
                .ToListAsync();

            var incomingIds = dto.Items.Where(i => i.QuotationDetailId > 0)
                .Select(i => i.QuotationDetailId).ToHashSet();

            var toRemove = existing.Where(d => !incomingIds.Contains(d.QuotationDetailId)).ToList();
            if (toRemove.Any()) _db.QuotationDetails.RemoveRange(toRemove);

            foreach (var item in dto.Items)
            {
                if (item.QuotationDetailId > 0)
                {
                    var row = existing.FirstOrDefault(d => d.QuotationDetailId == item.QuotationDetailId);
                    if (row != null)
                    {
                        var existingRowTier = NormalizePricingTier(item.PricingTier, item.Notes);

                        row.ProductId = item.ProductId;
                        row.Quantity = item.Quantity;
                        row.UnitPrice = item.UnitPrice;
                        row.TotalAmount = item.TotalAmount;
                        row.SelectedAlternativeId = item.SelectedAlternativeId;
                        row.PricingTier = existingRowTier;
                        row.Notes = BuildDetailNotes(existingRowTier, item.Notes);
                        continue;
                    }
                }

                var effectiveTier = NormalizePricingTier(item.PricingTier, item.Notes);

                _db.QuotationDetails.Add(new QuotationDetail
                {
                    QuotationId = quotation.QuotationId,
                    ProductId = item.ProductId,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    TotalAmount = item.TotalAmount,
                    SelectedAlternativeId = item.SelectedAlternativeId,
                    PricingTier = effectiveTier,
                    Notes = BuildDetailNotes(effectiveTier, item.Notes)
                });
            }

            await _db.SaveChangesAsync();

            if (oldOpportunityId.HasValue && oldOpportunityId != dto.OpportunityId)
            {
                var oldOpportunity = await _db.SalesOpportunities.FirstOrDefaultAsync(o => o.OpportunityId == oldOpportunityId.Value);
                if (oldOpportunity != null && oldOpportunity.QuotationId == quotation.QuotationId)
                    oldOpportunity.QuotationId = null;
            }

            if (dto.OpportunityId.HasValue)
            {
                var opportunity = await _db.SalesOpportunities.FirstOrDefaultAsync(o => o.OpportunityId == dto.OpportunityId.Value);
                if (opportunity != null && !opportunity.QuotationId.HasValue)
                    opportunity.QuotationId = quotation.QuotationId;
            }

            await _db.SaveChangesAsync();

            // ⭐ نسبة التسعير التجاري على عرض السعر فقط: الأدمن/مدير الحسابات
            //    يثبتها أو يلغيها، وحفظ أي مستخدم آخر لا يمسحها ولا يغيّرها.
            if (IsCommercialPricingUser())
                await PersistCommercialPricingPercentAsync(quotation.QuotationId, dto.CommercialPricingPercent);

            await tx.CommitAsync();

            // ⭐ (12-ح8) snapshot بدل الكيان كامل
            await _audit.LogAsync<object>("Quotations", "Update",
                quotation.QuotationId.ToString(), null,
                new
                {
                    quotation.QuotationId,
                    quotation.ReferenceNumber,
                    quotation.PartyId,
                    quotation.TotalAmount,
                    quotation.DiscountAmount,
                    quotation.GrandTotal,
                    quotation.InvoiceId,
                    quotation.Status,
                    quotation.ValidUntil,
                    AcceptanceVoided = acceptanceVoided,
                    ItemsCount = quotation.QuotationDetails?.Count ?? 0
                },
                currentUserName);

            if (!string.IsNullOrWhiteSpace(quotation.CreatedBy)
                && !string.Equals(quotation.CreatedBy, currentUserName, StringComparison.OrdinalIgnoreCase)
                && IsDiscountApprover()
                && Math.Round(existingDiscountAmount, 2) != Math.Round(quotation.DiscountAmount ?? 0m, 2))
            {
                await NotifyDiscountUpdatedToSellerAsync(
                    quotation,
                    dto.PartyName,
                    existingDiscountAmount,
                    quotation.DiscountAmount ?? 0m,
                    oldTotalAmount,
                    quotation.TotalAmount,
                    currentUserName);
            }

            // ⭐ (دفعة 2 — 2-3) تنبيه المنشئ عند إبطال قبول بسبب تعديل مالي من غيره
            if (acceptanceVoided)
            {
                if (!string.IsNullOrWhiteSpace(quotation.CreatedBy)
                    && !string.Equals(quotation.CreatedBy, currentUserName, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var reference = quotation.ReferenceNumber
                            ?? $"QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5}";
                        await _notify.AddAsync(
                            "↩️ أُلغي قبول عرض سعر — تعديل مالي",
                            $"تم تعديل بنود/أسعار/خصم عرض السعر {reference} وهو بحالة «مقبول» بواسطة {currentUserName}، فأُعيد تلقائيًا إلى «مسودة» وأُلغي قبول العميل السابق. يلزم إعادة الإرسال وقبول العميل من جديد قبل التحويل لفاتورة.",
                            quotation.CreatedBy!, currentUserName,
                            "quotations", "Quotations", quotation.QuotationId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to notify creator about voided acceptance for quotation {Id}", quotation.QuotationId);
                    }
                }

                return (true, "تم تحديث عرض السعر بنجاح. تنبيه: كان العرض «مقبولًا» والتعديل مالي، فأُعيد إلى «مسودة» وأُلغي قبول العميل السابق — أعد إرساله وانتظر قبولًا جديدًا قبل التحويل لفاتورة.");
            }

            return (true, "تم تحديث عرض السعر بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Error updating quotation {Id}", dto.QuotationId);
            return (false, "تعذّر تحديث عرض السعر.");
        }
    }

    // ============================================================
    //  تغيير الحالة
    // ============================================================
    /// <summary>
    /// ⭐ من يحق له تسجيل رد العميل (قبول/رفض) بالنيابة عنه داخليًا (هاتفيًا):
    ///    منشئ العرض نفسه، أو Admin، أو مدير الحسابات، أو المدير العام.
    ///    صلاحية المدير العام المستمدة من هذه القاعدة مقصورة على تسجيل
    ///    القبول/الرفض فقط، ولا تمتد لأي إجراء آخر على عروض الأسعار.
    /// </summary>
    private bool CanRecordCustomerResponse(Quotation quotation, string currentUserName)
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;

        if (user.IsInRole(SystemRoles.Admin)
            || user.IsInRole(SystemRoles.AccountManager)
            || user.IsInRole(SystemRoles.GeneralManager))
            return true;

        // منشئ العرض نفسه (CreatedBy يخزّن اسم مستخدم المنشئ)
        var loginName = user.Identity?.Name;
        return !string.IsNullOrWhiteSpace(quotation.CreatedBy)
            && (string.Equals(quotation.CreatedBy, loginName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(quotation.CreatedBy, currentUserName, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<(bool Success, string Message)> ChangeStatusAsync(
    int quotationId, string newStatus, string currentUserName, bool isPublic = false,
    string? rejectionReason = null)
{
    // ⭐ الانتقال إلى Accepted/Rejected هو تسجيل لرد العميل — وله قاعدة صلاحية خاصة
    var isCustomerResponse = newStatus == QuotationStatuses.Accepted
                          || newStatus == QuotationStatuses.Rejected;

    // ✅ تخطي فحص صلاحية المستخدم لو الاستدعاء من مسار التوكن العام (متحقق منه بالتوكن)
    // ⭐ مشاهدو التكلفة المقيّدون لا يغيّرون الحالة أبدًا
    // ⭐ الانتقالات العادية تشترط صلاحية Edit العامة، أما تسجيل رد العميل فيخضع
    //    لقاعدته الخاصة أدناه (بعد تحميل العرض لمعرفة منشئه)
    if (!isPublic && (IsRestrictedCostViewer() || (!isCustomerResponse && !HasPermission("Edit"))))
        return (false, "ليس لديك صلاحية تغيير حالة عرض السعر.");

        var quotation = await _db.Quotations
            .FirstOrDefaultAsync(q => q.QuotationId == quotationId);

        if (quotation == null) return (false, "عرض السعر غير موجود.");
        if (quotation.InvoiceId != null)
            return (false, "لا يمكن تغيير حالة عرض سعر تم تحويله لفاتورة.");

        // ⭐ قاعدة تسجيل رد العميل (قرار صاحب النظام — دفعة 1) + تحديد مصدر الرد للتدقيق
        string responseSource;
        if (isPublic)
        {
            responseSource = "PublicLink";
        }
        else if (isCustomerResponse)
        {
            if (!CanRecordCustomerResponse(quotation, currentUserName))
                return (false, "تسجيل موافقة/رفض العميل من صلاحية منشئ العرض أو الأدمن أو مدير الحسابات أو المدير العام فقط.");
            responseSource = "PhoneByStaff";
        }
        else
        {
            responseSource = "Internal";
        }

        if (!QuotationStatuses.All.ContainsKey(newStatus))
            return (false, "حالة غير صحيحة.");

        var oldStatus = string.IsNullOrWhiteSpace(quotation.Status)
            ? QuotationStatuses.Draft : quotation.Status;

        if (oldStatus == newStatus)
            return (true, "الحالة مطابقة، لم يتم إجراء أي تغيير.");

        if (!AllowedTransitions.TryGetValue(oldStatus, out var allowed) || !allowed.Contains(newStatus))
        {
            var fromText = QuotationStatuses.All.TryGetValue(oldStatus, out var ft) ? ft : oldStatus;
            var toText = QuotationStatuses.All.TryGetValue(newStatus, out var tt) ? tt : newStatus;
            return (false, $"لا يمكن تغيير الحالة من '{fromText}' إلى '{toText}'.");
        }

        try
        {
            quotation.Status = newStatus;

            // ⭐ (دفعة 2 — 2-7) نظافة بيانات القبول/الرفض: عند الانتقال خارج حالة
            //    «مقبول» أو «مرفوض» إلى أي حالة أخرى تُمسح بيانات تلك الحالة من
            //    سجل العرض الحالي (من ردّ/متى/سبب الرفض) حتى لا تعرض الشاشات
            //    والتقارير بيانات قديمة كاذبة — التاريخ الكامل محفوظ في سجل
            //    التدقيق (ChangeStatus يُسجَّل فيه بكل انتقال).
            if (oldStatus == QuotationStatuses.Accepted && newStatus != QuotationStatuses.Accepted)
            {
                quotation.AcceptedAt = null;
                quotation.AcceptedBy = null;
            }
            if (oldStatus == QuotationStatuses.Rejected && newStatus != QuotationStatuses.Rejected)
            {
                quotation.RejectedAt = null;
                quotation.RejectedBy = null;
                quotation.RejectionReason = null;
            }

            // ⭐ تسجيل تفاصيل الرد
    if (newStatus == QuotationStatuses.Accepted)
    {
        quotation.AcceptedAt = DateTime.Now;
        quotation.AcceptedBy = currentUserName;

        if (quotation.OpportunityId.HasValue)
        {
            var opportunity = await _db.SalesOpportunities.FirstOrDefaultAsync(o => o.OpportunityId == quotation.OpportunityId.Value);
            if (opportunity != null)
                opportunity.QuotationId = quotation.QuotationId;
        }
    }
    else if (newStatus == QuotationStatuses.Rejected)
    {
        quotation.RejectedAt = DateTime.Now;
        quotation.RejectedBy = currentUserName;
        // ⭐ (دفعة 2 — 2-8) سبب الرفض يُحفظ هنا، في نفس SaveChanges الخاصة
        //    بتغيير الحالة (عملية واحدة ذرّية) — لا خطوة منفصلة لاحقة يمكن
        //    أن تفشل أو تُستدعى بلا صلاحية كما كان من قبل.
        if (!string.IsNullOrWhiteSpace(rejectionReason))
            quotation.RejectionReason = rejectionReason.Trim();
    }
            await _db.SaveChangesAsync();
            await _audit.LogAsync<object>("Quotations", "ChangeStatus",
                quotationId.ToString(), new { OldStatus = oldStatus },
                new
                {
                    NewStatus = newStatus,
                    Source = responseSource,
                    RejectionReason = newStatus == QuotationStatuses.Rejected ? quotation.RejectionReason : null
                }, currentUserName);
            if (newStatus == QuotationStatuses.Accepted && oldStatus != QuotationStatuses.Accepted)
            {
                try
                {
                    await _engineers.NotifyAcceptedAsync(
                        quotation.QuotationId, quotation.PartyId, quotation.ReferenceNumber,
                        quotation.EmpId, quotation.CreatedBy, quotation.WarehouseId, currentUserName);
                }
                catch (Exception notifyEx)
                {
                    _logger.LogWarning(notifyEx, "Job engineer notify failed for quotation {Id}", quotationId);
                }
            }
            return (true, $"تم تغيير الحالة إلى: {QuotationStatuses.All[newStatus]}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error changing status of quotation {Id}", quotationId);
            return (false, "تعذّر تغيير حالة عرض السعر.");
        }
    }

    // ============================================================
    //  حذف
    // ============================================================
    public async Task<(bool Success, string Message)> DeleteQuotationAsync(
        int quotationId, string currentUserName)
    {
        if (!HasPermission("Delete") || IsRestrictedCostViewer())
            return (false, "ليس لديك صلاحية حذف عروض الأسعار.");

        var quotation = await _db.Quotations.FirstOrDefaultAsync(q => q.QuotationId == quotationId);
        if (quotation == null) return (false, "عرض السعر غير موجود.");
        if (quotation.InvoiceId != null)
            return (false, "لا يمكن حذف عرض سعر تم تحويله لفاتورة.");

        // ⭐ (دفعة 2 — 2-6) قواعد الحذف: العروض المُرسلة والمقبولة والمحوّلة لا
        //    تُحذف نهائيًا (لها أثر عند العميل أو في الحسابات). الحذف يبقى متاحًا
        //    للمسودات والمرفوضة والمنتهية كما كان.
        var deleteStatus = string.IsNullOrWhiteSpace(quotation.Status)
            ? QuotationStatuses.Draft : quotation.Status;
        if (deleteStatus == QuotationStatuses.Sent
            || deleteStatus == QuotationStatuses.Accepted
            || deleteStatus == QuotationStatuses.Converted)
        {
            var statusText = QuotationStatuses.All.TryGetValue(deleteStatus, out var dt)
                ? dt : deleteStatus;
            return (false, $"لا يمكن حذف عرض سعر بحالة «{statusText}». الحذف متاح فقط للمسودات والمرفوضة والمنتهية.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var details = await _db.QuotationDetails
                .Where(d => d.QuotationId == quotationId).ToListAsync();
            if (details.Any()) _db.QuotationDetails.RemoveRange(details);

            var linkedOpportunity = await _db.SalesOpportunities
                .FirstOrDefaultAsync(o => o.QuotationId == quotationId);
            if (linkedOpportunity != null)
                linkedOpportunity.QuotationId = null;

            _db.Quotations.Remove(quotation);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync("Quotations", "Delete",
                quotationId.ToString(), quotation, null, currentUserName);

            return (true, "تم حذف عرض السعر.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Error deleting quotation {Id}", quotationId);
            return (false, "تعذّر حذف عرض السعر.");
        }
    }

    // ============================================================
    //  تحويل لفاتورة
    // ============================================================
    // ============================================================
//  تحويل لفاتورة — (دفعة 2) بوابة «مقبول» فقط + معاملة واحدة محيطة
//  ينضم لها CreateInvoiceAsync على نفس السياق المشترك
// ============================================================
public async Task<(bool Success, string Message, int? InvoiceId)> ConvertToInvoiceAsync(
    int quotationId, List<int>? selectedAdvanceChargeIds,
    string currentUserName, DateTime? invoiceDate = null, DateTime? deliveryDate = null)
{
    if (!HasPermission("Edit") || IsRestrictedCostViewer())
        return (false, "ليس لديك صلاحية تحويل عرض السعر لفاتورة.", null);

    try
    {
        // ⭐ Pre-check قبل ما نستدعي InvoiceService
        var quotation = await _db.Quotations
            .FirstOrDefaultAsync(q => q.QuotationId == quotationId);

        if (quotation == null)
            return (false, "عرض السعر غير موجود.", null);

        if (quotation.InvoiceId != null)
            return (false, 
                $"تم تحويل هذا العرض من قبل للفاتورة #{quotation.InvoiceId}.", 
                quotation.InvoiceId);

        // ⭐ (دفعة 2 — 2-1) بوابة حالة صريحة: التحويل من «مقبول» فقط (قرار صاحب النظام).
        //    أي حالة أخرى (مسودة/مُرسل/مرفوض/منتهٍ) تُرفض — سجّل قبول العميل أولًا
        //    (من رابط التوكن أو هاتفيًا وفق قاعدة الدفعة 1) ثم أعد المحاولة.
        var currentStatus = string.IsNullOrWhiteSpace(quotation.Status)
            ? QuotationStatuses.Draft : quotation.Status;
        if (currentStatus != QuotationStatuses.Accepted)
        {
            var statusText = QuotationStatuses.All.TryGetValue(currentStatus, out var st)
                ? st : currentStatus;
            return (false,
                $"لا يمكن تحويل عرض السعر لفاتورة إلا إذا كانت حالته «مقبول». الحالة الحالية: «{statusText}».",
                null);
        }

        // جلب الأصناف مع بيانات المنتج
        var dRows = await _db.QuotationDetails.AsNoTracking()
            .Where(d => d.QuotationId == quotationId)
            .Select(d => new { d.ProductId, d.Quantity, d.UnitPrice, d.Notes, d.PricingTier, d.SelectedAlternativeId })
            .ToListAsync();

        if (!dRows.Any())
            return (false, "لا توجد أصناف في عرض السعر.", null);

        var productIds = dRows.Select(d => d.ProductId).Distinct().ToList();
        var selectedAlternativeIds = dRows.Where(d => d.SelectedAlternativeId.HasValue).Select(d => d.SelectedAlternativeId!.Value).Distinct().ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId))
            .Select(p => new
            {
                p.ProductId,
                p.ProductName,
                p.ProductDescription,
                p.SuggestedSalePriceCClass,
                p.SuggestedSalePrice,
                p.SuggestedSalePriceElite,
                p.PurchasePriceCClass,
                p.PurchasePrice,
                p.PurchasePriceElite,
                p.Period
            })
            .ToListAsync();
        var prodDict = products.ToDictionary(p => p.ProductId);
        var alternativesDict = selectedAlternativeIds.Any()
            ? await _db.ProductFactoryAlternatives.AsNoTracking()
                .Where(a => selectedAlternativeIds.Contains(a.AlternativeId))
                .ToDictionaryAsync(a => a.AlternativeId)
            : new Dictionary<int, ProductFactoryAlternative>();

        // تأكد من المخزن
        var warehouseId = quotation.WarehouseId;
        if (!warehouseId.HasValue)
        {
            warehouseId = await _db.Warehouses
                .Where(w => w.IsActive == true)
                .OrderBy(w => w.WarehouseId)
                .Select(w => (int?)w.WarehouseId)
                .FirstOrDefaultAsync();
        }

        if (!warehouseId.HasValue)
            return (false, "يرجى اختيار المخزن قبل التحويل.", null);

        var advanceChargeIds = selectedAdvanceChargeIds?
            .Where(id => id > 0)
            .Distinct()
            .ToList() ?? new List<int>();

        var invoiceDateValue = invoiceDate?.Date ?? DateTime.Today;
        var maxProductionDays = dRows
            .Select(d =>
            {
                if (d.SelectedAlternativeId.HasValue && alternativesDict.TryGetValue(d.SelectedAlternativeId.Value, out var altPeriod))
                    return altPeriod.Period ?? (prodDict.TryGetValue(d.ProductId, out var productRow) ? (productRow?.Period ?? 0) : 0);

                return prodDict.TryGetValue(d.ProductId, out var fallbackProductRow) ? (fallbackProductRow?.Period ?? 0) : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
        var calculatedDueDate = invoiceDateValue.AddDays(Math.Max(0, maxProductionDays));
        var dueDate = deliveryDate?.Date ?? calculatedDueDate;
        if (dueDate < invoiceDateValue)
            return (false, "تاريخ التسليم لا يسبق تاريخ الفاتورة.", null);

        if (quotation.BranchId is not > 0)
            quotation.BranchId = await WorkingBranch.ResolveAsync(_db, quotation.EmpId, currentUserName, warehouseId);

        // جهّز بيانات الفاتورة
        var invoiceForm = new InvoiceFormDto
        {
            TransactionDate = invoiceDateValue,
            PartyId = quotation.PartyId,
            WarehouseId = warehouseId,
            BranchId = quotation.BranchId,
            EmpId = quotation.EmpId,
            DueDate = dueDate,
            Notes = $"تحويل من عرض السعر QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5}" +
                    (string.IsNullOrEmpty(quotation.Notes) ? "" : $"\n{quotation.Notes}"),

            // ✅ (دفعة 2 — 2-2) عند التحويل نحافظ على قيمة الخصم كما اعتمدها العميل
            // في عرض السعر تمامًا (خانتان عشريتان، بلا تقريب لأقرب جنيه)،
            // ولا نعيد اشتقاقها من نسبة — حتى يطابق إجمالي الفاتورة صافي العرض.
            DiscountAmount = quotation.DiscountAmount.HasValue
                ? Math.Round(quotation.DiscountAmount.Value, 2)
                : null,
            DiscountPercentage = null,

            PaidAmount = 0,
            CashBoxId = null,
            PaymentMethod = PaymentMethods.Cash,
            OpportunityId = quotation.OpportunityId,
            SelectedAdvanceChargeIds = advanceChargeIds,

            Items = dRows.Select(d =>
            {
                prodDict.TryGetValue(d.ProductId, out var p);
                alternativesDict.TryGetValue(d.SelectedAlternativeId ?? 0, out var alt);
                var effectiveTier = string.IsNullOrWhiteSpace(d.PricingTier)
                    ? ExtractTier(d.Notes)
                    : d.PricingTier;

                return new InvoiceItemDto
                {
                    ProductId = d.ProductId,
                    ProductName = p?.ProductName,
                    ProductDescription = alt?.SpecificationSummary ?? p?.ProductDescription,
                    Quantity = d.Quantity,
                    // ⭐ (دفعة 2 — 2-2) سعر الوحدة كما هو في العرض بخانتين عشريتين —
                    // أُلغي تقريب سعر الوحدة لأقرب جنيه الذي كان يجعل الفاتورة
                    // تختلف عما وافق عليه العميل في العرض المعتمد.
                    UnitPrice = Math.Round(d.UnitPrice, 2),
                    Notes = StripTierTag(d.Notes),
                    SelectedAlternativeId = d.SelectedAlternativeId,
                    SelectedAlternativeName = alt?.AlternativeName,
                    SelectedAlternativeSummary = alt?.SpecificationSummary,
                    PricingTier = effectiveTier,
                    SalePriceCClass = p?.SuggestedSalePriceCClass,
                    SalePricePremium = p?.SuggestedSalePrice,
                    SalePriceElite = p?.SuggestedSalePriceElite,
                    PurchasePriceCClass = p?.PurchasePriceCClass,
                    PurchasePricePremium = p?.PurchasePrice,
                    PurchasePriceElite = p?.PurchasePriceElite,
                    Period = alt?.Period ?? p?.Period,
                    AlternativeSalePriceCClass = alt?.SuggestedSalePriceCClass,
                    AlternativeSalePricePremium = alt?.SuggestedSalePricePremium,
                    AlternativeSalePriceElite = alt?.SuggestedSalePriceElite,
                    AlternativePurchasePriceCClass = alt?.PurchasePriceCClass,
                    AlternativePurchasePricePremium = alt?.PurchasePricePremium,
                    AlternativePurchasePriceElite = alt?.PurchasePriceElite,
                    AlternativePeriod = alt?.Period
                };
            }).ToList()
        };

        // ⭐ (دفعة 2 — 2-1) معاملة واحدة على السياق المشترك: كلا الخدمتين
        //    (QuotationService وInvoiceService وNotificationService) تعمل على نفس
        //    الـ DbContext الـ Scoped داخل نفس الـ Circuit/الطلب، فنفتح المعاملة هنا
        //    وCreateInvoiceAsync ينضم لها (لا يفتح معاملته الخاصة)، وبذلك تشمل
        //    المعاملة الواحدة: رأس الفاتورة وبنودها والمرآة وقيود المخزون والدفعات
        //    والإشعارات وربط العرض وتحديث الفرصة — إما أن تُثبَّت كلها أو تُراجَع كلها.
        await using var tx = await _db.Database.BeginTransactionAsync();

        var (ok, msg, invoiceId, mirrorId) = 
            await _invoiceService.CreateInvoiceAsync(invoiceForm, currentUserName);

        if (!ok || invoiceId == null)
        {
            await tx.RollbackAsync();
            return (false, msg, null);
        }

        // ⭐ ربط عرض السعر بالفاتورة داخل نفس المعاملة
        quotation.InvoiceId = invoiceId.Value;
        quotation.Status = QuotationStatuses.Converted;

        if (quotation.OpportunityId.HasValue)
        {
            var opportunity = await _db.SalesOpportunities.FirstOrDefaultAsync(o => o.OpportunityId == quotation.OpportunityId.Value);
            if (opportunity != null)
            {
                var oldStageId = opportunity.StageId;

                opportunity.QuotationId = quotation.QuotationId;
                opportunity.TransactionId = invoiceId.Value;
                opportunity.StageId = ClosedDealStageId;
                opportunity.ActualValue = Math.Round(invoiceForm.GrandTotal, 0, MidpointRounding.AwayFromZero);
                opportunity.LastUpdatedBy = currentUserName;
                opportunity.LastUpdatedAt = DateTime.Now;
                opportunity.LastContactDate = DateTime.Now;
                opportunity.NextFollowUpDate = null;
                if (!opportunity.ClosedAt.HasValue)
                {
                    opportunity.ClosedAt = DateTime.Now;
                    opportunity.ClosedBy = currentUserName;
                }

                var openTasks = await _db.CrmTasks
                    .Where(t => t.OpportunityId == opportunity.OpportunityId
                             && (t.Status == "Pending" || t.Status == "In Progress"))
                    .ToListAsync();

                if (openTasks.Any())
                {
                    var now = DateTime.Now;
                    foreach (var task in openTasks)
                    {
                        task.Status = "Completed";
                        task.CompletedDate = now;
                        task.CompletedBy = currentUserName;
                        task.CompletionNotes = $"تم الإغلاق تلقائيًا بعد تحويل عرض السعر {quotation.ReferenceNumber ?? quotation.QuotationId.ToString()} إلى فاتورة بيع.";
                    }
                }

                _db.CustomerInteractions.Add(new CustomerInteraction
                {
                    OpportunityId = opportunity.OpportunityId,
                    PartyId = opportunity.PartyId,
                    EmployeeId = opportunity.EmployeeId,
                    SourceId = opportunity.SourceId,
                    StatusId = opportunity.StatusId,
                    InteractionDate = DateTime.Now,
                    Summary = $"تم تحويل عرض السعر {(quotation.ReferenceNumber ?? $"QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5}")} إلى فاتورة بيع {(invoiceForm.ReferenceNumber ?? $"#{invoiceId.Value}")}.",
                    StageBeforeId = oldStageId,
                    StageAfterId = ClosedDealStageId,
                    NextFollowUpDate = opportunity.NextFollowUpDate,
                    Notes = $"تم تحديث الفرصة تلقائيًا إلى Closed Deal (StageId = {ClosedDealStageId}).",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });
            }
        }

        await _db.SaveChangesAsync();

        // ⭐ (دفعة 2 — 2-2) تحقق رقمي قبل التثبيت: إجمالي الفاتورة المنشأة يجب أن
        //    يساوي صافي عرض السعر المعتمد (GrandTotal) تمامًا بخانتين عشريتين.
        //    أي انحراف ⇒ تراجع كامل برسالة واضحة بدل حفظ فاتورة تختلف عما
        //    وافق عليه العميل. (حساب الطرفين متماثل: مجموع Round(الكمية × السعر، 2)
        //    ناقص الخصم المنقول كما هو، والفاتورة بلا رسوم إضافية عند التحويل.)
        var createdInvoiceGrandTotal = await _db.Transactions
            .Where(t => t.TransactionId == invoiceId.Value)
            .Select(t => t.GrandTotal)
            .FirstOrDefaultAsync();

        if (Math.Round(createdInvoiceGrandTotal, 2) != Math.Round(quotation.GrandTotal ?? 0m, 2))
        {
            await tx.RollbackAsync();
            return (false,
                $"تم إيقاف التحويل: إجمالي الفاتورة ({createdInvoiceGrandTotal:N2} ج) لا يطابق صافي عرض السعر المعتمد ({quotation.GrandTotal:N2} ج). لم تُحفظ أي تغييرات — راجع بنود العرض وأسعاره ثم أعد المحاولة.",
                null);
        }

        // ⭐ تثبيت المعاملة الواحدة: الفاتورة + المخزون + الربط + الفرصة معًا.
        //    أي استثناء قبل هذا السطر يُراجَع تلقائيًا عند التخلص من المعاملة.
        await tx.CommitAsync();

        await _audit.LogAsync("Quotations", "ConvertToInvoice",
            quotationId.ToString(), null,
            new { InvoiceId = invoiceId.Value, MirrorId = mirrorId }, 
            currentUserName);

        return (true, "تم تحويل عرض السعر إلى فاتورة بنجاح. ✅", invoiceId);
    }
    catch (Exception ex)
    {
        var rootCause = ex.InnerException?.InnerException?.Message
                     ?? ex.InnerException?.Message
                     ?? ex.Message;
        
        _logger.LogError(ex, 
            "❌ Convert quotation {Id} FAILED. Root: {Root}", 
            quotationId, rootCause);
        
        return (false, $"تعذّر التحويل: {rootCause}", null);
    }
}
// ============================================================
//  ⭐ Public Access (بدون permission check)
// ============================================================
public async Task<QuotationFormDto?> GetQuotationPublicAsync(int quotationId)
{
    // ⭐ تحميل عام مخصص (دفعة 1): بدون أي فحص صلاحية مستخدم، وبـ DbContextFactory
    //    (لا يعتمد على الـ DbContext المشترك في الـ Circuit)، ولا يُحمّل أسعار الشراء إطلاقًا.

    await using var db = await _dbFactory.CreateDbContextAsync();
    var rawData = await db.Quotations.AsNoTracking()
        .Where(x => x.QuotationId == quotationId)
        .Select(x => new
        {
            QuotationId = (int?)x.QuotationId,
            QuotationDate = (DateTime?)x.QuotationDate,
            x.ValidUntil,
            PartyId = (int?)x.PartyId,
            x.WarehouseId,
            x.EmpId,
            x.OpportunityId,
            x.PricingType,
            TotalAmount = (decimal?)x.TotalAmount,
            x.DiscountAmount,
            x.GrandTotal,
            x.InvoiceId,
            x.Notes,
            x.Status,
            x.CreatedBy,
            CreatedAt = (DateTime?)x.CreatedAt
        })
        .FirstOrDefaultAsync();

    if (rawData == null) return null;

    var qid = rawData.QuotationId ?? 0;
    var pid = rawData.PartyId ?? 0;
    var qdate = rawData.QuotationDate ?? DateTime.Today;
    var total = rawData.TotalAmount ?? 0m;

    var party = await db.Parties.AsNoTracking()
        .Where(p => p.PartyId == pid)
        .Select(p => new { p.PartyName, p.Phone })
        .FirstOrDefaultAsync();

        var detailRows = await db.QuotationDetails.AsNoTracking()
        .Where(d => d.QuotationId == qid)
        .Select(d => new
        {
            DId = (int?)d.QuotationDetailId,
            PrId = (int?)d.ProductId,
            Qty = (decimal?)d.Quantity,
            Price = (decimal?)d.UnitPrice,
            d.Notes,
            d.PricingTier,
            d.SelectedAlternativeId
        })
        .ToListAsync();

    var productIds = detailRows.Where(d => d.PrId.HasValue)
        .Select(d => d.PrId!.Value).Distinct().ToList();
    var selectedAlternativeIds = detailRows.Where(d => d.SelectedAlternativeId.HasValue)
        .Select(d => d.SelectedAlternativeId!.Value).Distinct().ToList();

    var productsDict = new Dictionary<int, (string? Name, string? Desc, decimal? SaleC, decimal? SaleP, decimal? SaleE, decimal? PurchC, decimal? PurchP, decimal? PurchE, int? Period)>();
    if (productIds.Any())
    {
        var prods = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId))
            .Select(p => new {
                p.ProductId,
                p.ProductName,
                p.ProductDescription,
                p.SuggestedSalePriceCClass,
                p.SuggestedSalePrice,
                p.SuggestedSalePriceElite,
                p.Period })
            .ToListAsync();
        foreach (var p in prods)
            productsDict[p.ProductId] = (p.ProductName, p.ProductDescription, p.SuggestedSalePriceCClass, p.SuggestedSalePrice, p.SuggestedSalePriceElite, null, null, null, p.Period);
    }

    var alternativesDict = new Dictionary<int, ProductFactoryAlternative>();
    if (selectedAlternativeIds.Any())
    {
        alternativesDict = await db.ProductFactoryAlternatives.AsNoTracking()
            .Where(a => selectedAlternativeIds.Contains(a.AlternativeId))
            .ToDictionaryAsync(a => a.AlternativeId);
    }

    var items = detailRows.Select(d =>
    {
        productsDict.TryGetValue(d.PrId ?? 0, out var p);
        alternativesDict.TryGetValue(d.SelectedAlternativeId ?? 0, out var alt);
        return new QuotationItemDto
        {
            QuotationDetailId = d.DId ?? 0,
            ProductId = d.PrId ?? 0,
            ProductName = p.Name,
            ProductDescription = alt?.SpecificationSummary ?? p.Desc,
            Quantity = d.Qty ?? 0,
            UnitPrice = d.Price ?? 0,
            Notes = StripTierTag(d.Notes),
            SelectedAlternativeId = d.SelectedAlternativeId,
            SelectedAlternativeName = alt?.AlternativeName,
            SelectedAlternativeSummary = alt?.SpecificationSummary,
            PricingTier = NormalizePricingTier(d.PricingTier, d.Notes),
            SalePriceCClass = p.SaleC,
            SalePricePremium = p.SaleP,
            SalePriceElite = p.SaleE,
            PurchasePriceCClass = p.PurchC,
            PurchasePricePremium = p.PurchP,
            PurchasePriceElite = p.PurchE,
            Period = alt?.Period ?? p.Period,
            AlternativeSalePriceCClass = alt?.SuggestedSalePriceCClass,
            AlternativeSalePricePremium = alt?.SuggestedSalePricePremium,
            AlternativeSalePriceElite = alt?.SuggestedSalePriceElite,
            AlternativePurchasePriceCClass = null,
            AlternativePurchasePricePremium = null,
            AlternativePurchasePriceElite = null,
            AlternativePeriod = alt?.Period
        };
    }).ToList();

    decimal? discountPct = null;
    if (rawData.DiscountAmount.HasValue && rawData.DiscountAmount.Value > 0 && total > 0)
        discountPct = Math.Round((rawData.DiscountAmount.Value / total) * 100, 2);

    return new QuotationFormDto
    {
        QuotationId = qid,
        ReferenceNumber = $"QT-{qdate.Year}-{qid:D5}",
        QuotationDate = qdate,
        ValidUntil = rawData.ValidUntil,
        PartyId = pid,
        PartyName = party?.PartyName,
        PartyPhone = party?.Phone,
        WarehouseId = rawData.WarehouseId,
        OpportunityId = rawData.OpportunityId,
        EmpId = rawData.EmpId,
        PricingType = ResolveQuotationPricingType(items.Select(i => i.PricingTier), rawData.PricingType),
        TotalAmount = total,
        DiscountAmount = rawData.DiscountAmount,
        DiscountPercentage = discountPct,
        NetTotalAmount = total - (rawData.DiscountAmount ?? 0),
        GrandTotal = rawData.GrandTotal ?? total,
        Notes = rawData.Notes,
        Status = string.IsNullOrWhiteSpace(rawData.Status) ? QuotationStatuses.Draft : rawData.Status,
        InvoiceId = rawData.InvoiceId,
        CreatedBy = rawData.CreatedBy,
        CreatedAt = rawData.CreatedAt ?? DateTime.Today,
        Items = items
    };
}

    // ============================================================
    //  Helpers
    // ============================================================
    private async Task SendQuotationNotificationAsync(Quotation quotation, string actor, string action)
    {
        try
        {
            var partyName = await _db.Parties.AsNoTracking()
                .Where(p => p.PartyId == quotation.PartyId)
                .Select(p => p.PartyName).FirstOrDefaultAsync() ?? "غير محدد";

            var title = "📋 إشعار عرض سعر";
            var message = $"{action} - QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5} " +
                          $"للعميل {partyName} بقيمة {quotation.GrandTotal:N2} ج بواسطة {actor}";

            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, actor,
                "quotations", "Quotations", quotation.QuotationId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.SalesManager, actor,
                "quotations", "Quotations", quotation.QuotationId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.AccountManager, actor,
                "quotations", "Quotations", quotation.QuotationId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send notification for quotation {Id}", quotation.QuotationId);
        }
    }

    public async Task<(bool Success, string Message)> SendDiscountRequestAsync(
        QuotationDiscountRequestDto dto, string currentUserName)
    {
        try
        {
            if (dto.PartyId is null or 0)
                return (false, "يرجى اختيار العميل أولاً قبل إرسال طلب الخصم.");

            var requestedAmount = dto.RequestedDiscountAmount ?? 0m;
            var requestedPercentage = dto.RequestedDiscountPercentage ?? 0m;

            if (requestedAmount <= 0m && requestedPercentage <= 0m)
                return (false, "يرجى تحديد قيمة أو نسبة الخصم المطلوبة.");

            if (dto.TotalAmount > 0m && requestedAmount > dto.TotalAmount)
                return (false, "قيمة الخصم المطلوبة لا يمكن أن تتجاوز إجمالي عرض السعر.");

            var reference = !string.IsNullOrWhiteSpace(dto.ReferenceNumber)
                ? dto.ReferenceNumber
                : (dto.QuotationId.HasValue && dto.QuotationId.Value > 0
                    ? $"QT-{DateTime.Now.Year}-{dto.QuotationId.Value:D5}"
                    : "مسودة جديدة");

            var partyName = dto.PartyName;
            if (string.IsNullOrWhiteSpace(partyName) && dto.PartyId.HasValue)
            {
                partyName = await _db.Parties.AsNoTracking()
                    .Where(p => p.PartyId == dto.PartyId.Value)
                    .Select(p => p.PartyName)
                    .FirstOrDefaultAsync();
            }

            var title = "💸 طلب خصم على عرض سعر";
            var message =
                $"طلب خصم من البائع {currentUserName}\n" +
                $"مرجع العرض: {reference}\n" +
                $"العميل: {partyName ?? "غير محدد"}\n" +
                $"الموظف: {dto.EmpName ?? "غير محدد"}\n" +
                $"إجمالي الأصناف: {dto.TotalAmount:N2} ج\n" +
                $"الإجمالي الحالي: {dto.GrandTotal:N2} ج\n" +
                $"الخصم الحالي: {dto.CurrentDiscountAmount:N2} ج ({dto.CurrentDiscountPercentage:N2}%)\n" +
                $"الخصم المطلوب: {requestedAmount:N2} ج ({requestedPercentage:N2}%)\n" +
                $"السبب: {dto.Reason ?? "بدون سبب"}";

            await _notify.NotifyRoleAsync(title, message, SystemRoles.SalesManager, currentUserName,
                "quotations", dto.QuotationId.HasValue && dto.QuotationId.Value > 0 ? "Quotations" : null, dto.QuotationId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.AccountManager, currentUserName,
                "quotations", dto.QuotationId.HasValue && dto.QuotationId.Value > 0 ? "Quotations" : null, dto.QuotationId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, currentUserName,
                "quotations", dto.QuotationId.HasValue && dto.QuotationId.Value > 0 ? "Quotations" : null, dto.QuotationId);

            return (true, "تم إرسال طلب الخصم للمراجعة بنجاح.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send discount request notification.");
            return (false, "تعذّر إرسال طلب الخصم.");
        }
    }

    private bool IsDiscountApprover()
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.IsInRole(SystemRoles.Admin)
            || user.IsInRole(SystemRoles.AccountManager)
            || user.IsInRole(SystemRoles.SalesManager);
    }

    private async Task NotifyDiscountUpdatedToSellerAsync(
        Quotation quotation,
        string? partyName,
        decimal oldDiscountAmount,
        decimal newDiscountAmount,
        decimal oldTotalAmount,
        decimal newTotalAmount,
        string actor)
    {
        try
        {
            var customerName = !string.IsNullOrWhiteSpace(partyName)
                ? partyName
                : await _db.Parties.AsNoTracking()
                    .Where(p => p.PartyId == quotation.PartyId)
                    .Select(p => p.PartyName)
                    .FirstOrDefaultAsync() ?? "غير محدد";

            var reference = quotation.ReferenceNumber ?? $"QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5}";
            var oldPercent = oldTotalAmount > 0 ? Math.Round((oldDiscountAmount / oldTotalAmount) * 100m, 2) : 0m;
            var newPercent = newTotalAmount > 0 ? Math.Round((newDiscountAmount / newTotalAmount) * 100m, 2) : 0m;

            var title = "✅ تم تعديل خصم عرض السعر";
            var message =
                $"تم تعديل خصم عرض السعر {reference}\n" +
                $"العميل: {customerName}\n" +
                $"بواسطة: {actor}\n" +
                $"الخصم السابق: {oldDiscountAmount:N2} ج ({oldPercent:N2}%)\n" +
                $"الخصم الجديد: {newDiscountAmount:N2} ج ({newPercent:N2}%)";

            await _notify.AddAsync(title, message, quotation.CreatedBy!, actor,
                "quotations", "Quotations", quotation.QuotationId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify quotation creator about discount update for {Id}", quotation.QuotationId);
        }
    }

    private async Task<(bool IsValid, string Message)> ValidateSelectedAlternativesAsync(IEnumerable<QuotationItemDto> items)
    {
        var selectedRows = items
            .Where(i => i.SelectedAlternativeId.HasValue)
            .Select(i => new { i.ProductId, AlternativeId = i.SelectedAlternativeId!.Value })
            .Distinct()
            .ToList();

        if (!selectedRows.Any())
            return (true, "");

        var alternativeIds = selectedRows.Select(x => x.AlternativeId).Distinct().ToList();
        var alternatives = await _db.ProductFactoryAlternatives.AsNoTracking()
            .Where(a => alternativeIds.Contains(a.AlternativeId))
            .Select(a => new { a.AlternativeId, a.ProductId, a.Status, a.IsPrimary, a.AlternativeName })
            .ToDictionaryAsync(a => a.AlternativeId);

        foreach (var row in selectedRows)
        {
            if (!alternatives.TryGetValue(row.AlternativeId, out var alternative))
                return (false, "يوجد بديل مختار غير موجود.");

            if (alternative.ProductId != row.ProductId)
                return (false, $"البديل '{alternative.AlternativeName}' لا يخص المنتج المختار.");

            if (alternative.Status != ProductFactoryAlternativeStatuses.Approved && !alternative.IsPrimary)
                return (false, $"البديل '{alternative.AlternativeName}' غير معتمد ولا يمكن استخدامه في عرض السعر.");
        }

        return (true, "");
    }

    private static (bool IsValid, string Message) ValidateQuotation(QuotationFormDto dto)
    {
        if (dto.PartyId is null or 0) return (false, "يرجى اختيار العميل.");
        if (dto.Items == null || !dto.Items.Any()) return (false, "يجب إضافة صنف واحد على الأقل.");
        if (dto.Items.Any(i => i.ProductId == 0)) return (false, "هناك صنف بدون منتج محدد.");
        if (dto.Items.Any(i => i.Quantity <= 0)) return (false, "يجب أن تكون الكمية أكبر من صفر.");
        if (dto.Items.Any(i => i.UnitPrice < 0)) return (false, "السعر لا يمكن أن يكون سالباً.");
        if (dto.QuotationDate == default) return (false, "تاريخ عرض السعر غير صحيح.");
        if (dto.ValidUntil.HasValue && dto.ValidUntil.Value.Date < dto.QuotationDate.Date)
            return (false, "تاريخ انتهاء الصلاحية يجب أن يكون بعد تاريخ العرض.");
        return (true, "");
    }

    private const decimal SalesManagerDiscountLimitPercent = 10m;

    private static decimal GetBaseSalePrice(QuotationItemDto item)
    {
        var tier = NormalizePricingTier(item.PricingTier, item.Notes);
        if (item.SelectedAlternativeId.HasValue)
        {
            return tier switch
            {
                var t when t == PricingTiers.CClass => item.AlternativeSalePriceCClass ?? 0m,
                var t when t == PricingTiers.Elite => item.AlternativeSalePriceElite ?? item.AlternativeSalePricePremium ?? 0m,
                _ => item.AlternativeSalePricePremium ?? 0m
            };
        }

        return tier switch
        {
            var t when t == PricingTiers.CClass => item.SalePriceCClass ?? 0m,
            var t when t == PricingTiers.Elite => item.SalePriceElite ?? item.SalePricePremium ?? 0m,
            _ => item.SalePricePremium ?? 0m
        };
    }

    /// <summary>
    /// بعد جلب أسعار البيع من قاعدة البيانات: البديل المختار لازم يكون له سعر بيع على الباقة، وإلا العرض يتباع بصفر.
    /// </summary>
    private static (bool IsValid, string Message) ValidateSelectedAlternativeSalePrices(IEnumerable<QuotationItemDto> items)
    {
        foreach (var item in items.Where(i => i.SelectedAlternativeId.HasValue))
        {
            if (GetBaseSalePrice(item) > 0m)
                continue;

            var product = string.IsNullOrWhiteSpace(item.ProductName) ? "المنتج" : item.ProductName.Trim();
            var alt = string.IsNullOrWhiteSpace(item.SelectedAlternativeName) ? "المختار" : item.SelectedAlternativeName.Trim();
            var hasAnotherTier = (item.AlternativeSalePriceCClass ?? 0m) > 0m
                || (item.AlternativeSalePricePremium ?? 0m) > 0m
                || (item.AlternativeSalePriceElite ?? 0m) > 0m;
            return hasAnotherTier
                ? (false, $"الباقة المختارة للبديل «{alt}» على «{product}» من غير سعر بيع. غيّر الباقة، أو سجّل سعرها من شاشة المنتج.")
                : (false, $"البديل «{alt}» للمنتج «{product}» من غير سعر بيع. سجّل سعر البيع من شاشة المنتج قبل استخدامه في عرض السعر.");
        }

        return (true, "");
    }

    private static decimal GetBaseTotal(QuotationFormDto dto)
    {
        return Math.Round(dto.Items.Sum(i => i.Quantity * GetBaseSalePrice(i)), 2);
    }

    private static decimal ResolveRequestedDiscountAmount(QuotationFormDto dto)
    {
        dto.TotalAmount = Math.Round(dto.Items.Sum(i => i.TotalAmount), 2);

        if (dto.DiscountAmount.HasValue && dto.DiscountAmount.Value > 0)
            return Math.Round(dto.DiscountAmount.Value / 100m, 0) * 100m;

        if (dto.DiscountPercentage.HasValue && dto.DiscountPercentage.Value > 0 && dto.TotalAmount > 0)
        {
            var rawAmount = dto.TotalAmount * (dto.DiscountPercentage.Value / 100m);
            return Math.Round(rawAmount / 100m, 0) * 100m;
        }

        return 0m;
    }

    private static decimal GetIncreaseDiscountCap(QuotationFormDto dto)
    {
        return Math.Max(0, Math.Round(dto.TotalAmount - GetBaseTotal(dto), 2));
    }

    private decimal GetSalesManagerDiscountCap(QuotationFormDto dto)
    {
        return Math.Round(GetBaseTotal(dto) * (SalesManagerDiscountLimitPercent / 100m), 2);
    }

    private decimal GetRoleBaseDiscountCap(QuotationFormDto dto)
    {
        if (CurrentUser?.IsInRole(SystemRoles.Admin) == true || CurrentUser?.IsInRole(SystemRoles.AccountManager) == true)
            return GetBaseTotal(dto);

        if (CurrentUser?.IsInRole(SystemRoles.SalesManager) == true)
            return GetSalesManagerDiscountCap(dto);

        return 0m;
    }

    // ⭐ (دفعة 2 — 2-4) سقف «الخصم المحفوظ» عند التعديل: يُحسب كنسبة فعّالة من
    //    الإجمالي الجديد — (الخصم القائم ÷ الإجمالي قبل الخصم عند الاعتماد) ×
    //    الإجمالي الجديد قبل الخصم — لا كمبلغ مطلق قديم. بهذا يستحيل أن يحتفظ
    //    محرِّر بلا صلاحية بنسبة خصم أعلى من التي اعتُمدت له أصلًا عند تصغير
    //    البنود. إجمالي قديم صفر/غائب ⇒ لا خصم محفوظ.
    private static decimal GetPreservedDiscountCap(
        decimal existingDiscountAmount, decimal existingTotalAmount, decimal newTotalAmount)
    {
        if (existingDiscountAmount <= 0 || existingTotalAmount <= 0 || newTotalAmount <= 0)
            return 0m;

        var preserved = Math.Round(
            (existingDiscountAmount / existingTotalAmount) * newTotalAmount, 2);
        return Math.Min(preserved, newTotalAmount);
    }

    private (bool IsValid, string Message) ValidateDiscountPermission(QuotationFormDto dto, decimal existingDiscountAmount = 0m, decimal existingTotalAmount = 0m)
    {
        var requestedDiscount = ResolveRequestedDiscountAmount(dto);
        if (requestedDiscount <= 0)
            return (true, "");

        if (requestedDiscount > dto.TotalAmount)
            return (false, $"لا يمكن أن يتجاوز الخصم إجمالي عرض السعر الحالي ({dto.TotalAmount:N2} ج).");

        var increaseCap = GetIncreaseDiscountCap(dto);
        var preservedDiscount = GetPreservedDiscountCap(existingDiscountAmount, existingTotalAmount, dto.TotalAmount);

        if (requestedDiscount <= increaseCap || requestedDiscount <= preservedDiscount)
            return (true, "");

        if (CurrentUser?.IsInRole(SystemRoles.Admin) == true || CurrentUser?.IsInRole(SystemRoles.AccountManager) == true)
            return (true, "");

        var salesManagerTotalCap = Math.Min(dto.TotalAmount, increaseCap + GetSalesManagerDiscountCap(dto));

        if (CurrentUser?.IsInRole(SystemRoles.SalesManager) == true)
        {
            var allowed = Math.Max(preservedDiscount, salesManagerTotalCap);
            return requestedDiscount > allowed
                ? (false, $"هذا الخصم من صلاحية مدير الحسابات أو الأدمن. حد مدير المبيعات = الزيادة الحالية + {SalesManagerDiscountLimitPercent:N0}% من السعر الأساسي، بإجمالي {salesManagerTotalCap:N2} ج.")
                : (true, "");
        }

        return requestedDiscount <= salesManagerTotalCap
            ? (false, $"هذا الخصم من صلاحية مدير المبيعات. البائع يخصم فقط من الزيادة الحالية ({increaseCap:N2} ج)، وحد مدير المبيعات الإجمالي هو {salesManagerTotalCap:N2} ج.")
            : (false, "هذا الخصم من صلاحية مدير الحسابات أو الأدمن.");
    }

    // ⭐ (دفعة 2 — 2-5) آلية خصم واحدة: لا قصّ صامت عند سقف الدور هنا بعد الآن.
    //    ValidateDiscountPermission هو السلطة الوحيدة ويرفض برسالة واضحة قبل
    //    الحفظ؛ وهذه الدالة تحسب فقط ما تم التحقق منه. قاعدة العمل الوحيدة
    //    المتبقية هنا هي تقريب مبلغ الخصم لأقرب 100 ج — وهي نفس الصيغة التي
    //    يقارن بها التحقق (ResolveRequestedDiscountAmount) حرفيًا، فلا يمكن
    //    أن ينحرف المحسوب عن المتحقق منه بعد اليوم.
    private void CalculateTotals(QuotationFormDto dto)
    {
        dto.TotalAmount = Math.Round(dto.Items.Sum(i => i.TotalAmount), 2);

        if (dto.DiscountAmount.HasValue && dto.DiscountAmount.Value > 0)
        {
            dto.DiscountAmount = Math.Round(dto.DiscountAmount.Value / 100m, 0) * 100m;
            dto.DiscountPercentage = dto.TotalAmount > 0
                ? Math.Round((dto.DiscountAmount.Value / dto.TotalAmount) * 100, 2)
                : 0;
        }
        else if (dto.DiscountPercentage.HasValue && dto.DiscountPercentage.Value > 0)
        {
            var rawAmount = dto.TotalAmount * (dto.DiscountPercentage.Value / 100m);
            dto.DiscountAmount = Math.Round(rawAmount / 100m, 0) * 100m;
            dto.DiscountPercentage = dto.TotalAmount > 0
                ? Math.Round((dto.DiscountAmount.Value / dto.TotalAmount) * 100, 2)
                : 0;
        }
        else
        {
            dto.DiscountAmount = 0;
            dto.DiscountPercentage = 0;
        }

        dto.NetTotalAmount = dto.TotalAmount - (dto.DiscountAmount ?? 0);
        dto.GrandTotal = dto.NetTotalAmount ?? 0;
    }

    // ⭐ (دفعة 2 — 2-5) إعادة جلب أسعار البيع الأساسية من قاعدة البيانات قبل
    //    حساب سقف الخصم: أسعار باقات المنتج إلى SalePrice* وأسعار باقات البديل
    //    المختار إلى AlternativeSalePrice* — بنفس دلالات الحقول الحالية تمامًا —
    //    بدل الثقة بالأسعار المحمولة في الـ DTO. منتج/بديل غير موجود في القاعدة
    //    تُترك قيمه كما هي (تكشفه تحققات الحفظ الأخرى).
    /// <summary>
    /// التسعير التجاري: Admin/AccountManager فقط. يعيد الخادم حساب سعر البيع
    /// من تكلفة الباقة المختارة في قاعدة البيانات: التكلفة + التكلفة × النسبة،
    /// مع تقريب عرض السعر لأقرب 100. لا يثق بأي تكلفة أو سعر قادم من الشاشة.
    /// </summary>
    private async Task<(bool IsValid, string Message)> ApplyCommercialPricingAsync(QuotationFormDto dto)
    {
        if (!dto.CommercialPricingPercent.HasValue)
            return (true, "");

        var user = CurrentUser;
        if (user?.IsInRole(SystemRoles.Admin) != true
            && user?.IsInRole(SystemRoles.AccountManager) != true)
            return (false, "التسعير التجاري من صلاحية مدير الحسابات أو الأدمن فقط.");

        var percent = dto.CommercialPricingPercent.Value;
        if (percent < 0m || percent > 1000m)
            return (false, "نسبة التسعير التجاري غير صحيحة.");

        if (!await CommercialPricingColumnExistsAsync())
            return (false, "التسعير التجاري غير متاح حاليًا. تواصل مع مدير النظام.");

        var productIds = dto.Items.Select(i => i.ProductId).Distinct().ToList();
        var alternativeIds = dto.Items.Where(i => i.SelectedAlternativeId.HasValue)
            .Select(i => i.SelectedAlternativeId!.Value).Distinct().ToList();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var productCosts = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId))
            .Select(p => new { p.ProductId, p.PurchasePriceCClass, p.PurchasePrice, p.PurchasePriceElite })
            .ToDictionaryAsync(p => p.ProductId);
        var alternativeCosts = alternativeIds.Any()
            ? await db.ProductFactoryAlternatives.AsNoTracking()
                .Where(a => alternativeIds.Contains(a.AlternativeId))
                .Select(a => new { a.AlternativeId, a.PurchasePriceCClass, a.PurchasePricePremium, a.PurchasePriceElite })
                .ToDictionaryAsync(a => a.AlternativeId)
            : new();

        foreach (var item in dto.Items)
        {
            var tier = NormalizePricingTier(item.PricingTier, item.Notes);
            decimal? cost;
            if (item.SelectedAlternativeId.HasValue
                && alternativeCosts.TryGetValue(item.SelectedAlternativeId.Value, out var alt))
            {
                cost = tier switch
                {
                    var t when t == PricingTiers.CClass => alt.PurchasePriceCClass,
                    var t when t == PricingTiers.Elite => alt.PurchasePriceElite ?? alt.PurchasePricePremium,
                    _ => alt.PurchasePricePremium
                };
            }
            else if (productCosts.TryGetValue(item.ProductId, out var prod))
            {
                cost = tier switch
                {
                    var t when t == PricingTiers.CClass => prod.PurchasePriceCClass,
                    var t when t == PricingTiers.Elite => prod.PurchasePriceElite ?? prod.PurchasePrice,
                    _ => prod.PurchasePrice
                };
            }
            else
            {
                cost = null;
            }

            if (!cost.HasValue || cost.Value <= 0m)
            {
                var name = string.IsNullOrWhiteSpace(item.ProductName) ? "أحد المنتجات" : item.ProductName.Trim();
                return (false, $"لا توجد تكلفة مسجلة لباقة «{name}» المختارة، فلا يمكن تطبيق التسعير التجاري عليه.");
            }

            var rawPrice = cost.Value + (cost.Value * percent / 100m);
            item.UnitPrice = Math.Round(rawPrice / 100m, 0, MidpointRounding.AwayFromZero) * 100m;
        }

        return (true, "");
    }

    // ============================================================
    //  نسبة التسعير التجاري — تُحفظ على عرض السعر فقط (Quotations)
    //  ولا تُكتب أبدًا في جدول المنتجات أو نسب ربحه. العمود يُضاف
    //  بسكربت Database/QuotationCommercialPricing20261226.sql،
    //  والقراءة/الكتابة هنا محروسة بوجوده حتى لا تنكسر الشاشة قبله.
    // ============================================================
    private async Task<bool> CommercialPricingColumnExistsAsync()
    {
        var value = await CommercialScalarAsync<int>(
            "SELECT CASE WHEN COL_LENGTH('dbo.Quotations', 'CommercialPricingPercent') IS NULL THEN 0 ELSE 1 END");
        return value == 1;
    }

    private async Task<decimal?> ReadCommercialPricingPercentAsync(int quotationId)
    {
        if (!await CommercialPricingColumnExistsAsync()) return null;
        return await CommercialScalarAsync<decimal?>(
            "SELECT CommercialPricingPercent FROM dbo.Quotations WHERE QuotationID = @id",
            ("@id", quotationId));
    }

    private async Task PersistCommercialPricingPercentAsync(int quotationId, decimal? percent)
    {
        if (!await CommercialPricingColumnExistsAsync()) return;
        await CommercialExecAsync(
            "UPDATE dbo.Quotations SET CommercialPricingPercent = @percent WHERE QuotationID = @id",
            ("@percent", (object?)percent ?? DBNull.Value), ("@id", quotationId));
    }

    private async Task<T?> CommercialScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        var connection = _db.Database.GetDbConnection();
        var wasClosed = connection.State != ConnectionState.Open;
        if (wasClosed) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            foreach (var parameter in parameters) AddCommercialParameter(cmd, parameter.Name, parameter.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value) return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        }
        finally
        {
            if (wasClosed) await connection.CloseAsync();
        }
    }

    private async Task CommercialExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        var connection = _db.Database.GetDbConnection();
        var wasClosed = connection.State != ConnectionState.Open;
        if (wasClosed) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            foreach (var parameter in parameters) AddCommercialParameter(cmd, parameter.Name, parameter.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            if (wasClosed) await connection.CloseAsync();
        }
    }

    private static void AddCommercialParameter(DbCommand cmd, string name, object value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(parameter);
    }

    private async Task RefreshBasePricesFromDbAsync(QuotationFormDto dto)
    {
        var productIds = dto.Items.Select(i => i.ProductId).Distinct().ToList();
        var alternativeIds = dto.Items.Where(i => i.SelectedAlternativeId.HasValue)
            .Select(i => i.SelectedAlternativeId!.Value).Distinct().ToList();
        if (!productIds.Any() && !alternativeIds.Any()) return;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var productPrices = new Dictionary<int, (decimal? CClass, decimal? Premium, decimal? Elite)>();
        if (productIds.Any())
        {
            var rows = await db.Products.AsNoTracking()
                .Where(p => productIds.Contains(p.ProductId))
                .Select(p => new
                {
                    p.ProductId,
                    p.SuggestedSalePriceCClass,
                    p.SuggestedSalePrice,
                    p.SuggestedSalePriceElite
                })
                .ToListAsync();
            foreach (var r in rows)
                productPrices[r.ProductId] = (r.SuggestedSalePriceCClass, r.SuggestedSalePrice, r.SuggestedSalePriceElite);
        }

        var alternativePrices = new Dictionary<int, (decimal? CClass, decimal? Premium, decimal? Elite)>();
        if (alternativeIds.Any())
        {
            var rows = await db.ProductFactoryAlternatives.AsNoTracking()
                .Where(a => alternativeIds.Contains(a.AlternativeId))
                .Select(a => new
                {
                    a.AlternativeId,
                    a.SuggestedSalePriceCClass,
                    a.SuggestedSalePricePremium,
                    a.SuggestedSalePriceElite
                })
                .ToListAsync();
            foreach (var r in rows)
                alternativePrices[r.AlternativeId] = (r.SuggestedSalePriceCClass, r.SuggestedSalePricePremium, r.SuggestedSalePriceElite);
        }

        foreach (var item in dto.Items)
        {
            if (productPrices.TryGetValue(item.ProductId, out var prod))
            {
                item.SalePriceCClass = prod.CClass;
                item.SalePricePremium = prod.Premium;
                item.SalePriceElite = prod.Elite;
            }

            if (item.SelectedAlternativeId.HasValue
                && alternativePrices.TryGetValue(item.SelectedAlternativeId.Value, out var alt))
            {
                item.AlternativeSalePriceCClass = alt.CClass;
                item.AlternativeSalePricePremium = alt.Premium;
                item.AlternativeSalePriceElite = alt.Elite;
            }
        }
    }

    private static string NormalizePricingTier(string? tier, string? notes = null)
    {
        if (string.Equals(tier, PricingTiers.CClass, StringComparison.OrdinalIgnoreCase))
            return PricingTiers.CClass;

        if (string.Equals(tier, PricingTiers.Elite, StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Elite;

        if (string.Equals(tier, PricingTiers.Premium, StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Premium;

        return ExtractTier(notes);
    }

    private static string ResolveQuotationPricingType(IEnumerable<string?> tiers, string? fallback = null)
    {
        var normalized = tiers
            .Select(t => NormalizePricingTier(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalized.Count == 0)
        {
            if (string.Equals(fallback, QuotationPricingModes.Mixed, StringComparison.OrdinalIgnoreCase))
                return QuotationPricingModes.Mixed;

            return NormalizePricingTier(fallback);
        }

        return normalized.Count == 1
            ? normalized[0]
            : QuotationPricingModes.Mixed;
    }

    private static string BuildDetailNotes(string? tier, string? userNotes)
    {
        var safeTier = NormalizePricingTier(tier, userNotes);
        return string.IsNullOrWhiteSpace(userNotes)
            ? $"[{safeTier}]"
            : $"[{safeTier}] {userNotes.Trim()}";
    }

    private static string ExtractTier(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return PricingTiers.Premium;
        if (notes.StartsWith($"[{PricingTiers.CClass}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.CClass;
        if (notes.StartsWith($"[{PricingTiers.Elite}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Elite;
        return PricingTiers.Premium;
    }

    private static string? StripTierTag(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return null;
        var idx = notes.IndexOf(']');
        if (notes.StartsWith("[") && idx > 0)
        {
            var rest = notes.Substring(idx + 1).Trim();
            return string.IsNullOrEmpty(rest) ? null : rest;
        }
        return notes;
    }

    private static string? GetStringProperty(object obj, string propertyName)
    {
        var prop = obj.GetType().GetProperty(propertyName);
        return prop?.GetValue(obj)?.ToString();
    }
    /// <summary>تسجيل سبب رفض العميل</summary>
    // ⭐ (دفعة 2 — 2-8) المسار الموحّد الآن هو ChangeStatusAsync(rejectionReason)
    //    الذي يحفظ السبب ذرّيًا مع تغيير الحالة، وقد هُجّر مستدعيه الوحيد
    //    (نقطة رد التوكن العامة) إليه. تبقى هذه الدالة للتوافق فقط، مُحصّنة:
    //    لا تقبل سببًا إلا لعرض حالته «مرفوض» فعلًا (فلا يمكن حقن سبب في عرض
    //    لم يُرفض)، وتُسجَّل في التدقيق.
public async Task<bool> SaveRejectionReasonAsync(int quotationId, string reason)
{
    try
    {
        var quotation = await _db.Quotations
            .FirstOrDefaultAsync(q => q.QuotationId == quotationId);

        if (quotation == null) return false;

        var status = string.IsNullOrWhiteSpace(quotation.Status)
            ? QuotationStatuses.Draft : quotation.Status;
        if (status != QuotationStatuses.Rejected) return false;

        quotation.RejectionReason = reason;
        await _db.SaveChangesAsync();

        await _audit.LogAsync<object>("Quotations", "SaveRejectionReason",
            quotationId.ToString(), null,
            new { RejectionReason = reason },
            CurrentUser?.Identity?.Name ?? "Public");
        
        _logger.LogInformation(
            "Rejection reason saved for quotation {Id}: {Reason}", 
            quotationId, reason);
        
        return true;
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Failed to save rejection reason for {Id}", quotationId);
        return false;
    }
}
/// <summary>جلب تفاصيل الرفض</summary>
public async Task<(string? Reason, DateTime? RejectedAt, string? RejectedBy)> 
    GetRejectionDetailsAsync(int quotationId)
{
    var result = await _db.Quotations
        .AsNoTracking()
        .Where(q => q.QuotationId == quotationId)
        .Select(q => new
        {
            q.RejectionReason,
            q.RejectedAt,
            q.RejectedBy
        })
        .FirstOrDefaultAsync();

    string? rejectedByDisplay = null;
    if (!string.IsNullOrWhiteSpace(result?.RejectedBy))
        rejectedByDisplay = await ResolveQuotationActorDisplayNameAsync(result.RejectedBy!);
    
    return (result?.RejectionReason, result?.RejectedAt, rejectedByDisplay ?? result?.RejectedBy);
}

public async Task<(DateTime? AcceptedAt, string? AcceptedBy)> GetAcceptanceDetailsAsync(int quotationId)
{
    var result = await _db.Quotations
        .AsNoTracking()
        .Where(q => q.QuotationId == quotationId)
        .Select(q => new
        {
            q.AcceptedAt,
            q.AcceptedBy
        })
        .FirstOrDefaultAsync();

    string? acceptedByDisplay = null;
    if (!string.IsNullOrWhiteSpace(result?.AcceptedBy))
        acceptedByDisplay = await ResolveQuotationActorDisplayNameAsync(result.AcceptedBy!);

    return (result?.AcceptedAt, acceptedByDisplay ?? result?.AcceptedBy);
}

private async Task<string?> ResolveQuotationActorDisplayNameAsync(string userName)
{
    var userInfo = await (from u in _db.Users.AsNoTracking()
                          join e in _db.Employees.AsNoTracking() on u.EmployeeId equals e.EmployeeId into ee
                          from e in ee.DefaultIfEmpty()
                          where u.Username == userName
                          select new
                          {
                              EmployeeName = e != null ? e.FullName : null,
                              UserFullName = u.FullName,
                              u.Username
                          })
        .FirstOrDefaultAsync();

    if (!string.IsNullOrWhiteSpace(userInfo?.EmployeeName))
        return userInfo!.EmployeeName;

    if (!string.IsNullOrWhiteSpace(userInfo?.UserFullName))
        return userInfo!.UserFullName;

    return userInfo?.Username ?? userName;
}

    // ============================================================
    //  ⭐ حفظ تعديلات التكلفة بواسطة دور المصنع (وضع قناع الأسعار)
    //  يكتب أسعار الشراء على مستوى المنتج/البديل المصنعي + سجل PriceHistory
    // ============================================================
    public async Task<(bool Success, string Message, List<string> ChangedProducts)> SaveQuotationItemCostsAsync(
        int quotationId, List<QuotationItemCostUpdateDto> updates, string currentUserName)
    {
        if (!CanEditQuotationCost())
            return (false, "تعديل التكاليف من صلاحية دور المصنع فقط.", new List<string>());
        if (updates == null || updates.Count == 0)
            return (false, "لا توجد تعديلات تكلفة للحفظ.", new List<string>());

        try
        {
            var details = await _db.QuotationDetails
                .Where(d => d.QuotationId == quotationId).ToListAsync();
            if (details.Count == 0)
                return (false, "عرض السعر غير موجود أو لا يحتوي أصناف.", new List<string>());

            var detailIds = details.Select(d => d.QuotationDetailId).ToHashSet();
            foreach (var u in updates)
            {
                if (!detailIds.Contains(u.QuotationDetailId))
                    return (false, "أحد الأصناف المرسلة لا ينتمي لهذا عرض السعر.", new List<string>());
                if (u.UnitCost <= 0)
                    return (false, "التكلفة يجب أن تكون أكبر من صفر.", new List<string>());
            }

            // سياق مستقل حتى لا تبقى تعديلات معلقة على السياق الم scope
            await using var db = await _dbFactory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();
            try
            {
                var changed = new List<string>();

                foreach (var group in updates.GroupBy(u => u.QuotationDetailId))
                {
                    var detail = details.First(d => d.QuotationDetailId == group.Key);
                    var newCost = Math.Round(group.First().UnitCost, 2);

                    if (detail.SelectedAlternativeId.HasValue)
                    {
                        var alternative = await db.ProductFactoryAlternatives
                            .FirstOrDefaultAsync(a => a.AlternativeId == detail.SelectedAlternativeId.Value);
                        if (alternative == null)
                            return (false, "البديل المصنعي لأحد الأصناف غير موجود.", new List<string>());

                        var oldCost = GetAlternativeCostByTier(alternative, detail.PricingTier);
                        if (oldCost.HasValue && Math.Round(oldCost.Value, 2) == newCost)
                            continue;

                        SetAlternativeCostByTier(alternative, detail.PricingTier, newCost);
                        db.PriceHistories.Add(new PriceHistory
                        {
                            ProductId = alternative.ProductId,
                            PriceType = GetPriceTypeByTier(detail.PricingTier),
                            OldPrice = oldCost,
                            NewPrice = newCost,
                            ChangedBy = currentUserName,
                            ChangedAt = DateTime.Now,
                            ChangeReason = $"تكلفة بديل مصنعي من عرض السعر QT-{quotationId:D5}"
                        });

                        changed.Add($"{alternative.AlternativeName} = {newCost:N2} ج");
                    }
                    else
                    {
                        var product = await db.Products
                            .FirstOrDefaultAsync(p => p.ProductId == detail.ProductId);
                        if (product == null)
                            return (false, "أحد المنتجات غير موجود.", new List<string>());

                        var oldCost = GetProductCostByTier(product, detail.PricingTier);
                        if (oldCost.HasValue && Math.Round(oldCost.Value, 2) == newCost)
                            continue;

                        SetProductCostByTier(product, detail.PricingTier, newCost);
                        db.PriceHistories.Add(new PriceHistory
                        {
                            ProductId = product.ProductId,
                            PriceType = GetPriceTypeByTier(detail.PricingTier),
                            OldPrice = oldCost,
                            NewPrice = newCost,
                            ChangedBy = currentUserName,
                            ChangedAt = DateTime.Now,
                            ChangeReason = $"تكلفة من عرض السعر QT-{quotationId:D5}"
                        });

                        changed.Add($"{product.ProductName} = {newCost:N2} ج");
                    }
                }

                if (changed.Count == 0)
                {
                    await tx.RollbackAsync();
                    return (true, "التكاليف المرسلة مطابقة للحالية، لا يوجد تغيير.", new List<string>());
                }

                await db.SaveChangesAsync();
                await tx.CommitAsync();

                return (true, $"تم تحديث تكلفة {changed.Count} صنف: {string.Join("، ", changed)}", changed);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "SaveQuotationItemCostsAsync failed for quotation {Id}", quotationId);
                return (false, "حدث خطأ أثناء حفظ التكاليف، لم يتم حفظ أي تغيير.", new List<string>());
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SaveQuotationItemCostsAsync outer failure for quotation {Id}", quotationId);
            return (false, "حدث خطأ غير متوقع أثناء حفظ التكاليف.", new List<string>());
        }
    }

    // ============================================================
    //  ⭐ طلب تسعير: إشعار لدور المصنع بتحديث تكاليف عرض السعر
    // ============================================================
    public async Task<(bool Success, string Message)> SendPricingRequestAsync(
        int quotationId, string? note, string currentUserName)
    {
        if (IsRestrictedCostViewer())
            return (false, "طلب التسعير من صلاحية فريق المبيعات.");

        try
        {
            var quotation = await _db.Quotations.AsNoTracking()
                .FirstOrDefaultAsync(q => q.QuotationId == quotationId);

            if (quotation == null)
                return (false, "عرض السعر غير موجود.");

            if (quotation.InvoiceId != null)
                return (false, "لا يمكن طلب تسعير لعرض سعر تم تحويله لفاتورة.");

            var reference = $"QT-{quotation.QuotationDate.Year}-{quotation.QuotationId:D5}";
            var message = string.IsNullOrWhiteSpace(note)
                ? $"طلب تحديث تكاليف عرض السعر {reference} - برجاء فتح العرض وتحديث تكلفة الأصناف."
                : $"طلب تحديث تكاليف عرض السعر {reference}: {note}";

            var sent = 0;
            foreach (var role in new[] { SystemRoles.ProductionManager, "factory" })
            {
                try
                {
                    await _notify.NotifyRoleAsync(
                        "طلب تسعير",
                        message,
                        role,
                        currentUserName,
                        formName: "quotations",
                        relatedTable: "Quotations",
                        relatedId: quotation.QuotationId);
                    sent++;
                }
                catch (Exception notifyEx)
                {
                    _logger.LogWarning(notifyEx, "Failed to send pricing request notification to role {Role}", role);
                }
            }

            if (sent == 0)
                return (false, "تعذر إرسال إشعار طلب التسعير.");

            return (true, $"تم إرسال طلب التسعير لقسم المصنع بشأن عرض السعر {reference}.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SendPricingRequestAsync failed for quotation {Id}", quotationId);
            return (false, "تعذر إرسال طلب التسعير، حاول مرة أخرى.");
        }
    }

    private static string NormalizeTierKey(string? tier)
    {
        var value = (tier ?? "").Trim();
        if (value.Equals(PricingTiers.CClass, StringComparison.OrdinalIgnoreCase)) return PricingTiers.CClass;
        if (value.Equals(PricingTiers.Elite, StringComparison.OrdinalIgnoreCase)) return PricingTiers.Elite;
        return PricingTiers.Premium;
    }

    private static decimal? GetProductCostByTier(Product product, string? tier)
    {
        return NormalizeTierKey(tier) switch
        {
            PricingTiers.CClass => product.PurchasePriceCClass,
            PricingTiers.Elite => product.PurchasePriceElite ?? product.PurchasePrice,
            _ => product.PurchasePrice
        };
    }

    private static void SetProductCostByTier(Product product, string tier, decimal cost)
    {
        switch (NormalizeTierKey(tier))
        {
            case PricingTiers.CClass: product.PurchasePriceCClass = cost; break;
            case PricingTiers.Elite: product.PurchasePriceElite = cost; break;
            default: product.PurchasePrice = cost; break;
        }
    }

    private static decimal? GetAlternativeCostByTier(ProductFactoryAlternative alternative, string? tier)
    {
        return NormalizeTierKey(tier) switch
        {
            PricingTiers.CClass => alternative.PurchasePriceCClass,
            PricingTiers.Elite => alternative.PurchasePriceElite ?? alternative.PurchasePricePremium,
            _ => alternative.PurchasePricePremium
        };
    }

    private static void SetAlternativeCostByTier(ProductFactoryAlternative alternative, string tier, decimal cost)
    {
        switch (NormalizeTierKey(tier))
        {
            case PricingTiers.CClass: alternative.PurchasePriceCClass = cost; break;
            case PricingTiers.Elite: alternative.PurchasePriceElite = cost; break;
            default: alternative.PurchasePricePremium = cost; break;
        }
    }

    private static string GetPriceTypeByTier(string? tier)
    {
        return NormalizeTierKey(tier) switch
        {
            PricingTiers.CClass => "CClass",
            PricingTiers.Elite => "Elite",
            _ => "Premium"
        };
    }
}
