using System.Data;
using System.Data.Common;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class JobOrderReviewService
{
    public const string PhaseReviewing = "Reviewing";
    public const string PhaseWaiting = "WaitingManagers";
    public const string PhaseFollowUp = "FollowUp";

    public const string KindInquiry = "Inquiry";
    public const string KindNote = "Note";
    public const string KindComment = "Comment";
    public const string KindFinish = "Finish";
    public const string KindPreliminary = "Preliminary";
    public const string KindChange = "Change";
    public const string KindClientApproved = "ClientApproved";
    public const string KindClientChange = "ClientChange";

    public const string SeatFactory = "Factory";
    public const string SeatProduction = "Production";
    public const string TargetDesign = "Design";
    public const string TargetSales = "Sales";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationService _notify;

    public JobOrderReviewService(IDbContextFactory<db24804Context> dbFactory, NotificationService notify)
    {
        _dbFactory = dbFactory;
        _notify = notify;
    }

    public async Task<JobOrderReviewView> GetAsync(int partyId, int invoiceId, string? username)
    {
        if (partyId <= 0 || invoiceId <= 0)
            return new JobOrderReviewView();
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return new JobOrderReviewView();

        if (!await EnsureStateAsync(db, partyId, invoiceId))
            return new JobOrderReviewView();
        var state = await ReadStateAsync(db, partyId, invoiceId);
        var actor = await ActorAsync(db, username, partyId);
        if (!actor.CanView)
            return new JobOrderReviewView();
        var entries = await ReadEntriesAsync(db, partyId, invoiceId);
        var approvedAt = await ApprovedOrderAtAsync(db, invoiceId)
            ?? entries.LastOrDefault(e => e.RoundNo == state.RoundNo && e.Kind == KindClientApproved)?.CreatedAt;
        var closed = approvedAt.HasValue;
        return new JobOrderReviewView
        {
            Ready = true,
            Phase = state.Phase,
            RoundNo = state.RoundNo,
            FactoryCloseKind = state.FactoryCloseKind,
            ProductionCloseKind = state.ProductionCloseKind,
            Entries = entries,
            InvoiceId = invoiceId,
            InvoiceNumber = await InvoiceNumberAsync(db, invoiceId),
            Closed = closed,
            ApprovedAt = approvedAt,
            CanFinish = !closed && actor.CanFinish && state.Phase == PhaseReviewing,
            CanReopen = !closed && actor.CanFinish && state.Phase == PhaseFollowUp,
            CanInquire = !closed && actor.CanFinish,
            CanNote = !closed && actor.CanNote,
            CanComment = !closed && actor.CanComment,
            CanCloseFactory = !closed && actor.CanCloseFactory && state.Phase == PhaseWaiting && string.IsNullOrWhiteSpace(state.FactoryCloseKind),
            CanCloseProduction = !closed && actor.CanCloseProduction && state.Phase == PhaseWaiting && string.IsNullOrWhiteSpace(state.ProductionCloseKind),
            CanClientApprove = !closed && actor.CanFollowUp && state.Phase == PhaseFollowUp,
            CanClientChange = !closed && actor.CanFollowUp && state.Phase == PhaseFollowUp
        };
    }

    /// <summary>
    /// بوابة اعتماد أمر التنفيذ (خادمية): لا اعتماد قبل اكتمال مراجعة الجوب
    /// أوردر لهذه الفاتورة بعينها — إنهاء مهندس التنفيذ، وإغلاق مدير المصنع
    /// ومدير الإنتاج (اعتمادًا مبدئيًا أو طلب تعديل)، ثم موافقة العميل المسجلة
    /// في الجولة الحالية. أي خطوة ناقصة تمنع الاعتماد، ولا يكفي ظهور زر
    /// الاعتماد في الشاشة.
    /// </summary>
    public async Task<(bool Ok, string Message)> CanApproveExecutionOrderAsync(int partyId, int invoiceId)
    {
        if (partyId <= 0 || invoiceId <= 0)
            return (false, "لا يمكن الاعتماد. الفاتورة أو العميل غير محدد.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var invoice = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionId == invoiceId)
            .Select(t => new { t.PartyId, t.TransactionType, t.InvoiceStatus })
            .FirstOrDefaultAsync();
        if (invoice == null || invoice.PartyId != partyId
            || invoice.TransactionType != TransactionTypes.Sale
            || invoice.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "لا يمكن الاعتماد. الفاتورة ليست فاتورة بيع قائمة لهذا العميل.");
        if (!await TablesReadyAsync(db))
            return (false, "لا يمكن الاعتماد. مراجعة الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await EnsureStateAsync(db, partyId, invoiceId))
            return (false, "لا يمكن الاعتماد. مراجعة هذه الفاتورة غير متاحة حاليًا.");

        var state = await ReadStateAsync(db, partyId, invoiceId);
        if (state.Phase == PhaseReviewing)
            return (false, "لا يمكن الاعتماد. مراجعة مهندس التنفيذ لم تنتهِ بعد لهذه الفاتورة.");
        if (state.Phase == PhaseWaiting
            || string.IsNullOrWhiteSpace(state.FactoryCloseKind)
            || string.IsNullOrWhiteSpace(state.ProductionCloseKind))
            return (false, "لا يمكن الاعتماد. يلزم إغلاق مدير المصنع ومدير الإنتاج دورهما في مراجعة هذه الفاتورة أولًا.");
        if (state.Phase != PhaseFollowUp)
            return (false, "لا يمكن الاعتماد. مراجعة الجوب أوردر لهذه الفاتورة غير مكتملة.");

        var finished = await ScalarAsync<int>(db, @"
SELECT CASE WHEN EXISTS (
    SELECT 1 FROM dbo.JobOrderReviews
    WHERE PartyId = @party AND TransactionId = @invoice AND RoundNo = @round AND Kind = @kind
) THEN 1 ELSE 0 END",
            ("@party", partyId), ("@invoice", invoiceId), ("@round", state.RoundNo), ("@kind", KindFinish));
        if (finished != 1)
            return (false, "لا يمكن الاعتماد. إنهاء مراجعة مهندس التنفيذ غير مسجل في الجولة الحالية.");

        // آخر قرار للعميل في الجولة الحالية يجب أن يكون الموافقة؛ طلب تعديل
        // لاحق لها يمنع الاعتماد حتى تكتمل جولة جديدة بموافقة جديدة.
        var lastClientKind = await ScalarAsync<string>(db, @"
SELECT TOP 1 Kind FROM dbo.JobOrderReviews
WHERE PartyId = @party AND TransactionId = @invoice AND RoundNo = @round
  AND Kind IN (@approved, @change)
ORDER BY ReviewId DESC",
            ("@party", partyId), ("@invoice", invoiceId), ("@round", state.RoundNo),
            ("@approved", KindClientApproved), ("@change", KindClientChange));
        if (!string.Equals(lastClientKind, KindClientApproved, StringComparison.Ordinal))
            return (false, "لا يمكن الاعتماد. موافقة العميل على أمر التشغيل غير مسجلة لهذه الفاتورة بعد.");

        // بوابة الصور المطلوبة (2026-12-25): رسم وتصنيع لكل قطعة وموديل
        // لكل بند، أو عدم انطباق بسبب أو استثناء معتمد من مدير.
        var images = await JobOrderEngineerTaskService.ValidateImagesAsync(db, partyId, invoiceId);
        if (!images.Ok)
            return (false, images.Message.Replace("لا يمكن الإنهاء", "لا يمكن الاعتماد"));
        return (true, "");
    }

    public async Task<(bool Ok, string Message)> AddAsync(
        int partyId, int invoiceId, string kind, string? body, string? target, string? seat, bool affectsCost, string? username)
    {
        if (partyId <= 0 || invoiceId <= 0)
            return (false, "اختر فاتورة المراجعة أولًا.");
        var text = body?.Trim() ?? "";
        if (kind != KindPreliminary && kind != KindClientApproved && string.IsNullOrWhiteSpace(text))
            return (false, "اكتب النص.");
        if (text.Length > 1000)
            text = text[..1000];
        if (kind == KindPreliminary && string.IsNullOrWhiteSpace(text))
            text = "اعتماد مبدئي.";
        if (kind == KindClientApproved && string.IsNullOrWhiteSpace(text))
            text = "وافق العميل على أمر التشغيل.";

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return (false, "مراجعة الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");

        if (!await EnsureStateAsync(db, partyId, invoiceId))
            return (false, "مراجعة هذه الفاتورة غير متاحة حاليًا.");
        var state = await ReadStateAsync(db, partyId, invoiceId);
        var actor = await ActorAsync(db, username, partyId);
        var by = string.IsNullOrWhiteSpace(username) ? "System" : username.Trim();
        if ((await ApprovedOrderAtAsync(db, invoiceId)).HasValue)
            return (false, "أمر التنفيذ معتمد ومنتهى. المراجعة مغلقة.");
        var existing = await ReadEntriesAsync(db, partyId, invoiceId);
        if (existing.Any(e => e.RoundNo == state.RoundNo && e.Kind == KindClientApproved))
            return (false, "وافق العميل وسُجّلت الموافقة. المراجعة معتمدة ومنتهية.");

        switch (kind)
        {
            case KindInquiry:
                if (!actor.CanFinish)
                    return (false, "الاستفسار من مراجعة مهندس التنفيذ.");
                if (target != TargetDesign && target != TargetSales)
                    return (false, "اختر مهندس التصميم أو موظف المبيعات.");
                break;
            case KindNote:
                if (!actor.CanNote)
                    return (false, "ليس لديك صلاحية إضافة ملاحظة.");
                break;
            case KindComment:
                if (!actor.CanComment)
                    return (false, "التعليق لمدير المصنع أو مدير الإنتاج.");
                break;
            case KindFinish:
                if (!actor.CanFinish)
                    return (false, "إنهاء المراجعة لمهندس التنفيذ.");
                if (state.Phase != PhaseReviewing)
                    return (false, "المراجعة ليست في دور مهندس التنفيذ.");
                // بوابة الصور المطلوبة (2026-12-25) قبل تسجيل الإنهاء نفسه.
                var imagesGate = await JobOrderEngineerTaskService.ValidateImagesAsync(db, partyId, invoiceId);
                if (!imagesGate.Ok)
                    return (false, imagesGate.Message);
                break;
            case KindPreliminary:
            case KindChange:
                if (seat != SeatFactory && seat != SeatProduction)
                    return (false, "اختر دور المدير.");
                if (seat == SeatFactory && !actor.CanCloseFactory)
                    return (false, "اعتماد مدير المصنع له أو للأدمن.");
                if (seat == SeatProduction && !actor.CanCloseProduction)
                    return (false, "اعتماد مدير الإنتاج له أو للأدمن.");
                if (state.Phase != PhaseWaiting)
                    return (false, "دور المديرين يبدأ بعد إنهاء مراجعة مهندس التنفيذ.");
                if (seat == SeatFactory && !string.IsNullOrWhiteSpace(state.FactoryCloseKind))
                    return (false, "مدير المصنع أغلق دوره في هذه الجولة.");
                if (seat == SeatProduction && !string.IsNullOrWhiteSpace(state.ProductionCloseKind))
                    return (false, "مدير الإنتاج أغلق دوره في هذه الجولة.");
                if (kind == KindChange && string.IsNullOrWhiteSpace(body))
                    return (false, "اكتب طلب التعديل.");
                break;
            case KindClientApproved:
            case KindClientChange:
                if (!actor.CanFollowUp)
                    return (false, "متابعة العميل للمبيعات ومهندس التصميم.");
                if (state.Phase != PhaseFollowUp)
                    return (false, "متابعة العميل تبدأ بعد إغلاق مدير المصنع ومدير الإنتاج.");
                if (kind == KindClientChange && string.IsNullOrWhiteSpace(body))
                    return (false, "اكتب تعديل العميل المطلوب.");
                if (kind == KindClientApproved)
                {
                    // موافقة العميل تجمّد الصور؛ بوابتها قبل التسجيل حتى لا
                    // تُقفل خانات ناقصة ثم يتعذر اعتماد أمر التنفيذ.
                    var clientImagesGate = await JobOrderEngineerTaskService.ValidateImagesAsync(db, partyId, invoiceId);
                    if (!clientImagesGate.Ok)
                        return (false, clientImagesGate.Message.Replace("لا يمكن الإنهاء", "لا يمكن تسجيل موافقة العميل"));
                }
                break;
            default:
                return (false, "نوع المراجعة غير معروف.");
        }

        await InsertAsync(db, partyId, invoiceId, state.RoundNo, kind, text, target, kind == KindChange && affectsCost, by);

        if (kind == KindFinish)
        {
            await ExecAsync(db, @"
UPDATE dbo.JobOrderReviewStates
SET Phase = @phase, ExecutionFinishedAt = GETDATE()
WHERE PartyId = @party AND TransactionId = @invoice AND Phase = @reviewing",
                ("@phase", PhaseWaiting), ("@party", partyId), ("@invoice", invoiceId), ("@reviewing", PhaseReviewing));
            await NotifyManagersAsync(db, partyId, invoiceId, by);
            return (true, "انتهت المراجعة. وصل الإشعار لمدير المصنع ومدير الإنتاج.");
        }

        if (kind == KindInquiry)
        {
            await NotifyInquiryAsync(db, partyId, invoiceId, target!, text, by);
            return (true, "تم إرسال الاستفسار.");
        }

        if (kind is KindPreliminary or KindChange)
        {
            var column = seat == SeatFactory ? "FactoryCloseKind" : "ProductionCloseKind";
            var stored = kind == KindChange ? KindChange : KindPreliminary;
            await ExecAsync(db, $@"
UPDATE dbo.JobOrderReviewStates
SET {column} = @kind
WHERE PartyId = @party AND TransactionId = @invoice AND Phase = @phase AND {column} IS NULL",
                ("@kind", stored), ("@party", partyId), ("@invoice", invoiceId), ("@phase", PhaseWaiting));
            var sent = await TrySendFollowUpAsync(db, partyId, invoiceId, by);
            return (true, sent
                ? "أُغلق الدور، ووصل الإشعار لمتابعة العميل."
                : "أُغلق الدور. الإشعار ينتظر إغلاق المدير الآخر.");
        }

        if (kind == KindClientApproved)
        {
            // موافقة العميل تجمّد صور الجوب أوردر الجاهزة معتمدة (إن وجد جدولها).
            await JobOrderEngineerTaskService.SetFrozenAsync(db, partyId, invoiceId, frozen: true, by);
            var partyName = await PartyNameAsync(db, partyId);
            await NotifyConcernedAsync(db, partyId, invoiceId, "وافق العميل على أمر التشغيل",
                $"جوب أوردر العميل {partyName}: وافق العميل على أمر التشغيل وسُجّل الاعتماد الفعلي. المراجعة منتهية.", by);
            return (true, "سُجّلت موافقة العميل. المراجعة معتمدة ومنتهية.");
        }

        if (kind == KindClientChange)
        {
            await ExecAsync(db, @"
UPDATE dbo.JobOrderReviewStates
SET RoundNo = RoundNo + 1,
    Phase = @phase,
    ExecutionFinishedAt = NULL,
    FactoryCloseKind = NULL,
    ProductionCloseKind = NULL,
    FollowUpSentAt = NULL
WHERE PartyId = @party AND TransactionId = @invoice AND Phase = @follow",
                ("@phase", PhaseReviewing), ("@party", partyId), ("@invoice", invoiceId), ("@follow", PhaseFollowUp));
            // طلب تعديل العميل يفك تجميد الصور المعتمدة عائدة جاهزة للاستبدال.
            await JobOrderEngineerTaskService.SetFrozenAsync(db, partyId, invoiceId, frozen: false, by);
            var partyName = await PartyNameAsync(db, partyId);
            var preview = text.Length > 300 ? text[..300] + "…" : text;
            await NotifyConcernedAsync(db, partyId, invoiceId, "طلب العميل تعديلًا",
                $"جوب أوردر العميل {partyName}: طلب العميل تعديلًا وعادت المراجعة لمهندس التنفيذ بجولة جديدة. {preview}", by);
            return (true, "سُجّل طلب تعديل العميل. عادت المراجعة لمهندس التنفيذ بجولة جديدة.");
        }

        return (true, "تم التسجيل.");
    }

    public async Task<(bool Ok, string Message)> ReopenAsync(int partyId, int invoiceId, string? username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return (false, "مراجعة الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");
        var actor = await ActorAsync(db, username, partyId);
        if (!actor.CanFinish)
            return (false, "إعادة الفتح لمهندس التنفيذ.");
        if ((await ApprovedOrderAtAsync(db, invoiceId)).HasValue)
            return (false, "أمر التنفيذ معتمد ومنتهى. المراجعة مغلقة.");
        var count = await ExecAsync(db, @"
UPDATE dbo.JobOrderReviewStates
SET RoundNo = RoundNo + 1,
    Phase = @phase,
    ExecutionFinishedAt = NULL,
    FactoryCloseKind = NULL,
    ProductionCloseKind = NULL,
    FollowUpSentAt = NULL
WHERE PartyId = @party AND TransactionId = @invoice AND Phase = @follow",
            ("@phase", PhaseReviewing), ("@party", partyId), ("@invoice", invoiceId), ("@follow", PhaseFollowUp));
        if (count == 1)
            await JobOrderEngineerTaskService.SetFrozenAsync(db, partyId, invoiceId, frozen: false,
                string.IsNullOrWhiteSpace(username) ? "System" : username.Trim());
        return count == 1
            ? (true, "عادت المراجعة إلى مهندس التنفيذ.")
            : (false, "لا توجد متابعة مغلقة لإعادة فتحها.");
    }

    public async Task NotifyApprovedAsync(
        int partyId, string? customerName, string? invoiceNo, DateTime? due, int executionOrderId, int invoiceId, string? actor, bool sampleRequired)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var name = string.IsNullOrWhiteSpace(customerName) ? "العميل" : customerName.Trim();
            var number = string.IsNullOrWhiteSpace(invoiceNo) ? $"#{invoiceId}" : invoiceNo.Trim();
            var dueText = due.HasValue ? due.Value.ToString("yyyy/MM/dd") : "غير محدد";
            var sampleLine = sampleRequired ? "العينة: مطلوبة." : "العينة: غير مطلوبة.";
            var message = $"{number}: تم اعتماد أمر التنفيذ للعميل {name}. تاريخ التسليم {dueText}. {sampleLine} حضّروا اجتماع الخطة في أقرب وقت. الدعوة يرسلها مهندس التنفيذ أو الأدمن.";
            var by = string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim();
            var executionForm = $"sales/invoices/{invoiceId}/execution";
            await SendRoleAsync(db, SystemRoles.FactoryManager, "اعتماد أمر التنفيذ", message, by, executionForm, "Transactions", invoiceId);
            await SendRoleAsync(db, SystemRoles.ProductionManager, "اعتماد أمر التنفيذ", message, by, executionForm, "Transactions", invoiceId);
            foreach (var username in await ExecutionRecipientsAsync(db, partyId))
            {
                if (string.Equals(username, by, StringComparison.OrdinalIgnoreCase))
                    continue;
                var form = partyId > 0 ? $"customers/{partyId}/job-spec" : "job-spec";
                await _notify.AddAsync("اعتماد أمر التنفيذ", message, username, by, form, "Parties", null);
            }
            var invite = $"{number}: تم اعتماد أمر التنفيذ للعميل {name}. تاريخ التسليم {dueText}. أرسل دعوة اجتماع الخطة.";
            var planForm = "factory/production-plans";
            foreach (var username in await ExecutionReviewRecipientsAsync(partyId))
            {
                if (string.IsNullOrWhiteSpace(username) || string.Equals(username, by, StringComparison.OrdinalIgnoreCase))
                    continue;
                await _notify.AddAsync("دعوة اجتماع الخطة", invite, username, by, planForm, "ExecutionOrders", executionOrderId);
            }
        }
        catch
        {
            // الاعتماد محفوظ حتى لو الإشعار فشل
        }
    }

    private async Task<bool> TrySendFollowUpAsync(db24804Context db, int partyId, int invoiceId, string actor)
    {
        var state = await ReadStateAsync(db, partyId, invoiceId);
        if (state.Phase != PhaseWaiting
            || string.IsNullOrWhiteSpace(state.FactoryCloseKind)
            || string.IsNullOrWhiteSpace(state.ProductionCloseKind)
            || state.FollowUpSentAt.HasValue)
            return false;

        var changes = await ReadEntriesAsync(db, partyId, invoiceId);
        var roundChanges = changes
            .Where(e => e.RoundNo == state.RoundNo && e.Kind == KindChange)
            .ToList();
        var changeLines = roundChanges
            .Select(e => e.Body)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Take(4)
            .ToList();
        var touchesCost = roundChanges.Any(e => e.AffectsCost);
        var partyName = await PartyNameAsync(db, partyId);
        var invoiceNo = await InvoiceNumberAsync(db, invoiceId);
        var message = changeLines.Count > 0
            ? $"جوب أوردر العميل {partyName}، فاتورة {invoiceNo}: طُلب تعديل قبل اعتماد أمر التنفيذ. {string.Join(" ", changeLines)}"
            : $"جوب أوردر العميل {partyName}، فاتورة {invoiceNo}: الاعتماد المبدئي اكتمل من مدير المصنع ومدير الإنتاج. تابع مع العميل اعتماد أمر التنفيذ.";
        if (message.Length > 900)
            message = message[..900];

        var marked = await ExecAsync(db, @"
UPDATE dbo.JobOrderReviewStates
SET Phase = @phase, FollowUpSentAt = GETDATE()
WHERE PartyId = @party AND TransactionId = @invoice AND FollowUpSentAt IS NULL
  AND FactoryCloseKind IS NOT NULL AND ProductionCloseKind IS NOT NULL",
            ("@phase", PhaseFollowUp), ("@party", partyId), ("@invoice", invoiceId));
        if (marked != 1)
            return false;

        var form = $"customers/{partyId}/job-spec?invoice={invoiceId}";
        foreach (var username in await FollowUpRecipientsAsync(db, partyId))
        {
            if (string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                continue;
            await _notify.AddAsync("متابعة اعتماد أمر التنفيذ", message, username, actor, form, "Parties", null);
        }
        if (touchesCost)
            await NotifyCostReviewAsync(db, partyId, partyName, actor, "طلب تعديل المواصفات له أثر على التكلفة. راجعوا التكلفة والمدة. سعر البيع لا يُكتب من المصنع.");
        return true;
    }

    public async Task NotifyCostReviewAsync(db24804Context db, int partyId, string? partyName, string actor, string reason)
    {
        var name = string.IsNullOrWhiteSpace(partyName) ? await PartyNameAsync(db, partyId) : partyName.Trim();
        var message = $"جوب أوردر العميل {name}: {reason}";
        if (message.Length > 900)
            message = message[..900];
        var form = partyId > 0 ? $"customers/{partyId}/job-spec" : "job-spec";
        await SendRoleAsync(db, "factory", "مراجعة تكلفة المواصفات", message, actor, form, "Parties", null);
        await SendRoleAsync(db, SystemRoles.FactoryManager, "مراجعة تكلفة المواصفات", message, actor, form, "Parties", null);
        var engineer = await ExecutionRecipientsAsync(db, partyId);
        foreach (var username in engineer)
        {
            if (string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                continue;
            await _notify.AddAsync("مراجعة مواصفات التنفيذ", $"جوب أوردر العميل {name}: تغيّرت مواصفة تمس التكلفة. راجع المواصفات. التكلفة ليست من دورك.", username, actor, form, "Parties", null);
        }
    }

    private static async Task<DateTime?> ApprovedOrderAtAsync(db24804Context db, int invoiceId)
    {
        var order = await db.ExecutionOrders.AsNoTracking()
            .Where(o => o.TransactionId == invoiceId && o.Status == "Approved")
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new { o.CreatedAt, o.DueDate, o.PeriodDays })
            .FirstOrDefaultAsync();
        if (order == null)
            return null;
        return order.PeriodDays > 0 ? order.DueDate.Date.AddDays(-order.PeriodDays) : order.CreatedAt;
    }

    private async Task NotifyConcernedAsync(db24804Context db, int partyId, int invoiceId, string title, string message, string actor)
    {
        if (message.Length > 900)
            message = message[..900];
        var form = $"customers/{partyId}/job-spec?invoice={invoiceId}";
        var people = new List<string>();
        foreach (var role in new[] { SystemRoles.Admin, SystemRoles.FactoryManager, SystemRoles.ProductionManager })
            people.AddRange(await RoleUsernamesAsync(db, role, null));
        people.AddRange(await ExecutionRecipientsAsync(db, partyId));
        people.AddRange(await FollowUpRecipientsAsync(db, partyId));
        foreach (var username in people.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(username) || string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                continue;
            await _notify.AddAsync(title, message, username, actor, form, "Parties", null);
        }
    }

    private async Task NotifyManagersAsync(db24804Context db, int partyId, int invoiceId, string actor)
    {
        var partyName = await PartyNameAsync(db, partyId);
        var invoiceNo = await InvoiceNumberAsync(db, invoiceId);
        var message = $"جوب أوردر العميل {partyName}، فاتورة {invoiceNo}: أنهى مهندس التنفيذ المراجعة. سجّل اعتمادًا مبدئيًا أو طلب تعديل. الاعتماد المبدئي لا يعتمد أمر التنفيذ.";
        var form = $"customers/{partyId}/job-spec?invoice={invoiceId}";
        await SendRoleAsync(db, SystemRoles.FactoryManager, "مراجعة جوب أوردر", message, actor, form, "Parties", null);
        await SendRoleAsync(db, SystemRoles.ProductionManager, "مراجعة جوب أوردر", message, actor, form, "Parties", null);
    }

    private async Task NotifyInquiryAsync(db24804Context db, int partyId, int invoiceId, string target, string text, string actor)
    {
        var partyName = await PartyNameAsync(db, partyId);
        var preview = text.Length > 180 ? text[..180] + "…" : text;
        var invoiceNo = await InvoiceNumberAsync(db, invoiceId);
        var message = $"جوب أوردر العميل {partyName}، فاتورة {invoiceNo}: استفسار من مهندس التنفيذ. {preview}";
        var form = $"customers/{partyId}/job-spec?invoice={invoiceId}";
        var recipients = target == TargetDesign
            ? await DesignRecipientsAsync(db, partyId)
            : await SalesRecipientsAsync(db, partyId);
        foreach (var username in recipients)
        {
            if (string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                continue;
            await _notify.AddAsync("استفسار جوب أوردر", message, username, actor, form, "Parties", null);
        }
    }

    private async Task SendRoleAsync(db24804Context db, string role, string title, string message, string actor, string form, string table, int? relatedId)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null && u.Role != null)
            .Select(u => new { u.Username, u.Role })
            .ToListAsync();
        var norm = role.Replace(" ", "");
        foreach (var user in users)
        {
            var current = (user.Role ?? "").Replace(" ", "");
            if (!current.Equals(norm, StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(user.Username, actor, StringComparison.OrdinalIgnoreCase))
                continue;
            await _notify.AddAsync(title, message, user.Username!, actor, form, table, relatedId);
        }
    }

    private async Task<List<string>> FollowUpRecipientsAsync(db24804Context db, int partyId)
    {
        var people = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in await DesignRecipientsAsync(db, partyId))
            people.Add(name);
        foreach (var name in await SalesRecipientsAsync(db, partyId))
            people.Add(name);
        return people.ToList();
    }

    public async Task<List<string>> DesignReviewRecipientsAsync(int partyId)
    {
        if (partyId <= 0)
            return new List<string>();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var assigned = await AssignedUsernameAsync(db, partyId, "DesignEmployeeId");
        return string.IsNullOrWhiteSpace(assigned)
            ? new List<string>()
            : new List<string> { assigned };
    }

    public async Task<List<string>> ExecutionReviewRecipientsAsync(int partyId)
    {
        if (partyId <= 0)
            return new List<string>();
        await using var db = await _dbFactory.CreateDbContextAsync();
        // مهندس الخطة المسند وحده؛ مقعد فارغ لا يوزع المهمة على
        // كل مهندسي التنفيذ (ظهرت المهمة لمهندسين معًا).
        var assigned = await AssignedUsernameAsync(db, partyId, "ExecutionEmployeeId");
        return string.IsNullOrWhiteSpace(assigned)
            ? new List<string>()
            : new List<string> { assigned };
    }

    public async Task<bool> IsDesignSeatHolderAsync(int partyId, string? username)
    {
        if (partyId <= 0 || string.IsNullOrWhiteSpace(username)) return false;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "JobOrderEngineers")) return false;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
        if (employeeId is not int id) return false;
        var designEmployee = await ScalarAsync<int?>(db, "SELECT DesignEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        return designEmployee == id;
    }

    /// <summary>
    /// صاحب مقعد التنفيذ الفعلي على العميل. الإسناد الصريح هو الحكم:
    /// الموظف المسند نفسه يعتمد ولو كان دور حسابه مكتوبًا بصيغة أخرى
    /// أو تغيّر بعد الإسناد، وإلا وقفت الخطة بلا بديل. المقارنة برقم
    /// الموظف المرتبط بالحساب، لا بأول اسم مستخدم لذلك الموظف. عند
    /// فراغ المقعد: لا اعتماد لأحد حتى يُسند مهندس للخطة؛ المهمة
    /// عندها لمدير المصنع للتعيين، لا لكل مهندسي التنفيذ.
    /// </summary>
    public async Task<bool> IsExecutionSeatHolderAsync(int partyId, string? username)
    {
        if (partyId <= 0 || string.IsNullOrWhiteSpace(username)) return false;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "JobOrderEngineers")) return false;
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.Role })
            .FirstOrDefaultAsync();
        if (user?.EmployeeId is not int employeeId) return false;
        var executionEmployee = await ScalarAsync<int?>(
            db,
            "SELECT ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party",
            ("@party", partyId));
        return executionEmployee.HasValue && executionEmployee.Value == employeeId;
    }

    /// <summary>هل هذا الحساب صاحب مقعد تنفيذ مسند على أي عميل؟ للقائمة.</summary>
    public async Task<bool> HasEngineerSeatAsync(string? username)
    {
        if (string.IsNullOrWhiteSpace(username)) return false;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "JobOrderEngineers")) return false;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
        if (employeeId is not int id) return false;
        var count = await ScalarAsync<int>(
            db,
            "SELECT COUNT(1) FROM dbo.JobOrderEngineers WHERE ExecutionEmployeeId = @employee OR DesignEmployeeId = @employee",
            ("@employee", id));
        return count > 0;
    }

    /// <summary>
    /// مسؤول مرحلة أو مسؤول جودة بحساب عادي: يرى رابط خطط الإنتاج
    /// ومتابعة المراحل ليعمل على مرحلته، دون منحه صلاحية عرض عامة.
    /// </summary>
    public async Task<bool> HasAssignedStageAsync(string? username)
    {
        if (string.IsNullOrWhiteSpace(username)) return false;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var userId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => (int?)u.UserId)
            .FirstOrDefaultAsync();
        if (userId is not int id) return false;
        try
        {
            return await db.ProductionStages.AsNoTracking()
                .AnyAsync(s => s.WorkerUserId == id || s.QualityUserId == id);
        }
        catch { return false; }
    }

    public async Task<int?> ExecutionSeatEmployeeIdAsync(int partyId)
    {
        if (partyId <= 0) return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "JobOrderEngineers")) return null;
        return await ScalarAsync<int?>(db, "SELECT ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
    }

    public async Task<string?> DesignSeatHolderUsernameAsync(int partyId)
    {
        if (partyId <= 0) return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await AssignedUsernameAsync(db, partyId, "DesignEmployeeId");
    }

    public async Task<List<ExecutionEngineerOption>> ExecutionEngineerOptionsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.EmployeeId != null)
            .Select(u => new { EmployeeId = u.EmployeeId!.Value, u.Role })
            .ToListAsync();
        var wanted = SystemRoles.ExecutionEngineer.Replace(" ", "");
        var ids = users
            .Where(u => (u.Role ?? "").Replace(" ", "").Equals(wanted, StringComparison.OrdinalIgnoreCase))
            .Select(u => u.EmployeeId)
            .Distinct()
            .ToList();
        if (ids.Count == 0) return new List<ExecutionEngineerOption>();
        var names = await db.Employees.AsNoTracking()
            .Where(e => ids.Contains(e.EmployeeId))
            .GroupBy(e => e.EmployeeId)
            .Select(g => new { EmployeeId = g.Key, FullName = g.Select(e => e.FullName).FirstOrDefault() })
            .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);
        return ids.Where(names.ContainsKey)
            .Select(id => new ExecutionEngineerOption { EmployeeId = id, Name = names[id] ?? "" })
            .OrderBy(o => o.Name)
            .ToList();
    }

    /// <summary>
    /// إسناد مهندس التنفيذ من صفحة أمر التنفيذ، بالقاعدة نفسها في شاشة
    /// الجوب أوردر ومركز المراجعة: مهندس التصميم المسنَد، أو مدير المصنع،
    /// أو الأدمن. بعد موافقة العميل لا يغيّر مهندس التصميم مسؤولًا قائمًا؛
    /// تعيين أول مهندس والمقعد فارغ يبقى متاحًا له لأن الإسناد إلزامي مع
    /// اعتماد أمر التنفيذ. كل تعيين أو تغيير يُسجَّل ويُشعَر به المهندسان
    /// السابق والجديد ومدير المصنع ومدير الإنتاج، باسم العميل.
    /// </summary>
    public async Task<(bool Ok, string Message)> AssignExecutionSeatAsync(int partyId, int employeeId, string? actor)
    {
        if (partyId <= 0 || employeeId <= 0) return (false, "اختر مهندس التنفيذ.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "JobOrderEngineers"))
            return (false, "بيانات مهندسي الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");
        var by = string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim();
        var actorUser = await db.Users.AsNoTracking()
            .Where(u => u.Username == by && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.Role })
            .FirstOrDefaultAsync();
        var actorRole = (actorUser?.Role ?? "").Replace(" ", "");
        var isAdmin = actorRole.Equals(SystemRoles.Admin, StringComparison.OrdinalIgnoreCase);
        var isFactoryManager = actorRole.Equals(SystemRoles.FactoryManager, StringComparison.OrdinalIgnoreCase);
        var designEmployee = await ScalarAsync<int?>(db, "SELECT DesignEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        var currentEmployee = await ScalarAsync<int?>(db, "SELECT ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        var isAssignedDesign = actorUser?.EmployeeId is int actorEmployee
            && designEmployee == actorEmployee;
        if (!isAdmin && !isFactoryManager && !isAssignedDesign)
            return (false, "تعيين مهندس التنفيذ لمهندس التصميم المسنَد إلى العميل، أو مدير المصنع، أو الأدمن.");
        if (currentEmployee == employeeId)
        {
            var currentName = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId).Select(e => e.FullName)
                .FirstOrDefaultAsync();
            await EngineerAssignmentTaskCloser.CloseAsync(db, partyId,
                GeneralTaskLinks.ExecutionKind, by, currentName);
            return (true, "مهندس التنفيذ المختار هو المسؤول الحالي.");
        }
        if (isAssignedDesign && currentEmployee.HasValue
            && await JobOrderEngineerService.ClientApprovedAsync(db, partyId))
            return (false, "وافق العميل على الجوب أوردر. تغيير مهندس التنفيذ لمدير المصنع أو الأدمن فقط.");
        var holder = await db.Users.AsNoTracking()
            .Where(u => u.EmployeeId == employeeId && u.IsActive != false)
            .Select(u => new { u.Role, u.Username })
            .FirstOrDefaultAsync();
        var wanted = SystemRoles.ExecutionEngineer.Replace(" ", "");
        if (holder == null || !(holder.Role ?? "").Replace(" ", "").Equals(wanted, StringComparison.OrdinalIgnoreCase))
            return (false, "المهندس المختار ليس مهندس تنفيذ، أو غير مربوط بموظف.");
        if (designEmployee == employeeId)
            return (false, "مهندس التصميم ومهندس التنفيذ لا يكونان نفس الشخص.");
        if (!await TableExistsAsync(db, "JobOrderEngineerLogs"))
            return (false, "حفظ سجل مهندسي الجوب أوردر غير متاح حاليًا. تواصل مع مدير النظام.");
        var reason = currentEmployee.HasValue
            ? "تغيير من صفحة أمر التنفيذ"
            : "إسناد مع اعتماد أمر التنفيذ";
        await ExecAsync(db, @"
IF NOT EXISTS (SELECT 1 FROM dbo.JobOrderEngineers WHERE PartyId = @party)
    INSERT INTO dbo.JobOrderEngineers (PartyId) VALUES (@party)", ("@party", partyId));
        await ExecAsync(db, @"
UPDATE dbo.JobOrderEngineers
SET ExecutionEmployeeId = @emp, ExecutionAssignedAt = GETDATE(), ExecutionAssignedBy = @by
WHERE PartyId = @party",
            ("@emp", employeeId), ("@by", by), ("@party", partyId));
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderEngineerLogs (PartyId, Seat, FromEmployeeId, ToEmployeeId, Reason, ChangedBy)
VALUES (@party, @seat, @from, @to, @reason, @by)",
            ("@party", partyId), ("@seat", JobOrderEngineerService.ExecutionSeat),
            ("@from", (object?)currentEmployee ?? DBNull.Value), ("@to", employeeId),
            ("@reason", reason), ("@by", by));
        var assignedName = await db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == employeeId).Select(e => e.FullName)
            .FirstOrDefaultAsync();
        await EngineerAssignmentTaskCloser.CloseAsync(db, partyId,
            GeneralTaskLinks.ExecutionKind, by, assignedName);
        try
        {
            var partyName = await PartyNameAsync(db, partyId);
            var names = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId || e.EmployeeId == currentEmployee)
                .Select(e => new { e.EmployeeId, e.FullName })
                .ToListAsync();
            var newName = names.FirstOrDefault(n => n.EmployeeId == employeeId)?.FullName ?? "المهندس";
            var oldName = names.FirstOrDefault(n => n.EmployeeId == currentEmployee)?.FullName;
            var title = currentEmployee.HasValue ? "تغيير مهندس التنفيذ" : "تعيين مهندس التنفيذ";
            var message = currentEmployee.HasValue
                ? $"تم تغيير مهندس التنفيذ في جوب أوردر العميل {partyName} من {oldName ?? "غير محدد"} إلى {newName}. السبب: {reason}."
                : $"تم تعيين {newName} مهندس تنفيذ في جوب أوردر العميل {partyName}. السبب: {reason}.";
            var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(holder.Username)) recipients.Add(holder.Username);
            if (currentEmployee is int oldId)
            {
                var oldUser = await db.Users.AsNoTracking()
                    .Where(u => u.EmployeeId == oldId && u.IsActive != false)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(oldUser)) recipients.Add(oldUser);
            }
            foreach (var username in await RoleUsernamesAsync(db, SystemRoles.FactoryManager, null))
                recipients.Add(username);
            foreach (var username in await RoleUsernamesAsync(db, SystemRoles.ProductionManager, null))
                recipients.Add(username);
            recipients.RemoveWhere(u => string.Equals(u, by, StringComparison.OrdinalIgnoreCase));
            foreach (var username in recipients)
                await _notify.AddAsync(title, message, username, by,
                    $"customers/{partyId}/job-spec", "Parties", null);
        }
        catch
        {
            // الإسناد وسجله محفوظان حتى لو الإشعار فشل
        }
        return (true, currentEmployee.HasValue ? "تم تغيير مهندس التنفيذ." : "تم تعيين مهندس التنفيذ.");
    }

    private async Task<List<string>> DesignRecipientsAsync(db24804Context db, int partyId)
    {
        var assigned = await AssignedUsernameAsync(db, partyId, "DesignEmployeeId");
        return string.IsNullOrWhiteSpace(assigned)
            ? new List<string>()
            : new List<string> { assigned };
    }

    private async Task<List<string>> SalesRecipientsAsync(db24804Context db, int partyId)
    {
        var quote = await db.Quotations.AsNoTracking()
            .Where(q => q.PartyId == partyId && q.Status == QuotationStatuses.Accepted)
            .OrderByDescending(q => q.QuotationId)
            .Select(q => new { q.CreatedBy, q.EmpId })
            .FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(quote?.CreatedBy))
            return new List<string> { quote.CreatedBy };
        if (quote?.EmpId is int employeeId)
        {
            var username = await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == employeeId && u.IsActive != false && u.Username != null)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(username))
                return new List<string> { username };
        }
        return new List<string>();
    }

    private async Task<List<string>> ExecutionRecipientsAsync(db24804Context db, int partyId)
    {
        if (partyId <= 0)
            return new List<string>();
        var assigned = await AssignedUsernameAsync(db, partyId, "ExecutionEmployeeId");
        return string.IsNullOrWhiteSpace(assigned)
            ? new List<string>()
            : new List<string> { assigned };
    }

    private async Task<string?> AssignedUsernameAsync(db24804Context db, int partyId, string column)
    {
        if (!await TableExistsAsync(db, "JobOrderEngineers"))
            return null;
        var employeeId = await ScalarAsync<int?>(db, $@"
SELECT {column} FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        if (employeeId is not int id)
            return null;
        return await db.Users.AsNoTracking()
            .Where(u => u.EmployeeId == id && u.IsActive != false && u.Username != null)
            .Select(u => u.Username)
            .FirstOrDefaultAsync();
    }

    private async Task<List<string>> RoleUsernamesAsync(db24804Context db, string role, int? branchId)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null && u.Role != null && u.EmployeeId != null)
            .Select(u => new { u.Username, u.Role, u.EmployeeId, u.DefaultBranchId })
            .ToListAsync();
        var matched = users.Where(u => (u.Role ?? "").Replace(" ", "").Equals(role.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!branchId.HasValue)
            return matched.Select(u => u.Username!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var ids = matched.Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var branches = ids.Count == 0
            ? new Dictionary<int, int?>()
            : await db.Employees.AsNoTracking()
                .Where(e => ids.Contains(e.EmployeeId))
                .ToDictionaryAsync(e => e.EmployeeId, e => e.BranchId);
        return matched
            .Where(u =>
            {
                var branch = u.DefaultBranchId;
                if (u.EmployeeId is int id && branches.TryGetValue(id, out var employeeBranch) && employeeBranch.HasValue)
                    branch = employeeBranch;
                return branch == branchId;
            })
            .Select(u => u.Username!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<ReviewActor> ActorAsync(db24804Context db, string? username, int partyId)
    {
        if (string.IsNullOrWhiteSpace(username))
            return new ReviewActor();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.Role })
            .FirstOrDefaultAsync();
        if (user == null)
            return new ReviewActor();
        var role = (user.Role ?? "").Replace(" ", "");
        var admin = role.Equals("Admin", StringComparison.OrdinalIgnoreCase);
        var executionRole = role.Equals(SystemRoles.ExecutionEngineer, StringComparison.OrdinalIgnoreCase);
        var designRole = role.Equals(SystemRoles.DesignEngineer, StringComparison.OrdinalIgnoreCase);
        var sales = role.Equals(SystemRoles.Sales, StringComparison.OrdinalIgnoreCase)
            || role.Equals(SystemRoles.SalesManager, StringComparison.OrdinalIgnoreCase);
        var approvalSales = sales
            || role.Equals(SystemRoles.AccountManager, StringComparison.OrdinalIgnoreCase)
            || role.Equals(SystemRoles.GeneralManager, StringComparison.OrdinalIgnoreCase);
        var factoryManager = role.Equals(SystemRoles.FactoryManager, StringComparison.OrdinalIgnoreCase);
        var productionManager = role.Equals(SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase);
        int? executionEmployee = null;
        int? designEmployee = null;
        if (await TableExistsAsync(db, "JobOrderEngineers"))
        {
            executionEmployee = await ScalarAsync<int?>(db, "SELECT ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
            designEmployee = await ScalarAsync<int?>(db, "SELECT DesignEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        }
        var isAssignedExecution = user.EmployeeId.HasValue && user.EmployeeId == executionEmployee;
        // مقعد فارغ لا يمنح الفعل لكل أصحاب الدور؛ مهمته تعيين لمدير المصنع.
        var canFinish = admin || isAssignedExecution;
        var isAssignedDesign = user.EmployeeId.HasValue && user.EmployeeId == designEmployee;
        return new ReviewActor
        {
            CanView = admin || sales || approvalSales || factoryManager || productionManager
                || isAssignedExecution || isAssignedDesign,
            CanFollowUp = admin || approvalSales || isAssignedDesign,
            CanFinish = canFinish,
            CanNote = admin || canFinish || sales || isAssignedDesign || factoryManager || productionManager,
            CanComment = admin || factoryManager || productionManager,
            CanCloseFactory = admin || factoryManager,
            CanCloseProduction = admin || productionManager
        };
    }

    private static async Task<string> PartyNameAsync(db24804Context db, int partyId)
    {
        return await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId)
            .Select(p => p.PartyName)
            .FirstOrDefaultAsync() ?? "العميل";
    }

    private async Task<int?> DealBranchAsync(db24804Context db, int partyId)
    {
        var quote = await db.Quotations.AsNoTracking()
            .Where(q => q.PartyId == partyId && q.Status == QuotationStatuses.Accepted)
            .OrderByDescending(q => q.QuotationId)
            .Select(q => new { q.EmpId, q.CreatedBy, q.WarehouseId })
            .FirstOrDefaultAsync();
        if (quote == null)
            return null;
        if (quote.EmpId is int employeeId)
        {
            var branch = await db.Employees.AsNoTracking().Where(e => e.EmployeeId == employeeId).Select(e => e.BranchId).FirstOrDefaultAsync();
            if (branch.HasValue) return branch;
        }
        if (!string.IsNullOrWhiteSpace(quote.CreatedBy))
        {
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Username == quote.CreatedBy)
                .Select(u => new { u.EmployeeId, u.DefaultBranchId })
                .FirstOrDefaultAsync();
            if (user?.EmployeeId is int linked)
            {
                var branch = await db.Employees.AsNoTracking().Where(e => e.EmployeeId == linked).Select(e => e.BranchId).FirstOrDefaultAsync();
                if (branch.HasValue) return branch;
            }
            if (user?.DefaultBranchId is int preferred)
                return preferred;
        }
        if (quote.WarehouseId is int warehouse)
        {
            var branch = await db.Warehouses.AsNoTracking().Where(w => w.WarehouseId == warehouse).Select(w => w.BranchId).FirstOrDefaultAsync();
            return branch == 0 ? null : branch;
        }
        return null;
    }

    private async Task<int?> FactoryBranchIdAsync(db24804Context db)
    {
        var branches = await db.Branches.AsNoTracking()
            .Where(b => b.IsActive)
            .Select(b => new { b.BranchId, b.BranchCode, b.BranchNameAr })
            .ToListAsync();
        return branches.FirstOrDefault(b => string.Equals((b.BranchCode ?? "").Trim(), "3", StringComparison.OrdinalIgnoreCase))?.BranchId
            ?? branches.FirstOrDefault(b => b.BranchId == 3)?.BranchId
            ?? branches.FirstOrDefault(b => (b.BranchNameAr ?? "").Contains("مصنع"))?.BranchId;
    }

    private async Task<bool> EnsureStateAsync(db24804Context db, int partyId, int invoiceId)
    {
        // تبنّي آمن للصفوف القديمة على مستوى العميل: فقط إن كان للعميل فاتورة بيع واحدة،
        // فلا التباس. مع تعدد الفواتير تبقى الصفوف القديمة محفوظة غير معروضة، وتبدأ كل فاتورة مراجعتها.
        var scoped = await ScalarAsync<int>(db,
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.JobOrderReviewStates WHERE PartyId = @party AND TransactionId = @invoice) THEN 1 ELSE 0 END",
            ("@party", partyId), ("@invoice", invoiceId));
        if (scoped == 1)
            return true;
        var legacy = await ScalarAsync<int>(db,
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.JobOrderReviewStates WHERE PartyId = @party AND TransactionId IS NULL) THEN 1 ELSE 0 END",
            ("@party", partyId));
        if (legacy == 1)
        {
            var invoices = await db.Transactions.AsNoTracking()
                .CountAsync(t => t.PartyId == partyId && t.TransactionType == TransactionTypes.Sale
                    && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                    && db.TransactionDetails.Any(d => d.TransactionId == t.TransactionId));
            if (invoices == 1)
            {
                await ExecAsync(db,
                    "UPDATE dbo.JobOrderReviewStates SET TransactionId = @invoice WHERE PartyId = @party AND TransactionId IS NULL",
                    ("@party", partyId), ("@invoice", invoiceId));
                await ExecAsync(db,
                    "UPDATE dbo.JobOrderReviews SET TransactionId = @invoice WHERE PartyId = @party AND TransactionId IS NULL",
                    ("@party", partyId), ("@invoice", invoiceId));
                return true;
            }
        }
        try
        {
            await ExecAsync(db, @"
IF NOT EXISTS (SELECT 1 FROM dbo.JobOrderReviewStates WHERE PartyId = @party AND TransactionId = @invoice)
    INSERT INTO dbo.JobOrderReviewStates (PartyId, TransactionId) VALUES (@party, @invoice)",
                ("@party", partyId), ("@invoice", invoiceId));
            return true;
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException sql && (sql.Number == 2601 || sql.Number == 2627))
        {
            // الجدول القديم كان بحالة واحدة لكل عميل (قيد فريد على PartyId وحده):
            // مع فاتورة ثانية يرفض الإدخال. لا نسقط الصفحة؛ نتحقق أن حالة هذه
            // الفاتورة ظهرت بسباق متزامن، وإلا فالسكربت الإصلاحي مطلوب.
            var now = await ScalarAsync<int>(db,
                "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.JobOrderReviewStates WHERE PartyId = @party AND TransactionId = @invoice) THEN 1 ELSE 0 END",
                ("@party", partyId), ("@invoice", invoiceId));
            return now == 1;
        }
    }

    private static async Task<string> InvoiceNumberAsync(db24804Context db, int invoiceId)
    {
        var number = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionId == invoiceId)
            .Select(t => t.ReferenceNumber)
            .FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(number) ? $"#{invoiceId}" : number;
    }

    private async Task InsertAsync(db24804Context db, int partyId, int invoiceId, int round, string kind, string body, string? target, bool affectsCost, string by)
    {
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderReviews (PartyId, TransactionId, RoundNo, Kind, Body, TargetSeat, AffectsCost, CreatedBy)
VALUES (@party, @invoice, @round, @kind, @body, @target, @cost, @by)",
            ("@party", partyId), ("@invoice", invoiceId), ("@round", round), ("@kind", kind), ("@body", body),
            ("@target", (object?)target ?? DBNull.Value), ("@cost", affectsCost), ("@by", by));
    }

    private async Task<ReviewState> ReadStateAsync(db24804Context db, int partyId, int invoiceId)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT RoundNo, Phase, FactoryCloseKind, ProductionCloseKind, FollowUpSentAt
