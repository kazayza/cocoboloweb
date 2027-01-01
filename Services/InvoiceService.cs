using COCOBOLOERPNEW.DTOs;
using System.Text.Json;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;
using static COCOBOLOERPNEW.Services.StringExtensions;

namespace COCOBOLOERPNEW.Services;

public class InvoiceService : IInvoiceService
{
    private readonly db24804Context _db;
    private readonly IDbContextFactory<db24804Context> _dbFactory;   // سياقات مستقلة لعمليات البحث السريعة (حماية من التزامن)
    private readonly IAuditService _audit;
    private readonly NotificationService _notify;
    private readonly IHttpContextAccessor _http;
    private readonly ISalesDeliveryStatusService _deliveryStatus;   // ملخصات أحداث التسليم الجزئي لقائمة الفواتير

    public InvoiceService(db24804Context db, IDbContextFactory<db24804Context> dbFactory,
        IAuditService audit, NotificationService notify, IHttpContextAccessor http,
        ISalesDeliveryStatusService deliveryStatus)
    {
        _db = db;
        _dbFactory = dbFactory;
        _audit = audit;
        _notify = notify;
        _http = http;
        _deliveryStatus = deliveryStatus;
    }

    // ============================================================
    //  قائمة الفواتير
    // ============================================================
    public async Task<PagedResult<InvoiceListDto>> GetInvoicesAsync(InvoiceFilterDto filter)
    {
        // ⭐ سكوب تاريخ الاطلاع — من Users.CrmAccessFromDate عبر الـ Claim (Admin معفي تلقائياً)
        var accessFrom = _http.GetCrmAccessFrom();

        // ⭐ حماية فواتير مديري الحسابات: لا تظهر إلا لـ Admin/AccountManager/Account
        var protectedCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_http.HttpContext?.User)
            ? new List<string>()
            : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(_db);

        var query = _db.Transactions
            .AsNoTracking()
            .Where(t => t.TransactionType == filter.TransactionType)
            .AsQueryable();

        if (accessFrom.HasValue)
            query = query.Where(t => t.TransactionDate >= accessFrom.Value);

        query = query.ExcludeProtectedSales(protectedCreators);

        // ⭐ مصدر وحيد للفلاتر — نفس الفلاتر تُطبَّق على الجدول والكروت الإحصائية معاً
        query = await ApplyInvoiceFiltersAsync(query, filter);

        var totalCount = await query.CountAsync();

        query = filter.SortBy switch
        {
            "GrandTotal" => filter.SortDescending
                ? query.OrderByDescending(t => t.GrandTotal)
                : query.OrderBy(t => t.GrandTotal),
            "PaidAmount" => filter.SortDescending
                ? query.OrderByDescending(t => t.PaidAmount)
                : query.OrderBy(t => t.PaidAmount),
            "ReferenceNumber" => filter.SortDescending
                ? query.OrderByDescending(t => t.ReferenceNumber)
                : query.OrderBy(t => t.ReferenceNumber),
            _ => filter.SortDescending
                ? query.OrderByDescending(t => t.TransactionDate).ThenByDescending(t => t.TransactionId)
                : query.OrderBy(t => t.TransactionDate).ThenBy(t => t.TransactionId)
        };

        var items = await query
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(t => new InvoiceListDto
            {
                TransactionId = t.TransactionId,
                ReferenceNumber = t.ReferenceNumber,
                TransactionDate = t.TransactionDate,
                PartyId = t.PartyId,
                PartyName = _db.Parties.Where(p => p.PartyId == t.PartyId)
                    .Select(p => p.PartyName).FirstOrDefault() ?? "",
                PartyPhone = _db.Parties.Where(p => p.PartyId == t.PartyId)
                    .Select(p => p.Phone).FirstOrDefault(),
                WarehouseId = t.WarehouseId,
                WarehouseName = _db.Warehouses.Where(w => w.WarehouseId == t.WarehouseId)
                    .Select(w => w.WarehouseName).FirstOrDefault(),
                                EmpId = t.EmpId,
                EmpName = t.TransactionType == TransactionTypes.Purchase
                    ? (t.EmpId == null ? null :
                        _db.Parties.Where(p => p.PartyId == t.EmpId)
                            .Select(p => p.PartyName).FirstOrDefault())
                    : (t.EmpId == null ? null :
                        _db.Employees.Where(e => e.EmployeeId == t.EmpId)
                            .Select(e => e.FullName).FirstOrDefault()),
                TotalAmount = t.TotalAmount,
                DiscountAmount = t.DiscountAmount,
                NetTotalAmount = t.NetTotalAmount,
                TotalChargesAmount = t.TotalChargesAmount,
                GrandTotal = t.GrandTotal,
                PaidAmount = t.PaidAmount,
                PaymentMethod = t.PaymentMethod,
                InvoiceStatus = t.InvoiceStatus,
                IsDelivered = t.IsDelivered,
                DueDate = t.DueDate,
                ItemsCount = _db.TransactionDetails.Count(d => d.TransactionId == t.TransactionId),
                CreatedBy = t.CreatedBy,
                CreatedAt = t.CreatedAt,
                EditReason = t.EditReason,
                EditBy = t.EditBy,
                EditAt = t.EditAt,
                EditReviewedBy = t.EditReviewedBy,
                EditReviewedAt = t.EditReviewedAt,
                EditReviewNotes = t.EditReviewNotes,
                EditStatus = t.EditStatus,
                EditRequestDate = t.EditRequestDate,
                EditDone = t.EditDone
            })
            .ToListAsync();

        // ⭐ التسليم الجزئي: ملخصات أحداث تسليم فواتير الصفحة دفعة واحدة (نفس
        // اشتقاق شاشة متابعة التسليمات) — الفاتورة الجزئية تحمل وسمها وكمياتها،
        // والمكتملة تبقى على إسقاط IsDelivered كما هي. تدهور آمن عند غياب الجداول.
        if (filter.TransactionType == TransactionTypes.Sale && items.Count > 0)
        {
            try
            {
                var progress = await _deliveryStatus.GetDeliveryProgressBatchAsync(
                    items.Select(i => i.TransactionId).ToList());
                foreach (var it in items)
                {
                    if (it.IsDelivered == true) continue;
                    if (progress.TryGetValue(it.TransactionId, out var p)
                        && p.EffectiveStatus == DeliveryEffectiveStatuses.Partial)
                    {
                        it.IsPartiallyDelivered = true;
                        it.DeliveredQty = p.TotalDeliveredQty;
                        it.InvoicedQty = p.TotalInvoicedQty;
                    }
                }
            }
            catch { /* جداول التسليم الجزئي غير مهيأة — القائمة تعمل بدون الوسم */ }
        }

        // ⭐ ربح فاتورة البيع — يُحسب فقط لـ Admin/AccountManager (بدون الرسوم: صافي الأصناف − التكلفة)
        // نفس منهجية عروض الأسعار: التكلفة = Σ(الكمية × سعر الشراء حسب tier الصنف)
        var canViewProfit = CanViewInvoiceProfit();
        if (canViewProfit && filter.TransactionType == TransactionTypes.Sale && items.Count > 0)
        {
            var txIds = items.Select(i => i.TransactionId).ToList();
            var costs = await ComputeSalesCostByTransactionAsync(txIds);
            foreach (var it in items)
            {
                if (!costs.TryGetValue(it.TransactionId, out var cost) || cost <= 0) continue;
                it.TotalCost = cost;
                var net = it.NetTotalAmount ?? it.TotalAmount;
                var gross = net - cost;
                it.GrossProfit = Math.Round(gross, 2);
                it.ProfitMarginPercentage = Math.Round(gross / cost * 100m, 2);
            }
        }

        return new PagedResult<InvoiceListDto>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    // ============================================================
    //  ⭐ ربح فاتورة البيع — Admin/AccountManager فقط
    //  التكلفة = Σ(الكمية × سعر الشراء حسب tier الصنف) — نفس منهجية عروض الأسعار
    //  الربح = صافي الأصناف بعد الخصم − التكلفة (بدون الرسوم الإضافية)
    // ============================================================
    private bool CanViewInvoiceProfit()
    {
        var user = _http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.IsInRole("Admin") || user.IsInRole(SystemRoles.Admin)
            || user.IsInRole("AccountManager") || user.IsInRole(SystemRoles.AccountManager);
    }

