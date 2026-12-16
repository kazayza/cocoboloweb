using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IPurchaseReceiptStatusService
{
    /// <param name="supplierId">قصر النتائج على مورّد بعينه — «المصنع فقط» = الطرف 11؛ null = كل الموردين.</param>
    Task<List<PurchaseReceiptListDto>> GetFilteredAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        string dateFilterType,
        string? searchText,
        string? receiptStatus,
        int? supplierId = null);

    /// <summary>
    /// ملخص البطاقات والإجماليات على مجموعة الفترة والبحث والمورّد قبل فلتر
    /// الحالة — فلا تنهار العدّادات عند اختيار حالة (عيب الشاشة القديمة).
    /// </summary>
    Task<PurchaseReceiptSummaryDto> GetSummaryAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        string dateFilterType,
        string? searchText,
        string? receiptStatus,
        int? supplierId = null);
}
