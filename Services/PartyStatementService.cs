using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// كشف حساب العملاء والموردين (2026-12-22، قرار المالك):
/// شاشة واحدة بتبويبين، رصيد جارٍ بعد كل حركة، تقرير أرصدة مجمع،
/// تصدير Excel وPDF، وملخص واتساب. الصلاحية للأدمن ومدير الحسابات
/// والمحاسب فقط، مفروضة هنا في الخدمة قبل أي بيانات.
/// الرصيد الافتتاحي يدخل من أول يوم بنوعه (D مدين / C دائن)،
/// فواتير المرآة داخلة في كشف الطرف 11 كمستحقات حقيقية،
/// والدفعات المقدمة غير المطبقة حركة دائنة في كشف العميل.
/// الرسوم المطبقة على فاتورة والمحصلة بالخزنة (حركة Charge) حركة دائنة
/// ببيانها، إلا إن وُجدت دفعة تمثلها: مربوطة بحركة الخزنة نفسها، أو
/// يدوية بلا ربط بالخزنة بنفس المبلغ على الفاتورة نفسها ولو بلا
/// ملاحظات، أو دفعة تطبيق مقدمة، فتظهر الدفعة وحدها بلا ازدواج.
/// اتفاق الإشارة: الرصيد = مدين − دائن؛ الموجب «عليه»، والسالب «له».
/// </summary>
public class PartyStatementService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;

    public PartyStatementService(IDbContextFactory<db24804Context> dbFactory)
        => _dbFactory = dbFactory;

    public const string Customer = "Customer";
    public const string Supplier = "Supplier";

    private static void Guard(ClaimsPrincipal? user)
    {
        if (!AppAuthorization.CanViewPartyStatement(user))
            throw new UnauthorizedAccessException("كشف الحساب للأدمن ومدير الحسابات والمحاسب فقط.");
    }

    private static string[] TxTypes(string kind) => kind == Supplier
        ? new[] { TransactionTypes.Purchase, TransactionTypes.PurchaseReturn }
        : new[] { TransactionTypes.Sale, TransactionTypes.SaleReturn };

    private static decimal SignedOpening(Party p)
    {
        var amount = p.OpeningBalance ?? 0m;
        if (amount == 0) return 0m;
        return p.BalanceType == "C" ? -Math.Abs(amount) : Math.Abs(amount);
    }

    // ── بحث الأطراف ──────────────────────────────────────────────
    public async Task<List<StatementPartyDto>> SearchPartiesAsync(
        ClaimsPrincipal? user, string kind, string? search, int take = 30)
    {
        Guard(user);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var ids = await KindPartyIdsAsync(db, kind);
        var query = db.Parties.AsNoTracking().Where(p => ids.Contains(p.PartyId));
        var term = (search ?? "").Trim();
        // بحث فقط (قرار المالك 2026-12-22): لا اقتراحات عند فتح الشاشة.
        if (term.Length == 0) return new List<StatementPartyDto>();
        query = query.Where(StringExtensions.NormalizedContains<Party>(x => x.PartyName, StringExtensions.SearchLikePattern(term))
                .Or(StringExtensions.PhoneContains<Party>(x => x.Phone, term.PhoneDigits()))
                .Or(StringExtensions.PhoneContains<Party>(x => x.Phone2, term.PhoneDigits())));
        return await query.OrderBy(p => p.PartyName).Take(take)
            .Select(p => new StatementPartyDto
            {
                PartyId = p.PartyId, Name = p.PartyName, Phone = p.Phone ?? p.Phone2
            }).ToListAsync();
    }

    /// <summary>أطراف النوع: بنوع الطرف أو بوجود فواتير من نوعه (الطرف 11 مورد بفواتير المرآة).</summary>
    private static async Task<List<int>> KindPartyIdsAsync(db24804Context db, string kind)
    {
        var types = TxTypes(kind);
        var byTx = await db.Transactions.AsNoTracking()
            .Where(t => types.Contains(t.TransactionType))
            .Select(t => t.PartyId).Distinct().ToListAsync();
        var word = kind == Supplier ? "مورد" : "عميل";
        var wordEn = kind == Supplier ? "Supplier" : "Customer";
        var typeIds = (await db.PartyTypes.AsNoTracking().ToListAsync())
            .Where(t => (t.PartyTypeName ?? "").Contains(word)
                     || (t.PartyTypeName ?? "").Contains(wordEn, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.PartyTypeId).ToList();
        var byType = await db.Parties.AsNoTracking()
            .Where(p => typeIds.Contains(p.PartyType))
            .Select(p => p.PartyId).ToListAsync();
        return byTx.Union(byType).Distinct().ToList();
    }

    public async Task<List<(int Id, string Name)>> BranchesAsync(ClaimsPrincipal? user)
    {
        Guard(user);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.Branches.AsNoTracking().OrderBy(b => b.BranchNameAr)
            .Select(b => new { b.BranchId, b.BranchNameAr }).ToListAsync();
        return rows.Select(r => (r.BranchId, r.BranchNameAr)).ToList();
    }

    // ── كشف حساب واحد ─────────────────────────────────────────────
    public async Task<PartyStatementDto?> GetStatementAsync(
        ClaimsPrincipal? user, string kind, int partyId,
        DateTime? from, DateTime? to, int? branchId)
    {
        Guard(user);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var party = await db.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.PartyId == partyId);
        if (party == null) return null;

        var movements = await LoadMovementsAsync(db, kind, new[] { partyId }, branchId);
        var fromDate = from?.Date;
        var toEnd = to?.Date.AddDays(1).AddTicks(-1);

        var opening = SignedOpening(party)
            + movements.Where(m => fromDate.HasValue && m.Date < fromDate.Value)
                       .Sum(m => m.Debit - m.Credit);
        var period = movements
            .Where(m => (!fromDate.HasValue || m.Date >= fromDate.Value)
                     && (!toEnd.HasValue || m.Date <= toEnd.Value))
            .OrderBy(m => m.Date).ThenBy(m => m.SortOrder).ThenBy(m => m.RefId)
            .ToList();

        var running = opening;
        foreach (var m in period)
        {
            running += m.Debit - m.Credit;
            m.RunningBalance = running;
        }

        var dto = new PartyStatementDto
        {
            Kind = kind,
            PartyId = party.PartyId,
            PartyName = party.PartyName,
            Phone = party.Phone ?? party.Phone2,
            From = fromDate,
            To = to?.Date,
            OpeningBalance = opening,
            TotalDebit = period.Sum(m => m.Debit),
            TotalCredit = period.Sum(m => m.Credit),
            ClosingBalance = running,
            Movements = period,
            LastMovementDate = movements.Count == 0 ? null : movements.Max(m => m.Date)
        };
        dto.Aging = await AgingAsync(db, kind, partyId, branchId);
        dto.Overdue = dto.Aging.Where(a => a.Label != "حالي").Sum(a => a.Amount);
        dto.Invoices = await InvoicesAsync(db, kind, partyId, branchId);
        return dto;
    }

    private async Task<List<StatementMovementDto>> LoadMovementsAsync(
        db24804Context db, string kind, int[] partyIds, int? branchId)
    {
        var types = TxTypes(kind);
        var txQuery = db.Transactions.AsNoTracking()
            .Where(t => partyIds.Contains(t.PartyId) && types.Contains(t.TransactionType)
                     && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled));
        if (branchId.HasValue) txQuery = txQuery.Where(t => t.BranchId == branchId.Value);
        var txs = await txQuery.Select(t => new
        {
            t.TransactionId, t.PartyId, t.TransactionDate, t.TransactionType,
            t.ReferenceNumber, t.ReferenceType, t.GrandTotal, t.Notes
        }).ToListAsync();

        // ربط المرآة بفاتورة العميل (قرار المالك 2026-12-22): يظهر اسم
        // العميل ورقم فاتورته في حركة المرآة ودفعتها والتصدير.
        var mirrorSaleIds = txs
            .Where(t => (t.ReferenceType ?? "").StartsWith("MirrorOf:"))
            .Select(t => int.TryParse(t.ReferenceType!["MirrorOf:".Length..], out var id) ? id : 0)
            .Where(id => id > 0).Distinct().ToList();
        var mirrorLinks = new Dictionary<int, (string Client, string? Reference)>();
        if (mirrorSaleIds.Count > 0)
        {
            var sales = await db.Transactions.AsNoTracking()
                .Where(t => mirrorSaleIds.Contains(t.TransactionId))
                .Select(t => new { t.TransactionId, t.ReferenceNumber, t.PartyId })
                .ToListAsync();
            var clientIds = sales.Select(x => x.PartyId).Distinct().ToList();
            var clientNames = await db.Parties.AsNoTracking()
                .Where(x => clientIds.Contains(x.PartyId))
                .Select(x => new { x.PartyId, x.PartyName })
                .ToDictionaryAsync(x => x.PartyId, x => x.PartyName);
            foreach (var sale in sales)
                mirrorLinks[sale.TransactionId] =
                    (clientNames.GetValueOrDefault(sale.PartyId, "عميل"), sale.ReferenceNumber);
        }
        (string Client, string? Reference, int SaleId)? MirrorLink(string? referenceType)
        {
            if (!(referenceType ?? "").StartsWith("MirrorOf:")) return null;
            if (!int.TryParse(referenceType!["MirrorOf:".Length..], out var saleId)) return null;
            return mirrorLinks.TryGetValue(saleId, out var link)
                ? (link.Client, link.Reference, saleId) : null;
        }

        var movements = new List<StatementMovementDto>();
        foreach (var t in txs)
        {
            var isMirror = (t.ReferenceType ?? "").StartsWith("MirrorOf:");
            var mirror = MirrorLink(t.ReferenceType);
            var (label, debit, credit) = t.TransactionType switch
            {
                TransactionTypes.Sale => ("فاتورة مبيعات", t.GrandTotal, 0m),
                TransactionTypes.SaleReturn => ("مرتجع مبيعات", 0m, t.GrandTotal),
                TransactionTypes.Purchase => (isMirror
                    ? mirror == null ? "فاتورة مرآة" : $"فاتورة مرآة — العميل: {mirror.Value.Client}"
                    : "فاتورة شراء", 0m, t.GrandTotal),
                _ => ("مرتجع شراء", t.GrandTotal, 0m)
            };
            movements.Add(new StatementMovementDto
            {
                PartyId = t.PartyId, Date = t.TransactionDate, Kind = label,
                Reference = mirror == null ? t.ReferenceNumber
                    : $"{t.ReferenceNumber} ← فاتورة العميل {mirror.Value.Reference}",
                Debit = debit, Credit = credit, IsInvoice = true,
                TransactionId = t.TransactionId, RefId = t.TransactionId, SortOrder = 1,
                Notes = t.Notes,
                LinkedClientName = mirror?.Client,
                LinkedInvoiceReference = mirror?.Reference,
                LinkedTransactionId = mirror?.SaleId
            });
        }

        var txIds = txs.Select(t => t.TransactionId).ToList();
        var payments = new List<(int PaymentId, int TransactionId, DateTime PaymentDate,
            decimal Amount, string? PaymentMethod, string? Notes, int? CashboxTransactionId)>();
        if (txIds.Count > 0)
        {
            payments = (await db.Payments.AsNoTracking()
                .Where(p => txIds.Contains(p.TransactionId))
                .Select(p => new
                {
                    p.PaymentId, p.TransactionId, p.PaymentDate, p.Amount,
                    p.PaymentMethod, p.Notes, p.CashboxTransactionId
                })
                .ToListAsync())
                .Select(p => (p.PaymentId, p.TransactionId, p.PaymentDate, p.Amount,
                    p.PaymentMethod, p.Notes, p.CashboxTransactionId)).ToList();
            var txById = txs.ToDictionary(t => t.TransactionId);
            foreach (var p in payments)
            {
                var tx = txById[p.TransactionId];
                var mirror = MirrorLink(tx.ReferenceType);
                var isSaleSide = tx.TransactionType is TransactionTypes.Sale or TransactionTypes.SaleReturn;
                movements.Add(new StatementMovementDto
                {
                    PartyId = tx.PartyId, Date = p.PaymentDate,
                    Kind = isSaleSide ? "دفعة من العميل"
                        : mirror == null ? "دفعة للمورد" : $"دفعة للمصنع — العميل: {mirror.Value.Client}",
                    Reference = mirror == null ? tx.ReferenceNumber
                        : $"{tx.ReferenceNumber} ← فاتورة العميل {mirror.Value.Reference}",
                    Debit = isSaleSide ? 0m : p.Amount,
                    Credit = isSaleSide ? p.Amount : 0m,
                    TransactionId = tx.TransactionId, RefId = p.PaymentId, SortOrder = 2,
                    Notes = string.Join(" — ", new[] { MethodLabel(p.PaymentMethod), p.Notes }
                        .Where(s => !string.IsNullOrWhiteSpace(s))),
                    LinkedClientName = mirror?.Client,
                    LinkedInvoiceReference = mirror?.Reference,
                    LinkedTransactionId = mirror?.SaleId
                });
            }
        }

        if (kind == Customer && txIds.Count > 0)
        {
            // الرسوم المطبقة على فاتورة والمحصلة بالخزنة: قبضها مسجل حركة
            // Charge في الخزنة ولا سجل لها في المدفوعات، فبدونها يبقى مبلغها
            // في رصيد العميل رغم سداد فاتورته (م ساره: رسوم توصيل 1,000 × 2).
            // دليل التحصيل هو حركة الخزنة نفسها؛ رسوم الفاتورة غير المحصلة
            // منفصلة (بلا حركة Charge) لا تُضاف، فدفعات الفاتورة تغطيها.
            var appliedCharges = await db.AdditionalCharges.AsNoTracking()
                .Where(c => (c.AppliedToTransactionId != null && txIds.Contains(c.AppliedToTransactionId.Value))
                         || (c.TransactionId != null && txIds.Contains(c.TransactionId.Value)))
                .Where(c => c.Status == null || c.Status == ChargeStatuses.Applied
                         || c.Status == ChargeStatuses.Paid)
                .Select(c => new
                {
                    c.ChargeId, c.ChargeType, c.ChargeDescription, c.ChargeAmount,
                    c.TransactionId, c.AppliedToTransactionId, c.CreatedAt, c.Notes
                })
                .ToListAsync();
            if (appliedCharges.Count > 0)
            {
                var chargeIds = appliedCharges.Select(c => c.ChargeId).ToList();
                var chargeCash = await db.CashboxTransactions.AsNoTracking()
                    .Where(ct => ct.ReferenceType == "Charge"
                              && ct.ReferenceId != null && chargeIds.Contains(ct.ReferenceId.Value))
                    .OrderBy(ct => ct.TransactionDate).ThenBy(ct => ct.CashboxTransactionId)
                    .Select(ct => new
                    {
                        ct.CashboxTransactionId, ct.ReferenceId, ct.TransactionDate, ct.PaymentId
                    })
                    .ToListAsync();
                var cashByCharge = chargeCash
                    .GroupBy(ct => ct.ReferenceId!.Value)
                    .ToDictionary(g => g.Key, g => g.First());
                var txById2 = txs.ToDictionary(t => t.TransactionId);
                // دفعات قد تمثل الرسوم نفسها، وكل دفعة تُمثل رسمًا واحدًا فقط:
                // مربوطة بحركة خزنة الرسوم، أو يدوية بلا ربط بالخزنة بنفس
                // المبلغ على الفاتورة نفسها (بيانات المالك اليدوية القائمة،
                // ولو بلا ملاحظات)، أو دفعة تطبيق مقدمة، أو ببيان «رسوم».
                // الدفعة المربوطة بحركة خزنة أخرى دفعة حقيقية منفصلة،
                // فلا تمنع ظهور الرسوم ولو تساوى المبلغ.
                var represented = payments.ToList();
                foreach (var charge in appliedCharges)
                {
                    if (!cashByCharge.TryGetValue(charge.ChargeId, out var cash)) continue;
                    var amount = charge.ChargeAmount ?? 0m;
                    if (amount <= 0) continue;
                    var txId = charge.AppliedToTransactionId ?? charge.TransactionId;
                    if (txId == null || !txById2.TryGetValue(txId.Value, out var tx)) continue;
                    var duplicate = represented.FirstOrDefault(p =>
                        p.CashboxTransactionId == cash.CashboxTransactionId
                        || (cash.PaymentId.HasValue && p.PaymentId == cash.PaymentId.Value)
                        || (p.TransactionId == txId.Value && p.Amount == amount
                            && (!p.CashboxTransactionId.HasValue
                                || p.PaymentMethod == "Advance"
                                || (p.Notes ?? "").Contains("رسوم"))));
                    if (duplicate != default)
                    {
                        represented.Remove(duplicate);
                        continue;
                    }
                    var label = !string.IsNullOrWhiteSpace(charge.ChargeDescription)
                        ? charge.ChargeDescription.Trim()
                        : ChargeTypes.All.GetValueOrDefault(charge.ChargeType ?? "", "رسوم");
                    movements.Add(new StatementMovementDto
                    {
                        PartyId = tx.PartyId, Date = cash.TransactionDate,
                        Kind = $"{label} محصلة", Reference = tx.ReferenceNumber,
                        Debit = 0m, Credit = amount,
                        TransactionId = tx.TransactionId, RefId = charge.ChargeId, SortOrder = 2,
                        Notes = string.Join(" — ", new[] { "محصلة بالخزنة", charge.Notes }
                            .Where(s => !string.IsNullOrWhiteSpace(s)))
                    });
                }
            }
        }

        if (kind == Customer)
        {
            // الدفعات المقدمة غير المطبقة فقط؛ المطبقة تظهر أعلاه رسومًا محصلة
            // أو دفعة تطبيق على فاتورتها، فلا تُحسب مرتين.
            var advances = await db.AdditionalCharges.AsNoTracking()
                .Where(c => c.PartyId != null && partyIds.Contains(c.PartyId.Value)
                         && c.TransactionId == null
                         && (c.ChargeType == ChargeTypes.Advance || c.ChargeType == ChargeTypes.Other
                             || c.ChargeType == null))
                .Select(c => new { c.ChargeId, c.PartyId, c.ChargeAmount, c.ChargeDescription, c.CreatedAt, c.Notes })
                .ToListAsync();
            foreach (var a in advances)
            {
                movements.Add(new StatementMovementDto
                {
                    PartyId = a.PartyId ?? 0, Date = a.CreatedAt ?? DateTime.Today,
                    Kind = "دفعة مقدمة", Reference = a.ChargeDescription,
                    Debit = 0m, Credit = a.ChargeAmount ?? 0m,
                    RefId = a.ChargeId, SortOrder = 2, Notes = a.Notes
                });
            }
        }
        return movements;
    }

    private static string? MethodLabel(string? method)
        => method != null && PaymentMethods.All.TryGetValue(method, out var label) ? label : method;

    /// <summary>ملخص فواتير الطرف (بيع للعميل، شراء للمورد ومنها مرآة 11):
    /// العدد الكلي والمفتوح والمسدد، وخيارات فلتر الفاتورة في الشاشة.</summary>
    private static async Task<List<StatementInvoiceDto>> InvoicesAsync(
        db24804Context db, string kind, int partyId, int? branchId)
    {
        var invoiceType = kind == Supplier ? TransactionTypes.Purchase : TransactionTypes.Sale;
        var query = db.Transactions.AsNoTracking()
            .Where(t => t.PartyId == partyId && t.TransactionType == invoiceType
                     && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled));
        if (branchId.HasValue) query = query.Where(t => t.BranchId == branchId.Value);
        var rows = await query.OrderBy(t => t.TransactionDate).ThenBy(t => t.TransactionId)
            .Select(t => new
            {
                t.TransactionId, t.ReferenceNumber, t.ReferenceType,
                t.TransactionDate, t.DueDate, t.GrandTotal, t.PaidAmount
            }).ToListAsync();
        var today = DateTime.Today;
        return rows.Select(t =>
        {
            var remaining = t.GrandTotal - t.PaidAmount;
            var age = (today - (t.DueDate ?? t.TransactionDate).Date).Days;
            return new StatementInvoiceDto
            {
                TransactionId = t.TransactionId,
                Reference = t.ReferenceNumber,
                IsMirror = (t.ReferenceType ?? "").StartsWith("MirrorOf:"),
                Date = t.TransactionDate,
                DueDate = t.DueDate,
                Total = t.GrandTotal,
                Paid = t.PaidAmount,
                Remaining = remaining,
                IsSettled = remaining <= 0,
                AgeLabel = remaining <= 0 ? "مسددة"
                    : age <= 0 ? "حالي" : age <= 30 ? "من 1 إلى 30 يوم"
                    : age <= 60 ? "من 31 إلى 60 يوم" : age <= 90 ? "من 61 إلى 90 يوم"
                    : "أكثر من 90 يوم"
            };
        }).ToList();
    }

    private static async Task<List<StatementAgingDto>> AgingAsync(
        db24804Context db, string kind, int partyId, int? branchId)
    {
        var invoiceType = kind == Supplier ? TransactionTypes.Purchase : TransactionTypes.Sale;
        var query = db.Transactions.AsNoTracking()
            .Where(t => t.PartyId == partyId && t.TransactionType == invoiceType
                     && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                     && t.GrandTotal > t.PaidAmount);
        if (branchId.HasValue) query = query.Where(t => t.BranchId == branchId.Value);
        var open = await query
            .Select(t => new { t.TransactionId, Remaining = t.GrandTotal - t.PaidAmount, Eff = t.DueDate ?? t.TransactionDate })
            .ToListAsync();
        var labels = new[] { "حالي", "من 1 إلى 30 يوم", "من 31 إلى 60 يوم", "من 61 إلى 90 يوم", "أكثر من 90 يوم" };
        var buckets = labels.Select(l => new StatementAgingDto { Label = l }).ToList();
        var today = DateTime.Today;
        foreach (var o in open)
        {
            var age = (today - o.Eff.Date).Days;
            var idx = age <= 0 ? 0 : age <= 30 ? 1 : age <= 60 ? 2 : age <= 90 ? 3 : 4;
            buckets[idx].Amount += o.Remaining;
            buckets[idx].Count++;
            buckets[idx].InvoiceIds.Add(o.TransactionId);
        }
        return buckets;
    }

    // ── تقرير الأرصدة المجمع ─────────────────────────────────────
    public async Task<List<PartyBalanceRowDto>> GetBalancesAsync(
        ClaimsPrincipal? user, string kind, string? search, int? branchId, bool onlyWithBalance)
    {
        Guard(user);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var ids = await KindPartyIdsAsync(db, kind);
        var parties = await db.Parties.AsNoTracking()
            .Where(p => ids.Contains(p.PartyId))
            .Select(p => new { p.PartyId, p.PartyName, p.Phone, p.Phone2, p.OpeningBalance, p.BalanceType })
            .ToListAsync();
        var movements = await LoadMovementsAsync(db, kind, ids.ToArray(), branchId);
        var byParty = movements.GroupBy(m => m.PartyId).ToDictionary(g => g.Key, g => g.ToList());

        var invoiceType = kind == Supplier ? TransactionTypes.Purchase : TransactionTypes.Sale;
        var openQuery = db.Transactions.AsNoTracking()
            .Where(t => ids.Contains(t.PartyId) && t.TransactionType == invoiceType
                     && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                     && t.GrandTotal > t.PaidAmount);
        if (branchId.HasValue) openQuery = openQuery.Where(t => t.BranchId == branchId.Value);
        var today = DateTime.Today;
        var overdueByParty = (await openQuery
                .Select(t => new { t.PartyId, Remaining = t.GrandTotal - t.PaidAmount, Eff = t.DueDate ?? t.TransactionDate })
                .ToListAsync())
            .Where(o => o.Eff.Date < today)
            .GroupBy(o => o.PartyId)
            .ToDictionary(g => g.Key, g => g.Sum(o => o.Remaining));

        var term = (search ?? "").Trim();
        var rows = new List<PartyBalanceRowDto>();
        foreach (var p in parties)
        {
            if (term.Length > 0
                && !p.PartyName.Contains(term)
                && !(p.Phone ?? "").Contains(term) && !(p.Phone2 ?? "").Contains(term))
                continue;
            var mine = byParty.GetValueOrDefault(p.PartyId) ?? new List<StatementMovementDto>();
            var balance = SignedOpening(new Party { OpeningBalance = p.OpeningBalance, BalanceType = p.BalanceType })
                          + mine.Sum(m => m.Debit - m.Credit);
            if (onlyWithBalance && balance == 0) continue;
            rows.Add(new PartyBalanceRowDto
            {
                PartyId = p.PartyId, Name = p.PartyName, Phone = p.Phone ?? p.Phone2,
                Balance = balance,
                Overdue = overdueByParty.GetValueOrDefault(p.PartyId),
                LastMovementDate = mine.Count == 0 ? null : mine.Max(m => m.Date)
            });
        }
        return rows.OrderByDescending(r => Math.Abs(r.Balance)).ThenBy(r => r.Name).ToList();
    }

    // ── واتساب: ملخص نصي جاهز ────────────────────────────────────
    public static string? WhatsAppLink(PartyStatementDto s)
    {
        var digits = new string((s.Phone ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length < 10) return null;
        if (digits.StartsWith("00")) digits = digits[2..];
        else if (digits.StartsWith("0")) digits = "2" + digits;
        var balanceText = s.ClosingBalance > 0
            ? $"الرصيد المستحق عليكم: {Money(s.ClosingBalance)} جنيه"
            : s.ClosingBalance < 0
                ? $"رصيدكم لدينا: {Money(-s.ClosingBalance)} جنيه"
                : "لا يوجد رصيد مستحق";
        var lines = new List<string>
        {
            $"كشف حساب {s.PartyName}",
            balanceText
        };
        if (!string.IsNullOrWhiteSpace(s.FilterLabel)) lines.Add(s.FilterLabel);
        if (!string.IsNullOrWhiteSpace(s.ViewModeLabel)) lines.Add(s.ViewModeLabel);
        lines.Add($"عدد الفواتير: {s.Invoices.Count} (مفتوحة {s.Invoices.Count(i => !i.IsSettled)}، مسددة {s.Invoices.Count(i => i.IsSettled)})");
        if (s.Overdue > 0) lines.Add($"منه متأخر: {Money(s.Overdue)} جنيه");
        if (s.LastMovementDate.HasValue)
            lines.Add($"آخر حركة: {s.LastMovementDate.Value:yyyy/MM/dd}");
        lines.Add("يسعدنا خدمتكم دائمًا.");
        return $"https://wa.me/{digits}?text={Uri.EscapeDataString(string.Join("\n", lines))}";
    }

    public static string Money(decimal v) => v.ToString("N2", CultureInfo.InvariantCulture);
    public static string BalanceLabel(decimal balance)
        => balance > 0 ? "عليه" : balance < 0 ? "له" : "مسدد";

    // ── Excel ────────────────────────────────────────────────────
    public byte[] StatementExcel(ClaimsPrincipal? user, PartyStatementDto s)
    {
        Guard(user);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("كشف حساب");
        ws.RightToLeft = true;
        ws.Cell(1, 1).Value = $"كشف حساب {(s.Kind == Supplier ? "مورد" : "عميل")}: {s.PartyName}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = PeriodLine(s);
        ws.Cell(3, 1).Value = CountsLine(s);
        var headers = new[] { "التاريخ", "البيان", "المرجع", "مدين", "دائن", "الرصيد", "اتجاهه", "ملاحظات" };
        for (var i = 0; i < headers.Length; i++)
        {
            var c = ws.Cell(4, i + 1);
            c.Value = headers[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#0A1628");
            c.Style.Font.FontColor = XLColor.White;
        }
        var row = 5;
        if (string.IsNullOrWhiteSpace(s.FilterLabel))
            WriteRow(ws, row++, s.From, "رصيد افتتاحي", null,
                s.OpeningBalance > 0 ? s.OpeningBalance : 0,
                s.OpeningBalance < 0 ? -s.OpeningBalance : 0,
                s.OpeningBalance, null);
        foreach (var m in s.Movements)
            WriteRow(ws, row++, m.Date, m.Kind, m.Reference, m.Debit, m.Credit, m.RunningBalance, m.Notes);
        ws.Cell(row, 3).Value = "الإجمالي";
        ws.Cell(row, 3).Style.Font.Bold = true;
        ws.Cell(row, 4).Value = s.TotalDebit;
        ws.Cell(row, 5).Value = s.TotalCredit;
        ws.Cell(row, 6).Value = s.ClosingBalance;
        ws.Cell(row, 7).Value = BalanceLabel(s.ClosingBalance);
        for (var col = 4; col <= 7; col++) ws.Cell(row, col).Style.Font.Bold = true;
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BalancesExcel(ClaimsPrincipal? user, string kind, List<PartyBalanceRowDto> rows)
    {
        Guard(user);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("الأرصدة");
        ws.RightToLeft = true;
        ws.Cell(1, 1).Value = kind == Supplier ? "أرصدة الموردين" : "أرصدة العملاء";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        var headers = new[] { "الاسم", "الهاتف", "الرصيد", "اتجاهه", "المتأخر", "آخر حركة" };
        for (var i = 0; i < headers.Length; i++)
        {
            var c = ws.Cell(3, i + 1);
            c.Value = headers[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#0A1628");
            c.Style.Font.FontColor = XLColor.White;
        }
        var row = 4;
        foreach (var r in rows)
        {
            ws.Cell(row, 1).Value = r.Name;
            ws.Cell(row, 2).Value = r.Phone;
            ws.Cell(row, 3).Value = r.Balance;
            ws.Cell(row, 3).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 4).Value = BalanceLabel(r.Balance);
            ws.Cell(row, 5).Value = r.Overdue;
            ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
            if (r.LastMovementDate.HasValue)
            {
                ws.Cell(row, 6).Value = r.LastMovementDate.Value;
                ws.Cell(row, 6).Style.DateFormat.Format = "yyyy/MM/dd";
            }
            row++;
        }
        ws.Cell(row, 1).Value = "الإجمالي";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 3).Value = rows.Sum(r => r.Balance);
        ws.Cell(row, 3).Style.Font.Bold = true;
        ws.Cell(row, 3).Style.NumberFormat.Format = "#,##0.00";
        ws.Cell(row, 5).Value = rows.Sum(r => r.Overdue);
        ws.Cell(row, 5).Style.Font.Bold = true;
        ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteRow(IXLWorksheet ws, int row, DateTime? date, string kind,
        string? reference, decimal debit, decimal credit, decimal balance, string? notes)
    {
        if (date.HasValue)
        {
            ws.Cell(row, 1).Value = date.Value;
            ws.Cell(row, 1).Style.DateFormat.Format = "yyyy/MM/dd";
        }
        ws.Cell(row, 2).Value = kind;
        ws.Cell(row, 3).Value = reference;
        if (debit != 0) ws.Cell(row, 4).Value = debit;
        if (credit != 0) ws.Cell(row, 5).Value = credit;
        ws.Cell(row, 6).Value = balance;
        ws.Cell(row, 7).Value = BalanceLabel(balance);
        ws.Cell(row, 8).Value = notes;
        foreach (var col in new[] { 4, 5, 6 })
            ws.Cell(row, col).Style.NumberFormat.Format = "#,##0.00";
    }

    public static string PeriodLine(PartyStatementDto s)
    {
        var period = s.From.HasValue || s.To.HasValue
            ? $"الفترة: {s.From?.ToString("yyyy/MM/dd") ?? "البداية"} إلى {s.To?.ToString("yyyy/MM/dd") ?? "اليوم"}"
            : "كل الحركات من أول يوم";
        var line = string.IsNullOrWhiteSpace(s.FilterLabel) ? period : $"{period} — {s.FilterLabel}";
        return string.IsNullOrWhiteSpace(s.ViewModeLabel) ? line : $"{line} — {s.ViewModeLabel}";
    }

    public static string CountsLine(PartyStatementDto s)
        => $"الفواتير: {s.Invoices.Count} (مفتوحة {s.Invoices.Count(i => !i.IsSettled)}، مسددة {s.Invoices.Count(i => i.IsSettled)}) — الحركات المعروضة: {s.Movements.Count}";
}

public class StatementPartyDto
{
    public int PartyId { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
}

public class PartyStatementDto
{
    public string Kind { get; set; } = PartyStatementService.Customer;
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public string? Phone { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public decimal ClosingBalance { get; set; }
    public decimal Overdue { get; set; }
    public DateTime? LastMovementDate { get; set; }
    public List<StatementMovementDto> Movements { get; set; } = new();
    public List<StatementAgingDto> Aging { get; set; } = new();
    public List<StatementInvoiceDto> Invoices { get; set; } = new();
    /// <summary>وصف فلتر العرض المحدد (مدة أو فاتورة) ليظهر في التصدير والواتساب.</summary>
    public string? FilterLabel { get; set; }
    /// <summary>ترتيب العرض المختار (بترتيب التاريخ أو تجميع بالفاتورة)
    /// ليظهر في التصدير والواتساب دون إخفاء صف الرصيد الافتتاحي.</summary>
    public string? ViewModeLabel { get; set; }
}

public class StatementMovementDto
{
    public int PartyId { get; set; }
    public DateTime Date { get; set; }
    public string Kind { get; set; } = "";
    public string? Reference { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal RunningBalance { get; set; }
    public bool IsInvoice { get; set; }
    public int? TransactionId { get; set; }
    public int RefId { get; set; }
    public int SortOrder { get; set; }
    public string? Notes { get; set; }
    public string? LinkedClientName { get; set; }
    public string? LinkedInvoiceReference { get; set; }
    public int? LinkedTransactionId { get; set; }
}

public class StatementAgingDto
{
    public string Label { get; set; } = "";
    public decimal Amount { get; set; }
    public int Count { get; set; }
    public List<int> InvoiceIds { get; set; } = new();
}

public class StatementInvoiceDto
{
    public int TransactionId { get; set; }
    public string? Reference { get; set; }
    public bool IsMirror { get; set; }
    public DateTime Date { get; set; }
    public DateTime? DueDate { get; set; }
    public decimal Total { get; set; }
    public decimal Paid { get; set; }
    public decimal Remaining { get; set; }
    public bool IsSettled { get; set; }
    public string AgeLabel { get; set; } = "";
}

public class PartyBalanceRowDto
{
    public int PartyId { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public decimal Balance { get; set; }
    public decimal Overdue { get; set; }
    public DateTime? LastMovementDate { get; set; }
}
