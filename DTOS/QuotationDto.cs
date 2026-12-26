namespace COCOBOLOERPNEW.DTOs;

// ============================
// قائمة عروض الأسعار
// ============================
public class QuotationListDto
{
    public int QuotationId { get; set; }
    public string ReferenceNumber { get; set; } = "";
    public DateTime QuotationDate { get; set; }
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public string? PartyPhone { get; set; }
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public int? OpportunityId { get; set; }
    public int? EmpId { get; set; }
    public string? EmpName { get; set; }
    public string? PricingType { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public int ItemsCount { get; set; }
    public decimal? TotalCost { get; set; }

    // ⭐ أعلى مدة تصنيع (أيام) بين أصناف العرض — تُعرض في عمود الباقة مع Tooltip
    public int? MaxManufacturingDays { get; set; }

    // ⭐ قناع الأسعار: ProductionManager / factory يرون التكلفة فقط (يُضبط من الخدمة)
    public bool PricesMasked { get; set; }

    public decimal? GrossProfit => PricesMasked || !TotalCost.HasValue ? null : GrandTotal - TotalCost.Value;
    public decimal? ProfitMarginPercentage =>
    PricesMasked || !TotalCost.HasValue || TotalCost.Value <= 0
        ? null
        : Math.Round(((GrandTotal - TotalCost.Value) / TotalCost.Value) * 100m, 2);
    public string Status { get; set; } = QuotationStatuses.Draft;
    public int? InvoiceId { get; set; }
    public string? InvoiceReference { get; set; }
    public DateTime? ValidUntil { get; set; }

    public bool IsExpired =>
        ValidUntil.HasValue
        && ValidUntil.Value.Date < DateTime.Today
        && Status != QuotationStatuses.Converted
        && (string.IsNullOrWhiteSpace(Status)
            || Status == QuotationStatuses.Draft
            || Status == QuotationStatuses.Sent);

    // ✅ إصلاح: cast صريح لـ int? بدلاً من الاعتماد على الـ ternary
    public int? DaysUntilExpiry =>
        ValidUntil.HasValue
            ? (int?)(ValidUntil.Value.Date - DateTime.Today).TotalDays
            : null;

    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? RejectionReason { get; set; }
}

// ============================
// فورم عرض السعر
// ============================
public class QuotationFormDto
{
    public int QuotationId { get; set; }
    public string? ReferenceNumber { get; set; }
    public DateTime QuotationDate { get; set; } = DateTime.Now;
    public DateTime? ValidUntil { get; set; } = DateTime.Today.AddDays(15);

    public int? PartyId { get; set; }
    public string? PartyName { get; set; }
    public string? PartyPhone { get; set; }
    public int? WarehouseId { get; set; }
    public int? OpportunityId { get; set; }
    public int? EmpId { get; set; }
    public string? EmpName { get; set; }

    public string PricingType { get; set; } = PricingTiers.Premium;

    // نسبة التسعير التجاري المحفوظة على عرض السعر نفسه فقط — لا تُكتب في جدول المنتجات
    // ولا في نسبة ربح المنتج. تظهر للأدمن ومدير الحسابات فقط، ويعيد الخادم حساب الأسعار من التكلفة عند الحفظ.
    public decimal? CommercialPricingPercent { get; set; }

