namespace COCOBOLOERPNEW.DTOs;

// ============================
// DTO لقائمة الفواتير
// ============================
public class InvoiceListDto
{
    public int TransactionId { get; set; }
    public string? ReferenceNumber { get; set; }
    public DateTime TransactionDate { get; set; }
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public string? PartyPhone { get; set; }
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public int? EmpId { get; set; }
    public string? EmpName { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? NetTotalAmount { get; set; }
    public decimal TotalChargesAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Remaining => GrandTotal - PaidAmount;
    public decimal PaidPercentage => GrandTotal == 0 ? 0 : Math.Round((PaidAmount / GrandTotal) * 100, 1);

    // ⭐ ربح فاتورة البيع — Admin/AccountManager فقط (null لغيرهم) — بدون الرسوم: صافي الأصناف − التكلفة
    public decimal? TotalCost { get; set; }
    public decimal? GrossProfit { get; set; }
    public decimal? ProfitMarginPercentage { get; set; }

    public string? PaymentMethod { get; set; }
    public string? InvoiceStatus { get; set; }
    public bool? IsDelivered { get; set; }

    // ⭐ التسليم الجزئي (فواتير البيع): بدأ تسليمها بأحداث ولم تكتمل بعد —
    // تُملأ دفعة واحدة لقائمة الصفحة من ملخصات أحداث التسليم (بلا N+1)
    public bool IsPartiallyDelivered { get; set; }
    public decimal DeliveredQty { get; set; }
    public decimal InvoicedQty { get; set; }

    public DateTime? DueDate { get; set; }
    public int ItemsCount { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? EditReason { get; set; }
    public string? EditBy { get; set; }
    public DateTime? EditAt { get; set; }
    public string? EditReviewedBy { get; set; }
    public DateTime? EditReviewedAt { get; set; }
    public string? EditReviewNotes { get; set; }
    public int? EditStatus { get; set; }
    public DateTime? EditRequestDate { get; set; }
    public string? EditDone { get; set; }
}

// ============================
// DTO للفورم (إضافة / تعديل)
// ============================
public class InvoiceFormDto
{
    public int TransactionId { get; set; }
    public string? ReferenceNumber { get; set; }
    public DateTime TransactionDate { get; set; } = DateTime.Now;
    public int? PartyId { get; set; }
    public string? PartyName { get; set; }
    public int? WarehouseId { get; set; }
    public int? BranchId { get; set; }
    public int? OpportunityId { get; set; }
    public int? EmpId { get; set; }
    public string? EmpName { get; set; }
    public DateTime? DueDate { get; set; }
    public string TransactionType { get; set; } = "Sale";
    public string? ReferenceType { get; set; }   // MirrorOf:x لفواتير الشراء المرآة — يمنع حذف الأصناف في الواجهة
    // ⭐ سبب التعديل الكامل (إلزامي — Admin/AccountManager فقط)
    public string? FullEditReason { get; set; }
    // ⭐ رسوم إضافية جديدة تُضاف من داخل التعديل الكامل (فوق قيمة الفاتورة فقط — بدون معاينة/مقدم)
    public List<InvoiceChargeDto> NewCharges { get; set; } = new();

    public decimal TotalAmount { get; set; }
    public decimal? DiscountPercentage { get; set; }
    public decimal? DiscountAmount { get; set; }
    public string? DiscountEntryMode { get; set; }   // "percent" | "amount" — الصيغة المُدخلة تُحفظ كما هي
    public decimal? NetTotalAmount { get; set; }
    public decimal TotalChargesAmount { get; set; }
    public decimal GrandTotal { get; set; }

    public decimal PaidAmount { get; set; }
    public decimal AppliedAdvanceAmount { get; set; }
    public string? PaymentMethod { get; set; } = "InstaPay";
    public int? CashBoxId { get; set; }

    public string? Notes { get; set; }
    public string? InvoiceStatus { get; set; } = "Open";
    public bool? IsDelivered { get; set; } = false;
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? EditReason { get; set; }
    public string? EditBy { get; set; }
    public DateTime? EditAt { get; set; }
    public string? EditReviewedBy { get; set; }
    public DateTime? EditReviewedAt { get; set; }
    public string? EditReviewNotes { get; set; }
    public int? EditStatus { get; set; }
    public DateTime? EditRequestDate { get; set; }
    public string? EditDone { get; set; }

    public List<InvoiceItemDto> Items { get; set; } = new();
    public List<InvoiceChargeDto> Charges { get; set; } = new();
    public List<int> SelectedAdvanceChargeIds { get; set; } = new();

    public int? MirrorPurchaseTransactionId { get; set; }
    public string? MirrorPurchaseReferenceNumber { get; set; }
}

// ============================
// صنف داخل الفاتورة
// ============================
public class InvoiceItemDto
{
    public int DetailId { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }
    public string? ProductDescription { get; set; }
    public string? ProductImagePath { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal TotalAmount => Math.Round(Quantity * UnitPrice, 2);
    public string? Notes { get; set; }
    public int? AvailableStock { get; set; }
    public bool IsShowroomProduct { get; set; }

    // ⭐ جدولة تسليم البند: التاريخ الخاص لا يُخزَّن إلا مع DeliveryDateIsCustom،
    // وإلا فالبند وارث لتاريخ استحقاق الفاتورة ويتحرك معه (DeliveryScheduleResolver)
    public DateTime? DeliveryDate { get; set; }
    public bool DeliveryDateIsCustom { get; set; }

    public int? SelectedAlternativeId { get; set; }
    public string? SelectedAlternativeName { get; set; }
    public string? SelectedAlternativeSummary { get; set; }

    // Pricing Tier
    public string PricingTier { get; set; } = PricingTiers.Premium;

    // الأسعار المتاحة من المنتج
    public decimal? SalePriceCClass { get; set; }
    public decimal? SalePricePremium { get; set; }
    public decimal? SalePriceElite { get; set; }
    public decimal? PurchasePriceCClass { get; set; }
    public decimal? PurchasePricePremium { get; set; }
    public decimal? PurchasePriceElite { get; set; }
    public int? Period { get; set; }

    // أسعار البديل المختار إن وجد
    public decimal? AlternativeSalePriceCClass { get; set; }
    public decimal? AlternativeSalePricePremium { get; set; }
    public decimal? AlternativeSalePriceElite { get; set; }
    public decimal? AlternativePurchasePriceCClass { get; set; }
    public decimal? AlternativePurchasePricePremium { get; set; }
    public decimal? AlternativePurchasePriceElite { get; set; }
    public int? AlternativePeriod { get; set; }
}

// ============================
// رسوم إضافية داخل الفاتورة
// ============================
public class InvoiceChargeDto
{
    public int ChargeId { get; set; }
    public string? ChargeDescription { get; set; }
    public decimal ChargeAmount { get; set; }
    public string? ChargeType { get; set; }
    public string? Notes { get; set; }
}

// ============================
// دفعة مقدمة لعميل
// ============================
public class CustomerAdvanceDto
{
    public int ChargeId { get; set; }
    public int PartyId { get; set; }
    public string? ChargeType { get; set; }
    public string? ChargeDescription { get; set; }
    public decimal ChargeAmount { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? CreatedAt { get; set; }
    public bool IsApplied { get; set; }
    public int? AppliedToTransactionId { get; set; }
    public string? AppliedToReferenceNumber { get; set; }

    // ⭐ الاسم العربي للنوع (للعرض في Dialog التحويل)
    public string ChargeTypeName
        => ChargeTypes.All.TryGetValue(ChargeType ?? "", out var name) ? name : "رسوم أخرى";

    // ⭐ هل تُحدد تلقائياً عند تحويل عرض السعر؟ (رسوم المعاينة والدفعات المقدمة الصريحة فقط)
    public bool AutoApplyOnConvert => ChargeTypes.AddsToPaid(ChargeType);
}

// ============================
// تفاصيل الفاتورة للعرض
// ============================
public class InvoiceDetailsDto
{
    public InvoiceFormDto Invoice { get; set; } = new();
    public List<PaymentHistoryDto> Payments { get; set; } = new();

    // ⭐ ربح فاتورة البيع — Admin/AccountManager فقط (null لغيرهم) — بدون الرسوم
    public decimal? TotalCost { get; set; }
    public decimal? GrossProfit { get; set; }
    public decimal? ProfitMarginPercentage { get; set; }
}

public class PaymentHistoryDto
{
    public int PaymentId { get; set; }
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public string? PaymentMethod { get; set; }
    public string? CashBoxName { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public decimal Percentage { get; set; }  // النسبة من الإجمالي
}

// ============================
// فلتر الفواتير
// ============================
public class InvoiceFilterDto
{
    public string? SearchText { get; set; }
    public int? PartyId { get; set; }
    public int? WarehouseId { get; set; }
    // ⭐ فلتر الموظف (البائع) — لفواتير البيع فقط
    public int? EmployeeId { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public string? InvoiceStatus { get; set; }
    public string? PaymentMethod { get; set; }
    public bool? IsDelivered { get; set; }
    public bool? HasRemaining { get; set; }
    public bool? IsOverdue { get; set; }
    // شراء مباشر من المصنع، مش مرآة فاتورة بيع. null = الكل.
    public bool? IsDirectFactoryPurchase { get; set; }
    public string TransactionType { get; set; } = "Sale";
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string SortBy { get; set; } = "TransactionDate";
    public bool SortDescending { get; set; } = true;
}

// ⭐ عنصر قائمة فلتر الموظف
public class InvoiceEmployeeDto
{
    public int EmployeeId { get; set; }
    public string FullName { get; set; } = "";
}

// ============================
// إحصائيات الفواتير
// ============================
public class InvoiceStatsDto
{
    public int TotalCount { get; set; }
    public decimal TotalSales { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal TotalRemaining { get; set; }
    public int TodayCount { get; set; }
    public decimal TodaySales { get; set; }
    public int OpenCount { get; set; }
    public int OverdueCount { get; set; }
}

// ============================
// لـ Autocomplete العميل
// ============================
public class PartyLookupDto
{
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public string? Phone { get; set; }
    public string? Phone2 { get; set; }
    public string? City { get; set; }
    public decimal AdvanceBalance { get; set; }
}

// ============================
// لـ Autocomplete المنتج
// ============================
public class ProductLookupDto
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? ProductDescription { get; set; }
    public string? ImagePath { get; set; }
    public decimal? SuggestedSalePriceCClass { get; set; }
    public decimal? SuggestedSalePrice { get; set; }
    public decimal? SuggestedSalePriceElite { get; set; }
    public decimal? PurchasePriceCClass { get; set; }
    public decimal? PurchasePrice { get; set; }
    public decimal? PurchasePriceElite { get; set; }
    public int AvailableStock { get; set; }                     // الإجمالي في كل المخازن
    public int? StockInInvoiceWarehouse { get; set; }           // الموجود تحديداً في مخزن الفاتورة (وجهة التسليم)
    public int? StockInSearchWarehouse { get; set; }            // رصيده في مخزن البحث المختار (الفلتر)
    public bool IsWebsite { get; set; }                         // 🌐 منتجات الموقع
    public string? StockDetails { get; set; }   // توزيع الرصيد على المخازن: «المعرض: 3 · المخزن الرئيسي: 5»
    public bool IsShowroomProduct { get; set; }
    public string? PricingType { get; set; }
    public int? Period { get; set; }
}

// ============================
// طباعة الفاتورة
// ============================
public class InvoicePrintDto
{
    public InvoiceFormDto Invoice { get; set; } = new();
    public List<PaymentHistoryDto> Payments { get; set; } = new();

    // بيانات الشركة
    public string? CompanyName { get; set; }
    public string? CompanyPhone { get; set; }
    public string? CompanyAddress { get; set; }
    public string? CompanyTaxNumber { get; set; }
    public string? CompanyLogo { get; set; }

    // بيانات العميل الكاملة
    public string? CustomerAddress { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? CustomerCity { get; set; }
}

// ============================
// ثوابت
// ============================
public static class InvoiceStatuses
{
    public const string Open = "Open";
    public const string PartiallyPaid = "PartiallyPaid";
    public const string Paid = "Paid";
    public const string Cancelled = "Cancelled";

    public static readonly Dictionary<string, string> All = new()
    {
        { Open, "مفتوحة" },
        { PartiallyPaid, "مدفوعة جزئياً" },
        { Paid, "مدفوعة بالكامل" },
        { Cancelled, "ملغية" }
    };
}

// ⭐ سجل تعديلات الفاتورة (Drawer)
public class InvoiceEditHistoryDto
{
    public int TransactionId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? EditStatus { get; set; }
    public string? EditReason { get; set; }
    public string? EditBy { get; set; }
    public DateTime? EditAt { get; set; }
    public string? EditDone { get; set; }
    public List<InvoiceAuditEntryDto> Entries { get; set; } = new();
}

public class InvoiceAuditEntryDto
{
    public long AuditId { get; set; }
    public string ActionType { get; set; } = "";
    public DateTime? ActionDate { get; set; }
    public string? LoginName { get; set; }
    public string? OldData { get; set; }
    public string? NewData { get; set; }
    public bool CanRestore { get; set; }
    public string? Reason { get; set; }
}

// ⭐ نسخة محفوظة في الـ Audit (للاسترجاع)
public class InvoiceSnapshotDto
{
    public string? Reason { get; set; }
    public decimal? TotalAmount { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? DiscountPercentage { get; set; }
    public decimal? NetTotalAmount { get; set; }
    public decimal? GrandTotal { get; set; }
    public decimal? TotalChargesAmount { get; set; }
    public int? WarehouseId { get; set; }
    public DateTime? TransactionDate { get; set; }
    public DateTime? DueDate { get; set; }
    public string? PaymentMethod { get; set; }
    public bool? IsDelivered { get; set; }
    public string? Notes { get; set; }
    public int? OpportunityId { get; set; }
    public List<InvoiceSnapshotItemDto> Items { get; set; } = new();
}

public class InvoiceSnapshotItemDto
{
    public int DetailId { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string? PricingTier { get; set; }
    public int? SelectedAlternativeId { get; set; }

    // ⭐ جدولة تسليم البند (للنسخ المحفوظة بعد هذه الميزة؛ النسخ الأقدم بلا الحقلين
    // فتُقرأ «وارثة» — وهي حالتها الحقيقية وقت حفظها قبل وجود الميزة)
    public DateTime? DeliveryDate { get; set; }
    public bool DeliveryDateIsCustom { get; set; }
}

// ⭐ نسخة تعديل الهيدر العادي (حركات Update القديمة)
public class InvoiceHeaderSnapshotDto
{
    public string? Notes { get; set; }
    public DateTime? DueDate { get; set; }
    public bool? IsDelivered { get; set; }
    public string? PaymentMethod { get; set; }
}

public static class InvoiceEditStatuses
{
    public const int None = 0;
    public const int Pending = 1;
    public const int Approved = 2;
    public const int Rejected = 3;
    public const int Edited = 4;
}

public static class TransactionTypes
{
    public const string Sale = "Sale";
    public const string Purchase = "Purchase";
    public const string SaleReturn = "SaleReturn";
    public const string PurchaseReturn = "PurchaseReturn";
}

public static class PaymentMethods
{
    public const string Cash = "Cash";
    public const string Bank = "Bank";
    public const string Visa = "Visa";
    public const string InstaPay = "InstaPay";
    public const string Credit = "Credit";
    public const string Advance = "Advance";
    public const string Other = "Other";

    public static readonly Dictionary<string, string> All = new()
    {
        { Cash, "نقدى" },
        { Bank, "تحويل بنكى" },
        { Visa, "فيزا" },
        { InstaPay, "InstaPay" },
        { Credit, "آجل" },
        { Advance, "دفعة مقدمة" },
        { Other, "أخرى" }
    };

    // ⭐ طرق الدفع المتاحة للاختيار اليدوي في الشاشات
    // (Advance مستثنى لأنه يُنشأ تلقائياً فقط عند تطبيق دفعة مقدمة على فاتورة)
    public static readonly Dictionary<string, string> Selectable = new()
    {
        { Cash, "نقدى" },
        { Bank, "تحويل بنكى" },
        { Visa, "فيزا" },
        { InstaPay, "InstaPay" },
        { Credit, "آجل" },
        { Other, "أخرى" }
    };
}

public static class AdvanceChargeTypes
{
    public const string Inspection = "رسوم معاينة";
    public const string Deposit = "عربون";
    public const string Other = "دفعة مقدمة";
}

public static class PricingTiers
{
    public const string CClass = "CClass";
    public const string Premium = "Premium";
    public const string Elite = "Elite";

    public static readonly Dictionary<string, string> All = new()
    {
        { CClass, "ستاندرد" },
        { Premium, "بريميوم" },
        { Elite, "إيليت" }
    };

    public static readonly Dictionary<string, int> Order = new()
    {
        { CClass, 1 },
        { Premium, 2 },
        { Elite, 3 }
    };
}

public static class QuotationPricingModes
{
    public const string CClass = PricingTiers.CClass;
    public const string Premium = PricingTiers.Premium;
    public const string Elite = PricingTiers.Elite;
    public const string Mixed = "Mixed";

    public static readonly Dictionary<string, string> All = new()
    {
        { CClass, "ستاندرد" },
        { Premium, "بريميوم" },
        { Elite, "إيليت" },
        { Mixed, "مختلط" }
    };
}

public static class SystemConstants
{
    public const int DefaultSupplierId = 11;

    // النسب الجاهزة للدفع
    public static readonly int[] QuickPayPercentages = { 70, 20, 10 };
}

// ============================
// أدوار النظام (لإرسال الإشعارات)
// ============================
public static class SystemRoles
{
    public const string Admin = "Admin";
    public const string SalesManager = "SalesManager";
    public const string GeneralManager = "GeneralManager";
    public const string Sales = "Sales";
    public const string AccountManager = "AccountManager";
    public const string HrManager = "HrManager";
    public const string HrOperation = "HrOperation";
    public const string Account = "Account";
    public const string SocialManager = "SocialManager";
    public const string ProductionManager = "ProductionManager";
    public const string ProductionOfficer = "ProductionOfficer";
    public const string MaterialStorekeeper = "MaterialStorekeeper";
    public const string PlanningManager = "PlanningManager";
    public const string FactoryManager = "FactoryManager";
    public const string Factory = "factory";
    public const string DeliveryOfficer = "DeliveryOfficer";
    public const string DesignEngineer = "DesignEngineer";
    public const string ExecutionEngineer = "ExecutionEngineer";
}
// === قائمة الرسوم ===
public class AdditionalChargeListDto
{
    public int ChargeId { get; set; }
    public string? ChargeType { get; set; }
    public string? ChargeDescription { get; set; }
    public decimal ChargeAmount { get; set; }
    public string? Status { get; set; }
    public string? ChargeTypeName { get; set; }
    public string? StatusName { get; set; }
    public int? PartyId { get; set; }
    public string? PartyName { get; set; }
    public string? PartyPhone { get; set; }
    public int? TransactionId { get; set; }
    public string? TransactionRef { get; set; }

    /// <summary>حدث التسليم المولّد للرسم (رسوم التعديل فقط — القسم 11.4)</summary>
    public int? SourceDeliveryId { get; set; }

    /// <summary>رسم تعديل مولّد من نتيجة تسليم (له دورة اعتماد/تحصيل مؤجل خاصة — D8)</summary>
    public bool IsDeliveryModification =>
        ChargeType == ChargeTypes.Modification && SourceDeliveryId.HasValue;
    public int? AppliedToTransactionId { get; set; }
    public string? AppliedToTransactionRef { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? CreatedAt { get; set; }
}

// === فلتر الرسوم ===
public class AdditionalChargeFilterDto
{
    public string? SearchText { get; set; }
    public string? ChargeType { get; set; }
    public string? Status { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

// === إضافة/تعديل رسوم ===
public class AdditionalChargeFormDto
{
    public int ChargeId { get; set; }
    public int? PartyId { get; set; }
    public int? CashBoxId { get; set; }
    public string? ChargeType { get; set; }
    public string? ChargeDescription { get; set; }
    public decimal ChargeAmount { get; set; }
    public string? Status { get; set; }
    public string? Notes { get; set; }
}

public class AdditionalChargeReceiptDto
{
    public int ChargeId { get; set; }
    public string ReceiptNumber { get; set; } = "";
    public string ReceiptTitle { get; set; } = "إيصال استلام";
    public string ReceiptCategoryLabel { get; set; } = "رسوم إضافية";
    public string ReceiptTypeAr { get; set; } = "سند قبض";
    public string? CompanyName { get; set; }
    public string? CompanyPhone { get; set; }
    public string? CompanyAddress { get; set; }
    public string? CompanyTaxNumber { get; set; }
    public string? CompanyLogoPath { get; set; }
    public int? PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public string? PartyPhone { get; set; }
    public string? CustomerAddress { get; set; }
    public string? CustomerCity { get; set; }
    public string? CustomerEmail { get; set; }
    public string? ChargeType { get; set; }
    public string ChargeTypeName { get; set; } = "";
    public string? ChargeDescription { get; set; }
    public decimal ChargeAmount { get; set; }
    public string AmountInWords { get; set; } = "";
    public string? Status { get; set; }
    public string StatusName { get; set; } = "";
    public string? Notes { get; set; }
    public int? AppliedToTransactionId { get; set; }
    public string? AppliedToReferenceNumber { get; set; }
    public int? CashBoxId { get; set; }
    public string? CashBoxName { get; set; }
    public DateTime ReceiptDate { get; set; }
    public string? CreatedBy { get; set; }
    public string? CreatedByDisplayName { get; set; }
    public bool IsInspection => ChargeType == ChargeTypes.Inspection || (ChargeDescription?.Contains("معاينة") ?? false);
    public bool IsAdvanceLike => (ChargeDescription?.Contains("دفعة") ?? false) || (ChargeDescription?.Contains("عربون") ?? false) || (ChargeDescription?.Contains("مقدمة") ?? false);
}

// === إحصائيات الرسوم ===
public class AdditionalChargeStatsDto
{
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal AppliedAmount { get; set; }
    public decimal NonRefundableAmount { get; set; }
    public decimal PendingAmount { get; set; }
    public int TotalCount { get; set; }
}
public static class ChargeTypes
{
    public const string Inspection = "Inspection";
    public const string Shipping = "Shipping";
    public const string Installation = "Installation";
    public const string Advance = "Advance";
    public const string Other = "Other";

    /// <summary>رسوم تعديل بطلب العميل عند التسليم (القسم 11.4) — تُنشأ معلّقة من حدث تسليم فقط، لا من النموذج اليدوي</summary>
    public const string Modification = "Modification";

    public static readonly Dictionary<string, string> All = new()
    {
        { Inspection, "رسوم معاينة" },
        { Shipping, "رسوم شحن" },
        { Installation, "رسوم تركيب" },
        { Advance, "دفعة مقدمة" },
        { Modification, "رسوم تعديل" },
        { Other, "رسوم أخرى" }
    };

    // ⭐ الأنواع التي تُعامل كمدفوع على الفاتورة (تزيد PaidAmount وليس GrandTotal)
    // مثل رسوم المعاينة والدفعات المقدمة - تم جمعها هنا كمصدر واحد للحقيقة
    public static bool AddsToPaid(string? chargeType)
        => chargeType == Inspection || chargeType == Advance;
}

public static class ChargeStatuses
{
    public const string Paid = "Paid";
    public const string Applied = "Applied";
    public const string NonRefundable = "NonRefundable";

    // ⭐ نتائج التسليم (11.4): دورة حياة رسم التعديل المعلّق — «مستحق غير محصّل»
    //    كان مفهومًا غائبًا: التوليد عند التسليم ⟵ الاعتماد/التسعير ⟵ التحصيل
    //    (Paid) ⟵ التطبيق القائم (Applied)؛ والرفض منتهٍ بلا أي حركة خزينة.
    public const string PendingApproval = "PendingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";

    public static readonly Dictionary<string, string> All = new()
    {
        { Paid, "مدفوعة" },
        { Applied, "مطبقة" },
        { NonRefundable, "غير مستردة" },
        { PendingApproval, "بانتظار الاعتماد" },
        { Approved, "معتمدة — غير محصّلة" },
        { Rejected, "مرفوضة" }
    };
}
