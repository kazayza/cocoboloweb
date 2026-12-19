using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IMaterialPurchaseService
{
    Task<List<PartyLookupDto>> SearchSuppliersAsync(string? search, int max = 30);

    // إضافة مورد سريع (الأدمن والمصنع فقط — بوابة كتابة الفاتورة نفسها)
    Task<(bool Success, string Message, PartyLookupDto? Supplier)> CreateQuickSupplierAsync(
        QuickMaterialSupplierDto dto, string currentUserName);

    // آخر سعر شراء للخامة — تلميح قراءة فقط، وبوابته بوابة عرض الفواتير
    Task<decimal?> GetLastPurchasePriceAsync(int materialId);

    // القائمة والتفاصيل (مجموعة رؤية الفواتير فقط)
    Task<List<MaterialPurchaseInvoiceListDto>> GetInvoicesAsync(
        DateTime? from = null, DateTime? to = null, int? partyId = null, bool? isReceived = null);
    Task<MaterialPurchaseInvoiceDto?> GetInvoiceAsync(int invoiceId);

    // الإنشاء والتعديل والإلغاء (الأدمن والمصنع)
    Task<string> GenerateNextNumberAsync();
    Task<(bool Success, string Message, int? InvoiceId)> SaveInvoiceAsync(
        MaterialPurchaseInvoiceDto dto, string currentUserName);
    Task<(bool Success, string Message)> CancelInvoiceAsync(int invoiceId, string currentUserName);

    // الاستلام (كميات فقط — لا أسعار في أي نموذج هنا)
    Task<List<MaterialReceiptDto>> GetPendingReceiptsAsync();
    Task<MaterialReceiptDto?> GetReceiptAsync(int invoiceId);
    Task<(bool Success, string Message)> ReceiveInvoiceAsync(
        int invoiceId, string currentUserName, string? notes = null);
}
