using Microsoft.EntityFrameworkCore;
using MudBlazor;
using COCOBOLOERPNEW.Models;
using COCOBOLOERPNEW.DTOs;
using static COCOBOLOERPNEW.Services.StringExtensions;

namespace COCOBOLOERPNEW.Services;

// ===========================
// نموذج نتيجة البحث
// ===========================
public class SearchResult
{
    public string Title      { get; set; } = "";
    public string SubTitle   { get; set; } = "";
    public string CategoryAr { get; set; } = "";
    public string Icon       { get; set; } = "";
    public string Color      { get; set; } = "";
    public string Url        { get; set; } = "";
}

// ===========================
// السيرفس
// ===========================
public class GlobalSearchService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IHttpContextAccessor _http;

    public GlobalSearchService(IDbContextFactory<db24804Context> dbFactory, IHttpContextAccessor http)
    {
        _dbFactory = dbFactory;
        _http = http;
    }

    public async Task<List<SearchResult>> SearchAsync(
        string query,
        IEnumerable<string> userPermissions,
        int maxPerCategory = 5)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
            return new();

        var q       = query.Trim();
        // بحث موحّد في كل الفئات: همزة وتاء مربوطة وتشكيل وحالة حروف،
        // والهاتف بالأرقام فقط. النمط مهرَّب فلا تعمل % و_ كرموز بحث.
        var qPattern = SearchLikePattern(q);
        var qDigits  = q.PhoneDigits();

        // أطراف يطابق اسمها أو هاتفها البحث، لاستخدامها في الفئات
        // المرتبطة بعميل أو مورد دون تكرار الشرط في كل استعلام.
        List<int>? matchingPartyIds = null;
        async Task<List<int>> MatchingPartyIdsAsync()
            => matchingPartyIds ??= await db.Parties.AsNoTracking()
                .Where(NormalizedContains<Party>(x => x.PartyName, qPattern)
                    .Or(PhoneContains<Party>(x => x.Phone, qDigits))
                    .Or(PhoneContains<Party>(x => x.Phone2, qDigits)))
                .Select(x => x.PartyId)
                .ToListAsync();
        var perms  = userPermissions.ToHashSet();
        var all    = new List<SearchResult>();

        // ── 1. المنتجات ──────────────────────────────────────────
        // صلاحية: frm_ProductList:View
        // البحث في: اسم المنتج + رقمه + اسم العميل المرتبط به
        if (perms.Contains("frm_ProductList:View"))
        {
            var partyIdsForProducts = await MatchingPartyIdsAsync();
            var products = await db.Products.AsNoTracking()
                .Where(NormalizedContains<Product>(x => x.ProductName, qPattern)
                    .Or(x => x.ProductId.ToString() == q)
                    .Or(x => x.Customer != null && partyIdsForProducts.Contains(x.Customer.Value)))
                .OrderByDescending(x => x.ProductId)
                .Take(maxPerCategory)
                .Select(x => new
                {
                    x.ProductId,
                    x.ProductName,
                    x.PricingType,
                    CustomerName = db.Parties.AsNoTracking()
                        .Where(c => c.PartyId == x.Customer)
                        .Select(c => c.PartyName)
                        .FirstOrDefault()
                })
                .ToListAsync();

            all.AddRange(products.Select(p => new SearchResult
            {
                Title      = p.ProductName,
                SubTitle   = $"#{p.ProductId}" +
                             (p.CustomerName != null ? $" | {p.CustomerName}" : "") +
                             (p.PricingType   != null ? $" | {p.PricingType}"  : ""),
                CategoryAr = "المنتجات",
                Icon       = Icons.Material.Rounded.Inventory2,
                Color      = "#667eea",
                Url        = $"/products/form/{p.ProductId}"
            }));
        }

        // ── 2. العملاء ───────────────────────────────────────────
        // صلاحية: frm_PartiesList:View
        // البحث في: اسم العميل + تليفونه + رقمه
        if (perms.Contains("frm_PartiesList:View"))
        {
            var customersQuery = db.Parties.AsNoTracking().AsQueryable();
            // مورّدو خامات المصنع المميّزون خارج البحث العام لمن لا يرى فواتير الخامات.
            if (!MaterialGates.CanSeeMaterialsSuppliers(_http.HttpContext?.User))
                customersQuery = customersQuery.Where(p => !p.IsMaterialsSupplier);
            var customers = await customersQuery
                .Where(NormalizedContains<Party>(x => x.PartyName, qPattern)
                    .Or(PhoneContains<Party>(x => x.Phone, qDigits))
                    .Or(PhoneContains<Party>(x => x.Phone2, qDigits))
                    .Or(x => x.PartyId.ToString() == q))
                .OrderByDescending(p => p.PartyId)
                .Take(maxPerCategory)
                .Select(p => new { p.PartyId, p.PartyName, p.Phone })
                .ToListAsync();

            all.AddRange(customers.Select(c => new SearchResult
            {
                Title      = c.PartyName ?? "",
                SubTitle   = c.Phone ?? $"#{c.PartyId}",
                CategoryAr = "العملاء",
                Icon       = Icons.Material.Rounded.Groups,
                Color      = "#10b981",
                Url        = $"/customers/form/{c.PartyId}"
            }));
        }

        // ── 3. الليدز CRM ───────────────────────────────────────
        // صلاحية: frm_LeadsCRM:View
        // البحث في: اسم العميل + التليفون + الحملة + المنصة + رقم الليد
        if (perms.Contains(LeadsCrmPermissions.PermView))
        {
            var leads = await db.LeadsCRMs
                .AsNoTracking()
                .Where(NormalizedContains<LeadsCrm>(x => x.FullName, qPattern)
                    .Or(NormalizedContains<LeadsCrm>(x => x.CampaignName, qPattern))
                    .Or(NormalizedContains<LeadsCrm>(x => x.Platform, qPattern))
                    .Or(NormalizedContains<LeadsCrm>(x => x.City, qPattern))
                    .Or(NormalizedContains<LeadsCrm>(x => x.Area, qPattern))
                    .Or(PhoneContains<LeadsCrm>(x => x.Phone, qDigits))
                    .Or(PhoneContains<LeadsCrm>(x => x.Phone2, qDigits))
                    .Or(x => x.LeadId.ToString() == q))
                .OrderByDescending(l => l.LeadId)
                .Take(maxPerCategory)
                .Select(l => new
                {
                    l.LeadId,
                    l.FullName,
                    l.Phone,
                    l.Phone2,
                    l.CampaignName,
                    l.Platform,
                    l.City,
                    l.LeadStatus,
                    l.IsConverted
                })
                .ToListAsync();

            all.AddRange(leads.Select(l => new SearchResult
            {
                Title      = l.FullName,
                SubTitle   = $"Lead #{l.LeadId}" +
                             (!string.IsNullOrWhiteSpace(l.Phone) ? $" | {l.Phone}" : "") +
                             (!string.IsNullOrWhiteSpace(l.City) ? $" | {l.City}" : "") +
                             (!string.IsNullOrWhiteSpace(l.Platform) ? $" | {l.Platform}" : "") +
                             (!string.IsNullOrWhiteSpace(l.LeadStatus) ? $" | {l.LeadStatus}" : "") +
                             (l.IsConverted ? " | تم التحويل" : ""),
                CategoryAr = "الليدز",
                Icon       = Icons.Material.Rounded.ContactPhone,
                Color      = "#ec4899",
                Url        = $"/crm/leads/{l.LeadId}"
            }));
        }

        // ── 4. فرص البيع / مراحل البيع ──────────────────────────
        // صلاحية: frmNewInteraction:View
        // البحث في: اسم العميل + التليفون + المرحلة + المنتج + الموقع + رقم الفرصة
        if (perms.Contains("frmNewInteraction:View"))
        {
            var opportunities = await db.VwSalesOpportunities
                .AsNoTracking()
                .Where(NormalizedContains<VwSalesOpportunity>(x => x.ClientName, qPattern)
                    .Or(NormalizedContains<VwSalesOpportunity>(x => x.StageName, qPattern))
                    .Or(NormalizedContains<VwSalesOpportunity>(x => x.StageNameAr, qPattern))
                    .Or(NormalizedContains<VwSalesOpportunity>(x => x.InterestedProduct, qPattern))
                    .Or(NormalizedContains<VwSalesOpportunity>(x => x.Location, qPattern))
                    .Or(NormalizedContains<VwSalesOpportunity>(x => x.EmployeeName, qPattern))
                    .Or(PhoneContains<VwSalesOpportunity>(x => x.Phone1, qDigits))
                    .Or(PhoneContains<VwSalesOpportunity>(x => x.Phone2, qDigits))
                    .Or(x => x.OpportunityId.ToString() == q))
                .OrderByDescending(o => o.OpportunityId)
                .Take(maxPerCategory)
                .Select(o => new
                {
                    o.OpportunityId,
                    o.ClientName,
                    o.Phone1,
                    o.Phone2,
                    o.StageName,
                    o.StageNameAr,
                    o.InterestedProduct,
                    o.Location,
                    o.ExpectedValue,
                    o.EmployeeName
                })
                .ToListAsync();

            all.AddRange(opportunities.Select(o => new SearchResult
            {
                Title      = o.ClientName ?? "فرصة بيع",
                SubTitle   = $"فرصة #{o.OpportunityId}" +
                             (!string.IsNullOrWhiteSpace(o.Phone1) ? $" | {o.Phone1}" : "") +
                             (!string.IsNullOrWhiteSpace(o.StageNameAr) ? $" | {o.StageNameAr}" : !string.IsNullOrWhiteSpace(o.StageName) ? $" | {o.StageName}" : "") +
                             (!string.IsNullOrWhiteSpace(o.InterestedProduct) ? $" | {o.InterestedProduct}" : "") +
                             (o.ExpectedValue.HasValue ? $" | {o.ExpectedValue.Value:N0} ج.م" : ""),
                CategoryAr = "فرص البيع",
                Icon       = Icons.Material.Rounded.TrackChanges,
                Color      = "#14b8a6",
                Url        = $"/crm/opportunities/{o.OpportunityId}"
            }));
        }

        // ── 5. فواتير المبيعات ───────────────────────────────────
        // صلاحية: frm_PartiesInvoices:View
        // البحث في: اسم العميل + رقم الفاتورة + ReferenceNumber
        if (perms.Contains("frm_PartiesInvoices:View"))
        {
            // ⭐ نفس قيود شاشة الفواتير: سكوب التاريخ + حماية فواتير مديري الحسابات
            var accessFrom = _http.GetCrmAccessFrom();
            var protectedCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_http.HttpContext?.User)
                ? new List<string>()
                : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(db);

            var partyIdsForSales = await MatchingPartyIdsAsync();
            var salesInvoices = await db.Transactions.AsNoTracking()
                .Where(t => (t.TransactionType == TransactionTypes.Sale ||
                             t.TransactionType == TransactionTypes.SaleReturn) &&
                            (accessFrom == null || t.TransactionDate >= accessFrom.Value) &&
                            (t.TransactionType != TransactionTypes.Sale ||
                             !protectedCreators.Contains(t.CreatedBy)))
                .Where(NormalizedContains<Transaction>(x => x.ReferenceNumber, qPattern)
                    .Or(x => x.TransactionId.ToString() == q)
                    .Or(x => partyIdsForSales.Contains(x.PartyId)))
                .OrderByDescending(t => t.TransactionId)
                .Take(maxPerCategory)
                .Select(t => new
                {
                    t.TransactionId,
                    t.TransactionDate,
                    t.GrandTotal,
                    t.TransactionType,
                    t.ReferenceNumber,
                    PartyName = db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == t.PartyId)
                        .Select(p => p.PartyName)
                        .FirstOrDefault()
                })
                .ToListAsync();

            all.AddRange(salesInvoices.Select(i => new SearchResult
            {
                Title      = i.PartyName ?? "",
                SubTitle   = $"فاتورة #{i.TransactionId}" +
                             (i.ReferenceNumber != null ? $" | {i.ReferenceNumber}" : "") +
                             $" | {i.TransactionDate:yyyy/MM/dd} | {i.GrandTotal:N0} ج.م",
                CategoryAr = "فواتير المبيعات",
                Icon       = Icons.Material.Rounded.Receipt,
                Color      = "#f59e0b",
                Url        = $"/sales/invoices/{i.TransactionId}"
            }));
        }

        // ── 4. فواتير المشتريات ──────────────────────────────────
        // صلاحية: frm_SupplierInvoices:View
        // البحث في: اسم المورد + رقم الفاتورة
        if (perms.Contains("frm_SupplierInvoices:View"))
        {
            var partyIdsForPurchases = await MatchingPartyIdsAsync();
            var purchaseInvoices = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionType == TransactionTypes.Purchase ||
                            t.TransactionType == TransactionTypes.PurchaseReturn)
                .Where(NormalizedContains<Transaction>(x => x.ReferenceNumber, qPattern)
                    .Or(x => x.TransactionId.ToString() == q)
                    .Or(x => partyIdsForPurchases.Contains(x.PartyId)))
                .OrderByDescending(t => t.TransactionId)
                .Take(maxPerCategory)
                .Select(t => new
                {
                    t.TransactionId,
                    t.TransactionDate,
                    t.GrandTotal,
                    t.ReferenceNumber,
                    PartyName = db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == t.PartyId)
                        .Select(p => p.PartyName)
                        .FirstOrDefault()
                })
                .ToListAsync();

            all.AddRange(purchaseInvoices.Select(i => new SearchResult
            {
                Title      = i.PartyName ?? "",
                SubTitle   = $"مشتريات #{i.TransactionId}" +
                             (i.ReferenceNumber != null ? $" | {i.ReferenceNumber}" : "") +
                             $" | {i.TransactionDate:yyyy/MM/dd} | {i.GrandTotal:N0} ج.م",
                CategoryAr = "فواتير المشتريات",
                Icon       = Icons.Material.Rounded.ShoppingCart,
                Color      = "#8b5cf6",
                Url        = $"/sales/invoices/{i.TransactionId}"
            }));
        }

        // ── 5. عروض الأسعار ──────────────────────────────────────
        // صلاحية: frmQuotationsList:View
        // البحث في: اسم العميل + ReferenceNumber + تليفون العميل
        if (perms.Contains("frmQuotationsList:View"))
        {
            // ⭐ نفس قيود شاشة العروض: سكوب التاريخ + حماية عروض مديري الحسابات
            var quoteAccessFrom = _http.GetCrmAccessFrom();
            var protectedQuoteCreators = SalesInvoiceAccess.CanViewAccountManagerInvoices(_http.HttpContext?.User)
                ? new List<string>()
                : await SalesInvoiceAccess.GetProtectedCreatorUsernamesAsync(db);

            var partyIdsForQuotes = await MatchingPartyIdsAsync();
            var quotations = await db.Quotations.AsNoTracking()
                .Where(q2 => (quoteAccessFrom == null || q2.QuotationDate >= quoteAccessFrom.Value) &&
                             (q2.CreatedBy == null || !protectedQuoteCreators.Contains(q2.CreatedBy)))
                .Where(NormalizedContains<Quotation>(x => x.ReferenceNumber, qPattern)
                    .Or(x => x.QuotationId.ToString() == q)
                    .Or(x => partyIdsForQuotes.Contains(x.PartyId)))
                .OrderByDescending(q2 => q2.QuotationId)
                .Take(maxPerCategory)
                .Select(q2 => new
                {
                    q2.QuotationId,
                    q2.ReferenceNumber,
                    q2.QuotationDate,
                    q2.GrandTotal,
                    q2.Status,
                    PartyName = db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == q2.PartyId)
                        .Select(p => p.PartyName)
                        .FirstOrDefault()
                })
                .ToListAsync();

            all.AddRange(quotations.Select(q2 => new SearchResult
            {
                Title      = q2.PartyName ?? "",
                SubTitle   = $"{q2.ReferenceNumber ?? $"#{q2.QuotationId}"}" +
                             $" | {q2.QuotationDate:yyyy/MM/dd}" +
                             $" | {q2.GrandTotal:N0} ج.م" +
                             $" | {GetQuotationStatusAr(q2.Status)}",
                CategoryAr = "عروض الأسعار",
                Icon       = Icons.Material.Rounded.RequestQuote,
                Color      = "#06b6d4",
                Url        = $"/quotations/{q2.QuotationId}"
            }));
        }

        // ── 6. الموظفين ──────────────────────────────────────────
        // صلاحية: frm_Employeeslist:View
        // البحث في: الاسم + تليفون + رقم قومي
        if (perms.Contains("frm_Employeeslist:View"))
        {
            var employees = await db.Employees
                .AsNoTracking()
                .Where(NormalizedContains<Employee>(x => x.FullName, qPattern)
                    .Or(PhoneContains<Employee>(x => x.MobilePhone, qDigits))
                    .Or(PhoneContains<Employee>(x => x.MobilePhone2, qDigits))
                    .Or(PhoneContains<Employee>(x => x.NationalId, qDigits))
                    .Or(x => x.EmployeeId.ToString() == q))
                .OrderByDescending(e => e.EmployeeId)
                .Take(maxPerCategory)
                .Select(e => new { e.EmployeeId, e.FullName, e.JobTitle, e.MobilePhone })
                .ToListAsync();

            all.AddRange(employees.Select(e => new SearchResult
            {
                Title      = e.FullName,
                SubTitle   = (e.JobTitle ?? "") +
                             (e.MobilePhone != null ? $" | {e.MobilePhone}" : "") +
                             $" | #{e.EmployeeId}",
                CategoryAr = "الموظفين",
                Icon       = Icons.Material.Rounded.Badge,
                Color      = "#8b5cf6",
                Url        = $"/employees/{e.EmployeeId}"
            }));
        }

        // ── 7. الشكاوى ───────────────────────────────────────────
        // صلاحية: frm_Complaints_Main:View
        // البحث في: الموضوع + اسم العميل + تليفونه + رقم الفاتورة المرتبطة
        if (perms.Contains("frm_Complaints_Main:View"))
        {
            var partyIdsForComplaints = await MatchingPartyIdsAsync();
            var matchingTransactionIds = await db.Transactions.AsNoTracking()
                .Where(NormalizedContains<Transaction>(x => x.ReferenceNumber, qPattern)
                    .Or(x => x.TransactionId.ToString() == q))
                .Select(x => x.TransactionId)
                .ToListAsync();
            var complaints = await db.Complaints.AsNoTracking()
                .Where(NormalizedContains<Complaint>(x => x.Subject, qPattern)
                    .Or(x => x.ComplaintId.ToString() == q)
                    .Or(x => partyIdsForComplaints.Contains(x.PartyId))
                    .Or(x => x.TransactionId != null &&
                             matchingTransactionIds.Contains(x.TransactionId.Value)))
                .OrderByDescending(c => c.ComplaintId)
                .Take(maxPerCategory)
                .Select(c => new
                {
                    c.ComplaintId,
                    c.Subject,
                    c.CreatedAt,
                    PartyName = db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == c.PartyId)
                        .Select(p => p.PartyName)
                        .FirstOrDefault(),
                    Phone = db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == c.PartyId)
                        .Select(p => p.Phone)
                        .FirstOrDefault(),
                    c.TransactionId
                })
                .ToListAsync();

            all.AddRange(complaints.Select(c => new SearchResult
            {
                Title      = c.PartyName,
                SubTitle   = $"#{c.ComplaintId} | {c.Subject}" +
                             (c.TransactionId.HasValue ? $" | فاتورة #{c.TransactionId}" : "") +
                             $" | {c.CreatedAt:yyyy/MM/dd}",
                CategoryAr = "الشكاوى",
                Icon       = Icons.Material.Rounded.SupportAgent,
                Color      = "#ef4444",
                Url        = $"/complaints/{c.ComplaintId}"
            }));
        }

        // ── 8. المصروفات ─────────────────────────────────────────
        // صلاحية: frm_ExpensesList:View
        // البحث في: اسم المصروف + ملاحظاته
        if (perms.Contains("frm_ExpensesList:View"))
        {
            var expenses = await db.Expenses
                .AsNoTracking()
                .Where(NormalizedContains<Expense>(x => x.ExpenseName, qPattern)
                    .Or(NormalizedContains<Expense>(x => x.Notes, qPattern))
                    .Or(x => x.ExpenseId.ToString() == q))
                .OrderByDescending(e => e.ExpenseId)
                .Take(maxPerCategory)
                .Select(e => new { e.ExpenseId, e.ExpenseName, e.Amount, e.ExpenseDate })
                .ToListAsync();

            all.AddRange(expenses.Select(e => new SearchResult
            {
                Title      = e.ExpenseName,
                SubTitle   = $"{e.ExpenseDate:yyyy/MM/dd} | {e.Amount:N0} ج.م",
                CategoryAr = "المصروفات",
                Icon       = Icons.Material.Rounded.AccountBalanceWallet,
                Color      = "#f97316",
                Url        = "/expenses"
            }));
        }

        return all;
    }

    // ── Helper ───────────────────────────────────────────────────
    private static string GetQuotationStatusAr(string status) => status switch
    {
        "Draft"     => "مسودة",
        "Sent"      => "مرسل",
        "Accepted"  => "مقبول",
        "Rejected"  => "مرفوض",
        "Expired"   => "منتهي",
        "Converted" => "محوّل لفاتورة",
        _           => status
    };
}
