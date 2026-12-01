using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IInvoiceService
{
    // قراءة
    Task<PagedResult<InvoiceListDto>> GetInvoicesAsync(InvoiceFilterDto filter);
    Task<List<InvoiceEmployeeDto>> GetInvoiceEmployeesAsync(string transactionType);
    Task<InvoiceDetailsDto?> GetInvoiceDetailsAsync(int transactionId);
    Task<InvoiceFormDto?> GetInvoiceForEditAsync(int transactionId);
    Task<InvoicePrintDto?> GetInvoiceForPrintAsync(int transactionId);
    Task<InvoiceStatsDto> GetStatsAsync(DateTime? from = null, DateTime? to = null, string transactionType = "Sale");
    // ⭐ إحصائيات تحترم كل فلاتر القائمة (الكروت تتبع الفلاتر)
    Task<InvoiceStatsDto> GetStatsAsync(InvoiceFilterDto filter);
    Task<string> GenerateNextInvoiceNumberAsync(string transactionType = "Sale");

    // كتابة
    Task<(bool Success, string Message, int? TransactionId, int? MirrorTransactionId)> CreateInvoiceAsync(
        InvoiceFormDto dto, string currentUserName);

    Task<(bool Success, string Message)> UpdateInvoiceAsync(
        InvoiceFormDto dto, string currentUserName);

    // ⭐ التعديل الكامل للفاتورة — Admin/AccountManager فقط
    Task<(bool Success, string Message)> UpdateInvoiceFullyAsync(InvoiceFormDto dto, string currentUserName);

    // ⭐ تنبيه المرآة: قبل حفظ تعديل البيع — لو أصناف العميل اتغيرت وفيه مرآة يرجع رقمها (وإلا null)
    Task<int?> CheckMirrorSyncNeededAsync(int saleTransactionId, InvoiceFormDto dto);
    // ⭐ مزامنة المرآة أوتوماتيك — بزر صريح من المستخدم في دايلوج التنبيه بعد حفظ تعديل البيع
    Task<(bool Success, string Message)> SyncMirrorWithSaleAsync(int mirrorTransactionId, string currentUserName);
    // ⭐ سجل تعديلات الفاتورة (بيانات الشاشة الجانبية)
    Task<InvoiceEditHistoryDto?> GetInvoiceEditHistoryAsync(int transactionId);
    // ⭐ استرجاع نسخة من سجل التعديلات — Admin/AccountManager فقط
    Task<(bool Success, string Message)> RestoreInvoiceSnapshotAsync(int transactionId, long auditId, string currentUserName, string? reason = null);

    Task<(bool Success, string Message)> RequestInvoiceEditAsync(
        int transactionId, string reason, string currentUserName);

    Task<(bool Success, string Message)> ProcessInvoiceEditRequestAsync(
        int transactionId, bool approve, string? notes, string currentUserName);

    Task<(bool Success, string Message)> CancelInvoiceAsync(
        int transactionId, string reason, string currentUserName);

    Task<(bool Success, string Message)> ReceivePurchaseInvoiceAsync(
        int transactionId, string currentUserName, string? notes = null);

    Task<(bool Success, string Message)> PermanentlyDeleteInvoiceAsync(
        int transactionId, string currentUserName);

    Task<(bool Success, string Message)> AddPaymentAsync(
        int transactionId, decimal amount, string method, int? cashBoxId,
        string? notes, string currentUserName);

    // Lookups
    Task<List<PartyLookupDto>> SearchPartiesAsync(string? search, int max = 20);

    // ⭐ منتجات عميل معين فقط. includeSelected للتعديل فقط — الإنشاء يفضل يستبعد المحجوز.
    Task<List<ProductLookupDto>> SearchProductsForPartyAsync(int partyId, string? search, int max = 50, bool includeSelected = false);
    Task<List<ProductLookupDto>> SearchAvailableSaleProductsAsync(int partyId, int warehouseId, string? search, int max = 200, int? searchWarehouseId = null, bool includeSelected = false);
    // منتجات العميل الموجودة في فاتورة البيع المرتبطة بالمرآة، حتى لو IsSelected.
    Task<List<ProductLookupDto>> SearchLinkedSaleCustomerProductsAsync(int saleTransactionId, string? search, int max = 200);
    // آخر سعر فعلي لنفس نوع الفاتورة. excludeTransactionId عشان التعديل ما يقرأش سعره الحالي.
    Task<decimal?> GetLastUnitPriceAsync(int productId, string transactionType, int? excludeTransactionId = null);
    // warehouseId = مخزن الفاتورة (وجهة التسليم) — لحساب StockInInvoiceWarehouse فقط (ليس فلترة)
    // searchWarehouseId = فلتر عرض اختياري: يعرض المنتجات المتوفرة في مخزن محدد مرتبة برصيده فيه
    Task<List<ProductLookupDto>> SearchShowroomProductsAsync(string? search, int max = 200, int? warehouseId = null, int? searchWarehouseId = null);
    // عرض السعر: أصناف غير مربوطة بعميل، من أي مخزن. البحث بالاسم مش محدود بأول دفعة أسماء.
    Task<List<ProductLookupDto>> SearchQuotationStockProductsAsync(string? search, int max = 200);

    Task<List<Models.Warehouse>> GetWarehousesAsync();
    Task<List<Models.Warehouse>> GetWarehousesForUserAsync(string userName);
    Task<List<Models.CashBox>> GetCashBoxesAsync();

    // ⭐ Helper - جلب EmployeeId من اسم المستخدم
    Task<int?> GetEmployeeIdByUserNameAsync(string userName);
    Task<string?> GetEmployeeNameByIdAsync(int employeeId);

    // الدفعات المقدمة
    Task<List<CustomerAdvanceDto>> GetCustomerAdvancesAsync(int partyId, bool unappliedOnly = true);
    Task<decimal> GetCustomerAdvanceBalanceAsync(int partyId);

    Task<(bool Success, string Message, int? ChargeId)> AddCustomerAdvanceAsync(
        int partyId, decimal amount, string description, string? notes, string currentUserName);

    Task<(bool Success, string Message)> DeleteCustomerAdvanceAsync(
        int chargeId, string currentUserName);
}