    public decimal TotalAmount { get; set; }
    public decimal? DiscountPercentage { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? NetTotalAmount { get; set; }
    public decimal GrandTotal { get; set; }

    public string? Notes { get; set; }
    public string Status { get; set; } = QuotationStatuses.Draft;

    public int? InvoiceId { get; set; }
    public string? InvoiceReference { get; set; }

    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<QuotationItemDto> Items { get; set; } = new();

    // ⭐ قناع الأسعار: ProductionManager / factory يرون التكلفة فقط (يُضبط من الخدمة)
    public bool PricesMasked { get; set; }

    // Helper Properties
    public bool IsConverted => InvoiceId.HasValue;

    public bool IsExpired =>
        ValidUntil.HasValue
        && ValidUntil.Value.Date < DateTime.Today
        && !IsConverted
        && (string.IsNullOrWhiteSpace(Status)
            || Status == QuotationStatuses.Draft
            || Status == QuotationStatuses.Sent);

    public int? DaysUntilExpiry =>
        ValidUntil.HasValue
            ? (int?)(ValidUntil.Value.Date - DateTime.Today).TotalDays
            : null;
}

public class QuotationItemDto
{
    public int QuotationDetailId { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }
    public string? ProductDescription { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal TotalAmount => Math.Round(Quantity * UnitPrice, 2);
    public string? Notes { get; set; }
    public int? AvailableStock { get; set; }

    public int? SelectedAlternativeId { get; set; }
    public string? SelectedAlternativeName { get; set; }
    public string? SelectedAlternativeSummary { get; set; }

    public string PricingTier { get; set; } = PricingTiers.Premium;

    // أسعار البيع والشراء لكل الباقات (للمنتج الأساسي)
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
// فلتر عروض الأسعار
// ============================
public class QuotationFilterDto
{
    public string? SearchText { get; set; }
    public int? PartyId { get; set; }
    public int? EmpId { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public string? Status { get; set; }
    public bool? IsConverted { get; set; }
    public bool? IsExpired { get; set; }
    public bool? PendingOnly { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string SortBy { get; set; } = "QuotationDate";
    public bool SortDescending { get; set; } = true;
}

// ============================
// إحصائيات
// ============================
public class QuotationStatsDto
{
    public int TotalCount { get; set; }
    public int DistinctCustomersCount { get; set; }
    public decimal TotalValue { get; set; }
    public int DraftCount { get; set; }
    public int SentCount { get; set; }
    public int AcceptedCount { get; set; }
    public int RejectedCount { get; set; }
    public int ConvertedCount { get; set; }
    public int ExpiredCount { get; set; }
    public decimal ConvertedValue { get; set; }
    public decimal ConversionRate { get; set; }

    // ⭐ 12-ح5: إحصائيات التحويل الجديدة (أعداد/نسب — تُعرض للجميع · المبالغ تخضع لقيد مشاهدي التكلفة)
    public int ConvertedCustomersCount { get; set; }        // عملاء (بدون تكرار) عندهم عرض واحد على الأقل اتحوّل لفاتورة
    public decimal CustomerConversionRate { get; set; }     // عملاء محوّلون ÷ عملاء ليهم عروض × 100
    public decimal SentConversionRate { get; set; }         // محوّل ÷ الفرص المرسلة (كل العروض عدا مسودة لم تُحوّل) × 100
    public decimal AvgConvertedCustomerValue { get; set; }  // قيمة المحوّل ÷ عملاء محوّلون (مبلغ — مقيد)

    public int PendingCount => DraftCount + SentCount;
}

// ============================
// طباعة عرض السعر
// ============================
public class QuotationPrintDto
{
    public QuotationFormDto Quotation { get; set; } = new();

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

public class QuotationDiscountRequestDto
{
    public int? QuotationId { get; set; }
    public string? ReferenceNumber { get; set; }
    public int? PartyId { get; set; }
    public string? PartyName { get; set; }
    public int? EmpId { get; set; }
    public string? EmpName { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal CurrentDiscountAmount { get; set; }
    public decimal CurrentDiscountPercentage { get; set; }
    public decimal? RequestedDiscountAmount { get; set; }
    public decimal? RequestedDiscountPercentage { get; set; }
    public string? Reason { get; set; }
}

// ============================
// ثوابت
// ============================
public static class QuotationStatuses
{
    public const string Draft = "Draft";           // مسودة
    public const string Sent = "Sent";             // أُرسلت للعميل
    public const string Accepted = "Accepted";     // قبلها العميل
    public const string Rejected = "Rejected";     // رفضها
    public const string Converted = "Converted";   // تحوّلت لفاتورة
    public const string Expired = "Expired";       // انتهت صلاحيتها

    public static readonly Dictionary<string, string> All = new()
    {
        { Draft, "مسودة" },
        { Sent, "تم الإرسال" },
        { Accepted, "مقبول" },
        { Rejected, "مرفوض" },
        { Converted, "تحوّل لفاتورة" },
        { Expired, "منتهي الصلاحية" }
    };
}

// ============================
// ⭐ تعديل تكلفة صنف من داخل عرض السعر (صلاحية دور المصنع)
// ============================
public class QuotationItemCostUpdateDto
{
    public int QuotationDetailId { get; set; }
    public decimal UnitCost { get; set; }
}