FROM dbo.JobOrderReviewStates WHERE PartyId = @party AND TransactionId = @invoice";
            Add(cmd, "@party", partyId);
            Add(cmd, "@invoice", invoiceId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return new ReviewState { RoundNo = 1, Phase = PhaseReviewing };
            return new ReviewState
            {
                RoundNo = reader.GetInt32(0),
                Phase = reader.GetString(1),
                FactoryCloseKind = reader.IsDBNull(2) ? null : reader.GetString(2),
                ProductionCloseKind = reader.IsDBNull(3) ? null : reader.GetString(3),
                FollowUpSentAt = reader.IsDBNull(4) ? null : reader.GetDateTime(4)
            };
        });
    }

    private async Task<List<JobOrderReviewEntry>> ReadEntriesAsync(db24804Context db, int partyId, int invoiceId)
    {
        var rows = await WithConnectionAsync(db, async conn =>
        {
            var list = new List<JobOrderReviewEntry>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 20 ReviewId, RoundNo, Kind, Body, TargetSeat, AffectsCost, CreatedBy, CreatedAt
FROM dbo.JobOrderReviews
WHERE PartyId = @party AND TransactionId = @invoice
ORDER BY ReviewId DESC";
            Add(cmd, "@party", partyId);
            Add(cmd, "@invoice", invoiceId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new JobOrderReviewEntry
                {
                    ReviewId = reader.GetInt32(0),
                    RoundNo = reader.GetInt32(1),
                    Kind = reader.GetString(2),
                    Body = reader.GetString(3),
                    TargetSeat = reader.IsDBNull(4) ? null : reader.GetString(4),
                    AffectsCost = !reader.IsDBNull(5) && Convert.ToBoolean(reader.GetValue(5)),
                    CreatedBy = reader.GetString(6),
                    CreatedAt = reader.GetDateTime(7)
                });
            }
            return list;
        });
        rows.Reverse();
        return rows;
    }

    private static async Task<bool> TablesReadyAsync(db24804Context db) =>
        await TableExistsAsync(db, "JobOrderReviewStates") && await TableExistsAsync(db, "JobOrderReviews")
        && await ColumnExistsAsync(db, "JobOrderReviewStates", "TransactionId")
        && await ColumnExistsAsync(db, "JobOrderReviews", "TransactionId");

    private static async Task<bool> ColumnExistsAsync(db24804Context db, string table, string column)
    {
        var value = await ScalarAsync<int>(db,
            "SELECT CASE WHEN COL_LENGTH(@table, @column) IS NULL THEN 0 ELSE 1 END",
            ("@table", "dbo." + table), ("@column", column));
        return value == 1;
    }

    private static async Task<bool> TableExistsAsync(db24804Context db, string name)
    {
        var value = await ScalarAsync<int>(db, "SELECT CASE WHEN OBJECT_ID(@name, N'U') IS NULL THEN 0 ELSE 1 END", ("@name", "dbo." + name));
        return value == 1;
    }

    private static async Task<T?> ScalarAsync<T>(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value)
                return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        });
    }

    private static async Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            return await cmd.ExecuteNonQueryAsync();
        });
    }

    private static void Add(DbCommand cmd, string name, object value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(parameter);
    }

    private static async Task<T> WithConnectionAsync<T>(db24804Context db, Func<DbConnection, Task<T>> action)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await connection.OpenAsync();
        try
        {
            return await action(connection);
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }

    public sealed record PeerReviewEngineer(int UserId, string Username, string FullName);

    public async Task<List<PeerReviewEngineer>> OtherExecutionEngineersAsync(int excludeUserId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null && u.EmployeeId != null && u.UserId != excludeUserId && u.Role != null)
            .Select(u => new { u.UserId, u.Username, u.EmployeeId, u.Role })
            .ToListAsync();
        var matched = users
            .Where(u => (u.Role ?? "").Replace(" ", "").Equals(SystemRoles.ExecutionEngineer.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ids = matched.Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? new Dictionary<int, string>()
            : await db.Employees.AsNoTracking()
                .Where(e => ids.Contains(e.EmployeeId))
                .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);
        return matched
            .Select(u => new PeerReviewEngineer(u.UserId, u.Username!, u.EmployeeId is int id && names.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name) ? name : u.Username!))
            .OrderBy(e => e.FullName)
            .ToList();
    }

    public async Task<(bool Ok, string Message)> SendPeerReviewAsync(int executionOrderId, string number, string senderUsername, int reviewerUserId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var order = await db.ExecutionOrders.FirstOrDefaultAsync(o => o.ExecutionOrderId == executionOrderId);
        if (order == null)
            return (false, "أمر التنفيذ غير موجود.");
        var reviewer = await db.Users.AsNoTracking()
            .Where(u => u.UserId == reviewerUserId && u.IsActive != false && u.Username != null)
            .Select(u => new { u.Username, u.Role })
            .FirstOrDefaultAsync();
        if (reviewer == null || !(reviewer.Role ?? "").Replace(" ", "").Equals(SystemRoles.ExecutionEngineer.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            return (false, "المراجع المختار ليس مهندس تنفيذ فعّالًا.");
        if (string.Equals(reviewer.Username, senderUsername, StringComparison.OrdinalIgnoreCase))
            return (false, "لا يمكن إرسال الأمر لنفسه. اختر مهندس التنفيذ الآخر.");
        order.PeerReviewStatus = "Pending";
        order.PeerReviewSentBy = senderUsername;
        order.PeerReviewBy = reviewer.Username;
        order.PeerReviewSentAt = DateTime.Now;
        order.PeerReviewResultAt = null;
        order.PeerReviewNote = null;
        await db.SaveChangesAsync();
        try
        {
            await _notify.AddAsync("مراجعة أمر التنفيذ", $"{number}: مطلوب مراجعة أمر التنفيذ والرسم قبل إرسال دعوة اجتماع الخطة.", reviewer.Username!, string.IsNullOrWhiteSpace(senderUsername) ? "System" : senderUsername, "factory/production-plans", "ExecutionOrders", executionOrderId);
        }
        catch
        {
            // الإرسال محفوظ حتى لو فشل الإشعار
        }
        return (true, "أُرسل أمر التنفيذ للمراجعة.");
    }

    public async Task<(bool Ok, string Message)> ConfirmPeerReviewAsync(int executionOrderId, string number, string reviewerUsername)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var order = await db.ExecutionOrders.FirstOrDefaultAsync(o => o.ExecutionOrderId == executionOrderId);
        if (order == null)
            return (false, "أمر التنفيذ غير موجود.");
        if (order.PeerReviewStatus != "Pending" || !string.Equals(order.PeerReviewBy, reviewerUsername, StringComparison.OrdinalIgnoreCase))
            return (false, "لا توجد مراجعة بانتظار ردّك.");
        order.PeerReviewStatus = "Confirmed";
        order.PeerReviewResultAt = DateTime.Now;
        order.PeerReviewNote = null;
        await db.SaveChangesAsync();
        try
        {
            if (!string.IsNullOrWhiteSpace(order.PeerReviewSentBy))
                await _notify.AddAsync("مراجعة أمر التنفيذ", $"{number}: تمت مراجعة أمر التنفيذ.", order.PeerReviewSentBy, string.IsNullOrWhiteSpace(reviewerUsername) ? "System" : reviewerUsername, "factory/production-plans", "ExecutionOrders", executionOrderId);
        }
        catch
        {
            // التأكيد محفوظ حتى لو فشل الإشعار
        }
        return (true, "تم تأكيد المراجعة. يمكن الآن إرسال دعوة الاجتماع.");
    }

    public async Task<(bool Ok, string Message)> ReportPeerReviewIssuesAsync(int executionOrderId, string number, string reviewerUsername, string note)
    {
        if (string.IsNullOrWhiteSpace(note))
            return (false, "اكتب الأخطاء قبل الإرسال.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var order = await db.ExecutionOrders.FirstOrDefaultAsync(o => o.ExecutionOrderId == executionOrderId);
        if (order == null)
            return (false, "أمر التنفيذ غير موجود.");
        if (order.PeerReviewStatus != "Pending" || !string.Equals(order.PeerReviewBy, reviewerUsername, StringComparison.OrdinalIgnoreCase))
            return (false, "لا توجد مراجعة بانتظار ردّك.");
        order.PeerReviewStatus = "Issues";
        order.PeerReviewResultAt = DateTime.Now;
        order.PeerReviewNote = note.Trim();
        await db.SaveChangesAsync();
        try
        {
            if (!string.IsNullOrWhiteSpace(order.PeerReviewSentBy))
                await _notify.AddAsync("أخطاء مراجعة أمر التنفيذ", $"{number}: أخطاء مراجعة أمر التنفيذ — {note.Trim()}", order.PeerReviewSentBy, string.IsNullOrWhiteSpace(reviewerUsername) ? "System" : reviewerUsername, "factory/production-plans", "ExecutionOrders", executionOrderId);
        }
        catch
        {
            // الإرسال محفوظ حتى لو فشل الإشعار
        }
        return (true, "أُرسلت الأخطاء إلى المرسل. تُعاد المراجعة بعد الإصلاح.");
    }

    private sealed class ReviewState
    {
        public int RoundNo { get; init; }
        public string Phase { get; init; } = PhaseReviewing;
        public string? FactoryCloseKind { get; init; }
        public string? ProductionCloseKind { get; init; }
        public DateTime? FollowUpSentAt { get; init; }
    }

    private sealed class ReviewActor
    {
        public bool CanView { get; init; }
        public bool CanFollowUp { get; init; }
        public bool CanFinish { get; init; }
        public bool CanNote { get; init; }
        public bool CanComment { get; init; }
        public bool CanCloseFactory { get; init; }
        public bool CanCloseProduction { get; init; }
    }
}

public sealed class JobOrderReviewView
{
    public bool Ready { get; init; }
    public string Phase { get; init; } = JobOrderReviewService.PhaseReviewing;
    public int RoundNo { get; init; } = 1;
    public string? FactoryCloseKind { get; init; }
    public string? ProductionCloseKind { get; init; }
    public bool CanFinish { get; init; }
    public bool CanReopen { get; init; }
    public bool CanInquire { get; init; }
    public bool CanNote { get; init; }
    public bool CanComment { get; init; }
    public bool CanCloseFactory { get; init; }
    public bool CanCloseProduction { get; init; }
    public bool CanClientApprove { get; init; }
    public bool CanClientChange { get; init; }
    public int InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = "";
    public bool Closed { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public List<JobOrderReviewEntry> Entries { get; init; } = new();

    public string PhaseText => Closed ? "معتمد ومنتهى" : Phase switch
    {
        JobOrderReviewService.PhaseWaiting => "بانتظار مدير المصنع ومدير الإنتاج",
        JobOrderReviewService.PhaseFollowUp => "بانتظار متابعة المبيعات والتصميم مع العميل",
        _ => "بانتظار مراجعة مهندس التنفيذ"
    };

    public static string CloseText(string? kind) => kind switch
    {
        JobOrderReviewService.KindChange => "طلب تعديل",
        JobOrderReviewService.KindPreliminary => "اعتماد مبدئي",
        _ => "لم يُغلق"
    };
}

public sealed class JobOrderReviewEntry
{
    public int ReviewId { get; init; }
    public int RoundNo { get; init; }
    public string Kind { get; init; } = "";
    public string Body { get; init; } = "";
    public string? TargetSeat { get; init; }
    public bool AffectsCost { get; init; }
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; }

    public string KindText => Kind switch
    {
        JobOrderReviewService.KindInquiry => TargetSeat == JobOrderReviewService.TargetDesign ? "استفسار لمهندس التصميم" : "استفسار لموظف المبيعات",
        JobOrderReviewService.KindNote => "ملاحظة",
        JobOrderReviewService.KindComment => "تعليق",
        JobOrderReviewService.KindFinish => "إنهاء المراجعة",
        JobOrderReviewService.KindPreliminary => "اعتماد مبدئي",
        JobOrderReviewService.KindChange => "طلب تعديل",
        JobOrderReviewService.KindClientApproved => "وافق العميل",
        JobOrderReviewService.KindClientChange => "طلب العميل تعديلًا",
        _ => Kind
    };
}

public sealed class ExecutionEngineerOption
{
    public int EmployeeId { get; set; }
    public string Name { get; set; } = "";
}
