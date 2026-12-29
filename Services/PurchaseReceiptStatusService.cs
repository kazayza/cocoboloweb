using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class PurchaseReceiptStatusService : IPurchaseReceiptStatusService
{
    /// <summary>طرف المصنع — مورّد فواتير شراء المعرض المباشرة.</summary>
    public const int FactoryPartyId = 11;

    private readonly IDbContextFactory<db24804Context> _factory;
    private readonly IHttpContextAccessor _http;

    public PurchaseReceiptStatusService(
        IDbContextFactory<db24804Context> factory,
        IHttpContextAccessor http)
    {
        _factory = factory;
        _http = http;
    }

    // بوابة داخل الخدمة لا في الواجهة فقط: مستخدم مصادَق بلا صلاحية
    // الاستلامات لا تصله أي صفوف، ومن لا يرى المبالغ تُصفّى عنه خادميًا.
    // بلا مستخدم HTTP (مهام خلفية) لا حجب، فلا تنكسر الملخصات الداخلية.
    private bool CurrentUserDenied =>
        _http.HttpContext?.User is { Identity.IsAuthenticated: true } u
        && !DeliveryPermissions.CanViewPurchaseReceipts(u);

    private bool CurrentUserCannotSeeAmounts =>
        _http.HttpContext?.User is { Identity.IsAuthenticated: true } u
        && !DeliveryPermissions.CanSeePurchaseAmounts(u);

    public async Task<List<PurchaseReceiptListDto>> GetFilteredAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        string dateFilterType,
        string? searchText,
        string? receiptStatus,
        int? supplierId = null)
    {
        if (CurrentUserDenied)
            return new List<PurchaseReceiptListDto>();

        using var db = await _factory.CreateDbContextAsync();

        var query = BuildBaseQuery(db);
        if (supplierId.HasValue)
            query = query.Where(t => t.PartyId == supplierId.Value);
        query = ApplyDateFilter(query, dateFrom, dateTo, dateFilterType);

        var term = string.IsNullOrWhiteSpace(searchText) ? null : searchText.Trim();

        var items = await query
            // الترتيب كما كان حرفيًا: الأبعد استحقاقًا أولًا ثم الأحدث رقمًا
            .OrderByDescending(t => t.DueDate ?? t.TransactionDate)
            .ThenByDescending(t => t.TransactionId)
            .Select(t => new PurchaseReceiptListDto
            {
                TransactionId = t.TransactionId,
                ReferenceNumber = t.ReferenceNumber,
                TransactionDate = t.TransactionDate,
                SupplierId = t.PartyId,
                SupplierName = db.Parties.Where(p => p.PartyId == t.PartyId).Select(p => p.PartyName).FirstOrDefault() ?? "المصنع",
                WarehouseId = t.WarehouseId,
                WarehouseName = db.Warehouses.Where(w => w.WarehouseId == t.WarehouseId).Select(w => w.WarehouseName).FirstOrDefault() ?? "",
                DueDate = t.DueDate,
                IsDelivered = t.IsDelivered == true,
                DeliveredAt = t.DeliveredAt,
                DeliveredNotes = t.DeliveredNotes,
                GrandTotal = t.GrandTotal,
                PaidAmount = t.PaidAmount,
                ItemsCount = db.TransactionDetails.Count(d => d.TransactionId == t.TransactionId)
            })
            .ToListAsync();

        foreach (var item in items)
        {
            item.ReceiptStatus = GetReceiptStatus(item.IsDelivered, item.DueDate);
            item.DaysRemaining = item.IsDelivered || !item.DueDate.HasValue
                ? null
                : (item.DueDate.Value.Date - DateTime.Today).Days;
        }

        // البحث النصي كان يُستقبل ولا يُستخدم أبدًا في الشاشة القديمة —
        // الآن: رقم الفاتورة أو مرجعها أو المورّد أو المخزن.
        if (term != null)
        {
            items = items.Where(x =>
                x.TransactionId.ToString().ContainsArabic(term)
                || (x.ReferenceNumber ?? "").ContainsArabic(term)
                || x.SupplierName.ContainsArabic(term)
                || x.WarehouseName.ContainsArabic(term)).ToList();
        }

        if (CurrentUserCannotSeeAmounts)
        {
            foreach (var item in items)
            {
                item.GrandTotal = 0;
                item.PaidAmount = 0;
            }
        }

        if (!string.IsNullOrWhiteSpace(receiptStatus))
            items = items.Where(x => x.ReceiptStatus == receiptStatus).ToList();

        return items;
    }

    public async Task<PurchaseReceiptSummaryDto> GetSummaryAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        string dateFilterType,
        string? searchText,
        string? receiptStatus,
        int? supplierId = null)
    {
        // العدّادات والإجماليات قبل فلتر الحالة حتى تطابق البطاقات الجدول
        // ولا تنهار عند اختيار حالة — receiptStatus يُتجاهل هنا عمدًا.
        var items = await GetFilteredAsync(dateFrom, dateTo, dateFilterType, searchText, null, supplierId);

        return new PurchaseReceiptSummaryDto
        {
            TotalCount = items.Count,
            PendingCount = items.Count(x => x.ReceiptStatus == PurchaseReceiptStatusNames.Pending),
            ReceivedCount = items.Count(x => x.ReceiptStatus == PurchaseReceiptStatusNames.Received),
            OverdueCount = items.Count(x => x.ReceiptStatus == PurchaseReceiptStatusNames.Overdue),
            TotalGrandTotal = items.Sum(x => x.GrandTotal),
            TotalPaidAmount = items.Sum(x => x.PaidAmount)
        };
    }

    private static IQueryable<Transaction> BuildBaseQuery(db24804Context db)
    {
        return db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Purchase)
            .Where(t => t.ReferenceType == "PurchaseInvoice")
            .Where(t => t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled); // الملغية لا تظهر في الاستلامات أصلًا
    }

    private static IQueryable<Transaction> ApplyDateFilter(
        IQueryable<Transaction> query,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? dateFilterType)
    {
        var filterType = string.IsNullOrWhiteSpace(dateFilterType)
            ? PurchaseReceiptDateFilterTypes.DueDate
            : dateFilterType;

        var from = dateFrom?.Date;
        var toExclusive = dateTo?.Date.AddDays(1);

        return filterType switch
        {
            PurchaseReceiptDateFilterTypes.InvoiceDate => query
                .Where(x => !from.HasValue || x.TransactionDate >= from.Value)
                .Where(x => !toExclusive.HasValue || x.TransactionDate < toExclusive.Value),

            PurchaseReceiptDateFilterTypes.ReceivedDate => query
                .Where(x => !from.HasValue || (x.DeliveredAt.HasValue && x.DeliveredAt.Value >= from.Value))
                .Where(x => !toExclusive.HasValue || (x.DeliveredAt.HasValue && x.DeliveredAt.Value < toExclusive.Value)),

            _ => query
                .Where(x => !from.HasValue || (x.DueDate.HasValue && x.DueDate.Value >= from.Value))
                .Where(x => !toExclusive.HasValue || (x.DueDate.HasValue && x.DueDate.Value < toExclusive.Value))
        };
    }

    private static string GetReceiptStatus(bool isDelivered, DateTime? dueDate)
    {
        if (isDelivered)
            return PurchaseReceiptStatusNames.Received;

        if (dueDate.HasValue && dueDate.Value.Date < DateTime.Today)
            return PurchaseReceiptStatusNames.Overdue;

        return PurchaseReceiptStatusNames.Pending;
    }
}