    private static string ExtractTierFromNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return PricingTiers.Premium;
        if (notes.StartsWith($"[{PricingTiers.CClass}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.CClass;
        if (notes.StartsWith($"[{PricingTiers.Elite}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Elite;
        return PricingTiers.Premium;
    }

    // ⭐ مصدر التكلفة = نفس منطق GetPurchasePriceByTier المستخدم في فاتورة الشراء المرآتية بالحرف:
    // صنف عليه بديل مصنعي → أسعار البديل (CClass/Elite→Premium) / عادي → أسعار المنتج
    private async Task<Dictionary<int, decimal>> ComputeSalesCostByTransactionAsync(List<int> transactionIds)
    {
        var rows = await (from d in _db.TransactionDetails.AsNoTracking()
                          join p in _db.Products.AsNoTracking() on d.ProductId equals p.ProductId
                          where transactionIds.Contains(d.TransactionId)
                          select new
                          {
                              d.TransactionId,
                              d.Quantity,
                              d.PricingTier,
                              d.Notes,
                              d.SelectedAlternativeId,
                              p.PurchasePrice,
                              p.PurchasePriceCClass,
                              p.PurchasePriceElite,
                              AltPurchasePriceCClass = d.SelectedAlternativeId != null
                                  ? _db.ProductFactoryAlternatives
                                      .Where(a => a.AlternativeId == d.SelectedAlternativeId)
                                      .Select(a => a.PurchasePriceCClass).FirstOrDefault()
                                  : (decimal?)null,
                              AltPurchasePricePremium = d.SelectedAlternativeId != null
                                  ? _db.ProductFactoryAlternatives
                                      .Where(a => a.AlternativeId == d.SelectedAlternativeId)
                                      .Select(a => a.PurchasePricePremium).FirstOrDefault()
                                  : (decimal?)null,
                              AltPurchasePriceElite = d.SelectedAlternativeId != null
                                  ? _db.ProductFactoryAlternatives
                                      .Where(a => a.AlternativeId == d.SelectedAlternativeId)
                                      .Select(a => a.PurchasePriceElite).FirstOrDefault()
                                  : (decimal?)null
                          }).ToListAsync();

        var result = new Dictionary<int, decimal>();
        foreach (var g in rows.GroupBy(r => r.TransactionId))
        {
            decimal sum = 0m;
            foreach (var r in g)
            {
                var tier = string.IsNullOrWhiteSpace(r.PricingTier)
                    ? ExtractTierFromNotes(r.Notes)
                    : r.PricingTier;

                // ⭐ نفس ترتيب GetPurchasePriceByTier: البديل المصنعي أولاً ثم المنتج
                decimal unitCost;
                if (r.SelectedAlternativeId.HasValue)
                {
                    unitCost = tier switch
                    {
                        var t when t == PricingTiers.CClass => r.AltPurchasePriceCClass ?? 0m,
                        var t when t == PricingTiers.Elite => r.AltPurchasePriceElite ?? r.AltPurchasePricePremium ?? 0m,
                        _ => r.AltPurchasePricePremium ?? 0m
                    };
                }
                else
                {
                    unitCost = tier switch
                    {
                        var t when t == PricingTiers.CClass => r.PurchasePriceCClass ?? 0m,
                        var t when t == PricingTiers.Elite => r.PurchasePriceElite ?? r.PurchasePrice ?? 0m,
                        _ => r.PurchasePrice ?? 0m
                    };
                }

                sum += Math.Round(r.Quantity * unitCost, 2);
            }
            result[g.Key] = sum;
        }
        return result;
    }

    // ⭐ قائمة فلتر الموظف — موظفو قسم «المبيعات» النشطون فقط (بدورهم في النظام أي شيء)
    // المعيار: Employee.Department == «المبيعات» (مطابقة تامة) + Employee.Status == «نشط»
    // وبينهم من لهم فواتير من النوع المطلوب (حتى لا يظهر موظف بلا فواتير في القايمة)
    public async Task<List<InvoiceEmployeeDto>> GetInvoiceEmployeesAsync(string transactionType)
    {
        var salesEmpIds = await _db.Employees.AsNoTracking()
            .Where(e => e.Department == EmployeeDepartments.Sales
                     && (e.Status == EmployeeStatuses.Active || e.Status == "Active"))
            .Select(e => e.EmployeeId)
            .ToListAsync();

        if (!salesEmpIds.Any())
            return new List<InvoiceEmployeeDto>();

        return await _db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == transactionType
                     && t.EmpId != null
                     && salesEmpIds.Contains(t.EmpId.Value))
            .Join(_db.Employees.AsNoTracking(),
                  t => t.EmpId!.Value,
                  e => e.EmployeeId,
                  (t, e) => new { e.EmployeeId, e.FullName })
            .Distinct()
            .OrderBy(x => x.FullName)
            .Select(x => new InvoiceEmployeeDto { EmployeeId = x.EmployeeId, FullName = x.FullName })
            .ToListAsync();
    }

    // ============================================================
    //  تفاصيل الفاتورة
    // ============================================================
    public async Task<InvoiceDetailsDto?> GetInvoiceDetailsAsync(int transactionId)
    {
        var form = await GetInvoiceForEditAsync(transactionId);
        if (form == null) return null;

        var grandTotal = form.GrandTotal;

        var payments = await (from p in _db.Payments.AsNoTracking()
                              where p.TransactionId == transactionId
                              orderby p.PaymentDate
                              select new PaymentHistoryDto
                              {
                                  PaymentId = p.PaymentId,
                                  PaymentDate = p.PaymentDate,
                                  Amount = p.Amount,
                                  PaymentMethod = p.PaymentMethod,
                                  Notes = p.Notes,
                                  CreatedBy = p.CreatedBy,
                                  CashBoxName = (from ct in _db.CashboxTransactions
                                                 join c in _db.CashBoxes on ct.CashBoxId equals c.CashBoxId
                                                 where ct.PaymentId == p.PaymentId
                                                 select c.CashBoxName).FirstOrDefault()
                              }).ToListAsync();

        // احسب نسبة كل دفعة
        foreach (var p in payments)
            p.Percentage = grandTotal == 0 ? 0 : Math.Round((p.Amount / grandTotal) * 100, 1);

        var detailsDto = new InvoiceDetailsDto { Invoice = form, Payments = payments };

        // ⭐ الربح في التفاصيل — نفس القيود: فواتير البيع + Admin/AccountManager فقط (بدون الرسوم)
        if (CanViewInvoiceProfit() && form.TransactionType == TransactionTypes.Sale)
        {
            var costs = await ComputeSalesCostByTransactionAsync(new List<int> { transactionId });
            if (costs.TryGetValue(transactionId, out var invCost) && invCost > 0)
            {
                detailsDto.TotalCost = invCost;
                var net = form.NetTotalAmount ?? form.TotalAmount;
                detailsDto.GrossProfit = Math.Round(net - invCost, 2);
                detailsDto.ProfitMarginPercentage = Math.Round((net - invCost) / invCost * 100m, 2);
            }
        }

        return detailsDto;
    }

    public async Task<InvoiceFormDto?> GetInvoiceForEditAsync(int transactionId)
    {
        var t = await _db.Transactions
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TransactionId == transactionId);

        if (t == null) return null;

        // ⭐ حماية الفتح المباشر: فواتير مديري الحسابات لا تفتح إلا لـ Admin/AccountManager/Account
        // (تغطي التفاصيل والطباعة والتعديل — كلها تمر من هنا)
        if (await SalesInvoiceAccess.IsProtectedSaleAsync(_db, t, _http.HttpContext?.User))
            return null;

                var partyName = await _db.Parties
            .Where(p => p.PartyId == t.PartyId)
            .Select(p => p.PartyName).FirstOrDefaultAsync();

        string? empName;
        if (t.TransactionType == TransactionTypes.Purchase)
        {
            empName = t.EmpId == null ? null
                : await _db.Parties.Where(p => p.PartyId == t.EmpId)
                    .Select(p => p.PartyName).FirstOrDefaultAsync();
        }
        else
        {
            empName = t.EmpId == null ? null
                : await _db.Employees.Where(e => e.EmployeeId == t.EmpId)
                    .Select(e => e.FullName).FirstOrDefaultAsync();
        }

        var rawItems = await (from d in _db.TransactionDetails.AsNoTracking()
                              join p in _db.Products.AsNoTracking() on d.ProductId equals p.ProductId
                              where d.TransactionId == transactionId
                              select new
                              {
                                  d.DetailId,
                                  d.ProductId,
                                  ProductName = p.ProductName,
                                  ProductDescription = p.ProductDescription,
                                  d.Quantity,
                                  d.UnitPrice,
                                  d.Notes,
                                  d.PricingTier,
                                  d.SelectedAlternativeId,
                                  d.DeliveryDate,
                                  d.DeliveryDateIsCustom,
                                  p.SuggestedSalePriceCClass,
                                  p.SuggestedSalePrice,
                                  p.SuggestedSalePriceElite,
                                  p.PurchasePriceCClass,
                                  p.PurchasePrice,
                                  p.PurchasePriceElite,
                                  p.Period,
                                  ProductCustomer = p.Customer
                              }).ToListAsync();

        var itemAlternativeIds = rawItems.Where(x => x.SelectedAlternativeId.HasValue).Select(x => x.SelectedAlternativeId!.Value).Distinct().ToList();
        var itemAlternatives = itemAlternativeIds.Any()
            ? await _db.ProductFactoryAlternatives.AsNoTracking()
                .Where(a => itemAlternativeIds.Contains(a.AlternativeId))
                .ToDictionaryAsync(a => a.AlternativeId)
            : new Dictionary<int, ProductFactoryAlternative>();

        var items = rawItems.Select(d =>
        {
            itemAlternatives.TryGetValue(d.SelectedAlternativeId ?? 0, out var alt);
            return new InvoiceItemDto
            {
                DetailId = d.DetailId,
                ProductId = d.ProductId,
                ProductName = d.ProductName,
                ProductDescription = alt?.SpecificationSummary ?? d.ProductDescription,
                ProductImagePath = null,
                Quantity = d.Quantity,
                UnitPrice = d.UnitPrice,
                Notes = d.Notes,
                DeliveryDate = d.DeliveryDate,
                DeliveryDateIsCustom = d.DeliveryDateIsCustom,
                SelectedAlternativeId = d.SelectedAlternativeId,
                SelectedAlternativeName = alt?.AlternativeName,
                SelectedAlternativeSummary = alt?.SpecificationSummary,
                PricingTier = d.PricingTier,
                SalePriceCClass = d.SuggestedSalePriceCClass,
                SalePricePremium = d.SuggestedSalePrice,
                SalePriceElite = d.SuggestedSalePriceElite,
                PurchasePriceCClass = d.PurchasePriceCClass,
                PurchasePricePremium = d.PurchasePrice,
                PurchasePriceElite = d.PurchasePriceElite,
                Period = d.Period,
                AlternativeSalePriceCClass = alt?.SuggestedSalePriceCClass,
                AlternativeSalePricePremium = alt?.SuggestedSalePricePremium,
                AlternativeSalePriceElite = alt?.SuggestedSalePriceElite,
                AlternativePurchasePriceCClass = alt?.PurchasePriceCClass,
                AlternativePurchasePricePremium = alt?.PurchasePricePremium,
                AlternativePurchasePriceElite = alt?.PurchasePriceElite,
                AlternativePeriod = alt?.Period,
                IsShowroomProduct = !d.ProductCustomer.HasValue
            };
        }).ToList();

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.PricingTier))
                item.PricingTier = ExtractPricingTierFromNotes(item.Notes);
        }

        var charges = await _db.AdditionalCharges
            .AsNoTracking()
            .Where(c => c.TransactionId == transactionId)
            .Select(c => new InvoiceChargeDto
            {
                ChargeId = c.ChargeId,
                ChargeDescription = c.ChargeDescription,
                ChargeAmount = c.ChargeAmount ?? 0,
                ChargeType = c.ChargeType,
                Notes = c.Notes
            })
            .ToListAsync();

        // البحث عن الفاتورة المرآة
        int? mirrorId = null;
        string? mirrorRef = null;
        if (t.TransactionType == TransactionTypes.Sale)
        {
            var mirror = await _db.Transactions
                .Where(x => x.TransactionType == TransactionTypes.Purchase &&
                            x.ReferenceType == "MirrorOf:" + t.TransactionId)
                .Select(x => new { x.TransactionId, x.ReferenceNumber })
                .FirstOrDefaultAsync();
            if (mirror != null)
            {
                mirrorId = mirror.TransactionId;
                mirrorRef = mirror.ReferenceNumber;
            }
        }
        else if (t.TransactionType == TransactionTypes.Purchase && t.ReferenceType != null && t.ReferenceType.StartsWith("MirrorOf:"))
        {
            if (int.TryParse(t.ReferenceType.Substring("MirrorOf:".Length), out var saleId))
            {
                var saleInv = await _db.Transactions
                    .Where(x => x.TransactionId == saleId)
                    .Select(x => new { x.TransactionId, x.ReferenceNumber })
                    .FirstOrDefaultAsync();
                if (saleInv != null)
                {
                    mirrorId = saleInv.TransactionId;
                    mirrorRef = saleInv.ReferenceNumber;
                }
            }
        }

        return new InvoiceFormDto
        {
            TransactionId = t.TransactionId,
            ReferenceNumber = t.ReferenceNumber,
            TransactionDate = t.TransactionDate,
            PartyId = t.PartyId,
            PartyName = partyName,
            WarehouseId = t.WarehouseId,
            OpportunityId = t.OpportunityId,
            EmpId = t.EmpId,
            EmpName = empName,
            DueDate = t.DueDate,
            TransactionType = t.TransactionType,
            ReferenceType = t.ReferenceType,
            TotalAmount = t.TotalAmount,
            DiscountPercentage = t.DiscountPercentage,
            DiscountAmount = t.DiscountAmount,
            NetTotalAmount = t.NetTotalAmount,
            TotalChargesAmount = t.TotalChargesAmount,
            GrandTotal = t.GrandTotal,
            PaidAmount = t.PaidAmount,
            PaymentMethod = t.PaymentMethod,
            Notes = t.Notes,
            InvoiceStatus = t.InvoiceStatus,
            IsDelivered = t.IsDelivered,
            CreatedBy = t.CreatedBy,
            CreatedAt = t.CreatedAt,
            EditReason = t.EditReason,
            EditBy = t.EditBy,
            EditAt = t.EditAt,
            EditReviewedBy = t.EditReviewedBy,
            EditReviewedAt = t.EditReviewedAt,
            EditReviewNotes = t.EditReviewNotes,
            EditStatus = t.EditStatus,
            EditRequestDate = t.EditRequestDate,
            EditDone = t.EditDone,
            Items = items,
            Charges = charges,
            MirrorPurchaseTransactionId = mirrorId,
            MirrorPurchaseReferenceNumber = mirrorRef
        };
    }

    // ⭐ بوابة طباعة الفاتورة حسب نوعها — مرآة لمنطق InvoiceDetails (بيع/شراء منفصلتان، وطاقم المصنع للشراء فقط)
    private bool CanViewInvoiceForPrint(string? transactionType)
    {
        var user = _http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole("Admin")) return true;

        if (transactionType == TransactionTypes.Purchase)
        {
            var isSupplyViewer = user.IsInRole("factory")
                                 || user.IsInRole(SystemRoles.ProductionManager)
                                 || user.IsInRole(SystemRoles.FactoryManager);
            return user.HasClaim("Permission", "frm_SupplierInvoices:View") || isSupplyViewer;
        }

        return user.HasClaim("Permission", "frm_PartiesInvoices:View");
    }

    // ============================================================
    //  للطباعة - مع بيانات الشركة والعميل
    // ============================================================
    public async Task<InvoicePrintDto?> GetInvoiceForPrintAsync(int transactionId)
    {
        var details = await GetInvoiceDetailsAsync(transactionId);
        if (details == null) return null;

        // ⛔ دفاع في العمق لصفحة الطباعة: نفس بوابة شاشة تفاصيل الفاتورة حسب نوعها —
        // بيع: frm_PartiesInvoices:View · شراء: frm_SupplierInvoices:View أو طاقم المصنع · Admin للكل.
        if (!CanViewInvoiceForPrint(details.Invoice.TransactionType)) return null;

        var party = await _db.Parties.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PartyId == details.Invoice.PartyId);

        var company = await _db.CompanyInfos.AsNoTracking().FirstOrDefaultAsync();

        var dto = new InvoicePrintDto
        {
            Invoice = details.Invoice,
            Payments = details.Payments,
            CustomerAddress = party?.Address,
            CustomerEmail = party?.Email,
            CustomerPhone = party?.Phone,
            CustomerCity = party?.City
        };

        // محاولة قراءة بيانات الشركة (الحقول الشائعة)
        if (company != null)
        {
            var t = company.GetType();
            dto.CompanyName = t.GetProperty("CompanyName")?.GetValue(company)?.ToString()
                              ?? t.GetProperty("Name")?.GetValue(company)?.ToString()
                              ?? "COCOBOLO";
            dto.CompanyPhone = t.GetProperty("Phone")?.GetValue(company)?.ToString()
                               ?? t.GetProperty("PhoneNumber")?.GetValue(company)?.ToString();
            dto.CompanyAddress = t.GetProperty("Address")?.GetValue(company)?.ToString();
            dto.CompanyTaxNumber = t.GetProperty("TaxNumber")?.GetValue(company)?.ToString();
            dto.CompanyLogo = t.GetProperty("LogoPath")?.GetValue(company)?.ToString()
                              ?? t.GetProperty("Logo")?.GetValue(company)?.ToString();
        }
        else
        {
            dto.CompanyName = "COCOBOLO";
        }

        return dto;
    }

    // ============================================================
    //  الإحصائيات
    // ============================================================
        // ⭐ النسخة القديمة (تواريخ فقط) — للاستدعاءات الخارجية (FactoryPurchases) — تندمج في النسخة الكاملة
        public async Task<InvoiceStatsDto> GetStatsAsync(DateTime? from = null, DateTime? to = null, string transactionType = "Sale")
        => await GetStatsAsync(new InvoiceFilterDto { DateFrom = from, DateTo = to, TransactionType = transactionType });

        // ⭐ الكروت الإحصائية تتبع كل فلاتر القائمة (نفس مصدر الفلترة بالضبط)
        public async Task<InvoiceStatsDto> GetStatsAsync(InvoiceFilterDto filter)
        {
            // ⭐ نفس قيود القائمة: سكوب التاريخ + حماية فواتير مديري الحسابات
            var accessFrom = _http.GetCrmAccessFrom();
            var protectedCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_http.HttpContext?.User)
                ? new List<string>()
                : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(_db);

            var query = _db.Transactions
                .AsNoTracking()
                .Where(t => t.TransactionType == filter.TransactionType && t.InvoiceStatus != "Cancelled");

            if (accessFrom.HasValue) query = query.Where(t => t.TransactionDate >= accessFrom.Value);
            query = query.ExcludeProtectedSales(protectedCreators);

            // ⭐ نفس فلاتر الجدول بالظبط — تطابق كامل بين الكروت والقائمة
            query = await ApplyInvoiceFiltersAsync(query, filter);

            var today = DateTime.Today;
            // ⚡ استعلام تجميعي واحد بدل سبعة استعلامات منفصلة على نفس
            // الفلتر — كل رقم بنفس شرطه حرفيًا كما كان.
            var agg = await query
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    TotalCount = g.Count(),
                    TotalSales = g.Sum(t => (decimal?)t.GrandTotal),
                    TotalPaid = g.Sum(t => (decimal?)t.PaidAmount),
                    TodayCount = g.Count(t => t.TransactionDate.Date == today),
                    TodaySales = g.Sum(t => t.TransactionDate.Date == today ? (decimal?)t.GrandTotal : null),
                    OpenCount = g.Count(t => t.GrandTotal > t.PaidAmount),
                    OverdueCount = g.Count(t =>
                        t.GrandTotal > t.PaidAmount &&
                        t.DueDate.HasValue && t.DueDate.Value < today)
                })
                .FirstOrDefaultAsync();

            var stats = new InvoiceStatsDto
            {
                TotalCount = agg?.TotalCount ?? 0,
                TotalSales = agg?.TotalSales ?? 0,
                TotalPaid = agg?.TotalPaid ?? 0,
                TodayCount = agg?.TodayCount ?? 0,
                TodaySales = agg?.TodaySales ?? 0,
                OpenCount = agg?.OpenCount ?? 0,
                OverdueCount = agg?.OverdueCount ?? 0
            };

            stats.TotalRemaining = stats.TotalSales - stats.TotalPaid;
            return stats;
        }

        // ⭐ مصدر وحيد لفلاتر قائمة الفواتير — تستخدمه القائمة والإحصائيات معاً (تطابق كامل)
        private async Task<IQueryable<Transaction>> ApplyInvoiceFiltersAsync(IQueryable<Transaction> query, InvoiceFilterDto filter)
        {
            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var sv = filter.SearchText.Trim();

                // ⚡ ترشيح داخل قاعدة البيانات بنفس توحيد الحروف في
                // NormalizeArabic بدل تحميل جدول الأطراف كله: تُجلب الصفوف
                // المرشحة فقط، ثم يُعاد التحقق منها بنفس ContainsArabic
                // حرفيًا في الذاكرة فتبقى المعرفات المطابقة مطابقة تمامًا.
                var pattern = SearchLikePattern(sv);
                // أرقام داخل كلمة (مثل SALESCHK01) ليست بحث هاتف؛
                // مطابقة «01» في الهواتف كانت تُرجع أطرافًا كثيرة فلا
                // تُصفَّى القائمة. بحث الهاتف لأرقام فقط، وبثلاثة أرقام
                // على الأقل كما في ContainsArabic.
                var digits = sv.Any(char.IsLetter) ? "" : sv.PhoneDigits();
                if (digits.Length < 3) digits = "";
                var candidates = await _db.Parties
                    .AsNoTracking()
                    .Where(NormalizedContains<Party>(x => x.PartyName, pattern)
                        .Or(PhoneContains<Party>(x => x.Phone, digits))
                        .Or(PhoneContains<Party>(x => x.Phone2, digits)))
                    .Select(p => new { p.PartyId, p.PartyName, p.Phone, p.Phone2 })
                    .ToListAsync();

                var matchingPartyIds = candidates
                    .Where(p => (p.PartyName ?? "").ContainsArabic(sv) ||
                                (digits != "" && ((p.Phone ?? "").PhoneDigits().Contains(digits) ||
                                                  (p.Phone2 ?? "").PhoneDigits().Contains(digits))))
                    .Select(p => p.PartyId)
                    .ToList();

                if (filter.TransactionType == TransactionTypes.Purchase)
                {
                    query = query.Where(
                        NormalizedContains<Transaction>(x => x.ReferenceNumber, pattern)
                            .Or(x => matchingPartyIds.Contains(x.EmpId ?? 0)));
                }
                else
                {
                    query = query.Where(
                        NormalizedContains<Transaction>(x => x.ReferenceNumber, pattern)
                            .Or(x => matchingPartyIds.Contains(x.PartyId)));
                }
            }

            if (filter.PartyId.HasValue)
                query = query.Where(t => t.PartyId == filter.PartyId.Value);

            if (filter.WarehouseId.HasValue)
                query = query.Where(t => t.WarehouseId == filter.WarehouseId.Value);

            // ⭐ فلتر الموظف (البائع) — فواتير البيع فقط (في الشراء EmpId = المورد)
            if (filter.TransactionType == TransactionTypes.Sale && filter.EmployeeId.HasValue)
                query = query.Where(t => t.EmpId == filter.EmployeeId.Value);

            if (filter.DateFrom.HasValue)
                query = query.Where(t => t.TransactionDate >= filter.DateFrom.Value.Date);

            if (filter.DateTo.HasValue)
                // ⚠️ نهاية حصرية (< اليوم التالي) — نفس نمط القائمة
                query = query.Where(t => t.TransactionDate < filter.DateTo.Value.Date.AddDays(1));

            if (!string.IsNullOrWhiteSpace(filter.InvoiceStatus))
                query = query.Where(t => t.InvoiceStatus == filter.InvoiceStatus);

            if (!string.IsNullOrWhiteSpace(filter.PaymentMethod))
                query = query.Where(t => t.PaymentMethod == filter.PaymentMethod);

            if (filter.IsDelivered.HasValue)
                query = query.Where(t => t.IsDelivered == filter.IsDelivered.Value);

            if (filter.HasRemaining.HasValue)
            {
                if (filter.HasRemaining.Value)
                    query = query.Where(t => t.GrandTotal > t.PaidAmount);
                else
                    query = query.Where(t => t.GrandTotal <= t.PaidAmount);
            }

            if (filter.IsOverdue.HasValue && filter.IsOverdue.Value)
            {
                var todayDate = DateTime.Today;
                query = query.Where(t => t.GrandTotal > t.PaidAmount && t.DueDate.HasValue && t.DueDate.Value < todayDate);
            }

            if (filter.IsDirectFactoryPurchase == true)
                query = query.Where(t => t.ReferenceType == null || !t.ReferenceType.StartsWith("MirrorOf:"));
            else if (filter.IsDirectFactoryPurchase == false)
                query = query.Where(t => t.ReferenceType != null && t.ReferenceType.StartsWith("MirrorOf:"));

            return query;
        }

    // ============================================================
    //  توليد رقم فاتورة
    // ============================================================
    public async Task<string> GenerateNextInvoiceNumberAsync(string transactionType = "Sale")
    {
        var year = DateTime.Now.Year;
        var prefix = transactionType == TransactionTypes.Purchase
            ? $"PRC-{year}-"
            : $"INV-{year}-";

        var lastNumber = await _db.Transactions
            .Where(t => t.TransactionType == transactionType &&
                        t.ReferenceNumber != null &&
                        t.ReferenceNumber.StartsWith(prefix))
            .OrderByDescending(t => t.TransactionId)
            .Select(t => t.ReferenceNumber)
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

    // ============================================================
    //  إنشاء فاتورة + المرآة + الإشعارات
    // ============================================================
    public async Task<(bool Success, string Message, int? TransactionId, int? MirrorTransactionId)>
        CreateInvoiceAsync(InvoiceFormDto dto, string currentUserName)
    {
        var validation = ValidateInvoice(dto);
        if (!validation.IsValid) return (false, validation.Message, null, null);

        if (dto.TransactionType == TransactionTypes.Purchase)
            return await CreateShowroomPurchaseInvoiceAsync(dto, currentUserName);

        // ⭐ (دفعة 2 — 2-1) لو توجد معاملة محيطة على نفس السياق المشترك
        //    (حاليًا: تحويل عرض سعر لفاتورة) ننضم لها بدل فتح معاملة جديدة،
        //    والمستدعي هو من يثبّت/يتراجع. بدون معاملة محيطة يبقى السلوك
        //    كما كان تمامًا: معاملة مستقلة تُثبَّت/تُراجَع هنا.
        var joinedAmbientTransaction = _db.Database.CurrentTransaction != null;
        using var tx = joinedAmbientTransaction
            ? null
            : await _db.Database.BeginTransactionAsync();
        try
        {
            CalculateTotals(dto);

            // ⭐ حدد EmpId تلقائي من اليوزر الحالي لو مش محدد
            if (dto.EmpId == null || dto.EmpId == 0)
            {
                dto.EmpId = await GetEmployeeIdByUserNameAsync(currentUserName);
            }

            // رقم الفاتورة
            if (string.IsNullOrWhiteSpace(dto.ReferenceNumber))
                dto.ReferenceNumber = await GenerateNextInvoiceNumberAsync(TransactionTypes.Sale);
            else
            {
                var exists = await _db.Transactions.AnyAsync(t =>
                    t.ReferenceNumber == dto.ReferenceNumber &&
                    t.TransactionType == TransactionTypes.Sale);
                if (exists) return (false, $"رقم الفاتورة '{dto.ReferenceNumber}' مستخدم.", null, null);
            }

            var productIds = dto.Items.Select(i => i.ProductId).Distinct().ToList();
            var productMap = await _db.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.ProductId))
                .Select(p => new { p.ProductId, p.ProductName, p.Customer })
                .ToDictionaryAsync(p => p.ProductId);

            if (productMap.Count != productIds.Count)
                return (false, "يوجد صنف غير موجود أو تم حذفه.", null, null);

            var showroomItemGroups = dto.Items
                .Where(item => !productMap[item.ProductId].Customer.HasValue)
                .GroupBy(item => item.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    ProductName = productMap[g.Key].ProductName ?? $"#{g.Key}",
                    RequiredQuantity = (int)Math.Round(g.Sum(x => x.Quantity))
                })
                .Where(x => x.RequiredQuantity > 0)
                .ToList();

            if (showroomItemGroups.Any())
            {
                var showroomProductIds = showroomItemGroups.Select(x => x.ProductId).ToList();
                var stockMap = await _db.StockLevels
                    .AsNoTracking()
                    .Where(s => s.WarehouseId == dto.WarehouseId.Value && showroomProductIds.Contains(s.ProductId))
                    .ToDictionaryAsync(s => s.ProductId, s => s.Quantity);

                var shortages = showroomItemGroups
                    .Select(x => new
                    {
                        x.ProductName,
                        x.RequiredQuantity,
                        AvailableQuantity = stockMap.TryGetValue(x.ProductId, out var qty) ? qty : 0
                    })
                    .Where(x => x.AvailableQuantity < x.RequiredQuantity)
                    .ToList();

                if (shortages.Any())
                {
                    var shortageMessage = string.Join(" | ", shortages.Select(x =>
                        $"رصيد المنتج '{x.ProductName}' في المخزن المختار غير كافٍ. المتاح {x.AvailableQuantity} والمطلوب {x.RequiredQuantity}."));
                    return (false, shortageMessage, null, null);
                }
            }

            var customerLinkedItems = dto.Items
                .Where(item => productMap[item.ProductId].Customer.HasValue)
                .ToList();

            var saleBranchId = dto.BranchId is > 0
                ? dto.BranchId
                : await WorkingBranch.ResolveAsync(_db, dto.EmpId, currentUserName, dto.WarehouseId);

            // فاتورة المبيعات
            var saleTransaction = new Transaction
            {
                TransactionDate = dto.TransactionDate,
                PartyId = dto.PartyId!.Value,
                TransactionType = TransactionTypes.Sale,
                WarehouseId = dto.WarehouseId!.Value,
                BranchId = saleBranchId,
                ReferenceNumber = dto.ReferenceNumber,
                ReferenceType = "Invoice",
                OpportunityId = dto.OpportunityId,
                EmpId = dto.EmpId, // ⭐ موظف الفاتورة
                DueDate = dto.DueDate,
                TotalAmount = dto.TotalAmount,
                DiscountPercentage = dto.DiscountPercentage,
                DiscountAmount = dto.DiscountAmount,
                NetTotalAmount = dto.NetTotalAmount,
                TotalChargesAmount = dto.TotalChargesAmount,
                GrandTotal = dto.GrandTotal,
                PaidAmount = 0,
                PaymentMethod = dto.PaymentMethod,
                Notes = dto.Notes,
                InvoiceStatus = InvoiceStatuses.Open,
                IsDelivered = dto.IsDelivered ?? false,
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };

            _db.Transactions.Add(saleTransaction);
            await _db.SaveChangesAsync();

            Transaction? mirrorPurchase = null;
            string? mirrorRefNumber = null;

            if (customerLinkedItems.Any())
            {
                mirrorRefNumber = await GenerateNextInvoiceNumberAsync(TransactionTypes.Purchase);
                mirrorPurchase = new Transaction
                {
                    TransactionDate = dto.TransactionDate,
                    PartyId = SystemConstants.DefaultSupplierId,
                    TransactionType = TransactionTypes.Purchase,
                    WarehouseId = dto.WarehouseId.Value,
                    BranchId = saleBranchId,
                    ReferenceNumber = mirrorRefNumber,
                    ReferenceType = "MirrorOf:" + saleTransaction.TransactionId,
                    EmpId = dto.PartyId,
                    Notes = $"فاتورة شراء تلقائية مقابل البيع رقم {dto.ReferenceNumber}",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now,
                    InvoiceStatus = InvoiceStatuses.Open,
                    IsDelivered = true,
                    PaymentMethod = PaymentMethods.Credit,
                    PaidAmount = 0,
                    DiscountPercentage = 0,
                    DiscountAmount = 0,
                    TotalChargesAmount = 0
                };

                decimal mirrorTotal = 0;
                _db.Transactions.Add(mirrorPurchase);
                await _db.SaveChangesAsync();

                foreach (var item in customerLinkedItems)
                {
                    var effectiveTier = NormalizePricingTier(item.PricingTier);
                    var purchasePrice = GetPurchasePriceByTier(item, effectiveTier);

                    var purchaseDetail = new TransactionDetail
                    {
                        TransactionId = mirrorPurchase.TransactionId,
                        ProductId = item.ProductId,
                        Quantity = item.Quantity,
                        UnitPrice = purchasePrice,
                        TotalAmount = Math.Round(item.Quantity * purchasePrice, 2),
                        SelectedAlternativeId = item.SelectedAlternativeId,
                        PricingTier = effectiveTier,
                        Notes = $"[{effectiveTier}] - مقابل بيع {dto.ReferenceNumber}"
                    };
                    _db.TransactionDetails.Add(purchaseDetail);
                    mirrorTotal += purchaseDetail.TotalAmount ?? 0;

                    await UpdateStockAsync(item.ProductId, mirrorPurchase.WarehouseId,
                        +(int)Math.Round(item.Quantity), mirrorPurchase.TransactionId,
                        purchasePrice, currentUserName, "PurchaseInvoice");
                }

                mirrorPurchase.TotalAmount = mirrorTotal;
                mirrorPurchase.NetTotalAmount = mirrorTotal;
                mirrorPurchase.GrandTotal = mirrorTotal;
            }

            // أصناف فاتورة البيع (يخصم المخزون)
            foreach (var item in dto.Items)
            {
                var effectiveTier = NormalizePricingTier(item.PricingTier);

                // ⭐ جدولة تسليم البند: الافتراضي «وارث» لتاريخ الفاتورة (لا يُخزَّن
                // تاريخ)؛ لا يُحفظ تاريخ خاص إلا إن فصله المستخدم صراحة في النموذج
                var (lineDate, lineDateCustom) = DeliveryScheduleResolver.Normalize(
                    item.DeliveryDate, item.DeliveryDateIsCustom);

                var detail = new TransactionDetail
                {
                    TransactionId = saleTransaction.TransactionId,
                    ProductId = item.ProductId,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    TotalAmount = item.TotalAmount,
                    SelectedAlternativeId = item.SelectedAlternativeId,
                    DeliveryDate = lineDate,
                    DeliveryDateIsCustom = lineDateCustom,
                    PricingTier = effectiveTier,
                    Notes = string.IsNullOrEmpty(item.Notes)
                        ? $"[{effectiveTier}]"
                        : $"[{effectiveTier}] {item.Notes}"
                };
                _db.TransactionDetails.Add(detail);

                await UpdateStockAsync(item.ProductId, saleTransaction.WarehouseId,
                    -(int)Math.Round(item.Quantity), saleTransaction.TransactionId,
                    item.UnitPrice, currentUserName, "SaleInvoice");
            }

            if (customerLinkedItems.Any())
            {
                var customerProductIds = customerLinkedItems.Select(i => i.ProductId).Distinct().ToList();
                var soldCustomerProducts = await _db.Products
                    .Where(p => customerProductIds.Contains(p.ProductId))
                    .ToListAsync();

                foreach (var product in soldCustomerProducts)
                {
                    product.IsSelected = true;
                }
            }
            await _db.SaveChangesAsync();

            // الرسوم الإضافية
            foreach (var ch in dto.Charges)
            {
                _db.AdditionalCharges.Add(new AdditionalCharge
                {
                    TransactionId = saleTransaction.TransactionId,
                    PartyId = saleTransaction.PartyId,
                    ChargeDescription = ch.ChargeDescription,
                    ChargeAmount = ch.ChargeAmount,
                    Notes = ch.Notes,
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });
            }

            // الدفعات المقدمة
            decimal advanceTotal = 0;
            if (dto.SelectedAdvanceChargeIds.Any())
            {
                var advances = await _db.AdditionalCharges
                    .Where(c => dto.SelectedAdvanceChargeIds.Contains(c.ChargeId)
                                && c.PartyId == dto.PartyId
                                && c.TransactionId == null)
                    .ToListAsync();

                foreach (var adv in advances)
                {
                    adv.TransactionId = saleTransaction.TransactionId;

                    var advPayment = new Payment
                    {
                        TransactionId = saleTransaction.TransactionId,
                        PaymentDate = DateTime.Now,
                        Amount = adv.ChargeAmount ?? 0,
                        PaymentMethod = "Advance",
                        Notes = $"تطبيق دفعة مقدمة: {adv.ChargeDescription}",
                        CreatedBy = currentUserName,
                        CreatedAt = DateTime.Now
                    };
                    _db.Payments.Add(advPayment);
                    advanceTotal += adv.ChargeAmount ?? 0;

                    // ⭐ Audit
                    await _audit.LogAsync("Payments", "Insert",
                        "Advance:" + adv.ChargeId, null,
                        new { advPayment.Amount, advPayment.PaymentMethod, advPayment.Notes },
                        currentUserName);
                }
            }

            // الدفعة الفورية
            decimal newPaymentTotal = 0;
            if (dto.PaidAmount > 0)
            {
                if (dto.CashBoxId == null)
                    return (false, "يرجى اختيار الخزينة عند تسجيل دفعة.", null, null);

                var payment = new Payment
                {
                    TransactionId = saleTransaction.TransactionId,
                    PaymentDate = DateTime.Now,
                    Amount = dto.PaidAmount,
                    PaymentMethod = dto.PaymentMethod ?? PaymentMethods.Cash,
                    Notes = "دفعة عند إنشاء الفاتورة",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                };
                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                _db.CashboxTransactions.Add(new CashboxTransaction
                {
                    CashBoxId = dto.CashBoxId.Value,
                    PaymentId = payment.PaymentId,
                    ReferenceId = saleTransaction.TransactionId,
                    ReferenceType = "SaleInvoice",
                    TransactionType = "قبض",
                    Amount = dto.PaidAmount,
                    TransactionDate = DateTime.Now,
                    Notes = $"تحصيل فاتورة {saleTransaction.ReferenceNumber}",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });

                newPaymentTotal = dto.PaidAmount;

                // Audit
                await _audit.LogAsync("Payments", "Insert",
                    payment.PaymentId.ToString(), null, payment, currentUserName);
            }

            saleTransaction.PaidAmount = advanceTotal + newPaymentTotal;
            saleTransaction.InvoiceStatus = ComputeStatus(saleTransaction.GrandTotal, saleTransaction.PaidAmount);

            await _db.SaveChangesAsync();
            // ⭐ (دفعة 2) عند الانضمام لمعاملة محيطة لا نثبّت هنا — التثبيت للمستدعي
            if (!joinedAmbientTransaction)
                await tx!.CommitAsync();

            // ⭐ Audit للفواتير
            await _audit.LogAsync("Transactions", "Insert",
                saleTransaction.TransactionId.ToString(), null, saleTransaction, currentUserName);

            if (mirrorPurchase != null)
            {
                await _audit.LogAsync("Transactions", "Insert",
                    mirrorPurchase.TransactionId.ToString(), null, mirrorPurchase, currentUserName);
            }

            // ⭐ إشعارات الإدارة + الإنتاج
            await SendInvoiceNotificationsAsync(saleTransaction, currentUserName, "تم إنشاء فاتورة جديدة");
            if (customerLinkedItems.Any())
                await SendProductionStartNotificationAsync(saleTransaction, currentUserName);

            var successMessage = mirrorPurchase == null
                ? $"تم إنشاء الفاتورة {saleTransaction.ReferenceNumber} وخصم منتجات المعرض من المخزون بدون إنشاء فاتورة شراء مرآة."
                : showroomItemGroups.Any()
                    ? $"تم إنشاء الفاتورة {saleTransaction.ReferenceNumber}، وتم إنشاء فاتورة الشراء المرآة {mirrorRefNumber} للأصناف المخصصة للعميل فقط، مع خصم منتجات المعرض من المخزون مباشرة."
                    : $"تم إنشاء الفاتورة {saleTransaction.ReferenceNumber} مع فاتورة الشراء المرآة {mirrorRefNumber}.";

            return (true,
                successMessage,
                saleTransaction.TransactionId,
                mirrorPurchase?.TransactionId);
        }
        catch (Exception ex)
        {
            // ⭐ (دفعة 2) عند الانضمام لمعاملة محيطة لا نراجع هنا — المستدعي يراجع الكل
            if (!joinedAmbientTransaction && tx != null)
                await tx.RollbackAsync();
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}", null, null);
        }
    }

    private async Task<(bool Success, string Message, int? TransactionId, int? MirrorTransactionId)> CreateShowroomPurchaseInvoiceAsync(InvoiceFormDto dto, string currentUserName)
    {
        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            dto.PartyId = SystemConstants.DefaultSupplierId;
            dto.PartyName = "المصنع";

            CalculateTotals(dto);

            if (string.IsNullOrWhiteSpace(dto.ReferenceNumber))
                dto.ReferenceNumber = await GenerateNextInvoiceNumberAsync(TransactionTypes.Purchase);
            else
            {
                var exists = await _db.Transactions.AnyAsync(t =>
                    t.ReferenceNumber == dto.ReferenceNumber &&
                    t.TransactionType == TransactionTypes.Purchase);
                if (exists) return (false, $"رقم فاتورة الشراء '{dto.ReferenceNumber}' مستخدم.", null, null);
            }

            var purchaseBranchId = dto.BranchId is > 0
                ? dto.BranchId
                : await WorkingBranch.ResolveAsync(_db, null, currentUserName, dto.WarehouseId);

            var purchaseTransaction = new Transaction
            {
                TransactionDate = dto.TransactionDate,
                PartyId = dto.PartyId!.Value,
                TransactionType = TransactionTypes.Purchase,
                WarehouseId = dto.WarehouseId!.Value,
                BranchId = purchaseBranchId,
                ReferenceNumber = dto.ReferenceNumber,
                ReferenceType = "PurchaseInvoice",
                OpportunityId = dto.OpportunityId,
                EmpId = dto.EmpId,
                DueDate = dto.DueDate,
                TotalAmount = dto.TotalAmount,
                DiscountPercentage = dto.DiscountPercentage,
                DiscountAmount = dto.DiscountAmount,
                NetTotalAmount = dto.NetTotalAmount,
                TotalChargesAmount = dto.TotalChargesAmount,
                GrandTotal = dto.GrandTotal,
                PaidAmount = 0,
                PaymentMethod = dto.PaymentMethod,
                Notes = dto.Notes,
                InvoiceStatus = InvoiceStatuses.Open,
                IsDelivered = false,
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };

            _db.Transactions.Add(purchaseTransaction);
            await _db.SaveChangesAsync();

            var purchaseProductIds = dto.Items.Select(i => i.ProductId).Distinct().ToList();
            var customerLinkedProducts = await _db.Products
                .Where(p => purchaseProductIds.Contains(p.ProductId) && p.Customer.HasValue)
                .Select(p => p.ProductName)
                .ToListAsync();

            if (customerLinkedProducts.Any())
                return (false, "هذه الشاشة مخصصة لشراء منتجات المعرض فقط، ولا تسمح بشراء منتجات مرتبطة بعميل.", null, null);

            foreach (var item in dto.Items)
            {
                var detail = new TransactionDetail
                {
                    TransactionId = purchaseTransaction.TransactionId,
                    ProductId = item.ProductId,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    TotalAmount = item.TotalAmount,
                    SelectedAlternativeId = item.SelectedAlternativeId,
                    PricingTier = NormalizePricingTier(item.PricingTier),
                    Notes = item.Notes
                };
                _db.TransactionDetails.Add(detail);
            }

            foreach (var ch in dto.Charges)
            {
                _db.AdditionalCharges.Add(new AdditionalCharge
                {
                    TransactionId = purchaseTransaction.TransactionId,
                    PartyId = purchaseTransaction.PartyId,
                    ChargeDescription = ch.ChargeDescription,
                    ChargeAmount = ch.ChargeAmount,
                    Notes = ch.Notes,
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });
            }

            decimal newPaymentTotal = 0;
            if (dto.PaidAmount > 0)
            {
                if (dto.CashBoxId == null)
                    return (false, "يرجى اختيار الخزينة عند تسجيل دفعة شراء.", null, null);

                var payment = new Payment
                {
                    TransactionId = purchaseTransaction.TransactionId,
                    PaymentDate = DateTime.Now,
                    Amount = dto.PaidAmount,
                    PaymentMethod = dto.PaymentMethod ?? PaymentMethods.Cash,
                    Notes = "دفعة عند إنشاء فاتورة الشراء",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                };
                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                _db.CashboxTransactions.Add(new CashboxTransaction
                {
                    CashBoxId = dto.CashBoxId.Value,
                    PaymentId = payment.PaymentId,
                    ReferenceId = purchaseTransaction.TransactionId,
                    ReferenceType = "PurchaseInvoice",
                    TransactionType = "صرف",
                    Amount = dto.PaidAmount,
                    TransactionDate = DateTime.Now,
                    Notes = $"سداد فاتورة شراء {purchaseTransaction.ReferenceNumber}",
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });

                newPaymentTotal = dto.PaidAmount;

                await _audit.LogAsync("Payments", "Insert",
                    payment.PaymentId.ToString(), null, payment, currentUserName);
            }

            purchaseTransaction.PaidAmount = newPaymentTotal;
            purchaseTransaction.InvoiceStatus = ComputeStatus(purchaseTransaction.GrandTotal, purchaseTransaction.PaidAmount);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync("Transactions", "Insert",
                purchaseTransaction.TransactionId.ToString(), null, purchaseTransaction, currentUserName);

            await SendInvoiceNotificationsAsync(purchaseTransaction, currentUserName, "تم إنشاء فاتورة شراء للمعرض");

            // ⭐ طلب الفرع من المصنع يدخل دورة التصنيع: أمر تنفيذ داخلي باسم
            // الفرع مرتبط بهذه الفاتورة نفسها — بلا عميل وهمي وبلا فاتورة ثانية.
            // فشل الإنشاء لا يلغي الفاتورة؛ يبدأ من شاشة طلبات الفروع لاحقًا.
            string internalNote;
            try
            {
                var ensured = await InternalBranchOrderService.EnsureOrderAsync(
                    _db, purchaseTransaction.TransactionId, currentUserName);
                internalNote = ensured.Ok
                    ? $" وأُنشئ أمر التنفيذ الداخلي EXE-{ensured.OrderId:D5} لمراجعة الجوب أوردر واعتماد الفرع قبل خطة الإنتاج."
                    : $" ولم يبدأ أمر التنفيذ الداخلي بعد: {ensured.Message}";
            }
            catch
            {
                internalNote = " ولم يبدأ أمر التنفيذ الداخلي بعد؛ يبدأ من أمر تشغيل الفاتورة في «أوامر التشغيل» بالبحث بكلمة «المصنع».";
            }
            await SendPurchaseSupplyNotificationAsync(purchaseTransaction, currentUserName);

            return (true,
                $"تم إنشاء فاتورة الشراء {purchaseTransaction.ReferenceNumber} وسيتم إدخال المخزون عند الاستلام الفعلي بعد اكتمال التصنيع.{internalNote}",
                purchaseTransaction.TransactionId,
                null);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}", null, null);
        }
    }

    // ============================================================
    //  تعديل (محدود)
    // ============================================================
    public async Task<(bool Success, string Message)> UpdateInvoiceAsync(
    InvoiceFormDto dto, string currentUserName)
{
    var transaction = await _db.Transactions
        .FirstOrDefaultAsync(t => t.TransactionId == dto.TransactionId);

    if (transaction == null) return (false, "الفاتورة غير موجودة.");
    if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
        return (false, "لا يمكن تعديل فاتورة ملغية.");

    // طلب الفرع الداخلي: موعد التسليم يحدده اعتماد الفرع، والاستلام
    // بوابته اكتمال التصنيع — التعديل المحدود لا يغيّرهما أبدًا.
    if (InternalBranchOrderService.IsInternalInvoice(transaction)
        && (dto.DueDate != transaction.DueDate || dto.IsDelivered != transaction.IsDelivered))
        return (false, "طلب فرع داخلي: موعد التسليم والاستلام لا يُعدَّلان من هنا. الموعد عند اعتماد الفرع، والاستلام بعد اكتمال التصنيع من شاشة طلبات الفروع.");

    var oldSnapshot = new
    {
        transaction.Notes,
        transaction.DueDate,
        transaction.IsDelivered,
        transaction.PaymentMethod
    };

    transaction.Notes = dto.Notes;
    if (transaction.BranchId is not > 0
        && !InternalBranchOrderService.IsInternalInvoice(transaction))
    {
        var employeeId = transaction.TransactionType == TransactionTypes.Sale ? transaction.EmpId : null;
        transaction.BranchId = await WorkingBranch.ResolveAsync(_db, employeeId, currentUserName, transaction.WarehouseId);
    }
    transaction.DueDate = dto.DueDate;
    transaction.IsDelivered = dto.IsDelivered;
    transaction.PaymentMethod = dto.PaymentMethod;
    transaction.OpportunityId = dto.OpportunityId;
    transaction.EditBy = currentUserName;
    transaction.EditAt = DateTime.Now;
    if (transaction.EditStatus == InvoiceEditStatuses.Approved || transaction.EditStatus == InvoiceEditStatuses.Pending)
    {
        transaction.EditStatus = InvoiceEditStatuses.Edited;
        transaction.EditDone = $"تم التعديل بواسطة {currentUserName} بتاريخ {DateTime.Now:yyyy/MM/dd HH:mm}";
    }

    await _db.SaveChangesAsync();

    var newSnapshot = new
    {
        transaction.Notes,
        transaction.DueDate,
        transaction.IsDelivered,
        transaction.PaymentMethod
    };

    await _audit.LogAsync(
        "Transactions",
        "Update",
        transaction.TransactionId.ToString(),
        oldSnapshot,
        newSnapshot,
        currentUserName
    );

    await SendInvoiceNotificationsAsync(transaction, currentUserName, "تم تعديل فاتورة");

    return (true, "تم تحديث الفاتورة.");
}

    // ============================================================
    //  ⭐ حارس التسليم الجزئي في التعديل الكامل: كميات كل بند سُلّمت فعليًا
    //  من أحداث التسليم غير الملغاة. يُرجع رسالة رفض عربية واضحة عند أي
    //  حذف/استبدال/تخفيض يمس بندًا له مسلَّم، وnull عند السلامة.
    //  غياب جداول الأحداث (قبل تشغيل سكربتات SQL) = لا أحداث = لا حارس.
    // ============================================================
    private async Task<string?> CheckDeliveredLinesGuardAsync(
        int transactionId,
        List<TransactionDetail> oldDetails,
        List<InvoiceItemDto> newItems,
        List<TransactionDetail> removedDetails,
        Func<int, string> productName)
    {
        const decimal qtyEpsilon = 0.0005m;   // نفس مسامحة خدمة التسليمات

        Dictionary<int, decimal> deliveredByDetail;
        try
        {
            deliveredByDetail = await (from i in _db.InvoiceDeliveryItems.AsNoTracking()
                                       join dl in _db.InvoiceDeliveries.AsNoTracking()
                                           on i.DeliveryId equals dl.DeliveryId
                                       where dl.TransactionId == transactionId && !dl.IsVoided
                                       group i by i.TransactionDetailId into g
                                       select new { DetailId = g.Key, Total = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.DetailId, x => x.Total);
        }
        catch (Exception ex) when (IsMissingDeliveryTablesError(ex))
        {
            return null;   // جداول التسليم الجزئي غير مهيأة بعد — لا أحداث أصلًا
        }

        if (deliveredByDetail.Count == 0) return null;

        // حذف بند له مسلَّم
        foreach (var d in removedDetails)
        {
            if (deliveredByDetail.TryGetValue(d.DetailId, out var q) && q > qtyEpsilon)
                return $"لا يمكن حذف الصنف «{productName(d.ProductId)}» من الفاتورة — تم تسليم {q:0.###} منه فعليًا. " +
                       "لتصحيح التسليم ألغِ التسليمة أولًا من شاشة متابعة التسليمات، ثم عدّل الفاتورة.";
        }

        // استبدال/تخفيض بند قائم له مسلَّم
        var oldById = oldDetails.ToDictionary(d => d.DetailId);
        foreach (var i in newItems)
        {
            if (i.DetailId == 0) continue;
            if (!deliveredByDetail.TryGetValue(i.DetailId, out var delivered) || delivered <= qtyEpsilon)
                continue;
            if (!oldById.TryGetValue(i.DetailId, out var old)) continue;

            if (i.ProductId != old.ProductId)
                return $"لا يمكن استبدال الصنف «{productName(old.ProductId)}» في هذا السطر — تم تسليم {delivered:0.###} منه فعليًا. " +
                       "لتصحيح التسليم ألغِ التسليمة أولًا من شاشة متابعة التسليمات، ثم عدّل الفاتورة.";

            if (i.Quantity < delivered - qtyEpsilon)
                return $"لا يمكن تقليل كمية الصنف «{productName(old.ProductId)}» إلى {i.Quantity:0.###} — تم تسليم {delivered:0.###} منه فعليًا، " +
                       "فلا يمكن أن تقل كمية السطر عن الكمية المسلَّمة.";
        }

        return null;
    }

    /// <summary>خطأ «الجدول غير موجود» (SQL 208) — جداول أحداث التسليم قبل تشغيل سكربتاتها.</summary>
    private static bool IsMissingDeliveryTablesError(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException sql && sql.Number == 208)
                return true;
        return false;
    }

    // ============================================================
    //  ⭐ التعديل الكامل — Admin/AccountManager فقط
    //  الأصناف (كمية/سعر/استبدال صنف) + الخصم + المخزن + التواريخ + الدفع + التسليم
    //  مع تصحيح المخزون تلقائياً — فاتورة المرآة مستقلة تماماً (لا تُلمس)
    // ============================================================
    public async Task<(bool Success, string Message)> UpdateInvoiceFullyAsync(
        InvoiceFormDto dto, string currentUserName)
    {
        // 🔒 صلاحية الخدمة (مصدر الحقيقة): Admin/AccountManager فقط
        var httpUser = _http.HttpContext?.User;
        if (httpUser?.Identity?.IsAuthenticated != true)
            return (false, "غير مصرح.");
        var isPrivileged = httpUser.IsInRole("Admin") || httpUser.IsInRole(SystemRoles.Admin)
            || httpUser.IsInRole("AccountManager") || httpUser.IsInRole(SystemRoles.AccountManager);
        if (!isPrivileged)
            return (false, "التعديل الكامل متاح للمدير ومدير الحسابات فقط.");

        if (string.IsNullOrWhiteSpace(dto.FullEditReason))
            return (false, "سبب التعديل إلزامي.");

        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == dto.TransactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن تعديل فاتورة ملغية.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Paid)
            return (false, "لا يمكن تعديل فاتورة مسددة بالكامل.");
        if (await InternalBranchOrderService.IsApprovedInternalAsync(_db, transaction))
            return (false, "لا يمكن تعديل الفاتورة. اعتمد الفرع الطلب الداخلي وتجمّدت بنوده في أمر التنفيذ وخطة الإنتاج.");
        var isInternalPending = InternalBranchOrderService.IsInternalInvoice(transaction);
        if (isInternalPending && dto.IsDelivered != transaction.IsDelivered)
            return (false, "طلب فرع داخلي: الاستلام لا يُعدَّل من الفاتورة. الاستلام بعد اكتمال التصنيع من شاشة طلبات الفروع.");

        // 🚫 العميل/المورد ثابت — لا يتغير في التعديل الكامل
        dto.PartyId = transaction.PartyId;

        var oldDetails = await _db.TransactionDetails
            .Where(d => d.TransactionId == dto.TransactionId)
            .OrderBy(d => d.DetailId)
            .ToListAsync();

        // ✅ قرار المستخدم: مرونة كاملة — إضافة/حذف/استبدال أصناف في فواتير البيع والشراء (بما فيها المرايا)
        // الضوابط: إذن التعديل الكامل (Admin/AM) + سبب إلزامي + سجل تدقيق + تصحيح المخزون أوتوماتيك + الإجمالي ≥ المدفوع
        if (dto.Items == null || dto.Items.Count == 0)
            return (false, "لا يمكن حفظ الفاتورة بدون أصناف.");
        var oldIdSet = oldDetails.Select(d => d.DetailId).ToHashSet();
        if (dto.Items.Any(i => i.DetailId != 0 && !oldIdSet.Contains(i.DetailId)))
            return (false, "بيانات الأصناف غير مطابقة للفاتورة الأصلية.");
        if (dto.Items.Where(i => i.DetailId != 0).GroupBy(i => i.DetailId).Any(g => g.Count() > 1))
            return (false, "لا يمكن تكرار نفس الصف الأصلي أكثر من مرة.");

        // تغيّر مؤثر على طلب داخلي منتظر يعيد جولة المراجعة بعد الحفظ.
        var internalMaterialChange = isInternalPending && (
            dto.WarehouseId is > 0 && dto.WarehouseId != transaction.WarehouseId
            || dto.DueDate != transaction.DueDate
            || dto.Items.Count != oldDetails.Count
            || dto.Items.Any(i =>
            {
                var old = i.DetailId == 0 ? null : oldDetails.FirstOrDefault(d => d.DetailId == i.DetailId);
                return old == null || old.ProductId != i.ProductId
                    || old.Quantity != i.Quantity || old.UnitPrice != i.UnitPrice
                    || old.SelectedAlternativeId != i.SelectedAlternativeId;
            }));

        // 💰 إعادة حساب المجاميع — الرسوم القديمة تبقى كما هي + رسوم جديدة اختيارية (فوق القيمة فقط)
        // TotalAmount لكل صنف محسوبة تلقائياً (كمية × سعر)
        CalculateTotals(dto);

        // ⭐ رسوم إضافية جديدة من داخل الفاتورة — بدون معاينة/مقدم (لهما مسار خاص في شاشة الرسوم)
        decimal newChargesTotal = 0m;
        var newCharges = (dto.NewCharges ?? new List<InvoiceChargeDto>())
            .Where(c => c.ChargeAmount > 0).ToList();
        foreach (var c in newCharges)
        {
            if (string.IsNullOrWhiteSpace(c.ChargeDescription))
                return (false, "وصف الرسم الإضافي الجديد إلزامي.");
            if (c.ChargeType == ChargeTypes.Inspection || c.ChargeType == ChargeTypes.Advance)
                return (false, "رسوم المعاينة ودفعة المقدمة تُدار من شاشة الرسوم فقط.");
            newChargesTotal += c.ChargeAmount;
        }

        dto.TotalChargesAmount = transaction.TotalChargesAmount + newChargesTotal;
        dto.GrandTotal = Math.Round((dto.NetTotalAmount ?? 0) + dto.TotalChargesAmount, 2);

        if (dto.GrandTotal < transaction.PaidAmount)
            return (false, $"لا يمكن الحفظ: الإجمالي الجديد ({dto.GrandTotal:N2} ج) أقل من المدفوع ({transaction.PaidAmount:N2} ج).");

        var oldWarehouse = transaction.WarehouseId;
        var newWarehouse = dto.WarehouseId ?? transaction.WarehouseId;

        string? oldSnapshotReason = null; // تطابق النوع مع newSnapshot.Reason

        // أسماء المنتجات للنسختين (القديمة والجديدة)
        var allSnapshotProductIds = oldDetails.Select(d => d.ProductId)
            .Union(dto.Items.Select(i => i.ProductId)).Distinct().ToList();
        var snapshotProductNames = await _db.Products.AsNoTracking()
            .Where(pr => allSnapshotProductIds.Contains(pr.ProductId))
            .Select(pr => new { pr.ProductId, pr.ProductName })
            .ToDictionaryAsync(pr => pr.ProductId, pr => pr.ProductName);
        string ProdName(int pid) => snapshotProductNames.TryGetValue(pid, out var pn) ? pn : $"#{pid}";

        var oldSnapshot = new
        {
            transaction.TotalAmount,
            transaction.DiscountAmount,
            transaction.DiscountPercentage,
            transaction.NetTotalAmount,
            transaction.GrandTotal,
            transaction.TotalChargesAmount,
            transaction.WarehouseId,
            transaction.TransactionDate,
            transaction.DueDate,
            transaction.PaymentMethod,
            transaction.IsDelivered,
            transaction.Notes,
            transaction.OpportunityId,
            Reason = oldSnapshotReason,
            Items = oldDetails.Select(d => new { d.DetailId, d.ProductId, ProductName = ProdName(d.ProductId), d.Quantity, d.UnitPrice, d.PricingTier, d.SelectedAlternativeId, d.DeliveryDate, d.DeliveryDateIsCustom }).ToList()
        };

        // ⭐ الأصناف المحذوفة: رصيدها يرجع في حلقات المخزون أعلاه والصفوف تُحذف أدناه بتسجيل تدقيق (للبيع والشراء)
        var removedDetails = oldDetails
            .Where(d => dto.Items.All(i => i.DetailId != d.DetailId))
            .ToList();
        var newItems = dto.Items
            .Where(i => i.DetailId == 0 || oldDetails.All(d => d.DetailId != i.DetailId))
            .ToList();

        // ⭐ التسليم الجزئي — حارس البنود المسلَّمة فعليًا (فواتير البيع فقط):
        // أحداث التسليم مرتبطة بصف البند نفسه (DetailId)، فلا يجوز أن يختفي
        // البند أو تتغير هويته أو تنقص كميته عمّا خرج للعميل فعلًا — وإلا صارت
        // سجلات التسليم كاذبة. التصحيح الوحيد المشروع: إلغاء التسليمة أولًا من
        // شاشة متابعة التسليمات (بصلاحيتها وسببها)، ثم التعديل هنا.
        if (transaction.TransactionType == TransactionTypes.Sale)
        {
            var guardFailure = await CheckDeliveredLinesGuardAsync(
                dto.TransactionId, oldDetails, dto.Items, removedDetails, ProdName);
            if (guardFailure != null) return (false, guardFailure);
        }
        // ⭐ منتجات باسم العميل: تُصنع خصيصاً — لا رصيد مخزني لها ولا تُفحص ضده (نفس قاعدة الإنشاء)
        var allInvolvedProductIds = dto.Items.Select(i => i.ProductId)
            .Union(oldDetails.Select(d => d.ProductId)).Distinct().ToList();
        var customerProductIds = (await _db.Products.AsNoTracking()
            .Where(p => allInvolvedProductIds.Contains(p.ProductId) && p.Customer.HasValue)
            .Select(p => p.ProductId).ToListAsync()).ToHashSet();
        // ✅ قرار المستخدم: فواتير الشراء (بما فيها المرآة) تُعدَّل بحرية — كل تعديل مستقل
        // (لو بُدّل صنف في فاتورة البيع يُبدل يدوياً في المرآة أيضاً — والمخزون يتوازن من التعديلين)

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // 📦 تصحيح المخزون تلقائياً (عكس القديم ثم تطبيق الجديد)
            if (transaction.TransactionType == TransactionTypes.Sale)
            {
                foreach (var d in oldDetails)
                {
                    var match = dto.Items.FirstOrDefault(i => i.DetailId == d.DetailId);
                    bool unchanged = match != null && match.ProductId == d.ProductId
                        && newWarehouse == oldWarehouse
                        && (int)Math.Round(match.Quantity) == (int)Math.Round(d.Quantity);
                    if (unchanged) continue;
                    await UpdateStockAsync(d.ProductId, oldWarehouse,
                        +(int)Math.Round(d.Quantity), transaction.TransactionId,
                        d.UnitPrice, currentUserName, "SaleInvoiceEdit");
                }

                // التحقق من التوفر (بعد إرجاع القديم) — ⭐ البنود غير المتغيرة مستثناة:
                // رصيدها محسوب أصلاً ضمن هذه الفاتورة، وإدراجها في الفحص كان يرفض تعديلات
                // لا تمس الأصناف (مثل الخصم أو السعر) برسالة «غير كافٍ» رغم عدم تغيير أي كمية.
                var needed = dto.Items
                    .Where(i => !customerProductIds.Contains(i.ProductId))   // ⭐ منتجات العميل مصنوعة خصيصاً — بلا فحص مخزون
                    .Where(i =>
                    {
                        var od = oldDetails.FirstOrDefault(x => x.DetailId == i.DetailId);
                        if (od == null) return true; // بند جديد (احتياطاً)
                        return !(i.ProductId == od.ProductId && newWarehouse == oldWarehouse
                            && (int)Math.Round(i.Quantity) == (int)Math.Round(od.Quantity));
                    })
                    .GroupBy(i => new { i.ProductId, newWarehouse })
                    .ToDictionary(g => g.Key, g => (int)Math.Round(g.Sum(x => x.Quantity)));
                var productIds = needed.Keys.Select(k => k.ProductId).Distinct().ToList();
                var levels = await _db.StockLevels
                    .Where(sl => sl.WarehouseId == newWarehouse && productIds.Contains(sl.ProductId))
                    .ToDictionaryAsync(sl => sl.ProductId, sl => sl.Quantity);
                foreach (var kv in needed)
                {
                    levels.TryGetValue(kv.Key.ProductId, out var available);
                    if (available < kv.Value)
                    {
                        var prodName = await _db.Products.Where(pr => pr.ProductId == kv.Key.ProductId)
                            .Select(pr => pr.ProductName).FirstOrDefaultAsync() ?? ("#" + kv.Key.ProductId);
                        return (false, $"رصيد الصنف '{prodName}' غير كافٍ في المخزن. المتاح {available} والمطلوب {kv.Value}.");
                    }
                }

                foreach (var i in dto.Items)
                {
                    var d = oldDetails.FirstOrDefault(x => x.DetailId == i.DetailId);
                    bool unchanged = d != null && i.ProductId == d.ProductId && newWarehouse == oldWarehouse
                        && (int)Math.Round(i.Quantity) == (int)Math.Round(d.Quantity);
                    if (unchanged) continue;
                    await UpdateStockAsync(i.ProductId, newWarehouse,
                        -(int)Math.Round(i.Quantity), transaction.TransactionId,
                        i.UnitPrice, currentUserName, "SaleInvoiceEdit");
                }
            }
            else // Purchase — المخزون يدخل عند الاستلام فقط
            {
                if (transaction.IsDelivered == true)
                {
                    foreach (var d in oldDetails)
                    {
                        var match = dto.Items.FirstOrDefault(i => i.DetailId == d.DetailId);
                        bool unchanged = match != null && match.ProductId == d.ProductId
                            && newWarehouse == oldWarehouse
                            && (int)Math.Round(match.Quantity) == (int)Math.Round(d.Quantity);
                        if (unchanged) continue;
                        await UpdateStockAsync(d.ProductId, oldWarehouse,
                            -(int)Math.Round(d.Quantity), transaction.TransactionId,
                            d.UnitPrice, currentUserName, "PurchaseInvoiceEdit");
                    }
                    foreach (var i in dto.Items)
                    {
                        var d = oldDetails.FirstOrDefault(x => x.DetailId == i.DetailId);
                        bool unchanged = d != null && i.ProductId == d.ProductId && newWarehouse == oldWarehouse
                            && (int)Math.Round(i.Quantity) == (int)Math.Round(d.Quantity);
                        if (unchanged) continue;
                        await UpdateStockAsync(i.ProductId, newWarehouse,
                            +(int)Math.Round(i.Quantity), transaction.TransactionId,
                            i.UnitPrice, currentUserName, "PurchaseInvoiceEdit");
                    }
                }
            }

            // ⭐ إدراج الرسوم الإضافية الجديدة (تظهر في التفاصيل والطباعة تلقائياً)
            foreach (var c in newCharges)
            {
                _db.AdditionalCharges.Add(new AdditionalCharge
                {
                    TransactionId = transaction.TransactionId,
                    PartyId = transaction.PartyId,
                    ChargeType = string.IsNullOrWhiteSpace(c.ChargeType) ? ChargeTypes.Other : c.ChargeType,
                    ChargeDescription = c.ChargeDescription.Trim(),
                    ChargeAmount = c.ChargeAmount,
                    Status = ChargeStatuses.Applied,
                    AppliedToTransactionId = transaction.TransactionId,
                    CreatedBy = currentUserName,
                    CreatedAt = DateTime.Now
                });
            }

            // ⭐ جدولة تسليم البنود: تطبيع أزواج (التاريخ/مفصول؟) في الـDTO نفسه قبل
            // الكتابة واللقطة — الوارث لا يخزّن تاريخًا فيتحرك مع تاريخ الفاتورة،
            // والمفصول يحتفظ بتاريخه مهما تغيّر تاريخ الفاتورة في هذا التعديل نفسه
            foreach (var i in dto.Items)
            {
                var (nd, nc) = DeliveryScheduleResolver.Normalize(i.DeliveryDate, i.DeliveryDateIsCustom);
                i.DeliveryDate = nd;
                i.DeliveryDateIsCustom = nc;
            }

            // 🧾 تحديث تفاصيل الأصناف (استبدال مسموح + صفوف جديدة تُدرج)
            var detailMap = oldDetails.ToDictionary(d => d.DetailId);
            foreach (var i in dto.Items)
            {
                if (!detailMap.TryGetValue(i.DetailId, out var d))
                {
                    // ⭐ صنف جديد أُضيف أثناء التعديل — يدرج صفاً جديداً
                    d = new TransactionDetail { TransactionId = transaction.TransactionId };
                    _db.TransactionDetails.Add(d);
                }
                var tier = NormalizePricingTier(string.IsNullOrWhiteSpace(i.PricingTier) ? PricingTiers.Premium : i.PricingTier);
                d.ProductId = i.ProductId;
                d.Quantity = i.Quantity;
                d.UnitPrice = i.UnitPrice;
                d.TotalAmount = i.TotalAmount;
                d.SelectedAlternativeId = i.SelectedAlternativeId;
                d.DeliveryDate = i.DeliveryDate;
                d.DeliveryDateIsCustom = i.DeliveryDateIsCustom;
                d.PricingTier = tier;
                d.Notes = string.IsNullOrWhiteSpace(i.Notes) ? $"[{tier}]" : $"[{tier}] {i.Notes}";
            }

            // ⭐ تحرير/حجز منتجات العميل (IsSelected) — المبدَّلة/المحذوفة تتحرر والجديدة تُحجز
            if (transaction.TransactionType == TransactionTypes.Sale && customerProductIds.Count > 0)
            {
                var oldCustIds = oldDetails.Where(d => customerProductIds.Contains(d.ProductId))
                    .Select(d => d.ProductId).Distinct().ToList();
                var newCustIds = dto.Items.Where(i => customerProductIds.Contains(i.ProductId))
                    .Select(i => i.ProductId).Distinct().ToList();
                var toggleIds = oldCustIds.Concat(newCustIds).Distinct().ToList();
                if (toggleIds.Count > 0)
                {
                    var prods = await _db.Products.Where(x => toggleIds.Contains(x.ProductId)).ToListAsync();
                    foreach (var pr in prods)
                        pr.IsSelected = newCustIds.Contains(pr.ProductId);
                }
            }

            // 🧾 الهيدر
            transaction.TotalAmount = dto.TotalAmount;
            transaction.DiscountPercentage = dto.DiscountPercentage;
            transaction.DiscountAmount = dto.DiscountAmount;
            transaction.NetTotalAmount = dto.NetTotalAmount;
            transaction.TotalChargesAmount = dto.TotalChargesAmount;
            transaction.GrandTotal = dto.GrandTotal;
            transaction.WarehouseId = newWarehouse;
            if (transaction.BranchId is not > 0 && !isInternalPending)
            {
                var employeeId = transaction.TransactionType == TransactionTypes.Sale ? transaction.EmpId : null;
                transaction.BranchId = await WorkingBranch.ResolveAsync(_db, employeeId, currentUserName, newWarehouse);
            }
            transaction.TransactionDate = dto.TransactionDate;
            transaction.DueDate = dto.DueDate;
            transaction.PaymentMethod = dto.PaymentMethod;
            transaction.IsDelivered = dto.IsDelivered;
            transaction.Notes = dto.Notes;
            if (transaction.TransactionType == TransactionTypes.Sale)
                transaction.OpportunityId = dto.OpportunityId;

            transaction.EditBy = currentUserName;
            transaction.EditAt = DateTime.Now;
            transaction.EditReason = dto.FullEditReason.Trim();
            if (transaction.EditStatus == InvoiceEditStatuses.Approved || transaction.EditStatus == InvoiceEditStatuses.Pending)
            {
                transaction.EditStatus = InvoiceEditStatuses.Edited;
                transaction.EditDone = $"تم التعديل الكامل بواسطة {currentUserName} بتاريخ {DateTime.Now:yyyy/MM/dd HH:mm}";
            }

            transaction.InvoiceStatus = ComputeStatus(transaction.GrandTotal, transaction.PaidAmount);

            // ⭐ إزالة صفوف الأصناف المحذوفة فعلياً من التفاصيل (رصيدها رجع في حلقات المخزون أعلاه)
            if (removedDetails.Count > 0)
            {
                _db.TransactionDetails.RemoveRange(removedDetails);
                await _audit.LogAsync("TransactionDetails", "Delete",
                    transaction.TransactionId.ToString(), null,
                    new { Removed = removedDetails.Select(d => new { d.ProductId, d.Quantity }) },
                    currentUserName);
            }
            if (newItems.Count > 0)
            {
                await _audit.LogAsync("TransactionDetails", "Insert",
                    transaction.TransactionId.ToString(), null,
                    new { Added = newItems.Select(i => new { i.ProductId, i.Quantity }) },
                    currentUserName);
            }

            await _db.SaveChangesAsync();
            List<InternalBranchOrderService.ResetNotice> internalResets = new();
            if (internalMaterialChange)
                internalResets = await InternalBranchOrderService.ResetPendingAsync(
                    _db, new[] { transaction.TransactionId }, currentUserName,
                    "تغيّرت بنود فاتورة الشراء أثناء المراجعة، فعادت الجولة لمهندس التنفيذ.");
            await tx.CommitAsync();
            foreach (var reset in internalResets)
            {
                var resetMessage = $"فاتورة {reset.InvoiceNumber} لفرع {reset.BranchName}: تغيّرت بنود الطلب الداخلي أثناء المراجعة، وعادت الجولة لمهندس التنفيذ.";
                if (!string.IsNullOrWhiteSpace(reset.ExecutionUsername))
                    await _notify.AddAsync("إعادة مراجعة طلب فرع داخلي", resetMessage,
                        reset.ExecutionUsername, currentUserName,
                        $"sales/invoices/{reset.TransactionId}/job-order", "Transactions", reset.TransactionId);
                await _notify.NotifyRoleAsync("إعادة مراجعة طلب فرع داخلي", resetMessage,
                    SystemRoles.FactoryManager, currentUserName,
                    $"sales/invoices/{reset.TransactionId}/job-order", "Transactions", reset.TransactionId);
                await _notify.NotifyRoleAsync("إعادة مراجعة طلب فرع داخلي", resetMessage,
                    SystemRoles.ProductionManager, currentUserName,
                    $"sales/invoices/{reset.TransactionId}/job-order", "Transactions", reset.TransactionId);
            }

            var newSnapshot = new
            {
                transaction.TotalAmount,
                transaction.DiscountAmount,
                transaction.DiscountPercentage,
                transaction.NetTotalAmount,
                transaction.GrandTotal,
                transaction.TotalChargesAmount,
                transaction.WarehouseId,
                transaction.TransactionDate,
                transaction.DueDate,
                transaction.PaymentMethod,
                transaction.IsDelivered,
                transaction.Notes,
                transaction.OpportunityId,
                Reason = dto.FullEditReason,
                Items = dto.Items.Select(i => new { i.DetailId, i.ProductId, ProductName = string.IsNullOrWhiteSpace(i.ProductName) ? ProdName(i.ProductId) : i.ProductName, i.Quantity, i.UnitPrice, i.PricingTier, i.SelectedAlternativeId, i.DeliveryDate, i.DeliveryDateIsCustom }).ToList()
            };

            await _audit.LogAsync<object>("Transactions", "FullEdit",
                transaction.TransactionId.ToString(), oldSnapshot, newSnapshot, currentUserName);

            await SendInvoiceNotificationsAsync(transaction, currentUserName, "تم تعديل فاتورة بالكامل");

            return (true, $"تم حفظ التعديل الكامل للفاتورة {transaction.ReferenceNumber} بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ أثناء الحفظ: {UserFacingError.Message(ex)}");
        }
    }

    // ============================================================
    //  ⭐ سجل تعديلات الفاتورة (الشاشة الجانبية) + الاسترجاع
    // ============================================================
    public async Task<InvoiceEditHistoryDto?> GetInvoiceEditHistoryAsync(int transactionId)
    {
        var t = await _db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TransactionId == transactionId);
        if (t == null) return null;

        var dto = new InvoiceEditHistoryDto
        {
            TransactionId = transactionId,
            ReferenceNumber = t.ReferenceNumber,
            CreatedBy = t.CreatedBy,
            CreatedAt = t.CreatedAt,
            EditStatus = t.EditStatus,
            EditReason = t.EditReason,
            EditBy = t.EditBy,
            EditAt = t.EditAt,
            EditDone = t.EditDone
        };

        var audits = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.TableName == "Transactions" && a.PrimaryKeyValue == transactionId.ToString())
            .OrderByDescending(a => a.AuditId)
            .Take(60)
            .ToListAsync();

        dto.Entries = audits.Select(a => new InvoiceAuditEntryDto
        {
            AuditId = a.AuditId,
            ActionType = a.ActionType ?? "",
            ActionDate = a.ActionDate,
            LoginName = string.IsNullOrWhiteSpace(a.LoginName) ? a.AccessUserName : a.LoginName,
            OldData = a.OldData,
            NewData = a.NewData,
            CanRestore = a.ActionType == "FullEdit" && !string.IsNullOrWhiteSpace(a.OldData)
        }).ToList();

        // ⭐ استخراج سبب كل حركة تعديل كامل من النسخة الجديدة
        foreach (var en in dto.Entries.Where(x => x.ActionType == "FullEdit" && !string.IsNullOrWhiteSpace(x.NewData)))
        {
            try
            {
                using var doc = JsonDocument.Parse(en.NewData!);
                if (doc.RootElement.TryGetProperty("Reason", out var r) && r.ValueKind == JsonValueKind.String)
                    en.Reason = r.GetString();
            }
            catch { }
        }

        return dto;
    }

    public async Task<(bool Success, string Message)> RestoreInvoiceSnapshotAsync(
        int transactionId, long auditId, string currentUserName, string? reason = null)
    {
        // 🔒 صلاحية الخدمة: Admin/AccountManager فقط
        var user = _http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
            return (false, "غير مصرح.");
        var isPrivileged = user.IsInRole("Admin") || user.IsInRole(SystemRoles.Admin)
            || user.IsInRole("AccountManager") || user.IsInRole(SystemRoles.AccountManager);
        if (!isPrivileged)
            return (false, "الاسترجاع متاح للمدير ومدير الحسابات فقط.");

        var entry = await _db.AuditLogs.AsNoTracking()
            .FirstOrDefaultAsync(a => a.AuditId == auditId
                && a.TableName == "Transactions"
                && a.PrimaryKeyValue == transactionId.ToString()
                && a.ActionType == "FullEdit");
        if (entry == null || string.IsNullOrWhiteSpace(entry.OldData))
            return (false, "لا توجد نسخة قابلة للاسترجاع في هذا السجل.");

        InvoiceSnapshotDto? snap;
        try
        {
            snap = System.Text.Json.JsonSerializer.Deserialize<InvoiceSnapshotDto>(entry.OldData,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return (false, "تعذر قراءة النسخة المحفوظة.");
        }
        if (snap?.Items == null || !snap.Items.Any())
            return (false, "النسخة المحفوظة لا تحتوي أصنافًا.");

        var t = await _db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TransactionId == transactionId);
        if (t == null) return (false, "الفاتورة غير موجودة.");
        if (t.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن الاسترجاع لفاتورة ملغية.");
        if (t.InvoiceStatus == InvoiceStatuses.Paid)
            return (false, "لا يمكن الاسترجاع لفاتورة مسددة بالكامل.");

        var dto = new InvoiceFormDto
        {
            TransactionId = transactionId,
            TransactionType = t.TransactionType,
            PartyId = t.PartyId,
            WarehouseId = snap.WarehouseId ?? t.WarehouseId,
            TransactionDate = snap.TransactionDate ?? t.TransactionDate,
            DueDate = snap.DueDate ?? t.DueDate,
            PaymentMethod = snap.PaymentMethod ?? t.PaymentMethod,
            IsDelivered = snap.IsDelivered ?? t.IsDelivered,
            Notes = string.IsNullOrWhiteSpace(snap.Notes) ? t.Notes : snap.Notes,
            DiscountAmount = snap.DiscountAmount,
            DiscountPercentage = snap.DiscountPercentage,
            OpportunityId = t.OpportunityId,
            Items = snap.Items.Select(i => new InvoiceItemDto
            {
                DetailId = i.DetailId,
                ProductId = i.ProductId,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                PricingTier = string.IsNullOrWhiteSpace(i.PricingTier) ? PricingTiers.Premium : i.PricingTier,
                SelectedAlternativeId = i.SelectedAlternativeId,
                // نسخ ما قبل الميزة بلا الحقلين → تُقرأ «وارثة» وهي حالتها وقتها
                DeliveryDate = i.DeliveryDate,
                DeliveryDateIsCustom = i.DeliveryDateIsCustom
            }).ToList(),
            FullEditReason = $"استرجاع نسخة من سجل التعديلات ({entry.ActionDate:yyyy/MM/dd HH:mm}) — {reason} — بواسطة {currentUserName}"
        };

        return await UpdateInvoiceFullyAsync(dto, currentUserName);
    }

    // ============================================================
    //  طلب تعديل الفاتورة وإدارته (Workflow)
    // ============================================================
    public async Task<(bool Success, string Message)> RequestInvoiceEditAsync(
        int transactionId, string reason, string currentUserName)
    {
        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن طلب تعديل لفاتورة ملغية.");

        transaction.EditStatus = InvoiceEditStatuses.Pending;
        transaction.EditReason = reason;
        transaction.EditBy = currentUserName;
        transaction.EditRequestDate = DateTime.Now;
        transaction.EditReviewedBy = null;
        transaction.EditReviewedAt = null;
        transaction.EditReviewNotes = null;
        transaction.EditDone = null;

        await _db.SaveChangesAsync();

        await _audit.LogAsync("Transactions", "EditRequest",
            transactionId.ToString(), null, new { Reason = reason, RequestedBy = currentUserName }, currentUserName);

        // ⭐ إشعار طلب التعديل يوجَّه للإدارة (أدمن + مدير حسابات + مدير عام) لمراجعته من شاشة الفواتير
        await SendInvoiceEditRequestNotificationAsync(transaction, currentUserName, reason);

        return (true, "تم إرسال طلب التعديل وتسجيله في النظام بنجاح.");
    }

    public async Task<(bool Success, string Message)> ProcessInvoiceEditRequestAsync(
        int transactionId, bool approve, string? notes, string currentUserName)
    {
        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");

        var now = DateTime.Now;
        transaction.EditReviewedBy = currentUserName;
        transaction.EditReviewedAt = now;
        transaction.EditReviewNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();


        if (approve)
        {
            transaction.EditStatus = InvoiceEditStatuses.Approved;
            transaction.EditDone = $"تمت الموافقة بواسطة {currentUserName} بتاريخ {now:yyyy/MM/dd hh:mm tt}" + (string.IsNullOrWhiteSpace(notes) ? "" : $" ({notes})");

            await _audit.LogAsync("Transactions", "EditApprove",
                transactionId.ToString(), null, new { ApprovedBy = currentUserName, ApprovedAt = now, Notes = notes }, currentUserName);
        }
        else
        {
            transaction.EditStatus = InvoiceEditStatuses.Rejected;
            transaction.EditDone = $"تم الرفض بواسطة {currentUserName} بتاريخ {now:yyyy/MM/dd hh:mm tt}" + (string.IsNullOrWhiteSpace(notes) ? "" : $" - السبب: {notes}");

            await _audit.LogAsync("Transactions", "EditReject",
                transactionId.ToString(), null, new { RejectedBy = currentUserName, RejectedAt = now, Reason = notes }, currentUserName);
        }

        await _db.SaveChangesAsync();

        // ⭐ إشعار القرار لصاحب الطلب شخصياً فقط (بدون أدمن/مدير حسابات)
        await SendInvoiceEditDecisionNotificationToRequesterAsync(transaction, approve, currentUserName, notes);

        return (true, approve ? "تمت الموافقة على فتح الفاتورة للتعديل." : "تم رفض طلب التعديل.");
    }

    // ============================================================
    //  إلغاء فاتورة
    // ============================================================
    public async Task<(bool Success, string Message)> ReceivePurchaseInvoiceAsync(
        int transactionId, string currentUserName, string? notes = null)
    {
        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);

        if (transaction == null) return (false, "فاتورة الشراء غير موجودة.");

        // بوابة تأكيد الاستلام داخل الخدمة لا في الأزرار فقط. طلب الفرع
        // الداخلي يستلمه الفرع الطالب نفسه بعد اكتمال التصنيع، إضافة إلى
        // أصحاب بوابة الاستلام القائمة.
        var confirmUser = _http.HttpContext?.User;
        if (confirmUser?.Identity?.IsAuthenticated == true
            && !DeliveryPermissions.CanReceivePurchaseInvoice(confirmUser)
            && !await InternalBranchOrderService.CanReceiveInternalAsync(_db, confirmUser, transaction))
            return (false, "غير مصرح لك بتأكيد استلام فواتير الشراء.");
        if (transaction.TransactionType != TransactionTypes.Purchase)
            return (false, "هذا الإجراء متاح لفواتير الشراء فقط.");
        if (!string.IsNullOrWhiteSpace(transaction.ReferenceType) && transaction.ReferenceType.StartsWith("MirrorOf:"))
            return (false, "فاتورة الشراء المرآة لا تستقبل يدويًا.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن استلام فاتورة شراء ملغية.");
        if (transaction.IsDelivered == true)
            return (false, "تم استلام هذه الفاتورة بالفعل.");

        // ⭐ طلب الفرع من المصنع: لا مخزون في مخزن الفرع قبل مراجعة الجوب
        // أوردر الداخلي واعتماد الفرع وحفظ الخطة واكتمال المراحل واعتمادها.
        var internalGate = await InternalBranchOrderService.ReceiptGateAsync(_db, transaction);
        if (!internalGate.Allowed)
            return (false, internalGate.Message);

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var details = await _db.TransactionDetails
                .Where(d => d.TransactionId == transactionId)
                .ToListAsync();

            foreach (var d in details)
            {
                await UpdateStockAsync(d.ProductId, transaction.WarehouseId,
                    +(int)Math.Round(d.Quantity), transaction.TransactionId,
                    d.UnitPrice, currentUserName, "PurchaseInvoiceReceipt");
            }

            transaction.IsDelivered = true;
            transaction.DeliveredAt = DateTime.Now;
            transaction.DeliveredNotes = string.IsNullOrWhiteSpace(notes)
                ? "تم الاستلام وإدخال المخزون"
                : notes.Trim();

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync<object>(
                "Transactions",
                "ReceivePurchaseInvoice",
                transaction.TransactionId.ToString(),
                null,
                new
                {
                    transaction.TransactionId,
                    transaction.ReferenceNumber,
                    transaction.WarehouseId,
                    transaction.DeliveredAt,
                    transaction.DeliveredNotes
                },
                currentUserName);

            return (true, "تم استلام فاتورة الشراء وإدخال الأصناف إلى المخزن بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}");
        }
    }

    // ⛔ حارس صلاحية إلغاء الفواتير: مستخدم داخلي (مُصادَق وليس مستخدم بوابة B2B)
    // ويحمل صلاحية frm_PartiesInvoices:Delete أو دور Admin — الإلغاء يركب صلاحية
    // الحذف القائمة نفسها حسب إعداد المالك (لا توجد صلاحية إلغاء مستقلة) — يُقيَّم
    // محليًا داخل الخدمة بنفس نمط CanViewInvoiceProfit، دون أي اعتماد على مساعدات خارجية.
    private bool CanCancelInvoices()
    {
        var user = _http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (B2BPermissions.IsPortalUser(user)) return false;
        return user.IsInRole("Admin") || user.IsInRole(SystemRoles.Admin)
            || user.HasClaim("Permission", "frm_PartiesInvoices:Delete");
    }

    public async Task<(bool Success, string Message)> CancelInvoiceAsync(
        int transactionId, string reason, string currentUserName)
    {
        // ⛔ صلاحية الإلغاء (إعداد المالك): الإلغاء يركب صلاحية الحذف القائمة —
        // frm_PartiesInvoices:Delete أو Admin، ولمستخدم داخلي فقط.
        if (!CanCancelInvoices())
            return (false, "غير مصرح لك بإلغاء الفواتير — يلزم صلاحية حذف الفواتير أو دور المدير.");

        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "الفاتورة ملغية بالفعل.");

        // ⛔ فاتورة مسددة بالكامل لا تُلغى (طلب المالك): المدفوع يغطي الإجمالي كله فلا متبقّي لها
        if (transaction.GrandTotal > 0 && transaction.PaidAmount >= transaction.GrandTotal)
            return (false, "لا يمكن إلغاء فاتورة مسددة بالكامل.");

        // ⭐ طلب فرع داخلي اعتمده الفرع ودخل التصنيع لا تُلغى فاتورته؛
        // والمنتظر يُلغى أمره الداخلي مع فاتورته.
        var internalCancel = await InternalBranchOrderService.CancelGateAsync(_db, transaction);
        if (!internalCancel.Allowed)
            return (false, internalCancel.Message);

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // إلغاء الأمر الداخلي المنتظر داخل معاملة إلغاء فاتورته نفسها.
            var internalCancelInTx = await InternalBranchOrderService.CancelPendingOrderAsync(_db, transaction);
            if (!internalCancelInTx.Allowed)
            {
                await tx.RollbackAsync();
                return (false, internalCancelInTx.Message);
            }
            var mirrorWasCancelled = false;
            var invoiceDetails = await _db.TransactionDetails
                .Where(d => d.TransactionId == transactionId).ToListAsync();

            if (transaction.TransactionType == TransactionTypes.Sale)
            {
                foreach (var d in invoiceDetails)
                {
                    await UpdateStockAsync(d.ProductId, transaction.WarehouseId,
                        +(int)Math.Round(d.Quantity), transactionId,
                        d.UnitPrice, currentUserName, "SaleInvoiceCancel");
                }

                // ⭐ إرجاع IsSelected = false للمنتجات الخاصة بالعملاء فقط
                var cancelledProductIds = invoiceDetails.Select(d => d.ProductId).ToList();
                var cancelledProducts = await _db.Products
                    .Where(p => cancelledProductIds.Contains(p.ProductId) && p.Customer.HasValue)
                    .ToListAsync();
                foreach (var p in cancelledProducts)
                {
                    p.IsSelected = false;
                }

                // إلغاء المرآة
                var mirrorTag = "MirrorOf:" + transactionId;
                var mirror = await _db.Transactions
                    .FirstOrDefaultAsync(t => t.ReferenceType == mirrorTag);

                if (mirror != null && mirror.InvoiceStatus != InvoiceStatuses.Cancelled)
                {
                    var mirrorDetails = await _db.TransactionDetails
                        .Where(d => d.TransactionId == mirror.TransactionId).ToListAsync();
                    foreach (var d in mirrorDetails)
                    {
                        await UpdateStockAsync(d.ProductId, mirror.WarehouseId,
                            -(int)Math.Round(d.Quantity), mirror.TransactionId,
                            d.UnitPrice, currentUserName, "PurchaseInvoiceCancel");
                    }
                    mirror.InvoiceStatus = InvoiceStatuses.Cancelled;
                    mirror.EditReason = "إلغاء تلقائي مع فاتورة البيع";
                    mirror.EditBy = currentUserName;
                    mirror.EditAt = DateTime.Now;

                    await _audit.LogAsync("Transactions", "Cancel",
                        mirror.TransactionId.ToString(), null,
                        new { mirror.InvoiceStatus, mirror.EditReason, mirror.EditBy, mirror.EditAt }, currentUserName);

                    mirrorWasCancelled = true;
                }
            }
            else if (transaction.TransactionType == TransactionTypes.Purchase)
            {
                if (transaction.IsDelivered == true && (transaction.ReferenceType == "PurchaseInvoice" || string.IsNullOrWhiteSpace(transaction.ReferenceType)))
                {
                    foreach (var d in invoiceDetails)
                    {
                        await UpdateStockAsync(d.ProductId, transaction.WarehouseId,
                            -(int)Math.Round(d.Quantity), transactionId,
                            d.UnitPrice, currentUserName, "PurchaseInvoiceCancel");
                    }
                }
            }

            // فك الدفعات المقدمة
            var advancePayments = await _db.Payments
                .Where(p => p.TransactionId == transactionId && p.PaymentMethod == "Advance")
                .ToListAsync();

            foreach (var advPay in advancePayments)
            {
                var matchingAdvance = await _db.AdditionalCharges
                    .FirstOrDefaultAsync(c => c.TransactionId == transactionId
                        && c.PartyId == transaction.PartyId
                        && c.ChargeAmount == advPay.Amount);
                if (matchingAdvance != null)
                {
                    matchingAdvance.TransactionId = null;
                }
                _db.Payments.Remove(advPay);
            }

            // ⭐ فك ارتباط عروض الأسعار المرتبطة بفاتورة بيع ملغاة:
            // العرض يعود لحالة «مقبول» — العميل قبله فعلاً وما أُلغي هو التنفيذ فقط —
            // فيصبح جاهزاً لإعادة التحويل من جديد دون أي عمل يدوي.
            var quotationUnlinkNote = string.Empty;
            if (transaction.TransactionType == TransactionTypes.Sale)
            {
                var linkedQuotations = await _db.Quotations
                    .Where(q => q.InvoiceId == transactionId)
                    .ToListAsync();

                foreach (var q in linkedQuotations)
                {
                    q.InvoiceId = null;
                    q.Status = QuotationStatuses.Accepted;

                    await _audit.LogAsync("Quotations", "CancelUnlink",
                        q.QuotationId.ToString(), null,
                        new
                        {
                            q.QuotationId,
                            q.ReferenceNumber,
                            UnlinkedInvoiceId = transactionId,
                            NewStatus = q.Status,
                            Reason = $"فك ارتباط تلقائي بسبب إلغاء الفاتورة {transaction.ReferenceNumber ?? transactionId.ToString()}",
                            By = currentUserName,
                            At = DateTime.Now
                        }, currentUserName);

                    quotationUnlinkNote += $"، وفُك ارتباط عرض السعر {q.ReferenceNumber ?? q.QuotationId.ToString()} وأُعيد لحالة «مقبول»";
                }
            }

            transaction.InvoiceStatus = InvoiceStatuses.Cancelled;
            transaction.EditReason = reason;
            transaction.EditBy = currentUserName;
            transaction.EditAt = DateTime.Now;

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync("Transactions", "Cancel",
                transactionId.ToString(), null, new { Reason = reason }, currentUserName);

            await SendInvoiceNotificationsAsync(transaction, currentUserName,
                $"تم إلغاء فاتورة - السبب: {reason}");

            var cancelMessage = transaction.TransactionType == TransactionTypes.Sale
                ? (mirrorWasCancelled
                    ? "تم إلغاء الفاتورة وفاتورة الشراء المرآة وإعادة المخزون."
                    : "تم إلغاء الفاتورة وإعادة المخزون بدون وجود فاتورة شراء مرآة مرتبطة.")
                : "تم إلغاء فاتورة الشراء ومعالجة المخزون حسب حالة الاستلام.";

            if (!string.IsNullOrEmpty(quotationUnlinkNote))
                cancelMessage += quotationUnlinkNote + ".";

            return (true, cancelMessage);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}");
        }
    }

    // ============================================================
    //  مسح الفاتورة الملغية نهائياً من النظام (لصلاحية الأدمن)
    // ============================================================
    public async Task<(bool Success, string Message)> PermanentlyDeleteInvoiceAsync(
        int transactionId, string currentUserName)
    {
        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");
        if (transaction.InvoiceStatus != InvoiceStatuses.Cancelled && transaction.InvoiceStatus != "ملغية")
            return (false, "لا يمكن مسح فاتورة غير ملغية نهائياً من السيستيم.");

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // إذا كانت هناك فاتورة مرآة (شراء/بيع) نحذفها هي وسجلاتها أولاً
            var mirrorTag = "MirrorOf:" + transactionId;
            var mirrors = await _db.Transactions.Where(t => t.ReferenceType == mirrorTag).ToListAsync();
            foreach (var mirror in mirrors)
            {
                await CleanTransactionDependenciesAsync(mirror.TransactionId);
                _db.Transactions.Remove(mirror);
            }

            await CleanTransactionDependenciesAsync(transactionId);
            _db.Transactions.Remove(transaction);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync("Transactions", "PermanentDelete",
                transactionId.ToString(), transaction, null, currentUserName);

            return (true, "تم مسح الفاتورة الملغية وسجلاتها نهائياً من السيستيم.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ أثناء المسح النهائي: {UserFacingError.Message(ex)}");
        }
    }

    private async Task CleanTransactionDependenciesAsync(int id)
    {
        // طلب فرع داخلي: أمره ومراجعاته وبنوده وخطته تُمسح مع فاتورته.
        await InternalBranchOrderService.DeleteForTransactionAsync(_db, id);
        var opps = await _db.SalesOpportunities.Where(o => o.TransactionId == id).ToListAsync();
        foreach (var o in opps) o.TransactionId = null;

        var charges = await _db.AdditionalCharges.Where(c => c.TransactionId == id || c.AppliedToTransactionId == id).ToListAsync();
        foreach (var c in charges)
        {
            if (c.TransactionId == id) _db.AdditionalCharges.Remove(c);
            if (c.AppliedToTransactionId == id) c.AppliedToTransactionId = null;
        }

        var complaints = await _db.Complaints.Where(c => c.TransactionId == id).ToListAsync();
        foreach (var comp in complaints) comp.TransactionId = null;

        var tempPrints = await _db.TempInvoicePrintDetails.Where(t => t.TransactionId == id).ToListAsync();
        _db.TempInvoicePrintDetails.RemoveRange(tempPrints);

        var stockTrans = await _db.StockTransactions
            .Where(st => st.ReferenceId == id &&
                (st.ReferenceType == "SaleInvoice" || st.ReferenceType == "SaleInvoiceCancel" ||
                 st.ReferenceType == "PurchaseInvoice" || st.ReferenceType == "PurchaseInvoiceCancel" ||
                 st.ReferenceType == "SaleInvoiceEdit"))
            .ToListAsync();
        _db.StockTransactions.RemoveRange(stockTrans);

        var commissions = await _db.CommissionAssignments.Where(c => c.TransactionId == id).ToListAsync();
        _db.CommissionAssignments.RemoveRange(commissions);

        var payments = await _db.Payments.Where(p => p.TransactionId == id).ToListAsync();
        foreach (var p in payments)
        {
            var cashboxTrans = await _db.CashboxTransactions.Where(ct => ct.PaymentId == p.PaymentId).ToListAsync();
            _db.CashboxTransactions.RemoveRange(cashboxTrans);
        }
        _db.Payments.RemoveRange(payments);

        var details = await _db.TransactionDetails.Where(d => d.TransactionId == id).ToListAsync();
        _db.TransactionDetails.RemoveRange(details);
    }

    // ============================================================
    //  إضافة دفعة
    // ============================================================
    public async Task<(bool Success, string Message)> AddPaymentAsync(
        int transactionId, decimal amount, string method, int? cashBoxId,
        string? notes, string currentUserName)
    {
        if (amount <= 0) return (false, "المبلغ يجب أن يكون أكبر من صفر.");
        if (cashBoxId == null) return (false, "يرجى اختيار الخزينة.");

        var transaction = await _db.Transactions
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (transaction == null) return (false, "الفاتورة غير موجودة.");
        if (transaction.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن إضافة دفعة لفاتورة ملغية.");

        var remaining = transaction.GrandTotal - transaction.PaidAmount;
        if (amount > remaining)
            return (false, $"المبلغ أكبر من المتبقي ({remaining:N2}).");

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var payment = new Payment
            {
                TransactionId = transactionId,
                PaymentDate = DateTime.Now,
                Amount = amount,
                PaymentMethod = method,
                Notes = notes,
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            };
            _db.Payments.Add(payment);
            await _db.SaveChangesAsync();

            _db.CashboxTransactions.Add(new CashboxTransaction
            {
                CashBoxId = cashBoxId.Value,
                PaymentId = payment.PaymentId,
                ReferenceId = transactionId,
                ReferenceType = "SaleInvoice",
                TransactionType = "قبض",
                Amount = amount,
                TransactionDate = DateTime.Now,
                Notes = $"تحصيل فاتورة {transaction.ReferenceNumber}",
                CreatedBy = currentUserName,
                CreatedAt = DateTime.Now
            });

            transaction.PaidAmount += amount;
            transaction.InvoiceStatus = ComputeStatus(transaction.GrandTotal, transaction.PaidAmount);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            await _audit.LogAsync("Payments", "Insert",
                payment.PaymentId.ToString(), null, payment, currentUserName);

            // إشعار للدفعة
            var pct = transaction.GrandTotal == 0 ? 0 : Math.Round((amount / transaction.GrandTotal) * 100, 1);
            await SendInvoiceNotificationsAsync(transaction, currentUserName,
                $"تحصيل دفعة {amount:N2} ج ({pct}%) على فاتورة");

            return (true, "تم تسجيل الدفعة بنجاح.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}");
        }
    }

    // ============================================================
    //  Lookups
    // ============================================================
        public async Task<List<PartyLookupDto>> SearchPartiesAsync(string? search, int max = 20)
    {
        var query = _db.Parties.AsNoTracking().Where(p => p.IsActive == true);
        // مورّدو الخامات المميّزون لا يظهرون في بحث أطراف المبيعات.
        if (!MaterialGates.CanSeeMaterialsSuppliers(_http.HttpContext?.User))
            query = query.Where(p => !p.IsMaterialsSupplier);

        // جلب البيانات من الداتابيز أولاً
        var list = await query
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

        // ⭐ تطبيق البحث بالعربي في الذاكرة
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(p =>
                (p.PartyName ?? "").ContainsArabic(s) ||
                (p.Phone ?? "").ContainsArabic(s) ||
                (p.Phone2 ?? "").ContainsArabic(s))
                .ToList();
        }

        list = list.Take(max).ToList();

        var ids = list.Select(x => x.PartyId).ToList();
        var balances = await _db.AdditionalCharges
            .AsNoTracking()
            .Where(c => ids.Contains(c.PartyId ?? 0) && c.TransactionId == null)
            .GroupBy(c => c.PartyId)
            .Select(g => new { PartyId = g.Key, Total = g.Sum(x => x.ChargeAmount ?? 0) })
            .ToListAsync();

        foreach (var item in list)
        {
            item.AdvanceBalance = balances
                .FirstOrDefault(b => b.PartyId == item.PartyId)?.Total ?? 0;
        }

        return list;
    }

    // ⭐⭐⭐ منتجات العميل المختار فقط
        public async Task<List<ProductLookupDto>> SearchProductsForPartyAsync(
        int partyId, string? search, int max = 50, bool includeSelected = false)
    {
        var query = _db.Products.AsNoTracking()
            .Where(p => p.Customer == partyId);
        if (!includeSelected)
            query = query.Where(p => p.IsSelected == false || p.IsSelected == null);

        // جلب البيانات من الداتابيز أولاً
        var products = await query
            .OrderBy(p => p.ProductName)
            .Select(p => new ProductLookupDto
            {
                ProductId = p.ProductId,
                ProductName = p.ProductName,
                ProductDescription = p.ProductDescription,
                ImagePath = null,
                SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                SuggestedSalePrice = p.SuggestedSalePrice,
                SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                PurchasePriceCClass = p.PurchasePriceCClass,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceElite = p.PurchasePriceElite,
                AvailableStock = _db.StockLevels
                    .Where(s => s.ProductId == p.ProductId)
                    .Sum(s => (int?)s.Quantity) ?? 0,
                IsShowroomProduct = false,
                Period = p.Period,
                PricingType = p.PricingType
            })
            .ToListAsync();

        // ⭐ البحث بالعربي + بالكود (رقم المنتج)
        if (!string.IsNullOrWhiteSpace(search))
        {
            var numeric = int.TryParse(search.Trim(), out var searchId);
            products = products
                .Where(p => (p.ProductName ?? "").ContainsArabic(search) ||
                            (p.ProductDescription ?? "").ContainsArabic(search) ||
                            (numeric && p.ProductId == searchId))
                .ToList();
        }

        return products.Take(max).ToList();
    }

    public async Task<List<ProductLookupDto>> SearchAvailableSaleProductsAsync(int partyId, int warehouseId, string? search, int max = 200, int? searchWarehouseId = null, bool includeSelected = false)
    {
        var customerProducts = await SearchProductsForPartyAsync(partyId, search, int.MaxValue, includeSelected);

        var showroomProducts = await _db.Products.AsNoTracking()
            .Where(p => !p.Customer.HasValue)
            .OrderBy(p => p.ProductName)
            .Select(p => new ProductLookupDto
            {
                ProductId = p.ProductId,
                ProductName = p.ProductName,
                ProductDescription = p.ProductDescription,
                ImagePath = null,
                SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                SuggestedSalePrice = p.SuggestedSalePrice,
                SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                PurchasePriceCClass = p.PurchasePriceCClass,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceElite = p.PurchasePriceElite,
                // ⭐ نفس بحث المشتريات: الإجمالي في كل المخازن + رصيد مخزن الفاتورة في حقل منفصل
                AvailableStock = _db.StockLevels
                    .Where(s => s.ProductId == p.ProductId)
                    .Sum(s => (int?)s.Quantity) ?? 0,
                StockInInvoiceWarehouse = _db.StockLevels
                    .Where(s => s.ProductId == p.ProductId && s.WarehouseId == warehouseId)
                    .Sum(s => (int?)s.Quantity) ?? 0,
                IsShowroomProduct = true,
                IsWebsite = p.IsWebsite,
                Period = p.Period,
                PricingType = p.PricingType
            })
            .ToListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            showroomProducts = showroomProducts
                .Where(p => (p.ProductName ?? "").ContainsArabic(s) ||
                            (p.ProductDescription ?? "").ContainsArabic(s))
                .ToList();
        }

        // ⭐ فلتر «بحث في مخزن»: كل المنتجات تظهر — مرتبة برصيد المخزن المختار (الأوفر أولاً) — نفس فاتورة المشتريات
        if (searchWarehouseId.HasValue)
        {
            var qtyByWarehouse = (await _db.StockLevels.AsNoTracking()
                    .Where(s => s.WarehouseId == searchWarehouseId.Value)
                    .ToListAsync())
                .GroupBy(s => s.ProductId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            showroomProducts = showroomProducts
                .OrderByDescending(p => qtyByWarehouse.TryGetValue(p.ProductId, out var q) ? q : 0)
                .ThenBy(p => p.ProductName)
                .ToList();

            return customerProducts.Concat(showroomProducts).Take(max).ToList();
        }

        return customerProducts
            .Concat(showroomProducts)
            .OrderBy(p => p.IsShowroomProduct)
            .ThenBy(p => p.ProductName)
            .Take(max)
            .ToList();
    }

    public async Task<List<ProductLookupDto>> SearchLinkedSaleCustomerProductsAsync(int saleTransactionId, string? search, int max = 200)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var salePartyId = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionId == saleTransactionId && t.TransactionType == TransactionTypes.Sale)
            .Select(t => t.PartyId)
            .FirstOrDefaultAsync();
        if (salePartyId is not > 0)
            return new();

        var productIds = await db.TransactionDetails.AsNoTracking()
            .Where(d => d.TransactionId == saleTransactionId)
            .Select(d => d.ProductId)
            .Distinct()
            .ToListAsync();
        if (productIds.Count == 0)
            return new();

        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId) && p.Customer == salePartyId)
            .OrderBy(p => p.ProductName)
            .Select(p => new ProductLookupDto
            {
                ProductId = p.ProductId,
                ProductName = p.ProductName,
                ProductDescription = p.ProductDescription,
                ImagePath = null,
                SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                SuggestedSalePrice = p.SuggestedSalePrice,
                SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                PurchasePriceCClass = p.PurchasePriceCClass,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceElite = p.PurchasePriceElite,
                AvailableStock = db.StockLevels
                    .Where(s => s.ProductId == p.ProductId)
                    .Sum(s => (int?)s.Quantity) ?? 0,
                IsShowroomProduct = false,
                Period = p.Period,
                PricingType = p.PricingType
            })
            .ToListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var numeric = int.TryParse(search.Trim(), out var searchId);
            products = products
                .Where(p => (p.ProductName ?? "").ContainsArabic(search) ||
                            (p.ProductDescription ?? "").ContainsArabic(search) ||
                            (numeric && p.ProductId == searchId))
                .ToList();
        }

        return products.Take(max).ToList();
    }

    public async Task<decimal?> GetLastUnitPriceAsync(int productId, string transactionType, int? excludeTransactionId = null)
    {
        if (productId <= 0 || string.IsNullOrWhiteSpace(transactionType))
            return null;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var query =
            from d in db.TransactionDetails.AsNoTracking()
            join t in db.Transactions.AsNoTracking() on d.TransactionId equals t.TransactionId
            where d.ProductId == productId
                  && t.TransactionType == transactionType
                  && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                  && d.UnitPrice > 0
            select new { d.UnitPrice, t.TransactionDate, t.TransactionId, d.DetailId };

        if (excludeTransactionId is > 0)
            query = query.Where(x => x.TransactionId != excludeTransactionId.Value);

        var row = await query
            .OrderByDescending(x => x.TransactionDate)
            .ThenByDescending(x => x.TransactionId)
            .ThenByDescending(x => x.DetailId)
            .FirstOrDefaultAsync();
        return row == null ? null : row.UnitPrice;
    }

    public async Task<List<ProductLookupDto>> SearchShowroomProductsAsync(string? search, int max = 200, int? warehouseId = null, int? searchWarehouseId = null)
    {
        // ⭐ سياق مستقل من الـFactory: البحث بيتنادى مع كل ضغطة حرف — لا يجوز مشاركة الـcontext العام
        // (سبب خطأ "A second operation was started on this context instance" سابقاً)
        await using var db = await _dbFactory.CreateDbContextAsync();

        var query = db.Products.AsNoTracking()
            .Where(p => !p.Customer.HasValue);

        // تصفية مبدئية على مستوى SQL لتقليل الحمل (التنقيح العربي الدقيق بعد الجلب)
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var numeric = int.TryParse(term, out var searchId);
            query = query.Where(p =>
                p.ProductName.Contains(term) ||
                (p.ProductDescription != null && p.ProductDescription.Contains(term)) ||
                (numeric && p.ProductId == searchId));
        }

        var products = await query
            .OrderBy(p => p.ProductName)
            .Select(p => new ProductLookupDto
            {
                ProductId = p.ProductId,
                ProductName = p.ProductName,
                ProductDescription = p.ProductDescription,
                ImagePath = null,
                SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                SuggestedSalePrice = p.SuggestedSalePrice,
                SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                PurchasePriceCClass = p.PurchasePriceCClass,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceElite = p.PurchasePriceElite,
                // ⭐ الإجمالي في كل المخازن دائماً — مخزن الفاتورة يظهر في حقل منفصل
                AvailableStock = db.StockLevels
                    .Where(s => s.ProductId == p.ProductId)
                    .Sum(s => (int?)s.Quantity) ?? 0,
                StockInInvoiceWarehouse = warehouseId.HasValue
                    ? db.StockLevels
                        .Where(s => s.ProductId == p.ProductId && s.WarehouseId == warehouseId.Value)
                        .Sum(s => (int?)s.Quantity) ?? 0
                    : (int?)null,
                IsShowroomProduct = true,
                IsWebsite = p.IsWebsite,
                Period = p.Period,
                PricingType = p.PricingType
            })
            .ToListAsync();

        // ⭐ التنقيح بالعربي (همزات/تشكيل) + بالكود (رقم المنتج)
        if (!string.IsNullOrWhiteSpace(search))
        {
            var numeric = int.TryParse(search.Trim(), out var searchId);
            products = products
                .Where(p => (p.ProductName ?? "").ContainsArabic(search) ||
                            (p.ProductDescription ?? "").ContainsArabic(search) ||
                            (numeric && p.ProductId == searchId))
                .ToList();
        }

        var final = products.Take(max).ToList();

        // ⭐ توزيع الرصيد على المخازن — للمستخدم يعرف الصنف فين
        if (final.Count > 0)
        {
            var ids = final.Select(p => p.ProductId).ToList();
            var breakdown = await (from sl in db.StockLevels.AsNoTracking()
                                   join w in db.Warehouses.AsNoTracking() on sl.WarehouseId equals w.WarehouseId
                                   where ids.Contains(sl.ProductId) && sl.Quantity > 0 && w.IsActive == true
                                   select new { sl.ProductId, w.WarehouseName, w.WarehouseId, sl.Quantity })
                                  .ToListAsync();

            // ⭐ فلتر «مخزن محدد» (قرار المستخدم): كل المنتجات تظهر — مرتبة برصيد المخزن المختار (الأوفر أولاً)
            var qtyByProduct = new Dictionary<int, decimal>();
            if (searchWarehouseId.HasValue)
            {
                qtyByProduct = breakdown
                    .Where(b => b.WarehouseId == searchWarehouseId.Value)
                    .ToDictionary(b => b.ProductId, b => (decimal)b.Quantity);
                final = final
                    .OrderByDescending(p => qtyByProduct.TryGetValue(p.ProductId, out var q) ? q : 0)
                    .ToList();
            }

            foreach (var g in breakdown.GroupBy(b => b.ProductId))
            {
                var dtoRow = final.FirstOrDefault(p => p.ProductId == g.Key);
                if (dtoRow == null) continue;
                if (searchWarehouseId.HasValue && qtyByProduct.TryGetValue(g.Key, out var qSel))
                    dtoRow.StockInSearchWarehouse = (int)qSel;
                dtoRow.StockDetails = string.Join(" · ",
                    g.OrderByDescending(x => x.WarehouseId == searchWarehouseId)
                     .ThenByDescending(x => x.Quantity)
                     .Select(x => $"{x.WarehouseName}: {x.Quantity:0.##}"));
            }
        }

        return final;
    }

    public async Task<List<ProductLookupDto>> SearchQuotationStockProductsAsync(string? search, int max = 200)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var term = search?.Trim();
        var hasSearch = !string.IsNullOrWhiteSpace(term);
        var searchId = 0;
        var numeric = hasSearch && int.TryParse(term, out searchId);

        var query = db.Products.AsNoTracking()
            .Where(p => p.Customer == null || p.Customer == 0);

        List<ProductLookupDto> products;
        if (!hasSearch)
        {
            // عرض السعر لا يخصم ولا يحجز مخزوناً: الرصيد معلومة فقط، لا شرط لظهور المنتج العام.
            // أصحاب الرصيد الموجب أولاً حتى لا يضيعوا وسط الكتالوج، ثم الترتيب بالاسم.
            products = await query
                .OrderByDescending(p => (db.StockLevels
                    .Where(s => s.ProductId == p.ProductId)
                    .Sum(s => (int?)s.Quantity) ?? 0) > 0)
                .ThenBy(p => p.ProductName)
                .Take(max)
                .Select(p => new ProductLookupDto
                {
                    ProductId = p.ProductId,
                    ProductName = p.ProductName,
                    ProductDescription = p.ProductDescription,
                    ImagePath = null,
                    SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                    SuggestedSalePrice = p.SuggestedSalePrice,
                    SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                    PurchasePriceCClass = p.PurchasePriceCClass,
                    PurchasePrice = p.PurchasePrice,
                    PurchasePriceElite = p.PurchasePriceElite,
                    AvailableStock = db.StockLevels
                        .Where(s => s.ProductId == p.ProductId)
                        .Sum(s => (int?)s.Quantity) ?? 0,
                    IsShowroomProduct = true,
                    IsWebsite = p.IsWebsite,
                    Period = p.Period,
                    PricingType = p.PricingType
                })
                .ToListAsync();
        }
        else
        {
            var names = await query
                .Select(p => new
                {
                    p.ProductId,
                    p.ProductName,
                    p.ProductDescription,
                    AvailableStock = db.StockLevels
                        .Where(s => s.ProductId == p.ProductId)
                        .Sum(s => (int?)s.Quantity) ?? 0
                })
                .ToListAsync();

            var ids = names
                .Where(p => (p.ProductName ?? "").ContainsArabic(term!)
                            || (p.ProductDescription ?? "").ContainsArabic(term!)
                            || (numeric && p.ProductId == searchId))
                .OrderByDescending(p => p.AvailableStock > 0)
                .ThenBy(p => p.ProductName)
                .Take(max)
                .Select(p => p.ProductId)
                .ToList();

            if (ids.Count == 0)
                return new List<ProductLookupDto>();

            products = await db.Products.AsNoTracking()
                .Where(p => ids.Contains(p.ProductId))
                .Select(p => new ProductLookupDto
                {
                    ProductId = p.ProductId,
                    ProductName = p.ProductName,
                    ProductDescription = p.ProductDescription,
                    ImagePath = null,
                    SuggestedSalePriceCClass = p.SuggestedSalePriceCClass,
                    SuggestedSalePrice = p.SuggestedSalePrice,
                    SuggestedSalePriceElite = p.SuggestedSalePriceElite,
                    PurchasePriceCClass = p.PurchasePriceCClass,
                    PurchasePrice = p.PurchasePrice,
                    PurchasePriceElite = p.PurchasePriceElite,
                    AvailableStock = db.StockLevels
                        .Where(s => s.ProductId == p.ProductId)
                        .Sum(s => (int?)s.Quantity) ?? 0,
                    IsShowroomProduct = true,
                    IsWebsite = p.IsWebsite,
                    Period = p.Period,
                    PricingType = p.PricingType
                })
                .ToListAsync();

            var order = ids.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
            products = products.OrderBy(p => order.TryGetValue(p.ProductId, out var i) ? i : int.MaxValue).ToList();
        }

        if (products.Count > 0)
        {
            var ids = products.Select(p => p.ProductId).ToList();
            var breakdown = await (from sl in db.StockLevels.AsNoTracking()
                                   join w in db.Warehouses.AsNoTracking() on sl.WarehouseId equals w.WarehouseId
                                   where ids.Contains(sl.ProductId) && sl.Quantity > 0 && w.IsActive == true
                                   select new { sl.ProductId, w.WarehouseName, sl.Quantity })
                                  .ToListAsync();

            foreach (var g in breakdown.GroupBy(b => b.ProductId))
            {
                var row = products.FirstOrDefault(p => p.ProductId == g.Key);
                if (row == null) continue;
                row.StockDetails = string.Join(" · ",
                    g.OrderByDescending(x => x.Quantity)
                     .Select(x => $"{x.WarehouseName}: {x.Quantity:0.##}"));
            }
        }

        return products;
    }

    public async Task<List<Warehouse>> GetWarehousesAsync()
    {
        return await _db.Warehouses
            .AsNoTracking()
            .Include(w => w.Branch)
            .Where(w => w.IsActive == true)
            .OrderBy(w => w.Branch != null ? w.Branch.BranchNameAr : "")
            .ThenBy(w => w.WarehouseName)
            .ToListAsync();
    }

    public async Task<List<Warehouse>> GetWarehousesForUserAsync(string userName)
    {
        var preferredBranchId = await _db.Users
            .AsNoTracking()
            .Where(u => u.Username == userName)
            .Select(u => u.DefaultBranchId)
            .FirstOrDefaultAsync();

        if (!preferredBranchId.HasValue)
        {
            preferredBranchId = await _db.Users
                .AsNoTracking()
                .Where(u => u.Username == userName && u.EmployeeId.HasValue)
                .Join(_db.Employees.AsNoTracking(),
                    u => u.EmployeeId,
                    e => (int?)e.EmployeeId,
                    (u, e) => e.BranchId)
                .FirstOrDefaultAsync();
        }

        var warehouses = await _db.Warehouses
            .AsNoTracking()
            .Include(w => w.Branch)
            .Where(w => w.IsActive == true)
            .ToListAsync();

        return warehouses
            .OrderByDescending(w => preferredBranchId.HasValue && w.BranchId == preferredBranchId.Value)
            .ThenBy(w => w.Branch != null ? w.Branch.BranchNameAr : "")
            .ThenBy(w => w.WarehouseName)
            .ToList();
    }

    public async Task<List<CashBox>> GetCashBoxesAsync()
    {
        return await _db.CashBoxes
            .AsNoTracking()
            .OrderBy(c => c.CashBoxName)
            .ToListAsync();
    }

    // ============================================================
    //  جلب الموظف من اليوزر
    // ============================================================
    public async Task<int?> GetEmployeeIdByUserNameAsync(string userName)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => u.Username == userName && u.EmployeeId.HasValue)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
    }

    public async Task<string?> GetEmployeeNameByIdAsync(int employeeId)
    {
        return await _db.Employees
            .AsNoTracking()
            .Where(e => e.EmployeeId == employeeId)
            .Select(e => e.FullName)
            .FirstOrDefaultAsync();
    }

    // ============================================================
    //  الدفعات المقدمة
    // ============================================================
    public async Task<List<CustomerAdvanceDto>> GetCustomerAdvancesAsync(int partyId, bool unappliedOnly = true)
    {
        var query = _db.AdditionalCharges
            .AsNoTracking()
            .Where(c => c.PartyId == partyId);

        if (unappliedOnly)
            query = query.Where(c => c.TransactionId == null);

        return await query
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new CustomerAdvanceDto
            {
                ChargeId = c.ChargeId,
                PartyId = c.PartyId ?? 0,
                ChargeType = c.ChargeType,
                ChargeDescription = c.ChargeDescription,
                ChargeAmount = c.ChargeAmount ?? 0,
                Notes = c.Notes,
                CreatedBy = c.CreatedBy,
                CreatedAt = c.CreatedAt,
                IsApplied = c.TransactionId != null,
                AppliedToTransactionId = c.TransactionId,
                AppliedToReferenceNumber = c.TransactionId == null ? null :
                    _db.Transactions.Where(t => t.TransactionId == c.TransactionId)
                        .Select(t => t.ReferenceNumber).FirstOrDefault()
            })
            .ToListAsync();
    }

    public async Task<decimal> GetCustomerAdvanceBalanceAsync(int partyId)
    {
        return await _db.AdditionalCharges
            .AsNoTracking()
            .Where(c => c.PartyId == partyId && c.TransactionId == null)
            .SumAsync(c => (decimal?)(c.ChargeAmount ?? 0)) ?? 0;
    }

    public async Task<(bool Success, string Message, int? ChargeId)> AddCustomerAdvanceAsync(
        int partyId, decimal amount, string description, string? notes, string currentUserName)
    {
        if (amount <= 0) return (false, "المبلغ يجب أن يكون أكبر من صفر.", null);

        var party = await _db.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.PartyId == partyId);
        if (party == null) return (false, "العميل غير موجود.", null);

        // ⭐ الدفعات الجديدة تُسجل بالنوع الصريح Advance (ما عدا رسوم المعاينة)
        var chargeType = description == AdvanceChargeTypes.Inspection
            ? ChargeTypes.Inspection
            : ChargeTypes.Advance;

        var charge = new AdditionalCharge
        {
            PartyId = partyId,
            TransactionId = null,
            ChargeType = chargeType,
            ChargeDescription = description,
            ChargeAmount = amount,
            Status = ChargeStatuses.Paid,
            Notes = notes,
            CreatedBy = currentUserName,
            CreatedAt = DateTime.Now
        };

        _db.AdditionalCharges.Add(charge);
        await _db.SaveChangesAsync();

        var cashBoxId = await GetDefaultCashBoxIdAsync();
        _db.CashboxTransactions.Add(new CashboxTransaction
        {
            CashBoxId = cashBoxId,
            ReferenceId = charge.ChargeId,
            ReferenceType = "Charge",
            TransactionType = "قبض",
            Amount = amount,
            TransactionDate = DateTime.Now,
            Notes = $"تحصيل {amount:N2} ج - {description} - {party.PartyName}",
            CreatedBy = currentUserName,
            CreatedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();

        await _audit.LogAsync("AdditionalCharges", "Insert",
            charge.ChargeId.ToString(), null, charge, currentUserName);

        return (true, "تم تسجيل الدفعة المقدمة بنجاح.", charge.ChargeId);
    }

    public async Task<(bool Success, string Message)> DeleteCustomerAdvanceAsync(
        int chargeId, string currentUserName)
    {
        var charge = await _db.AdditionalCharges.FirstOrDefaultAsync(c => c.ChargeId == chargeId);
        if (charge == null) return (false, "الدفعة غير موجودة.");
        if (charge.TransactionId != null)
            return (false, "لا يمكن حذف دفعة تم تطبيقها على فاتورة.");

        _db.AdditionalCharges.Remove(charge);
        await _db.SaveChangesAsync();

        await _audit.LogAsync("AdditionalCharges", "Delete",
            chargeId.ToString(), charge, null, currentUserName);

        return (true, "تم حذف الدفعة المقدمة.");
    }

    // ============================================================
    //  Helpers
    // ============================================================
    private async Task<int> GetDefaultCashBoxIdAsync()
    {
        var cashBox = await _db.CashBoxes.AsNoTracking().FirstOrDefaultAsync();
        return cashBox?.CashBoxId ?? 1;
    }

    private async Task SendInvoiceNotificationsAsync(
        Transaction transaction, string actor, string action)
    {
        try
        {
            var partyName = await _db.Parties
                .Where(p => p.PartyId == transaction.PartyId)
                .Select(p => p.PartyName).FirstOrDefaultAsync() ?? "غير محدد";

            var title = "🧾 إشعار فاتورة";
            var message = $"{action}: {transaction.ReferenceNumber} للعميل {partyName} " +
                          $"بقيمة {transaction.GrandTotal:N2} ج بواسطة {actor}";

            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, actor,
                "sales/invoices", "Transactions", transaction.TransactionId);

            await _notify.NotifyRoleAsync(title, message, SystemRoles.AccountManager, actor,
                "sales/invoices", "Transactions", transaction.TransactionId);

            if (transaction.TransactionType == TransactionTypes.Sale)
            {
                await _notify.NotifyRoleAsync(title, message, SystemRoles.SalesManager, actor,
                    "sales/invoices", "Transactions", transaction.TransactionId);

                await _notify.NotifyRoleAsync(title, message, SystemRoles.GeneralManager, actor,
                    "sales/invoices", "Transactions", transaction.TransactionId);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[InvoiceService.Notify] {ex.Message}");
        }
    }

    // ⭐ إشعار طلب تعديل الفاتورة — كان يذهب لمدير الإنتاج، وبقرار المالك أصبح للإدارة:
    // الأدمن + مدير الحسابات + المدير العام (المدير العام حلّ محل مدير الإنتاج)
    private async Task SendInvoiceEditRequestNotificationAsync(Transaction transaction, string requester, string reason)
    {
        try
        {
            var partyName = await _db.Parties
                .Where(p => p.PartyId == transaction.PartyId)
                .Select(p => p.PartyName)
                .FirstOrDefaultAsync() ?? "غير محدد";

            var title = "🧾 طلب تعديل فاتورة";
            var message = $"طلب تعديل الفاتورة {transaction.ReferenceNumber} للعميل {partyName} بواسطة {requester}." +
                          $"\nالسبب: {reason}" +
                          "\nبرجاء مراجعة طلب التعديل من شاشة الفواتير.";

            await _notify.NotifyRoleAsync(title, message, SystemRoles.Admin, requester,
                "sales/invoices", "Transactions", transaction.TransactionId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.AccountManager, requester,
                "sales/invoices", "Transactions", transaction.TransactionId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.GeneralManager, requester,
                "sales/invoices", "Transactions", transaction.TransactionId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[InvoiceService.EditRequestNotify] {ex.Message}");
        }
    }

    private async Task SendProductionStartNotificationAsync(Transaction transaction, string actor)
    {
        try
        {
            if (transaction.TransactionType != TransactionTypes.Sale)
                return;

            var partyName = await _db.Parties
                .Where(p => p.PartyId == transaction.PartyId)
                .Select(p => p.PartyName)
                .FirstOrDefaultAsync() ?? "غير محدد";

            var title = "🏭 أمر تصنيع جديد";
            var message = $"تم إنشاء فاتورة بيع {transaction.ReferenceNumber} للعميل {partyName}. برجاء بدء التصنيع أو تحديد تاريخ الاستلام.";

            if (transaction.DueDate.HasValue)
                message += $"\nتاريخ الاستحقاق/الاستلام المتوقع: {transaction.DueDate.Value:yyyy/MM/dd}";

            await _notify.NotifyRoleAsync(
                title: title,
                message: message,
                role: SystemRoles.ProductionManager,
                createdBy: actor,
                formName: $"sales/invoices/{transaction.TransactionId}/job-order",
                relatedTable: "Transactions");

            await _notify.NotifyRoleAsync(
                title: title,
                message: message,
                role: "factory",
                createdBy: actor,
                formName: $"sales/invoices/{transaction.TransactionId}/job-order",
                relatedTable: "Transactions");

            await _notify.NotifyRoleAsync(
                title: title,
                message: message,
                role: SystemRoles.FactoryManager,
                createdBy: actor,
                formName: $"sales/invoices/{transaction.TransactionId}/job-order",
                relatedTable: "Transactions");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[InvoiceService.ProductionNotify] {ex.Message}");
        }
    }

    // ⭐ إشعار "أمر توريد جديد" عند إنشاء فاتورة شراء مباشرة للمعرض — يُوجَّه لأدوار المصنع/الإنتاج الثلاثة
    private async Task SendPurchaseSupplyNotificationAsync(Transaction transaction, string actor)
    {
        try
        {
            // ⭐ تفصيل المنتجات المطلوب إنتاجها (اسم × كمية) — جوهر أمر الإنتاج
            var items = await (from d in _db.TransactionDetails.AsNoTracking()
                               join pr in _db.Products.AsNoTracking() on d.ProductId equals pr.ProductId
                               where d.TransactionId == transaction.TransactionId
                               select new { pr.ProductName, d.Quantity })
                              .ToListAsync();

            var itemsCount = items.Count;
            var itemLines = items
                .Take(8)
                .Select(x => $"• {x.ProductName} — كمية {x.Quantity:0.##}")
                .ToList();
            var moreCount = itemsCount - itemLines.Count;
            var itemsBlock = itemsCount > 0
                ? "\n🧾 المنتجات المطلوب إنتاجها:\n" + string.Join("\n", itemLines)
                  + (moreCount > 0 ? $"\n• … و{moreCount} أصناف أخرى (التفاصيل في الفاتورة)" : "")
                : $"\nعدد الأصناف: {itemsCount}";

            var internalNames = await InternalBranchOrderService.DisplayNamesAsync(
                _db, new[] { transaction.TransactionId });
            var internalName = internalNames.TryGetValue(transaction.TransactionId, out var displayName)
                ? displayName : "طلب فرع داخلي";
            var title = "طلب فرع داخلي جديد من المصنع";
            var message = $"صدر {internalName} بفاتورة شراء {transaction.ReferenceNumber} بواسطة {actor}."
                          + itemsBlock
                          + (transaction.DueDate.HasValue
                              ? $"\n📅 تاريخ الاستلام المتوقع: {transaction.DueDate.Value:yyyy/MM/dd}"
                              : "")
                          + "\nراجعوا الجوب أوردر الداخلي وأسندوا مهندس التنفيذ؛ خطة الإنتاج تبدأ بعد اعتماد الفرع الطالب.";

            // ⭐ الضغط على الإشعار يفتح الجوب أوردر الداخلي للطلب
            var jobOrderForm = $"sales/invoices/{transaction.TransactionId}/job-order";
            await _notify.NotifyRoleAsync(title, message, SystemRoles.ProductionManager, actor,
                jobOrderForm, "Transactions", transaction.TransactionId);
            await _notify.NotifyRoleAsync(title, message, "factory", actor,
                jobOrderForm, "Transactions", transaction.TransactionId);
            await _notify.NotifyRoleAsync(title, message, SystemRoles.FactoryManager, actor,
                jobOrderForm, "Transactions", transaction.TransactionId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[InvoiceService.PurchaseSupplyNotify] {ex.Message}");
        }
    }

    private async Task SendInvoiceEditDecisionNotificationToRequesterAsync(Transaction transaction, bool approved, string reviewer, string? reviewNotes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(transaction.EditBy))
                return;

            if (string.Equals(transaction.EditBy, reviewer, StringComparison.OrdinalIgnoreCase))
                return;

            var partyName = await _db.Parties
                .Where(p => p.PartyId == transaction.PartyId)
                .Select(p => p.PartyName)
                .FirstOrDefaultAsync() ?? "غير محدد";

            var title = approved ? "✅ تمت الموافقة على طلب تعديل الفاتورة" : "❌ تم رفض طلب تعديل الفاتورة";
            var message = approved
                ? $"تمت الموافقة بواسطة {reviewer} على طلب تعديل الفاتورة {transaction.ReferenceNumber} للعميل {partyName}. يمكنك الآن فتح الفاتورة واستكمال التعديل."
                : $"تم رفض طلب تعديل الفاتورة {transaction.ReferenceNumber} للعميل {partyName} بواسطة {reviewer}.";

            if (!string.IsNullOrWhiteSpace(reviewNotes))
                message += approved
                    ? $"\nملاحظات المراجعة: {reviewNotes}"
                    : $"\nسبب / ملاحظات الرفض: {reviewNotes}";

            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: transaction.EditBy,
                createdBy: reviewer,
                formName: "sales/invoices",
                relatedTable: "Transactions",
                relatedId: transaction.TransactionId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[InvoiceService.EditDecisionNotify] {ex.Message}");
        }
    }

    // ⭐ تنبيه المرآة: قبل حفظ تعديل البيع — مقارنة أصناف العميل القديمة بالجديدة، ولو فيه فرق وفيه مرآة يرجع رقمها
    public async Task<int?> CheckMirrorSyncNeededAsync(int saleTransactionId, InvoiceFormDto dto)
    {
        try
        {
            if (dto.PartyId is null or 0) return null;

            var sale = await _db.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.TransactionId == saleTransactionId);
            if (sale == null || sale.TransactionType != TransactionTypes.Sale) return null;

            var customerProductIds = await _db.Products.AsNoTracking()
                .Where(p => p.Customer == dto.PartyId.Value)
                .Select(p => p.ProductId).ToListAsync();
            if (customerProductIds.Count == 0) return null;

            var oldCust = (await _db.TransactionDetails.AsNoTracking()
                    .Where(d => d.TransactionId == saleTransactionId
                             && customerProductIds.Contains(d.ProductId))
                    .ToListAsync())
                .GroupBy(d => d.ProductId)
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Quantity), 2));

            var newCust = dto.Items
                .Where(i => customerProductIds.Contains(i.ProductId))
                .GroupBy(i => i.ProductId)
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Quantity), 2));

            bool changed = oldCust.Count != newCust.Count
                || oldCust.Any(kv => !newCust.TryGetValue(kv.Key, out var q) || q != kv.Value);
            if (!changed) return null;

            var mirror = await _db.Transactions.AsNoTracking().FirstOrDefaultAsync(t =>
                t.ReferenceType == "MirrorOf:" + saleTransactionId
                && t.InvoiceStatus != InvoiceStatuses.Cancelled);
            return mirror?.TransactionId;
        }
        catch { return null; }
    }

    // ⭐ مزامنة المرآة أوتوماتيك — تطبق حالة فاتورة البيع الحالية على أصناف العميل في المرآة (كمية/استبدال/إضافة/حذف)
    public async Task<(bool Success, string Message)> SyncMirrorWithSaleAsync(int mirrorTransactionId, string currentUserName)
    {
        var mirror = await _db.Transactions.FirstOrDefaultAsync(t => t.TransactionId == mirrorTransactionId);
        if (mirror == null || mirror.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "فاتورة المرآة غير موجودة أو ملغاة.");
        if (string.IsNullOrWhiteSpace(mirror.ReferenceType) || !mirror.ReferenceType.StartsWith("MirrorOf:"))
            return (false, "هذه الفاتورة ليست مرآة لفاتورة بيع.");
        if (!int.TryParse(mirror.ReferenceType.Substring("MirrorOf:".Length), out var saleId))
            return (false, "رقم الفاتورة الأصل في المرجع غير صحيح.");

        var sale = await _db.Transactions.FirstOrDefaultAsync(t => t.TransactionId == saleId);
        if (sale == null) return (false, "فاتورة البيع الأصل غير موجودة.");

        using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var customerProductIds = await _db.Products
                .Where(p => p.Customer == sale.PartyId)
                .Select(p => p.ProductId).ToListAsync();

            var mirrorDetails = await _db.TransactionDetails
                .Where(d => d.TransactionId == mirror.TransactionId).ToListAsync();
            var mirrorCust = mirrorDetails
                .Where(d => customerProductIds.Contains(d.ProductId)).ToList();

            var saleCust = await _db.TransactionDetails.AsNoTracking()
                .Where(d => d.TransactionId == sale.TransactionId
                         && customerProductIds.Contains(d.ProductId))
                .ToListAsync();
            var saleGroups = saleCust.GroupBy(d => d.ProductId).Select(g => new
            {
                ProductId = g.Key,
                Qty = g.Sum(x => x.Quantity),
                Tier = NormalizePricingTier(g.First().PricingTier),
                AltId = g.First().SelectedAlternativeId
            }).ToList();

            var touchedIds = mirrorCust.Select(d => d.ProductId)
                .Concat(saleGroups.Select(x => x.ProductId)).Distinct().ToList();
            var products = touchedIds.Count > 0
                ? await _db.Products.Where(p => touchedIds.Contains(p.ProductId)).ToListAsync()
                : new List<Product>();
            var altIds = saleGroups.Where(x => x.AltId.HasValue)
                .Select(x => x.AltId!.Value).Distinct().ToList();
            var alternatives = altIds.Count > 0
                ? await _db.ProductFactoryAlternatives.Where(a => altIds.Contains(a.AlternativeId)).ToListAsync()
                : new List<ProductFactoryAlternative>();

            decimal mirrorDelta = 0m;
            var auditLines = new List<string>();

            // 1) أصناف اتشالت من البيع → تُحذف من المرآة + يترد كميتها من المخزون
            foreach (var d in mirrorCust.Where(md => saleGroups.All(sg => sg.ProductId != md.ProductId)).ToList())
            {
                var qty = (int)Math.Round(d.Quantity);
                await UpdateStockAsync(d.ProductId, mirror.WarehouseId, -qty, mirror.TransactionId,
                    d.UnitPrice, currentUserName, "PurchaseInvoice");
                mirrorDelta -= d.TotalAmount ?? 0m;
                auditLines.Add($"حذف المنتج #{d.ProductId} × {qty}");
                _db.TransactionDetails.Remove(d);
            }

            // 2) أصناف مشتركة → مزامنة الكمية (والتير/البديل/السعر لو اتغيروا)
            foreach (var d in mirrorCust)
            {
                var s = saleGroups.FirstOrDefault(x => x.ProductId == d.ProductId);
                if (s == null) continue;
                if (Math.Round(d.Quantity, 2) == Math.Round(s.Qty, 2)
                    && d.PricingTier == s.Tier && d.SelectedAlternativeId == s.AltId) continue;

                var price = ComputeMirrorUnitPrice(s.Tier, s.AltId,
                    products.FirstOrDefault(p => p.ProductId == d.ProductId),
                    alternatives.FirstOrDefault(a => a.AlternativeId == s.AltId));
                var qtyDelta = (int)Math.Round(s.Qty - d.Quantity);
                var oldTotal = d.TotalAmount ?? 0m;
                d.Quantity = s.Qty;
                d.PricingTier = s.Tier;
                d.SelectedAlternativeId = s.AltId;
                d.UnitPrice = price;
                d.TotalAmount = Math.Round(s.Qty * price, 2);
                mirrorDelta += (d.TotalAmount ?? 0m) - oldTotal;
                if (qtyDelta != 0)
                    await UpdateStockAsync(d.ProductId, mirror.WarehouseId, qtyDelta, mirror.TransactionId,
                        price, currentUserName, "PurchaseInvoice");
                auditLines.Add($"كمية المنتج #{d.ProductId} → {s.Qty}");
            }

            // 3) أصناف جديدة في البيع → تُضاف للمرآة بسعر الباقة + تدخل المخزون
            foreach (var s in saleGroups.Where(sg => mirrorCust.All(md => md.ProductId != sg.ProductId)))
            {
                var price = ComputeMirrorUnitPrice(s.Tier, s.AltId,
                    products.FirstOrDefault(p => p.ProductId == s.ProductId),
                    alternatives.FirstOrDefault(a => a.AlternativeId == s.AltId));
                var det = new TransactionDetail
                {
                    TransactionId = mirror.TransactionId,
                    ProductId = s.ProductId,
                    Quantity = s.Qty,
                    UnitPrice = price,
                    TotalAmount = Math.Round(s.Qty * price, 2),
                    SelectedAlternativeId = s.AltId,
                    PricingTier = s.Tier,
                    Notes = $"[{s.Tier}] - مزامنة مع فاتورة البيع {sale.ReferenceNumber}"
                };
                _db.TransactionDetails.Add(det);
                mirrorDelta += det.TotalAmount ?? 0m;
                await UpdateStockAsync(s.ProductId, mirror.WarehouseId, +(int)Math.Round(s.Qty),
                    mirror.TransactionId, price, currentUserName, "PurchaseInvoice");
                auditLines.Add($"إضافة المنتج #{s.ProductId} × {s.Qty}");
            }

            if (auditLines.Count == 0)
            {
                await tx.RollbackAsync();
                return (false, "لا توجد فروق — المرآة متزامنة بالفعل مع فاتورة البيع.");
            }

            mirror.TotalAmount = Math.Max(0m, mirror.TotalAmount + mirrorDelta);
            mirror.NetTotalAmount = mirror.TotalAmount;
            mirror.GrandTotal = mirror.TotalAmount;
            var syncNote = $"مزامنة تلقائية {DateTime.Now:yyyy-MM-dd HH:mm}: {string.Join("، ", auditLines)}";
            mirror.Notes = string.IsNullOrWhiteSpace(mirror.Notes) ? syncNote : mirror.Notes + " | " + syncNote;

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, $"تمت مزامنة المرآة #{mirror.TransactionId} مع فاتورة البيع بنجاح ({auditLines.Count} تغيير).");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (false, "فشلت المزامنة: " + UserFacingError.Message(ex));
        }
    }

    // سعر شراء صنف المرآة — نفس منطق GetPurchasePriceByTier (البديل المصنعي أولاً ثم المنتج)
    private static decimal ComputeMirrorUnitPrice(string tier, int? altId, Product? p, ProductFactoryAlternative? alt)
    {
        if (alt != null)
            return tier switch
            {
                var t when t == PricingTiers.CClass => alt.PurchasePriceCClass ?? 0m,
                var t when t == PricingTiers.Elite => alt.PurchasePriceElite ?? alt.PurchasePricePremium ?? 0m,
                _ => alt.PurchasePricePremium ?? 0m
            };
        if (p == null) return 0m;
        return tier switch
        {
            var t when t == PricingTiers.CClass => p.PurchasePriceCClass ?? 0m,
            var t when t == PricingTiers.Elite => p.PurchasePriceElite ?? p.PurchasePrice ?? 0m,
            _ => p.PurchasePrice ?? 0m
        };
    }

    private static string NormalizePricingTier(string? tier)
    {
        if (string.Equals(tier, PricingTiers.CClass, StringComparison.OrdinalIgnoreCase))
            return PricingTiers.CClass;

        if (string.Equals(tier, PricingTiers.Elite, StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Elite;

        return PricingTiers.Premium;
    }

    private static string ExtractPricingTierFromNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return PricingTiers.Premium;

        if (notes.StartsWith($"[{PricingTiers.CClass}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.CClass;

        if (notes.StartsWith($"[{PricingTiers.Elite}]", StringComparison.OrdinalIgnoreCase))
            return PricingTiers.Elite;

        return PricingTiers.Premium;
    }

    private static decimal GetPurchasePriceByTier(InvoiceItemDto item, string tier)
    {
        if (item.SelectedAlternativeId.HasValue)
        {
            return tier switch
            {
                var t when t == PricingTiers.CClass => item.AlternativePurchasePriceCClass ?? 0m,
                var t when t == PricingTiers.Elite => item.AlternativePurchasePriceElite ?? item.AlternativePurchasePricePremium ?? 0m,
                _ => item.AlternativePurchasePricePremium ?? 0m
            };
        }

        return tier switch
        {
            var t when t == PricingTiers.CClass => item.PurchasePriceCClass ?? 0m,
            var t when t == PricingTiers.Elite => item.PurchasePriceElite ?? item.PurchasePricePremium ?? 0m,
            _ => item.PurchasePricePremium ?? 0m
        };
    }

    private (bool IsValid, string Message) ValidateInvoice(InvoiceFormDto dto)
    {
        if (dto.PartyId == null || dto.PartyId == 0)
            return (false, "يرجى اختيار العميل.");
        if (dto.WarehouseId == null || dto.WarehouseId == 0)
            return (false, "يرجى اختيار المخزن.");
        if (dto.Items == null || !dto.Items.Any())
            return (false, "يجب إضافة صنف واحد على الأقل.");
        if (dto.Items.Any(i => i.ProductId == 0))
            return (false, "هناك صنف بدون منتج محدد.");
        if (dto.Items.Any(i => i.Quantity <= 0))
            return (false, "يجب أن تكون الكمية أكبر من صفر لكل صنف.");
        if (dto.Items.Any(i => i.UnitPrice < 0))
            return (false, "السعر لا يمكن أن يكون سالباً.");

        return (true, "");
    }

    private void CalculateTotals(InvoiceFormDto dto)
    {
        dto.TotalAmount = Math.Round(dto.Items.Sum(i => i.TotalAmount), 2);

        // ⭐ قاعدة المستخدم: الصيغة المُدخلة هي اللي تثبت —
        // خصم كقيمة يُحفظ قيمة (بلا نسبة مشتقة)، وخصم كنسبة يُحفظ نسبة (بلا تقريب).
        var amountEntered = dto.DiscountEntryMode == "amount"
            || (dto.DiscountEntryMode == null && dto.DiscountAmount.HasValue && dto.DiscountAmount.Value > 0
                && !(dto.DiscountPercentage.HasValue && dto.DiscountPercentage.Value > 0));

        if (amountEntered && dto.DiscountAmount.HasValue && dto.DiscountAmount.Value > 0)
        {
            var amt = Math.Round(Math.Min(Math.Max(dto.DiscountAmount.Value, 0m), dto.TotalAmount), 2);
            dto.DiscountAmount = amt;
            dto.DiscountPercentage = null;   // قيمة فقط — لا تُشتق نسبة
        }
        else if (dto.DiscountPercentage.HasValue && dto.DiscountPercentage.Value > 0)
        {
            var pct = Math.Min(Math.Max(dto.DiscountPercentage.Value, 0m), 100m);
            var amt = Math.Round(dto.TotalAmount * (pct / 100m), 2);
            if (amt > dto.TotalAmount) amt = dto.TotalAmount;
            dto.DiscountPercentage = pct;
            dto.DiscountAmount = amt;
        }
        else
        {
            dto.DiscountAmount = 0;
            dto.DiscountPercentage = null;
        }

        dto.NetTotalAmount = dto.TotalAmount - (dto.DiscountAmount ?? 0);
        dto.TotalChargesAmount = Math.Round(dto.Charges.Sum(c => c.ChargeAmount), 2);
        dto.GrandTotal = (dto.NetTotalAmount ?? 0) + dto.TotalChargesAmount;
    }

    private string ComputeStatus(decimal grandTotal, decimal paid)
    {
        if (paid >= grandTotal && grandTotal > 0) return InvoiceStatuses.Paid;
        if (paid > 0) return InvoiceStatuses.PartiallyPaid;
        return InvoiceStatuses.Open;
    }

    private async Task UpdateStockAsync(int productId, int warehouseId, int qtyChange,
        int referenceId, decimal unitPrice, string user, string referenceType)
    {
        var stock = await _db.StockLevels
            .FirstOrDefaultAsync(s => s.ProductId == productId && s.WarehouseId == warehouseId);

        if (stock == null)
        {
            stock = new StockLevel
            {
                ProductId = productId,
                WarehouseId = warehouseId,
                Quantity = qtyChange,
                CreatedBy = user,
                CreatedAt = DateTime.Now,
                LastUpdatedAt = DateTime.Now
            };
            _db.StockLevels.Add(stock);
        }
        else
        {
            stock.Quantity += qtyChange;
            stock.LastUpdatedAt = DateTime.Now;
        }

        _db.StockTransactions.Add(new StockTransaction
        {
            ProductId = productId,
            WarehouseId = warehouseId,
            TransactionType = qtyChange < 0 ? "Out" : "In",
            Quantity = Math.Abs(qtyChange),
            TransactionDate = DateTime.Now,
            ReferenceId = referenceId,
            ReferenceType = referenceType,
            UnitPrice = unitPrice,
            TotalAmount = unitPrice * Math.Abs(qtyChange),
            CreatedBy = user,
            CreatedAt = DateTime.Now
        });

        await _db.SaveChangesAsync();
    }
}
