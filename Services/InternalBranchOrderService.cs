using System.Data;
using System.Data.Common;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// طلب الفرع الداخلي من المصنع: فاتورة شراء المعرض القائمة (المورد = المصنع)
/// تولّد أمر تنفيذ داخليًا باسم الفرع الطالب مرتبطًا برقم الفاتورة، بلا عميل
/// وهمي وبلا فاتورة ثانية. الجوب أوردر الداخلي يُراجَع (منتج ومكونات وصورة
/// ومواصفات) من مهندس التنفيذ ثم مدير المصنع ومدير الإنتاج، ثم يعتمد الفرع،
/// فيصبح الأمر معتمدًا وتُبنى خطة الإنتاج والمراحل القائمة كما هي، ولا يدخل
/// المخزون مخزن الفرع إلا عند الاستلام بعد اكتمال المراحل واعتمادها.
///
/// الأعمدة الداخلية على ExecutionOrders تُقرأ وتُكتب بـ SQL خام عمدًا: إضافة
/// خصائص إلى نموذج EF قبل وجود الأعمدة في القاعدة الحية كانت ستكسر كل شاشة
/// تقرأ أمر تنفيذ. الأعمدة تُضاف تلقائيًا عند أول لمس (نفس نمط أعمدة البصمة)
/// ويوجد سكربت مكافئ في Database/InternalBranchOrders20261229.sql.
/// لا أسعار خامات هنا إطلاقًا؛ مبلغ فاتورة الشراء نفسه لا يخرج من الخدمة إلا
/// للمصنع ومدير المصنع والأدمن ومدير الحسابات والمحاسب.
/// </summary>
public class InternalBranchOrderService
{
    public const string KindInternal = "InternalBranch";
    public const string StatusPending = "PendingBranchApproval";
    public const string StatusApproved = "Approved";
    public const string StatusCancelled = "Cancelled";

    public const string PhaseReviewing = "Reviewing";
    public const string PhaseWaiting = "WaitingManagers";
    public const string PhaseFollowUp = "FollowUp";
    public const string PhaseApproved = "Approved";

    public const string ReviewNote = "Note";
    public const string ReviewFinish = "Finish";
    public const string ReviewFactoryClose = "FactoryClose";
    public const string ReviewProductionClose = "ProductionClose";
    public const string ReviewFactoryChange = "FactoryChange";
    public const string ReviewProductionChange = "ProductionChange";
    public const string ReviewBranchApproved = "BranchApproved";
    public const string ReviewBranchChange = "BranchChange";
    public const string ReviewReset = "Reset";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationService _notify;
    private readonly IHttpContextAccessor _http;
    private readonly ISpecService _spec;

    public InternalBranchOrderService(
        IDbContextFactory<db24804Context> dbFactory,
        NotificationService notify,
        IHttpContextAccessor http,
        ISpecService spec)
    {
        _dbFactory = dbFactory;
        _notify = notify;
        _http = http;
        _spec = spec;
    }

    private ClaimsPrincipal? User => _http.HttpContext?.User;
    private string Username => User?.Identity?.Name ?? "System";

    // ============================================================
    //  مخطط القاعدة — إضافة ذاتية آمنة ومتكررة
    // ============================================================
    private static int _schemaReady;
    private static readonly SemaphoreSlim _schemaGate = new(1, 1);

    public static async Task EnsureSchemaAsync(db24804Context db)
    {
        if (Volatile.Read(ref _schemaReady) == 1)
            return;
        await _schemaGate.WaitAsync();
        try
        {
            if (Volatile.Read(ref _schemaReady) == 1)
                return;
            // كل DDL في أمر مستقل: إضافة عمود ثم فهرس مفلتر عليه في دفعة
            // واحدة قد تفشل عند الترجمة، والتزامن بلا قفل قد يصطدم.
            string[] statements =
            {
                "IF COL_LENGTH('dbo.ExecutionOrders','OrderKind') IS NULL ALTER TABLE dbo.ExecutionOrders ADD OrderKind NVARCHAR(20) NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','BranchId') IS NULL ALTER TABLE dbo.ExecutionOrders ADD BranchId INT NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','DesignEmployeeId') IS NULL ALTER TABLE dbo.ExecutionOrders ADD DesignEmployeeId INT NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','ExecutionEmployeeId') IS NULL ALTER TABLE dbo.ExecutionOrders ADD ExecutionEmployeeId INT NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','ReviewPhase') IS NULL ALTER TABLE dbo.ExecutionOrders ADD ReviewPhase NVARCHAR(20) NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','ReviewRoundNo') IS NULL ALTER TABLE dbo.ExecutionOrders ADD ReviewRoundNo INT NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','FactoryCloseKind') IS NULL ALTER TABLE dbo.ExecutionOrders ADD FactoryCloseKind NVARCHAR(30) NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','ProductionCloseKind') IS NULL ALTER TABLE dbo.ExecutionOrders ADD ProductionCloseKind NVARCHAR(30) NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','BranchApprovedBy') IS NULL ALTER TABLE dbo.ExecutionOrders ADD BranchApprovedBy NVARCHAR(100) NULL",
                "IF COL_LENGTH('dbo.ExecutionOrders','BranchApprovedAt') IS NULL ALTER TABLE dbo.ExecutionOrders ADD BranchApprovedAt DATETIME2 NULL",
                // حالة الانتظار PendingBranchApproval طولها 21: عمود Status
                // الأضيق من 30 حرفًا يُوسَّع قبل أي إدخال (فحص الطول أولًا).
                @"IF EXISTS (SELECT 1 FROM sys.columns
                             WHERE object_id = OBJECT_ID('dbo.ExecutionOrders') AND name = 'Status'
                               AND max_length > 0 AND max_length < 60 AND is_nullable = 0)
                      ALTER TABLE dbo.ExecutionOrders ALTER COLUMN Status NVARCHAR(30) NOT NULL",
                @"IF EXISTS (SELECT 1 FROM sys.columns
                             WHERE object_id = OBJECT_ID('dbo.ExecutionOrders') AND name = 'Status'
                               AND max_length > 0 AND max_length < 60 AND is_nullable = 1)
                      ALTER TABLE dbo.ExecutionOrders ALTER COLUMN Status NVARCHAR(30) NULL",
                @"IF OBJECT_ID('dbo.InternalOrderReviews','U') IS NULL
                      CREATE TABLE dbo.InternalOrderReviews (
                          ReviewId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InternalOrderReviews PRIMARY KEY,
                          ExecutionOrderId INT NOT NULL,
                          RoundNo INT NOT NULL CONSTRAINT DF_InternalOrderReviews_Round DEFAULT (1),
                          Kind NVARCHAR(30) NOT NULL,
                          Body NVARCHAR(1000) NOT NULL,
                          CreatedBy NVARCHAR(100) NOT NULL,
                          CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_InternalOrderReviews_At DEFAULT (GETDATE()))",
                @"IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_InternalOrderReviews_Order'
                                 AND object_id=OBJECT_ID('dbo.InternalOrderReviews'))
                      CREATE INDEX IX_InternalOrderReviews_Order ON dbo.InternalOrderReviews (ExecutionOrderId, ReviewId)",
                @"IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_ExecutionOrders_Internal_Tx'
                                 AND object_id=OBJECT_ID('dbo.ExecutionOrders'))
                      CREATE UNIQUE INDEX UX_ExecutionOrders_Internal_Tx
                          ON dbo.ExecutionOrders (TransactionId) WHERE OrderKind = 'InternalBranch'"
            };
            foreach (var statement in statements)
                await ExecAsync(db, statement);
            Volatile.Write(ref _schemaReady, 1);
        }
        finally { _schemaGate.Release(); }
    }

    private static async Task<bool> SchemaExistsAsync(db24804Context db)
    {
        try
        {
            var value = await ScalarAsync<int>(db,
                "SELECT CASE WHEN COL_LENGTH('dbo.ExecutionOrders','OrderKind') IS NULL THEN 0 ELSE 1 END");
            return value == 1;
        }
        catch { return false; }
    }

    // ============================================================
    //  تعريف الطلب الداخلي
    // ============================================================
    /// <summary>فاتورة شراء المعرض من المصنع: شراء، المورد هو المصنع، وليست مرآة بيع عميل.</summary>
    public static bool IsInternalInvoice(Transaction t) =>
        t.TransactionType == TransactionTypes.Purchase
        && t.PartyId == SystemConstants.DefaultSupplierId
        && string.Equals(t.ReferenceType, "PurchaseInvoice", StringComparison.OrdinalIgnoreCase);

    private static async Task<int?> FactoryBranchIdAsync(db24804Context db)
    {
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive)
            .Select(b => new { b.BranchId, b.BranchCode, b.BranchNameAr }).ToListAsync();
        return branches.FirstOrDefault(b => string.Equals((b.BranchCode ?? "").Trim(), "3", StringComparison.OrdinalIgnoreCase))?.BranchId
            ?? branches.FirstOrDefault(b => b.BranchId == 3)?.BranchId
            ?? branches.FirstOrDefault(b => (b.BranchNameAr ?? "").Contains("مصنع"))?.BranchId;
    }

    private static async Task<int?> ResolveBranchIdAsync(db24804Context db, Transaction t)
    {
        if (t.BranchId is > 0)
            return t.BranchId;
        var fromWarehouse = await db.Warehouses.AsNoTracking()
            .Where(w => w.WarehouseId == t.WarehouseId)
            .Select(w => w.BranchId).FirstOrDefaultAsync();
        return fromWarehouse is > 0 ? fromWarehouse : null;
    }

    // ============================================================
    //  إنشاء أمر التنفيذ الداخلي — مرة واحدة لكل فاتورة
    // ============================================================
    public async Task<(bool Ok, string Message, int? OrderId)> EnsureOrderAsync(int transactionId, string actor)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        // صلاحية خادمية: بدء الدورة من الشاشة ليس لأي مستخدم مسجل.
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (invoice == null || !IsInternalInvoice(invoice))
            return (false, "فاتورة شراء الفرع من المصنع غير موجودة.", null);
        var actorInfo = await ActorAsync(db);
        var branchId = await SchemaExistsAsync(db)
            ? (await ReadOrderRowAsync(db, transactionId))?.BranchId
              ?? await ResolveBranchIdAsync(db, invoice)
            : await ResolveBranchIdAsync(db, invoice);
        var allowed = actorInfo.FactorySide
            || User?.IsInRole(SystemRoles.AccountManager) == true
            || User?.IsInRole(SystemRoles.GeneralManager) == true
            || User?.IsInRole(SystemRoles.Account) == true
            || (branchId is > 0
                && await IsBranchApproverAsync(db, actorInfo, invoice, branchId.Value));
        if (!allowed)
            return (false, "بدء دورة التصنيع للمصنع أو الفرع الطالب فقط.", null);
        return await EnsureOrderAsync(db, transactionId, actor);
    }

    internal static async Task<(bool Ok, string Message, int? OrderId)> EnsureOrderAsync(
        db24804Context db, int transactionId, string actor)
    {
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (invoice == null)
            return (false, "فاتورة الشراء غير موجودة.", null);
        if (!IsInternalInvoice(invoice))
            return (false, "هذه الفاتورة ليست فاتورة شراء فرع من المصنع.", null);
        if (invoice.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (false, "فاتورة الشراء ملغية، ولا ينشأ لها أمر تنفيذ داخلي.", null);
        if (invoice.IsDelivered == true)
            return (false, "تم استلام هذه الفاتورة ودخلت المخزون بالفعل.", null);

        var branchId = await ResolveBranchIdAsync(db, invoice);
        if (branchId is not > 0)
            return (false, "فرع الطلب غير محدد على الفاتورة أو مخزنها. حدّد الفرع أولًا.", null);
        if (branchId == await FactoryBranchIdAsync(db))
            return (false, "فرع المصنع لا يطلب من نفسه. الطلب الداخلي لفروع المعرض.", null);

        await EnsureSchemaAsync(db);
        var existingRow = await ReadOrderRowAsync(db, transactionId);
        if (existingRow != null && existingRow.Status != StatusCancelled)
            return (true, "أمر التنفيذ الداخلي موجود بالفعل.", existingRow.OrderId);

        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => d.TransactionId == transactionId).OrderBy(d => d.DetailId).ToListAsync();
        if (details.Count == 0)
            return (false, "فاتورة الشراء لا تحتوي على منتجات.", null);
        var days = await MaxPeriodDaysAsync(db, details);
        var due = invoice.DueDate?.Date ?? DateTime.Today.AddDays(Math.Max(0, days));

        if (existingRow != null)
        {
            // أمر ملغي مع فاتورة عادت قائمة: يُحيا بجولة جديدة بدل أمر ثانٍ
            // يصطدم بالفهرس الفريد أو يترك الطلب ميتًا.
            var revived = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET Status=@status, BranchId=@branch, ReviewPhase=@phase,
    ReviewRoundNo=COALESCE(ReviewRoundNo,1)+1,
    FactoryCloseKind=NULL, ProductionCloseKind=NULL,
    BranchApprovedBy=NULL, BranchApprovedAt=NULL,
    PeriodDays=@days, DueDate=@due
WHERE ExecutionOrderId=@id AND Status=@cancelled",
                ("@status", StatusPending), ("@branch", branchId.Value),
                ("@phase", PhaseReviewing), ("@days", days), ("@due", due),
                ("@id", existingRow.OrderId), ("@cancelled", StatusCancelled));
            if (revived != 1)
                return (false, "تغيّرت حالة الطلب. حدّث الصفحة وحاول مرة أخرى.", null);
            await InsertReviewAsync(db, existingRow.OrderId, existingRow.RoundNo + 1,
                ReviewReset, "أُعيد بدء دورة التصنيع بعد إلغاء سابق.", actor);
            return (true, "أُعيد بدء أمر التنفيذ الداخلي باسم الفرع.", existingRow.OrderId);
        }

        // إدخال ذرّي: فهرس فريد مفلتر على الفاتورة يمنع أمرين عند التزامن.
        var orderId = await ScalarAsync<int?>(db, @"
INSERT INTO dbo.ExecutionOrders
    (TransactionId, Status, CreatedBy, CreatedAt, PeriodDays, DueDate,
     OrderKind, BranchId, ReviewPhase, ReviewRoundNo)
OUTPUT INSERTED.ExecutionOrderId
VALUES (@tx, @status, @by, GETDATE(), @days, @due, @kind, @branch, @phase, 1)",
            ("@tx", transactionId), ("@status", StatusPending),
            ("@by", string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim()),
            ("@days", days), ("@due", due), ("@kind", KindInternal),
            ("@branch", branchId.Value), ("@phase", PhaseReviewing));
        return (true, "أُنشئ أمر التنفيذ الداخلي باسم الفرع.", orderId);
    }

    private static async Task<int> MaxPeriodDaysAsync(db24804Context db, List<TransactionDetail> details)
    {
        var days = 0;
        foreach (var detail in details)
        {
            int? period = null;
            if (detail.SelectedAlternativeId is int altId)
                period = await db.ProductFactoryAlternatives.AsNoTracking()
                    .Where(a => a.AlternativeId == altId).Select(a => a.Period).FirstOrDefaultAsync();
            period ??= await db.Products.AsNoTracking()
                .Where(p => p.ProductId == detail.ProductId).Select(p => p.Period).FirstOrDefaultAsync();
            days = Math.Max(days, period ?? 0);
        }
        return days;
    }

    // ============================================================
    //  بوابة الاستلام: لا مخزون قبل اكتمال التصنيع
    // ============================================================
    /// <summary>
    /// تُستدعى من استلام فاتورة الشراء القائم: الفاتورة الداخلية لا تدخل مخزن
    /// الفرع إلا بعد اعتماد الفرع وحفظ الخطة واكتمال كل المراحل باعتماداتها.
    /// غير الداخلية تمر كما كانت. لا فاتورة جديدة ولا مخزون مكرر هنا.
    /// </summary>
    public static async Task<(bool Allowed, string Message)> ReceiptGateAsync(
        db24804Context db, Transaction invoice)
    {
        if (!IsInternalInvoice(invoice))
            return (true, "");
        if (!await SchemaExistsAsync(db))
        {
            var preBranch = await ResolveBranchIdAsync(db, invoice);
            if (preBranch is > 0 && preBranch == await FactoryBranchIdAsync(db))
                return (true, "");
            return (false, "لا يمكن الاستلام بعد. افتح أمر تشغيل هذه الفاتورة من «أوامر التشغيل» بالبحث بكلمة «المصنع» لبدء دورة التصنيع أولًا.");
        }

        var row = await ReadOrderRowAsync(db, invoice.TransactionId);
        // مصدر الفرع الوحيد بعد نشأة الأمر هو فرع الأمر نفسه.
        if (row != null && row.BranchId == await FactoryBranchIdAsync(db))
            return (true, "");
        if (row == null)
            return (false, "لا يمكن الاستلام بعد. افتح أمر تشغيل هذه الفاتورة من «أوامر التشغيل» بالبحث بكلمة «المصنع» لبدء دورة التصنيع أولًا.");
        if (row.Status == StatusCancelled)
            return (false, "أمر التنفيذ الداخلي لهذه الفاتورة ملغي، فلا استلام لها.");
        if (row.Status != StatusApproved)
            return (false, "لا يمكن الاستلام قبل مراجعة الجوب أوردر الداخلي واعتماد الفرع الطالب.");

        var plan = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.ExecutionOrderId == row.OrderId)
            .Select(p => new { p.PlanId, p.Status }).FirstOrDefaultAsync();
        if (plan == null || plan.Status != "Saved")
            return (false, "لا يمكن الاستلام قبل حفظ خطة الإنتاج ومراحلها.");
        var stages = await db.ProductionStages.AsNoTracking()
            .Where(s => s.PlanId == plan.PlanId).ToListAsync();
        if (stages.Count == 0)
            return (false, "لا يمكن الاستلام. خطة الإنتاج بلا مراحل.");
        // المراحل العشر الثابتة كلها مطلوبة: خطة ناقصة مرحلة لا تفتح الاستلام
        // ولو اكتملت مراحلها الموجودة.
        var missing = MaintenanceStagePlanService.FixedStages
            .Where(name => stages.All(s => !string.Equals(
                (s.StageName ?? "").Trim(), name, StringComparison.Ordinal)))
            .ToList();
        if (missing.Count > 0)
            return (false, $"لا يمكن الاستلام. خطة الإنتاج ناقصة مراحل مطلوبة: {string.Join("، ", missing)}.");
        var open = stages.Where(s => !ProductionStageStatusRules.IsFullyApproved(s))
            .Select(s => s.StageName).ToList();
        if (open.Count > 0)
            return (false, $"لا يمكن الاستلام قبل اكتمال المراحل واعتمادها. المتبقي: {string.Join("، ", open)}.");
        return (true, "");
    }

    /// <summary>
    /// استلام الفرع لطلبه الداخلي بعد اكتمال التصنيع: معتمد الفرع أو مديره أو
    /// منشئ الفاتورة من الفرع نفسه، إضافة إلى أصحاب بوابة الاستلام القائمة.
    /// لا يفتح هذا استلام فواتير شراء أخرى.
    /// </summary>
    public static async Task<bool> CanReceiveInternalAsync(
        db24804Context db, ClaimsPrincipal? user, Transaction invoice)
    {
        if (user?.Identity?.IsAuthenticated != true || !IsInternalInvoice(invoice))
            return false;
        if (user.IsInRole(SystemRoles.Admin) || user.IsInRole("Admin"))
            return true;
        int? branchId = null;
        if (await SchemaExistsAsync(db))
            branchId = (await ReadOrderRowAsync(db, invoice.TransactionId))?.BranchId;
        branchId ??= await ResolveBranchIdAsync(db, invoice);
        if (branchId is not > 0)
            return false;
        var username = user.Identity.Name ?? "";
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.DefaultBranchId }).FirstOrDefaultAsync();
        int? userBranch = null;
        if (row?.EmployeeId is int employeeId)
            userBranch = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId).Select(e => e.BranchId)
                .FirstOrDefaultAsync();
        userBranch ??= row?.DefaultBranchId;
        if (userBranch != branchId)
            return false;
        if (user.IsInRole(SystemRoles.Sales) || user.IsInRole(SystemRoles.SalesManager)
            || user.IsInRole(SystemRoles.AccountManager) || user.IsInRole(SystemRoles.GeneralManager)
            || string.Equals(invoice.CreatedBy, username, StringComparison.OrdinalIgnoreCase))
            return true;
        if (row?.EmployeeId is int managerCandidate)
        {
            var manager = await db.Branches.AsNoTracking()
                .Where(b => b.BranchId == branchId).Select(b => b.ManagerEmployeeId)
                .FirstOrDefaultAsync();
            return manager == managerCandidate;
        }
        return false;
    }

    /// <summary>بعد اعتماد الفرع تجمّدت البنود في أمر التنفيذ؛ تعديل الفاتورة الكامل ممنوع حتى لا ينفصلان.</summary>
    public static async Task<bool> IsApprovedInternalAsync(db24804Context db, Transaction invoice)
    {
        if (!IsInternalInvoice(invoice) || !await SchemaExistsAsync(db))
            return false;
        var row = await ReadOrderRowAsync(db, invoice.TransactionId);
        return row?.Status == StatusApproved;
    }

    /// <summary>حالة الأمر الداخلي عند إلغاء الفاتورة: المعتمد يمنع الإلغاء، والمنتظر يُلغى معها.</summary>
    public static async Task<(bool Allowed, string Message)> CancelGateAsync(
        db24804Context db, Transaction invoice)
    {
        if (!IsInternalInvoice(invoice) || !await SchemaExistsAsync(db))
            return (true, "");
        var row = await ReadOrderRowAsync(db, invoice.TransactionId);
        if (row == null || row.Status == StatusCancelled)
            return (true, "");
        if (row.Status == StatusApproved)
            return (false, "لا يمكن إلغاء الفاتورة. أمر التنفيذ الداخلي معتمد من الفرع ودخل دورة التصنيع.");
        // الفحص وحده هنا؛ إلغاء الأمر نفسه داخل معاملة إلغاء الفاتورة
        // (CancelPendingOrderAsync) حتى لا يبقى ملغيًا وفاتورته قائمة.
        return (true, "");
    }

    /// <summary>
    /// إلغاء الأمر المنتظر داخل معاملة إلغاء فاتورته نفسها، بفحص ذرّي:
    /// إن اعتُمد بين الفحص والمعاملة يُرفض الإلغاء كله.
    /// </summary>
    public static async Task<(bool Allowed, string Message)> CancelPendingOrderAsync(
        db24804Context db, Transaction invoice)
    {
        if (!IsInternalInvoice(invoice) || !await SchemaExistsAsync(db))
            return (true, "");
        var row = await ReadOrderRowAsync(db, invoice.TransactionId);
        if (row == null || row.Status == StatusCancelled)
            return (true, "");
        if (row.Status == StatusApproved)
            return (false, "لا يمكن إلغاء الفاتورة. أمر التنفيذ الداخلي معتمد من الفرع ودخل دورة التصنيع.");
        var changed = await ExecAsync(db,
            "UPDATE dbo.ExecutionOrders SET Status=@s WHERE ExecutionOrderId=@id AND Status=@pending",
            ("@s", StatusCancelled), ("@id", row.OrderId), ("@pending", StatusPending));
        return changed == 1
            ? (true, "")
            : (false, "تغيّرت حالة الطلب الداخلي. حدّث الصفحة وحاول مرة أخرى.");
    }

    /// <summary>تنظيف نهائي عند مسح فاتورة ملغية: مراجعات الأمر وبنوده وخطته والأمر نفسه.</summary>
    public static async Task DeleteForTransactionAsync(db24804Context db, int transactionId)
    {
        if (!await SchemaExistsAsync(db))
            return;
        var row = await ReadOrderRowAsync(db, transactionId);
        if (row == null)
            return;
        await ExecAsync(db, @"
IF OBJECT_ID('dbo.InternalOrderReviews','U') IS NOT NULL
    DELETE FROM dbo.InternalOrderReviews WHERE ExecutionOrderId=@id",
            ("@id", row.OrderId));
        await ExecAsync(db,
            "DELETE FROM dbo.ExecutionOrderLines WHERE ExecutionOrderId=@id",
            ("@id", row.OrderId));
        // خطة إن وُجدت (دفاعي): تبعيات المراحل ثم المراحل ثم الخطة.
        await ExecAsync(db, @"
IF OBJECT_ID('dbo.ProductionStageDependencies','U') IS NOT NULL
    DELETE d FROM dbo.ProductionStageDependencies d
    JOIN dbo.ProductionStages s ON s.StageId = d.StageId
    JOIN dbo.ProductionPlans p ON p.PlanId = s.PlanId
    WHERE p.ExecutionOrderId=@id",
            ("@id", row.OrderId));
        await ExecAsync(db, @"
DELETE s FROM dbo.ProductionStages s
JOIN dbo.ProductionPlans p ON p.PlanId = s.PlanId
WHERE p.ExecutionOrderId=@id",
            ("@id", row.OrderId));
        await ExecAsync(db,
            "DELETE FROM dbo.ProductionPlans WHERE ExecutionOrderId=@id",
            ("@id", row.OrderId));
        await ExecAsync(db,
            "DELETE FROM dbo.ExecutionOrders WHERE ExecutionOrderId=@id AND OrderKind=@kind",
            ("@id", row.OrderId), ("@kind", KindInternal));
    }

    public sealed class ResetNotice
    {
        public int TransactionId { get; set; }
        public int OrderId { get; set; }
        public string InvoiceNumber { get; set; } = "";
        public string BranchName { get; set; } = "";
        public string? ExecutionUsername { get; set; }
    }

    /// <summary>
    /// تغيّر مؤثر أثناء المراجعة (بنود الفاتورة أو مواصفات منتج فيها):
    /// تعود كل طلبة منتظرة متأثرة لجولة جديدة عند مهندس التنفيذ، وتُلغى
    /// إغلاقات المديرين، فلا يعتمد الفرع على مراجعة لبيانات قديمة.
    /// المعتمدة لا تُمس: بنودها مجمّدة في لقطتها.
    /// </summary>
    public static async Task<List<ResetNotice>> ResetPendingAsync(
        db24804Context db, IReadOnlyCollection<int> transactionIds, string actor, string reason)
    {
        var notices = new List<ResetNotice>();
        if (transactionIds.Count == 0 || !await SchemaExistsAsync(db))
            return notices;
        foreach (var transactionId in transactionIds.Distinct())
        {
            var row = await ReadOrderRowAsync(db, transactionId);
            if (row == null || row.Status != StatusPending)
                continue;
            var changed = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET ReviewRoundNo=COALESCE(ReviewRoundNo,1)+1, ReviewPhase=@phase,
    FactoryCloseKind=NULL, ProductionCloseKind=NULL
WHERE ExecutionOrderId=@id AND Status=@pending",
                ("@phase", PhaseReviewing), ("@id", row.OrderId),
                ("@pending", StatusPending));
            if (changed != 1)
                continue;
            await InsertReviewAsync(db, row.OrderId, row.RoundNo + 1, ReviewReset,
                reason, string.IsNullOrWhiteSpace(actor) ? "System" : actor);
            var invoice = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == transactionId)
                .Select(t => t.ReferenceNumber).FirstOrDefaultAsync();
            notices.Add(new ResetNotice
            {
                TransactionId = transactionId,
                OrderId = row.OrderId,
                InvoiceNumber = invoice ?? $"#{transactionId}",
                BranchName = await BranchNameAsync(db, row.BranchId),
                ExecutionUsername = await UsernameOfEmployeeAsync(db, row.ExecutionEmployeeId)
            });
        }
        return notices;
    }

    /// <summary>طلبات منتظرة تحتوي منتجًا تغيّرت مواصفاته.</summary>
    public static async Task<List<ResetNotice>> ResetPendingForProductsAsync(
        db24804Context db, IReadOnlyCollection<int> productIds, string actor, string reason)
    {
        if (productIds.Count == 0 || !await SchemaExistsAsync(db))
            return new List<ResetNotice>();
        var ids = string.Join(",", productIds.Where(id => id > 0).Distinct());
        if (ids.Length == 0)
            return new List<ResetNotice>();
        var txIds = new List<int>();
        await WithConnectionAsync(db, async (conn, tx) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
SELECT DISTINCT o.TransactionId
FROM dbo.ExecutionOrders o
JOIN dbo.TransactionDetails d ON d.TransactionId = o.TransactionId
WHERE o.OrderKind=@kind AND o.Status=@pending AND d.ProductId IN ({ids})";
            Add(cmd, "@kind", KindInternal);
            Add(cmd, "@pending", StatusPending);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                txIds.Add(reader.GetInt32(0));
            return true;
        });
        return await ResetPendingAsync(db, txIds, actor, reason);
    }

    /// <summary>أسماء عرض الطلبات الداخلية بفرع الأمر نفسه، للوحات والتقارير والإشعارات.</summary>
    public static async Task<Dictionary<int, string>> DisplayNamesAsync(
        db24804Context db, IReadOnlyCollection<int> transactionIds)
    {
        var result = new Dictionary<int, string>();
        if (transactionIds.Count == 0 || !await SchemaExistsAsync(db))
            return result;
        var ids = string.Join(",", transactionIds.Where(id => id > 0).Distinct());
        if (ids.Length == 0)
            return result;
        await WithConnectionAsync(db, async (conn, tx) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
SELECT o.TransactionId, b.BranchNameAr
FROM dbo.ExecutionOrders o
LEFT JOIN dbo.Branches b ON b.BranchID = o.BranchId
WHERE o.OrderKind=@kind AND o.TransactionId IN ({ids})";
            Add(cmd, "@kind", KindInternal);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var name = reader.IsDBNull(1) ? "المعرض" : reader.GetString(1);
                result[reader.GetInt32(0)] = $"طلب داخلي — فرع {name}";
            }
            return true;
        });
        return result;
    }

    /// <summary>اسم مستخدم مقعد تنفيذ الطلب الداخلي، لإشعارات الخطة ومراحلها.</summary>
    public static async Task<string?> ExecutionUsernameByOrderAsync(db24804Context db, int orderId)
    {
        var info = await InfoByOrderAsync(db, orderId);
        return await UsernameOfEmployeeAsync(db, info?.ExecutionEmployeeId);
    }

    // ============================================================
    //  العرض
    // ============================================================
    public sealed class OrderListRow
    {
        public int TransactionId { get; set; }
        public string InvoiceNumber { get; set; } = "";
        public int? OrderId { get; set; }
        public string BranchName { get; set; } = "";
        public DateTime InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }
        public string StateText { get; set; } = "";
        public bool Received { get; set; }
    }

    public sealed class ComponentLine
    {
        public string Name { get; set; } = "";
        public decimal Quantity { get; set; }
        public string? SpecText { get; set; }
        public List<(string Url, string KindText)> Images { get; set; } = new();
    }

    public sealed class OrderLine
    {
        public string ProductName { get; set; } = "";
        public string? AlternativeName { get; set; }
        public decimal Quantity { get; set; }
        public int? PeriodDays { get; set; }
        public string? SpecText { get; set; }
        public string? ComponentText { get; set; }
        public List<ComponentLine> Components { get; set; } = new();
        public string? ImageUrl { get; set; }
        public decimal? UnitPrice { get; set; }
    }

    public sealed class ReviewEntry
    {
        public int RoundNo { get; set; }
        public string Kind { get; set; } = "";
        public string KindText { get; set; } = "";
        public string Body { get; set; } = "";
        public string CreatedBy { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public sealed class OrderView
    {
        public bool Found { get; set; }
        public string Message { get; set; } = "";
        public int TransactionId { get; set; }
        public string InvoiceNumber { get; set; } = "";
        public int? OrderId { get; set; }
        public string OrderNumber => OrderId is > 0 ? $"EXE-{OrderId:D5}" : "لم ينشأ بعد";
        public int BranchId { get; set; }
        public string BranchName { get; set; } = "";
        public string WarehouseName { get; set; } = "";
        public DateTime InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }
        public string Status { get; set; } = "";
        public string Phase { get; set; } = PhaseReviewing;
        public int RoundNo { get; set; } = 1;
        public string? FactoryCloseKind { get; set; }
        public string? ProductionCloseKind { get; set; }
        public string? BranchApprovedBy { get; set; }
        public DateTime? BranchApprovedAt { get; set; }
        public bool Received { get; set; }
        public decimal? GrandTotal { get; set; }
        public int? DesignEmployeeId { get; set; }
        public int? ExecutionEmployeeId { get; set; }
        public string? DesignName { get; set; }
        public string? ExecutionName { get; set; }
        public List<OrderLine> Lines { get; set; } = new();
        public List<ReviewEntry> Reviews { get; set; } = new();
        public string PlanText { get; set; } = "لا توجد خطة بعد";
        public int StagesTotal { get; set; }
        public int StagesDone { get; set; }
        public bool CanAssign { get; set; }
        public bool CanFinish { get; set; }
        public bool CanCloseFactory { get; set; }
        public bool CanCloseProduction { get; set; }
        public bool CanBranchApprove { get; set; }
        public bool CanNote { get; set; }
        public bool CanReceive { get; set; }
        public bool PlanSaved { get; set; }
        public bool RequiredStagesComplete { get; set; }
        public string StateText { get; set; } = "";
    }

    public sealed class EngineerOption
    {
        public int EmployeeId { get; set; }
        public string FullName { get; set; } = "";
    }

    private sealed class Actor
    {
        public string Username { get; init; } = "";
        public int? EmployeeId { get; init; }
        public int? BranchId { get; init; }
        public bool Admin { get; init; }
        public bool FactorySide { get; init; }
        public bool CanSeePrices { get; init; }
        public bool BranchApproverRole { get; init; }
    }

    private async Task<Actor> ActorAsync(db24804Context db)
    {
        var user = User;
        var username = Username;
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.DefaultBranchId }).FirstOrDefaultAsync();
        int? branchId = null;
        if (row?.EmployeeId is int employeeId)
            branchId = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId).Select(e => e.BranchId).FirstOrDefaultAsync();
        branchId ??= row?.DefaultBranchId;
        bool Role(string role) => user?.IsInRole(role) == true;
        var admin = Role(SystemRoles.Admin) || Role("Admin");
        return new Actor
        {
            Username = username,
            EmployeeId = row?.EmployeeId,
            BranchId = branchId,
            Admin = admin,
            FactorySide = admin || Role(SystemRoles.Factory) || Role(SystemRoles.FactoryManager)
                || Role(SystemRoles.ProductionManager) || Role(SystemRoles.ProductionOfficer)
                || Role(SystemRoles.PlanningManager),
            // أسعار شراء المصنع: المصنع ومديره والأدمن ومدير الحسابات والمحاسب فقط.
            CanSeePrices = admin || Role(SystemRoles.Factory) || Role(SystemRoles.FactoryManager)
                || Role(SystemRoles.AccountManager) || Role(SystemRoles.Account),
            BranchApproverRole = admin || Role(SystemRoles.Sales) || Role(SystemRoles.SalesManager)
                || Role(SystemRoles.AccountManager) || Role(SystemRoles.GeneralManager)
        };
    }

    private async Task<bool> CanViewAsync(db24804Context db, Actor actor, Transaction invoice, int branchId, OrderRow? row)
    {
        if (actor.FactorySide || actor.Admin
            || User?.IsInRole(SystemRoles.AccountManager) == true
            || User?.IsInRole(SystemRoles.GeneralManager) == true
            || User?.IsInRole(SystemRoles.Account) == true)
            return true;
        if (row != null && actor.EmployeeId is int employeeId
            && (employeeId == row.DesignEmployeeId || employeeId == row.ExecutionEmployeeId))
            return true;
        // الفرع الطالب يرى طلبه هو فقط، لا طلبات الفروع الأخرى.
        // مدير الفرع نفسه صاحب الاعتماد ولو لم يحمل دور مبيعات.
        return await IsBranchApproverAsync(db, actor, invoice, branchId);
    }

    private async Task<bool> IsBranchApproverAsync(
        db24804Context db, Actor actor, Transaction invoice, int branchId)
    {
        if (actor.Admin)
            return true;
        if (actor.BranchId != branchId)
            return false;
        if (actor.BranchApproverRole
            || string.Equals(invoice.CreatedBy, actor.Username, StringComparison.OrdinalIgnoreCase))
            return true;
        if (actor.EmployeeId is int employeeId)
        {
            var manager = await db.Branches.AsNoTracking()
                .Where(b => b.BranchId == branchId).Select(b => b.ManagerEmployeeId)
                .FirstOrDefaultAsync();
            return manager == employeeId;
        }
        return false;
    }

    public async Task<List<OrderListRow>> ListAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var actor = await ActorAsync(db);
        var factoryBranch = await FactoryBranchIdAsync(db);
        var invoices = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionType == TransactionTypes.Purchase
                        && t.PartyId == SystemConstants.DefaultSupplierId
                        && t.ReferenceType == "PurchaseInvoice"
                        && t.InvoiceStatus != InvoiceStatuses.Cancelled)
            .OrderByDescending(t => t.TransactionId)
            .Take(300)
            .ToListAsync();
        var branches = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(b => b.BranchId, b => b.BranchNameAr);
        var warehouseBranch = await db.Warehouses.AsNoTracking()
            .ToDictionaryAsync(w => w.WarehouseId, w => w.BranchId);
        var rows = new List<OrderListRow>();
        foreach (var invoice in invoices)
        {
            var order = await ReadOrderRowAsync(db, invoice.TransactionId);
            // بعد نشأة الأمر فرعه هو المصدر الوحيد؛ قبله فرع الفاتورة/مخزنها.
            var branchId = order != null
                ? order.BranchId
                : invoice.BranchId is > 0
                    ? invoice.BranchId
                    : warehouseBranch.TryGetValue(invoice.WarehouseId, out var wb) ? wb : null;
            if (branchId is not > 0 || branchId == factoryBranch)
                continue;
            if (!await CanViewAsync(db, actor, invoice, branchId.Value, order))
                continue;
            rows.Add(new OrderListRow
            {
                TransactionId = invoice.TransactionId,
                InvoiceNumber = invoice.ReferenceNumber ?? $"#{invoice.TransactionId}",
                OrderId = order?.OrderId,
                BranchName = branches.TryGetValue(branchId.Value, out var name) ? name : "فرع",
                InvoiceDate = invoice.TransactionDate,
                DueDate = invoice.DueDate,
                Received = invoice.IsDelivered == true,
                StateText = StateText(invoice, order)
            });
        }
        return rows;
    }

    private static string StateText(Transaction invoice, OrderRow? order)
    {
        if (invoice.IsDelivered == true) return "تم الاستلام في مخزن الفرع";
        if (order == null) return "لم تبدأ دورة التصنيع";
        if (order.Status == StatusCancelled) return "ملغي";
        if (order.Status == StatusApproved) return "معتمد من الفرع — في التصنيع";
        return order.Phase switch
        {
            PhaseReviewing => "مراجعة مهندس التنفيذ",
            PhaseWaiting => "بانتظار مدير المصنع ومدير الإنتاج",
            PhaseFollowUp => "بانتظار اعتماد الفرع",
            _ => "بانتظار الاعتماد"
        };
    }

    public async Task<OrderView> GetAsync(int transactionId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (invoice == null || !IsInternalInvoice(invoice))
            return new OrderView { Message = "فاتورة شراء الفرع من المصنع غير موجودة." };
        var actor = await ActorAsync(db);
        var order = await ReadOrderRowAsync(db, transactionId);
        var branchId = order != null
            ? order.BranchId
            : await ResolveBranchIdAsync(db, invoice);
        if (branchId is not > 0 || branchId == await FactoryBranchIdAsync(db))
            return new OrderView { Message = "هذه الفاتورة ليست طلب فرع معرض من المصنع." };
        if (!await CanViewAsync(db, actor, invoice, branchId.Value, order))
            return new OrderView { Message = "هذا الطلب الداخلي ليس ضمن فرعك أو تعيينك." };

        var view = new OrderView
        {
            Found = true,
            TransactionId = invoice.TransactionId,
            InvoiceNumber = invoice.ReferenceNumber ?? $"#{invoice.TransactionId}",
            OrderId = order?.OrderId,
            BranchId = branchId.Value,
            BranchName = await db.Branches.AsNoTracking()
                .Where(b => b.BranchId == branchId.Value).Select(b => b.BranchNameAr)
                .FirstOrDefaultAsync() ?? "فرع",
            WarehouseName = await db.Warehouses.AsNoTracking()
                .Where(w => w.WarehouseId == invoice.WarehouseId).Select(w => w.WarehouseName)
                .FirstOrDefaultAsync() ?? "",
            InvoiceDate = invoice.TransactionDate,
            DueDate = order?.DueDate ?? invoice.DueDate,
            Status = order?.Status ?? "",
            Phase = order?.Phase ?? PhaseReviewing,
            RoundNo = order?.RoundNo ?? 1,
            FactoryCloseKind = order?.FactoryCloseKind,
            ProductionCloseKind = order?.ProductionCloseKind,
            BranchApprovedBy = order?.BranchApprovedBy,
            BranchApprovedAt = order?.BranchApprovedAt,
            Received = invoice.IsDelivered == true,
            GrandTotal = actor.CanSeePrices ? invoice.GrandTotal : null,
            DesignEmployeeId = order?.DesignEmployeeId,
            ExecutionEmployeeId = order?.ExecutionEmployeeId,
            StateText = StateText(invoice, order)
        };
        view.DesignName = await EmployeeNameAsync(db, view.DesignEmployeeId);
        view.ExecutionName = await EmployeeNameAsync(db, view.ExecutionEmployeeId);
        // بعد اعتماد الفرع العرض من اللقطة المجمّدة لا من الكتالوج الحي.
        view.Lines = order?.Status == StatusApproved
            ? await SnapshotLinesAsync(db, order.OrderId, invoice.TransactionId, actor.CanSeePrices)
            : await LinesAsync(db, invoice.TransactionId, actor.CanSeePrices);
        if (order != null)
        {
            view.Reviews = await ReadReviewsAsync(db, order.OrderId);
            var plan = await db.ProductionPlans.AsNoTracking()
                .Where(p => p.ExecutionOrderId == order.OrderId)
                .Select(p => new { p.PlanId, p.Status }).FirstOrDefaultAsync();
            if (plan != null)
            {
                var stages = await db.ProductionStages.AsNoTracking()
                    .Where(s => s.PlanId == plan.PlanId).ToListAsync();
                view.StagesTotal = stages.Count;
                view.StagesDone = stages.Count(s => ProductionStageStatusRules.IsFullyApproved(s));
                view.PlanText = plan.Status == "Saved"
                    ? $"خطة محفوظة — اكتمل {view.StagesDone} من {view.StagesTotal} مرحلة"
                    : "خطة مسودة لم تُحفظ بعد";
                view.PlanSaved = plan.Status == "Saved";
                view.RequiredStagesComplete = MaintenanceStagePlanService.FixedStages.All(name =>
                    stages.Any(s => string.Equals((s.StageName ?? "").Trim(), name, StringComparison.Ordinal)
                                    && ProductionStageStatusRules.IsFullyApproved(s)))
                    && stages.All(s => ProductionStageStatusRules.IsFullyApproved(s));
            }
        }

        var open = order != null && order.Status == StatusPending;
        view.CanAssign = open && (actor.Admin || User?.IsInRole(SystemRoles.FactoryManager) == true);
        view.CanFinish = open && view.Phase == PhaseReviewing
            && (actor.Admin || (actor.EmployeeId is int me && me == view.ExecutionEmployeeId));
        view.CanCloseFactory = open && view.Phase == PhaseWaiting
            && string.IsNullOrWhiteSpace(view.FactoryCloseKind)
            && (actor.Admin || User?.IsInRole(SystemRoles.FactoryManager) == true);
        view.CanCloseProduction = open && view.Phase == PhaseWaiting
            && string.IsNullOrWhiteSpace(view.ProductionCloseKind)
            && (actor.Admin || User?.IsInRole(SystemRoles.ProductionManager) == true);
        view.CanBranchApprove = open && view.Phase == PhaseFollowUp
            && await IsBranchApproverAsync(db, actor, invoice, branchId.Value);
        view.CanNote = open && (actor.FactorySide || view.CanBranchApprove
            || (actor.EmployeeId is int noteMe
                && (noteMe == view.DesignEmployeeId || noteMe == view.ExecutionEmployeeId)));
        // زر الاستلام بنفس بوابة الخادم: معتمد + خطة محفوظة + كل المراحل
        // المطلوبة معتمدة + صلاحية الاستلام لهذا المستخدم بعينه.
        view.CanReceive = order?.Status == StatusApproved && !view.Received
            && view.PlanSaved && view.RequiredStagesComplete
            && User != null
            && (DeliveryPermissions.CanReceivePurchaseInvoice(User)
                || await CanReceiveInternalAsync(db, User, invoice));
        return view;
    }

    private async Task<List<OrderLine>> LinesAsync(db24804Context db, int transactionId, bool withPrices)
    {
        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => d.TransactionId == transactionId).OrderBy(d => d.DetailId).ToListAsync();
        List<SpecQuestionDto> questions;
        try { questions = await _spec.GetStandardQuestionsAsync(); }
        catch { questions = new(); }
        var jobImages = await JobImagesAsync(db, transactionId);
        var lines = new List<OrderLine>();
        foreach (var detail in details)
        {
            var product = await db.Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ProductId == detail.ProductId);
            var alt = detail.SelectedAlternativeId is int altId
                ? await db.ProductFactoryAlternatives.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.AlternativeId == altId)
                : null;
            var parts = await db.ProductComponents.AsNoTracking()
                .Where(c => c.ProductId == detail.ProductId)
                .OrderBy(c => c.ComponentId).ToListAsync();
            string? spec = null;
            try
            {
                // مواصفات المنتج/البديل كما هي، و«بانتظار تحديد القيمة»
                // إجابة ظاهرة لا تُخفى عن المراجعين والفرع.
                spec = await SpecTextAsync(questions,
                    alt == null ? SpecOwners.Product : SpecOwners.Alternative,
                    alt?.AlternativeId ?? detail.ProductId);
                if (alt != null)
                {
                    var productSpec = await SpecTextAsync(questions, SpecOwners.Product, detail.ProductId);
                    if (!string.IsNullOrWhiteSpace(productSpec))
                        spec = string.IsNullOrWhiteSpace(spec) ? productSpec : spec + " | " + productSpec;
                }
            }
            catch { spec = null; }

            var catalogImages = await ComponentCatalogImagesAsync(
                db, parts.Select(c => c.ComponentId).ToList());
            var components = new List<ComponentLine>();
            foreach (var part in parts)
            {
                string? componentSpec = null;
                try
                {
                    // إجابات مواصفات المكون نفسه، بما فيها «بانتظار تحديد القيمة».
                    componentSpec = await SpecTextAsync(questions, SpecOwners.Component, part.ComponentId);
                }
                catch { componentSpec = null; }
                if (!string.IsNullOrWhiteSpace(part.SpecNote))
                    componentSpec = string.IsNullOrWhiteSpace(componentSpec)
                        ? part.SpecNote
                        : componentSpec + " | " + part.SpecNote;
                var images = new List<(string Url, string KindText)>();
                // صور الجوب أوردر لهذا البند والمكون أولًا، بكل أنواعها
                // ومنها صورة 3D، ثم صور كتالوج المكون.
                foreach (var image in jobImages
                             .Where(i => i.DetailId == detail.DetailId && i.ComponentId == part.ComponentId)
                             .OrderBy(i => i.Kind))
                    images.Add(($"/api/job-order-images/{image.Id}", KindText(image.Kind)));
                if (catalogImages.TryGetValue(part.ComponentId, out var catalog))
                    foreach (var image in catalog)
                        if (images.All(i => i.Url != image.Url))
                            images.Add(image);
                components.Add(new ComponentLine
                {
                    Name = part.ComponentName,
                    Quantity = part.Quantity,
                    SpecText = componentSpec,
                    Images = images
                });
            }

            // صورة 3D الخاصة بالبند تتقدم على صورة الكتالوج/البديل.
            var hero = jobImages
                .Where(i => i.DetailId == detail.DetailId && i.ComponentId == 0
                            && NormalizeKind(i.Kind) == "Model3D")
                .OrderByDescending(i => i.Id)
                .Select(i => $"/api/job-order-images/{i.Id}")
                .FirstOrDefault()
                ?? await ImageUrlAsync(db, detail.ProductId, alt?.AlternativeId);
            var line = new OrderLine
            {
                ProductName = product?.ProductName ?? $"منتج {detail.ProductId}",
                AlternativeName = alt?.AlternativeName,
                Quantity = detail.Quantity,
                PeriodDays = alt?.Period ?? product?.Period,
                SpecText = spec,
                Components = components,
                ImageUrl = hero,
                UnitPrice = withPrices ? detail.UnitPrice : null
            };
            line.ComponentText = ComponentSnapshotText(line);
            lines.Add(line);
        }
        return lines;
    }

    private static string NormalizeKind(string? kind)
    {
        var text = (kind ?? "").Trim();
        if (text.Equals("Main", StringComparison.OrdinalIgnoreCase)
            || text.Contains("3D", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Model", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Render", StringComparison.OrdinalIgnoreCase)) return "Model3D";
        if (text.Contains("Manufactur", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Factory", StringComparison.OrdinalIgnoreCase)) return "Manufacturing";
        if (text.Contains("Draw", StringComparison.OrdinalIgnoreCase)
            || text.Contains("2D", StringComparison.OrdinalIgnoreCase)) return "Drawing";
        if (text.Equals("Final", StringComparison.OrdinalIgnoreCase)) return "Final";
        if (text.Equals("Gallery", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Reference", StringComparison.OrdinalIgnoreCase)) return "Gallery";
        return text;
    }

    private static string KindText(string? kind) => NormalizeKind(kind) switch
    {
        "Model3D" => "صورة 3D",
        "Drawing" => "رسم 2D",
        "Manufacturing" => "تصميم تصنيع",
        "Final" => "صورة نهائية",
        "Gallery" => "صورة إضافية",
        _ => string.IsNullOrWhiteSpace(kind) ? "صورة" : kind.Trim()
    };

    private sealed record JobImage(int Id, int DetailId, int ComponentId, string Kind);

    private static async Task<List<JobImage>> JobImagesAsync(db24804Context db, int transactionId)
    {
        var result = new List<JobImage>();
        try
        {
            if (!await SchemaExistsAsync(db))
                return result;
            await WithConnectionAsync(db, async (conn, tx) =>
            {
                await using var check = conn.CreateCommand();
                check.Transaction = tx;
                check.CommandText = "SELECT OBJECT_ID(N'dbo.JobOrderImages', N'U')";
                if (await check.ExecuteScalarAsync() is null or DBNull)
                    return true;
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"
SELECT JobOrderImageId, DetailId, ComponentId, ImageKind
FROM dbo.JobOrderImages
WHERE TransactionId=@tx AND Status IN (N'Ready', N'Approved')
ORDER BY VersionNo DESC, JobOrderImageId DESC";
                Add(cmd, "@tx", transactionId);
                await using var reader = await cmd.ExecuteReaderAsync();
                var seen = new HashSet<(int, int, string)>();
                while (await reader.ReadAsync())
                {
                    var detailId = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                    var componentId = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
                    var kind = reader.IsDBNull(3) ? "" : reader.GetString(3);
                    // الأحدث لكل خانة فقط، كما في ورقة الجوب أوردر.
                    if (!seen.Add((detailId, componentId, NormalizeKind(kind))))
                        continue;
                    result.Add(new JobImage(reader.GetInt32(0), detailId, componentId, kind));
                }
                return true;
            });
        }
        catch { /* غياب جدول الصور لا يعطّل الجوب أوردر الداخلي */ }
        return result;
    }

    private static async Task<Dictionary<int, List<(string Url, string KindText)>>>
        ComponentCatalogImagesAsync(db24804Context db, List<int> componentIds)
    {
        var result = new Dictionary<int, List<(string, string)>>();
        var ids = componentIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            return result;
        try
        {
            await WithConnectionAsync(db, async (conn, tx) =>
            {
                await using var check = conn.CreateCommand();
                check.Transaction = tx;
                check.CommandText = "SELECT OBJECT_ID(N'dbo.ComponentImages', N'U')";
                if (await check.ExecuteScalarAsync() is null or DBNull)
                    return true;
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT ComponentId, ImagePath, ImageKind FROM dbo.ComponentImages WHERE ComponentId IN ("
                    + string.Join(",", ids) + ") ORDER BY ComponentImageId";
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    if (reader.IsDBNull(1))
                        continue;
                    var id = reader.GetInt32(0);
                    if (!result.TryGetValue(id, out var list))
                        result[id] = list = new List<(string, string)>();
                    var kind = reader.FieldCount > 2 && !reader.IsDBNull(2)
                        ? reader.GetString(2) : "Final";
                    list.Add((reader.GetString(1), KindText(kind)));
                }
                return true;
            });
        }
        catch { /* صور الكتالوج تحسين عرض */ }
        return result;
    }

    /// <summary>نص لقطة المكونات المجمّدة: الاسم والكمية والمواصفات وروابط الصور بأنواعها.</summary>
    internal static string? ComponentSnapshotText(OrderLine line)
    {
        if (line.Components.Count == 0)
            return null;
        return string.Join("\n", line.Components.Select(c =>
            $"{c.Name} × {c.Quantity:0.##}"
            + (string.IsNullOrWhiteSpace(c.SpecText) ? "" : $" — {c.SpecText}")
            + (c.Images.Count == 0
                ? ""
                : " [صور: " + string.Join("; ", c.Images.Select(i => $"{i.KindText}={i.Url}")) + "]")));
    }

    internal static string? SpecSnapshotText(OrderLine line) =>
        string.IsNullOrWhiteSpace(line.ImageUrl)
            ? line.SpecText
            : (string.IsNullOrWhiteSpace(line.SpecText) ? "" : line.SpecText + "\n")
              + $"[صورة المنتج={line.ImageUrl}]";

    /// <summary>بنود ما بعد الاعتماد من اللقطة المجمّدة وحدها.</summary>
    private async Task<List<OrderLine>> SnapshotLinesAsync(
        db24804Context db, int orderId, int transactionId, bool withPrices)
    {
        var snapshot = await db.ExecutionOrderLines.AsNoTracking()
            .Where(l => l.ExecutionOrderId == orderId)
            .OrderBy(l => l.LineId).ToListAsync();
        if (snapshot.Count == 0)
            return await LinesAsync(db, transactionId, withPrices);
        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => d.TransactionId == transactionId).OrderBy(d => d.DetailId).ToListAsync();
        var lines = new List<OrderLine>();
        for (var i = 0; i < snapshot.Count; i++)
        {
            var row = snapshot[i];
            var spec = row.SpecSnapshot;
            string? image = null;
            var marker = "[صورة المنتج=";
            var at = spec?.LastIndexOf(marker, StringComparison.Ordinal) ?? -1;
            if (spec != null && at >= 0 && spec.EndsWith("]", StringComparison.Ordinal))
            {
                image = spec[(at + marker.Length)..^1].Trim();
                spec = spec[..at].TrimEnd();
                if (spec.Length == 0) spec = null;
            }
            var components = new List<ComponentLine>();
            foreach (var text in (row.ComponentSnapshot ?? "")
                         .Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var component = new ComponentLine { Name = text.Trim(), Quantity = 1 };
                var imagesAt = text.IndexOf(" [صور: ", StringComparison.Ordinal);
                var body = imagesAt >= 0 ? text[..imagesAt] : text;
                if (imagesAt >= 0 && text.EndsWith("]", StringComparison.Ordinal))
                {
                    var inside = text[(imagesAt + " [صور: ".Length)..^1];
                    foreach (var pair in inside.Split("; ", StringSplitOptions.RemoveEmptyEntries))
                    {
                        var eq = pair.IndexOf('=');
                        if (eq > 0)
                            component.Images.Add((pair[(eq + 1)..].Trim(), pair[..eq].Trim()));
                    }
                }
                var qtyAt = body.IndexOf(" × ", StringComparison.Ordinal);
                if (qtyAt > 0)
                {
                    component.Name = body[..qtyAt].Trim();
                    var rest = body[(qtyAt + 3)..];
                    var specAt = rest.IndexOf(" — ", StringComparison.Ordinal);
                    var qtyText = specAt >= 0 ? rest[..specAt] : rest;
                    if (decimal.TryParse(qtyText.Trim(),
                            System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out var qty))
                        component.Quantity = qty;
                    if (specAt >= 0)
                        component.SpecText = rest[(specAt + 3)..].Trim();
                }
                components.Add(component);
            }
            lines.Add(new OrderLine
            {
                ProductName = row.ProductName,
                AlternativeName = row.AlternativeName,
                Quantity = row.Quantity,
                PeriodDays = row.PeriodDays,
                SpecText = spec,
                ComponentText = row.ComponentSnapshot,
                Components = components,
                ImageUrl = image,
                UnitPrice = withPrices && i < details.Count ? details[i].UnitPrice : null
            });
        }
        return lines;
    }

    private async Task<string?> SpecTextAsync(List<SpecQuestionDto> questions, string owner, int ownerId)
    {
        var answers = await _spec.GetAnswersAsync(owner, ownerId);
        var lines = new List<string>();
        foreach (var question in questions)
        {
            var answer = answers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
            if (answer == null) continue;
            var value = question.DataType == SpecDataTypes.Number
                ? answer.NumberValue.HasValue ? $"{answer.NumberValue:0.##} {question.UnitName}".Trim() : null
                : !string.IsNullOrWhiteSpace(answer.TextValue)
                    ? answer.TextValue
                    : question.Options.FirstOrDefault(o => o.OptionId == answer.OptionId)?.OptionNameAr;
            // «بانتظار تحديد القيمة» و«لا يوجد» إجابتان مقصودتان تظهران
            // للمراجع والفرع كما هما، لا تُحذفان من الجوب أوردر الداخلي.
            if (!string.IsNullOrWhiteSpace(value))
                lines.Add($"{question.QuestionNameAr}: {value}");
        }
        return lines.Count == 0 ? null : string.Join(" | ", lines);
    }

    private static async Task<string?> ImageUrlAsync(db24804Context db, int productId, int? alternativeId)
    {
        if (alternativeId is int altId)
        {
            var altImage = await db.ProductFactoryAlternativeImages.AsNoTracking()
                .Where(i => i.AlternativeId == altId && i.ImagePath != "")
                .OrderByDescending(i => i.IsPrimary)
                .Select(i => i.ImagePath).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(altImage))
                return altImage;
        }
        var photo = await db.ProductImages.AsNoTracking()
            .Where(i => i.ProductId == productId)
            .OrderByDescending(i => i.IsPrimary).ThenBy(i => i.ProductImagesId)
            .Select(i => new { i.ProductImagesId, i.ImagePath }).FirstOrDefaultAsync();
        if (photo == null)
            return null;
        return photo.ProductImagesId > 0 ? $"/api/product-image-by-id/{photo.ProductImagesId}" : photo.ImagePath;
    }

    public async Task<List<EngineerOption>> EngineerOptionsAsync(string role)
    {
        // صلاحية خادمية: قوائم المهندسين لمن يسند فقط.
        if (User?.IsInRole(SystemRoles.Admin) != true && User?.IsInRole("Admin") != true
            && User?.IsInRole(SystemRoles.FactoryManager) != true)
            return new List<EngineerOption>();
        if (!string.Equals(role, SystemRoles.DesignEngineer, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(role, SystemRoles.ExecutionEngineer, StringComparison.OrdinalIgnoreCase))
            return new List<EngineerOption>();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.EmployeeId != null && u.Role != null)
            .Select(u => new { u.EmployeeId, u.Role }).ToListAsync();
        var ids = users
            .Where(u => (u.Role ?? "").Replace(" ", "")
                .Equals(role.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            .Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? new Dictionary<int, string>()
            : await db.Employees.AsNoTracking().Where(e => ids.Contains(e.EmployeeId))
                .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);
        return ids.Select(id => new EngineerOption
            {
                EmployeeId = id,
                FullName = names.TryGetValue(id, out var name) ? name : $"موظف {id}"
            })
            .OrderBy(o => o.FullName).ToList();
    }

    // ============================================================
    //  الإسناد والمراجعة واعتماد الفرع
    // ============================================================
    public async Task<(bool Ok, string Message)> AssignEngineersAsync(
        int transactionId, int? designEmployeeId, int? executionEmployeeId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var actor = await ActorAsync(db);
        if (!actor.Admin && User?.IsInRole(SystemRoles.FactoryManager) != true)
            return (false, "إسناد المهندسين لمدير المصنع أو الأدمن.");
        var order = await ReadOrderRowAsync(db, transactionId);
        if (order == null || order.Status != StatusPending)
            return (false, "لا يوجد أمر تنفيذ داخلي منتظر لهذه الفاتورة.");
        if (designEmployeeId is > 0 && designEmployeeId == executionEmployeeId)
            return (false, "مهندس التصميم ومهندس التنفيذ لا يكونان نفس الشخص.");
        foreach (var (employeeId, role, label) in new[]
                 {
                     (designEmployeeId, SystemRoles.DesignEngineer, "مهندس التصميم"),
                     (executionEmployeeId, SystemRoles.ExecutionEngineer, "مهندس التنفيذ")
                 })
        {
            if (employeeId is not > 0) continue;
            var holderRole = await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == employeeId && u.IsActive != false)
                .Select(u => u.Role).FirstOrDefaultAsync();
            if (!(holderRole ?? "").Replace(" ", "")
                    .Equals(role.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                return (false, $"المختار ليس {label} مربوطًا بحساب فعّال.");
        }
        // الفارغ مسح صريح للمقعد لا «اتركه كما هو»، والمقعدان مختلفان.
        // تغيير أي مقعد بعد إنهاء المراجعة يعيد الجولة لمهندس التنفيذ:
        // إغلاقات المديرين كانت على مراجعة صاحب المقعد السابق.
        var seatChanged = designEmployeeId != order.DesignEmployeeId
                          || executionEmployeeId != order.ExecutionEmployeeId;
        var reset = seatChanged && order.Phase != PhaseReviewing;
        var changed = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET DesignEmployeeId = @design, ExecutionEmployeeId = @exec,
    ReviewPhase = CASE WHEN @reset = 1 THEN @phase ELSE ReviewPhase END,
    ReviewRoundNo = CASE WHEN @reset = 1 THEN COALESCE(ReviewRoundNo,1)+1 ELSE ReviewRoundNo END,
    FactoryCloseKind = CASE WHEN @reset = 1 THEN NULL ELSE FactoryCloseKind END,
    ProductionCloseKind = CASE WHEN @reset = 1 THEN NULL ELSE ProductionCloseKind END
WHERE ExecutionOrderId = @id AND Status = @pending AND ReviewPhase = @oldPhase
  AND ((DesignEmployeeId IS NULL AND @oldDesign IS NULL) OR DesignEmployeeId = @oldDesign)
  AND ((ExecutionEmployeeId IS NULL AND @oldExec IS NULL) OR ExecutionEmployeeId = @oldExec)",
            ("@design", (object?)designEmployeeId ?? DBNull.Value),
            ("@exec", (object?)executionEmployeeId ?? DBNull.Value),
            ("@reset", reset ? 1 : 0), ("@phase", PhaseReviewing),
            ("@id", order.OrderId), ("@pending", StatusPending),
            ("@oldPhase", order.Phase),
            ("@oldDesign", (object?)order.DesignEmployeeId ?? DBNull.Value),
            ("@oldExec", (object?)order.ExecutionEmployeeId ?? DBNull.Value));
        if (changed != 1)
            return (false, "تغيّرت حالة الطلب أو إسناده. حدّث الصفحة وحاول مرة أخرى.");
        if (reset)
            await InsertReviewAsync(db, order.OrderId, order.RoundNo + 1, ReviewReset,
                "تغيّر إسناد المهندسين بعد إنهاء المراجعة، فعادت الجولة لمهندس التنفيذ.",
                actor.Username);
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        var branchName = await BranchNameAsync(db, order.BranchId);
        // مهام نظام المقعدين: القديم تُغلق مهمته، والجديد تصله مهمة وإشعار.
        foreach (var oldId in new[] { order.DesignEmployeeId, order.ExecutionEmployeeId })
            if (oldId is > 0 && oldId != designEmployeeId && oldId != executionEmployeeId)
                await CloseSeatTasksAsync(db, order.OrderId, oldId.Value);
        foreach (var employeeId in new[] { designEmployeeId, executionEmployeeId })
        {
            if (employeeId is not > 0) continue;
            var isExecution = employeeId == executionEmployeeId;
            await EnsureSeatTaskAsync(db, order.OrderId, employeeId.Value,
                isExecution
                    ? $"[طلب داخلي {order.OrderId}] مراجعة الجوب أوردر الداخلي لفرع {branchName} — فاتورة {invoice?.ReferenceNumber}. راجع المنتج والمكونات والصور والمواصفات ثم أنهِ المراجعة."
                    : $"[طلب داخلي {order.OrderId}] متابعة تصميم الجوب أوردر الداخلي لفرع {branchName} — فاتورة {invoice?.ReferenceNumber}.",
                order.DueDate);
            var username = await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == employeeId && u.IsActive != false)
                .Select(u => u.Username).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(username))
                await NotifyUserAsync(username, "إسناد طلب فرع داخلي",
                    $"فاتورة {invoice?.ReferenceNumber}: أُسندت إليك مراجعة الجوب أوردر الداخلي لفرع {branchName}.",
                    transactionId);
        }
        return (true, reset
            ? "تم إسناد المهندسين، وعادت المراجعة لمهندس التنفيذ بجولة جديدة."
            : "تم إسناد المهندسين.");
    }

    private async Task EnsureSeatTaskAsync(
        db24804Context db, int orderId, int employeeId, string description, DateTime due)
    {
        try
        {
            var exists = await db.CrmTasks.AsNoTracking().AnyAsync(t =>
                t.IsActive && t.TaskScope == TaskScopes.General
                && t.LinkedEntityType == "InternalBranchOrder" && t.LinkedEntityId == orderId
                && t.AssignedTo == employeeId
                && (t.Status == "Pending" || t.Status == "In Progress")
                && t.TaskDescription == description);
            if (exists)
                return;
            db.CrmTasks.Add(new CrmTask
            {
                AssignedTo = employeeId,
                TaskDescription = description,
                DueDate = due.Date,
                DueTime = new TimeOnly(23, 59),
                Priority = "High",
                Status = "Pending",
                ReminderEnabled = true,
                IsActive = true,
                AssignmentSource = "System",
                TaskScope = TaskScopes.General,
                LinkedEntityType = "InternalBranchOrder",
                LinkedEntityId = orderId,
                LinkedEntityTitle = $"طلب داخلي EXE-{orderId:D5}",
                CreatedBy = Username,
                CreatedAt = DateTime.Now
            });
            await db.SaveChangesAsync();
        }
        catch { /* الإسناد والإشعار محفوظان ولو تعذرت المهمة */ }
    }

    private static async Task CloseSeatTasksAsync(db24804Context db, int orderId, int? employeeId = null)
    {
        try
        {
            var tasks = await db.CrmTasks
                .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                            && t.LinkedEntityType == "InternalBranchOrder"
                            && t.LinkedEntityId == orderId
                            && (employeeId == null || t.AssignedTo == employeeId.Value)
                            && (t.Status == "Pending" || t.Status == "In Progress"))
                .ToListAsync();
            foreach (var task in tasks)
            {
                task.Status = "Completed";
                task.CompletedDate = DateTime.Now;
                task.CompletedBy = "system";
            }
            if (tasks.Count > 0)
                await db.SaveChangesAsync();
        }
        catch { /* إغلاق المهمة لا يعطّل الإجراء الأصلي */ }
    }

    public async Task<(bool Ok, string Message)> AddReviewAsync(
        int transactionId, string kind, string? body)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        var order = await ReadOrderRowAsync(db, transactionId);
        if (invoice == null || order == null || order.Status != StatusPending)
            return (false, "لا يوجد أمر تنفيذ داخلي منتظر لهذه الفاتورة.");
        var actor = await ActorAsync(db);
        var text = (body ?? "").Trim();
        if (text.Length > 1000) text = text[..1000];
        var branchName = await BranchNameAsync(db, order.BranchId);
        var number = invoice.ReferenceNumber ?? $"#{transactionId}";

        switch (kind)
        {
            case ReviewNote:
                if (string.IsNullOrWhiteSpace(text))
                    return (false, "اكتب الملاحظة.");
                var isEngineer = actor.EmployeeId is int me
                    && (me == order.DesignEmployeeId || me == order.ExecutionEmployeeId);
                if (!actor.FactorySide && !isEngineer
                    && !await IsBranchApproverAsync(db, actor, invoice, order.BranchId))
                    return (false, "ليس لديك صلاحية إضافة ملاحظة على هذا الطلب.");
                break;
            case ReviewFinish:
                if (order.Phase != PhaseReviewing)
                    return (false, "المراجعة ليست في دور مهندس التنفيذ.");
                if (!actor.Admin && actor.EmployeeId != order.ExecutionEmployeeId)
                    return (false, "إنهاء المراجعة لمهندس التنفيذ المسند إلى هذا الطلب.");
                if (string.IsNullOrWhiteSpace(text))
                    text = "انتهت مراجعة المنتج والمكونات والصور.";
                break;
            case ReviewFactoryClose:
            case ReviewFactoryChange:
                if (order.Phase != PhaseWaiting || !string.IsNullOrWhiteSpace(order.FactoryCloseKind))
                    return (false, "دور مدير المصنع غير مفتوح الآن.");
                if (!actor.Admin && User?.IsInRole(SystemRoles.FactoryManager) != true)
                    return (false, "إغلاق دور المصنع لمدير المصنع أو الأدمن.");
                if (kind == ReviewFactoryChange && string.IsNullOrWhiteSpace(text))
                    return (false, "اكتب التعديل المطلوب.");
                if (string.IsNullOrWhiteSpace(text)) text = "اعتماد مبدئي من مدير المصنع.";
                break;
            case ReviewProductionClose:
            case ReviewProductionChange:
                if (order.Phase != PhaseWaiting || !string.IsNullOrWhiteSpace(order.ProductionCloseKind))
                    return (false, "دور مدير الإنتاج غير مفتوح الآن.");
                if (!actor.Admin && User?.IsInRole(SystemRoles.ProductionManager) != true)
                    return (false, "إغلاق دور الإنتاج لمدير الإنتاج أو الأدمن.");
                if (kind == ReviewProductionChange && string.IsNullOrWhiteSpace(text))
                    return (false, "اكتب التعديل المطلوب.");
                if (string.IsNullOrWhiteSpace(text)) text = "اعتماد مبدئي من مدير الإنتاج.";
                break;
            case ReviewBranchChange:
                if (order.Phase != PhaseFollowUp)
                    return (false, "اعتماد الفرع يبدأ بعد إغلاق مدير المصنع ومدير الإنتاج.");
                if (!await IsBranchApproverAsync(db, actor, invoice, order.BranchId))
                    return (false, "طلب التعديل للفرع الطالب.");
                if (string.IsNullOrWhiteSpace(text))
                    return (false, "اكتب التعديل المطلوب من الفرع.");
                break;
            default:
                return (false, "نوع المراجعة غير معروف.");
        }

        // الانتقال الذرّي أولًا وفحص عدد الصفوف: لا سجل مراجعة ولا إشعار
        // لانتقال لم يحدث، ولا سباق يفتح دورين معًا.
        if (kind == ReviewFinish)
        {
            var changed = await ExecAsync(db,
                "UPDATE dbo.ExecutionOrders SET ReviewPhase=@p WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@from",
                ("@p", PhaseWaiting), ("@id", order.OrderId),
                ("@pending", StatusPending), ("@from", PhaseReviewing));
            if (changed != 1)
                return (false, "تغيّرت حالة المراجعة. حدّث الصفحة وحاول مرة أخرى.");
            await InsertReviewAsync(db, order.OrderId, order.RoundNo, kind, text, actor.Username);
            if (order.ExecutionEmployeeId is > 0)
                await CloseSeatTasksAsync(db, order.OrderId, order.ExecutionEmployeeId.Value);
            await NotifyRoleAsync(SystemRoles.FactoryManager, "مراجعة طلب فرع داخلي",
                $"فاتورة {number} لفرع {branchName}: انتهت مراجعة مهندس التنفيذ، ودورك في الإغلاق.", transactionId);
            await NotifyRoleAsync(SystemRoles.ProductionManager, "مراجعة طلب فرع داخلي",
                $"فاتورة {number} لفرع {branchName}: انتهت مراجعة مهندس التنفيذ، ودورك في الإغلاق.", transactionId);
            return (true, "انتهت المراجعة. وصل الإشعار لمدير المصنع ومدير الإنتاج.");
        }
        if (kind is ReviewFactoryChange or ReviewProductionChange)
        {
            // طلب تعديل أي مدير يعيد الجولة لمهندس التنفيذ فورًا، لا ينتظر
            // المدير الآخر ولا يذهب للفرع باعتماد على مراجعة ناقصة.
            var changed = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET ReviewRoundNo=COALESCE(ReviewRoundNo,1)+1, ReviewPhase=@p,
    FactoryCloseKind=NULL, ProductionCloseKind=NULL
WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@from",
                ("@p", PhaseReviewing), ("@id", order.OrderId),
                ("@pending", StatusPending), ("@from", PhaseWaiting));
            if (changed != 1)
                return (false, "تغيّرت حالة المراجعة. حدّث الصفحة وحاول مرة أخرى.");
            await InsertReviewAsync(db, order.OrderId, order.RoundNo, kind, text, actor.Username);
            var managerLabel = kind == ReviewFactoryChange ? "مدير المصنع" : "مدير الإنتاج";
            if (order.ExecutionEmployeeId is > 0)
            {
                await EnsureSeatTaskAsync(db, order.OrderId, order.ExecutionEmployeeId.Value,
                    $"[طلب داخلي {order.OrderId}] طلب {managerLabel} تعديلًا على الجوب أوردر الداخلي لفرع {branchName} — فاتورة {number}: {text}",
                    order.DueDate);
                var engineer = await UsernameOfEmployeeAsync(db, order.ExecutionEmployeeId);
                if (!string.IsNullOrWhiteSpace(engineer))
                    await NotifyUserAsync(engineer, "طلب تعديل على طلب فرع داخلي",
                        $"فاتورة {number} لفرع {branchName}: طلب {managerLabel} تعديلًا وعادت المراجعة إليك. {text}",
                        transactionId);
            }
            await NotifyRoleAsync(
                kind == ReviewFactoryChange ? SystemRoles.ProductionManager : SystemRoles.FactoryManager,
                "طلب تعديل على طلب فرع داخلي",
                $"فاتورة {number} لفرع {branchName}: طلب {managerLabel} تعديلًا وعادت المراجعة لمهندس التنفيذ. {text}",
                transactionId);
            return (true, "سُجّل طلب التعديل. عادت المراجعة لمهندس التنفيذ بجولة جديدة.");
        }
        if (kind is ReviewFactoryClose or ReviewProductionClose)
        {
            var column = kind == ReviewFactoryClose ? "FactoryCloseKind" : "ProductionCloseKind";
            var changed = await ExecAsync(db,
                $"UPDATE dbo.ExecutionOrders SET {column}=@k WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@phase AND {column} IS NULL",
                ("@k", kind), ("@id", order.OrderId),
                ("@pending", StatusPending), ("@phase", PhaseWaiting));
            if (changed != 1)
                return (false, "تغيّرت حالة المراجعة. حدّث الصفحة وحاول مرة أخرى.");
            await InsertReviewAsync(db, order.OrderId, order.RoundNo, kind, text, actor.Username);
            var updated = await ReadOrderRowAsync(db, transactionId);
            if (updated != null
                && !string.IsNullOrWhiteSpace(updated.FactoryCloseKind)
                && !string.IsNullOrWhiteSpace(updated.ProductionCloseKind)
                && updated.Phase == PhaseWaiting)
            {
                var moved = await ExecAsync(db,
                    "UPDATE dbo.ExecutionOrders SET ReviewPhase=@p WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@from",
                    ("@p", PhaseFollowUp), ("@id", order.OrderId),
                    ("@pending", StatusPending), ("@from", PhaseWaiting));
                if (moved == 1)
                {
                    await NotifyBranchAsync(db, invoice, order.BranchId,
                        "اعتماد طلب الفرع من المصنع",
                        $"فاتورة {number}: اكتملت مراجعة المصنع لطلب فرع {branchName}. راجع الجوب أوردر الداخلي واعتمد لبدء خطة الإنتاج.",
                        transactionId);
                    return (true, "أُغلق الدور، ووصل الإشعار للفرع الطالب للاعتماد.");
                }
            }
            return (true, "أُغلق الدور. الإشعار ينتظر إغلاق المدير الآخر.");
        }
        if (kind == ReviewBranchChange)
        {
            var changed = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET ReviewRoundNo = COALESCE(ReviewRoundNo,1) + 1, ReviewPhase=@p,
    FactoryCloseKind=NULL, ProductionCloseKind=NULL
WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@from",
                ("@p", PhaseReviewing), ("@id", order.OrderId),
                ("@pending", StatusPending), ("@from", PhaseFollowUp));
            if (changed != 1)
                return (false, "تغيّرت حالة المراجعة. حدّث الصفحة وحاول مرة أخرى.");
            await InsertReviewAsync(db, order.OrderId, order.RoundNo, kind, text, actor.Username);
            // مهندس التنفيذ صاحب الجولة الجديدة يُنبَّه وتُنشأ مهمته،
            // لا المديران وحدهما.
            if (order.ExecutionEmployeeId is > 0)
            {
                await EnsureSeatTaskAsync(db, order.OrderId, order.ExecutionEmployeeId.Value,
                    $"[طلب داخلي {order.OrderId}] طلب فرع {branchName} تعديلًا على الجوب أوردر الداخلي — فاتورة {number}: {text}",
                    order.DueDate);
                var engineer = await UsernameOfEmployeeAsync(db, order.ExecutionEmployeeId);
                if (!string.IsNullOrWhiteSpace(engineer))
                    await NotifyUserAsync(engineer, "طلب تعديل من الفرع",
                        $"فاتورة {number} لفرع {branchName}: طلب الفرع تعديلًا وعادت المراجعة إليك. {text}",
                        transactionId);
            }
            await NotifyRoleAsync(SystemRoles.FactoryManager, "طلب تعديل من الفرع",
                $"فاتورة {number} لفرع {branchName}: طلب الفرع تعديلًا وعادت المراجعة لمهندس التنفيذ. {text}", transactionId);
            await NotifyRoleAsync(SystemRoles.ProductionManager, "طلب تعديل من الفرع",
                $"فاتورة {number} لفرع {branchName}: طلب الفرع تعديلًا وعادت المراجعة لمهندس التنفيذ. {text}", transactionId);
            return (true, "سُجّل طلب تعديل الفرع. عادت المراجعة لمهندس التنفيذ بجولة جديدة.");
        }
        await InsertReviewAsync(db, order.OrderId, order.RoundNo, kind, text, actor.Username);
        return (true, "تم التسجيل.");
    }

    /// <summary>
    /// اعتماد الفرع الطالب: يجمّد بنود الفاتورة في أمر التنفيذ الداخلي
    /// (منتج وبديل وكمية ومواصفات ومكونات ومدة) ويفتح خطة الإنتاج القائمة.
    /// الفاتورة نفسها لا تتغير ولا تُنشأ فاتورة أخرى.
    /// </summary>
    public async Task<(bool Ok, string Message)> BranchApproveAsync(int transactionId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureSchemaAsync(db);
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        var order = await ReadOrderRowAsync(db, transactionId);
        if (invoice == null || order == null || order.Status != StatusPending)
            return (false, "لا يوجد أمر تنفيذ داخلي منتظر لهذه الفاتورة.");
        if (order.Phase != PhaseFollowUp)
            return (false, "لا يمكن اعتماد الفرع قبل إنهاء مهندس التنفيذ وإغلاق مدير المصنع ومدير الإنتاج.");
        var actor = await ActorAsync(db);
        if (!await IsBranchApproverAsync(db, actor, invoice, order.BranchId))
            return (false, "اعتماد الطلب للفرع الطالب فقط.");
        if (order.ExecutionEmployeeId is not > 0)
            return (false, "عيّن مهندس التنفيذ لهذا الطلب قبل اعتماد الفرع، حتى يعتمد مراحل الخطة.");

        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => d.TransactionId == transactionId).OrderBy(d => d.DetailId).ToListAsync();
        if (details.Count == 0)
            return (false, "لا يمكن الاعتماد. الفاتورة لا تحتوي على منتجات.");
        var lines = await LinesAsync(db, transactionId, withPrices: false);
        var days = lines.Select(l => l.PeriodDays ?? 0).DefaultIfEmpty(0).Max();
        var due = DateTime.Today.AddDays(Math.Max(0, days));

        await using var tx = await db.Database.BeginTransactionAsync();
        var oldLines = await db.ExecutionOrderLines
            .Where(l => l.ExecutionOrderId == order.OrderId).ToListAsync();
        db.ExecutionOrderLines.RemoveRange(oldLines);
        for (var i = 0; i < details.Count; i++)
        {
            var detail = details[i];
            var line = lines[i];
            db.ExecutionOrderLines.Add(new ExecutionOrderLine
            {
                ExecutionOrderId = order.OrderId,
                ProductId = detail.ProductId,
                ProductName = line.ProductName,
                AlternativeId = detail.SelectedAlternativeId,
                AlternativeName = line.AlternativeName,
                Quantity = detail.Quantity,
                PeriodDays = line.PeriodDays,
                SpecSnapshot = SpecSnapshotText(line),
                ComponentSnapshot = ComponentSnapshotText(line)
            });
        }
        await db.SaveChangesAsync();
        var changed = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET Status=@status, ReviewPhase=@phase, PeriodDays=@days, DueDate=@due,
    BranchApprovedBy=@by, BranchApprovedAt=GETDATE()
WHERE ExecutionOrderId=@id AND Status=@pending AND ReviewPhase=@follow",
            ("@status", StatusApproved), ("@phase", PhaseApproved),
            ("@days", days), ("@due", due), ("@by", actor.Username),
            ("@id", order.OrderId), ("@pending", StatusPending), ("@follow", PhaseFollowUp));
        if (changed != 1)
        {
            await tx.RollbackAsync();
            return (false, "تغيّرت حالة الطلب. حدّث الصفحة وحاول مرة أخرى.");
        }
        // تاريخ التسليم على الفاتورة نفسها كما في أمر تنفيذ العميل.
        var tracked = await db.Transactions.FirstAsync(t => t.TransactionId == transactionId);
        tracked.DueDate = due;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await InsertReviewAsync(db, order.OrderId, order.RoundNo, ReviewBranchApproved,
            "اعتمد الفرع الطالب الجوب أوردر الداخلي.", actor.Username);
        var branchName = await BranchNameAsync(db, order.BranchId);
        var number = invoice.ReferenceNumber ?? $"#{transactionId}";
        var message = $"فاتورة {number}: اعتمد فرع {branchName} طلبه الداخلي. تاريخ التسليم {due:yyyy/MM/dd}. حضّروا خطة الإنتاج ومراحلها.";
        await NotifyRoleAsync(SystemRoles.FactoryManager, "اعتماد طلب فرع داخلي", message, transactionId);
        await NotifyRoleAsync(SystemRoles.ProductionManager, "اعتماد طلب فرع داخلي", message, transactionId);
        if (order.ExecutionEmployeeId is > 0)
            await EnsureSeatTaskAsync(db, order.OrderId, order.ExecutionEmployeeId.Value,
                $"[طلب داخلي {order.OrderId}] اعتمد فرع {branchName} طلبه الداخلي — فاتورة {number}. أرسل دعوة اجتماع خطة الإنتاج وحضّر مراحلها. التسليم {due:yyyy/MM/dd}.",
                due);
        var engineer = await UsernameOfEmployeeAsync(db, order.ExecutionEmployeeId);
        if (!string.IsNullOrWhiteSpace(engineer))
            await NotifyUserAsync(engineer, "دعوة اجتماع الخطة",
                $"فاتورة {number} لفرع {branchName}: اعتُمد الطلب الداخلي. أرسل دعوة اجتماع الخطة من صفحة خطة الإنتاج.",
                transactionId);
        return (true, $"تم اعتماد الفرع. تاريخ التسليم {due:yyyy/MM/dd}، وخطة الإنتاج مفتوحة الآن.");
    }

    // ============================================================
    //  مساعدات لصفحة خطة الإنتاج
    // ============================================================
    public sealed class InternalInfo
    {
        public int BranchId { get; set; }
        public string BranchName { get; set; } = "";
        public int? DesignEmployeeId { get; set; }
        public int? ExecutionEmployeeId { get; set; }
    }

    public static async Task<InternalInfo?> InfoByOrderAsync(db24804Context db, int orderId)
    {
        if (!await SchemaExistsAsync(db))
            return null;
        var row = await ReadOrderRowByIdAsync(db, orderId);
        if (row == null)
            return null;
        return new InternalInfo
        {
            BranchId = row.BranchId,
            BranchName = await BranchNameAsync(db, row.BranchId),
            DesignEmployeeId = row.DesignEmployeeId,
            ExecutionEmployeeId = row.ExecutionEmployeeId
        };
    }

    /// <summary>رؤية طلب داخلي لمستخدم بعينه، لبوابات الصور والملفات.</summary>
    public static async Task<bool> CanViewInternalAsync(
        db24804Context db, ClaimsPrincipal? user, int transactionId)
    {
        if (user?.Identity?.IsAuthenticated != true || !await SchemaExistsAsync(db))
            return false;
        var invoice = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId);
        if (invoice == null || !IsInternalInvoice(invoice))
            return false;
        bool Role(string role) => user.IsInRole(role);
        if (Role(SystemRoles.Admin) || Role("Admin") || Role(SystemRoles.Factory)
            || Role(SystemRoles.FactoryManager) || Role(SystemRoles.ProductionManager)
            || Role(SystemRoles.ProductionOfficer) || Role(SystemRoles.PlanningManager)
            || Role(SystemRoles.AccountManager) || Role(SystemRoles.GeneralManager)
            || Role(SystemRoles.Account))
            return true;
        var row = await ReadOrderRowAsync(db, transactionId);
        var branchId = row?.BranchId ?? await ResolveBranchIdAsync(db, invoice);
        if (branchId is not > 0)
            return false;
        var username = user.Identity.Name ?? "";
        var userRow = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.EmployeeId, u.DefaultBranchId }).FirstOrDefaultAsync();
        if (row != null && userRow?.EmployeeId is int employeeId
            && (employeeId == row.DesignEmployeeId || employeeId == row.ExecutionEmployeeId))
            return true;
        int? userBranch = null;
        if (userRow?.EmployeeId is int empId)
            userBranch = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == empId).Select(e => e.BranchId).FirstOrDefaultAsync();
        userBranch ??= userRow?.DefaultBranchId;
        if (userRow?.EmployeeId is int managerCandidate)
        {
            var manager = await db.Branches.AsNoTracking()
                .Where(b => b.BranchId == branchId.Value).Select(b => b.ManagerEmployeeId)
                .FirstOrDefaultAsync();
            if (manager == managerCandidate)
                return true;
        }
        return userBranch == branchId
            && (Role(SystemRoles.Sales) || Role(SystemRoles.SalesManager)
                || string.Equals(invoice.CreatedBy, username, StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<bool> IsSeatHolderAsync(
        db24804Context db, int orderId, string? username, bool execution)
    {
        var info = await InfoByOrderAsync(db, orderId);
        var employeeId = execution ? info?.ExecutionEmployeeId : info?.DesignEmployeeId;
        if (employeeId is not > 0 || string.IsNullOrWhiteSpace(username))
            return false;
        var mine = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => u.EmployeeId).FirstOrDefaultAsync();
        return mine == employeeId;
    }

    // ============================================================
    //  قراءة الصف الداخلي والإشعارات
    // ============================================================
    private sealed class OrderRow
    {
        public int OrderId { get; set; }
        public int TransactionId { get; set; }
        public int BranchId { get; set; }
        public string Status { get; set; } = "";
        public string Phase { get; set; } = PhaseReviewing;
        public int RoundNo { get; set; } = 1;
        public string? FactoryCloseKind { get; set; }
        public string? ProductionCloseKind { get; set; }
        public int? DesignEmployeeId { get; set; }
        public int? ExecutionEmployeeId { get; set; }
        public string? BranchApprovedBy { get; set; }
        public DateTime? BranchApprovedAt { get; set; }
        public DateTime DueDate { get; set; }
    }

    private static Task<OrderRow?> ReadOrderRowAsync(db24804Context db, int transactionId) =>
        ReadOrderRowAsync(db, "TransactionId=@key", transactionId);

    private static Task<OrderRow?> ReadOrderRowByIdAsync(db24804Context db, int orderId) =>
        ReadOrderRowAsync(db, "ExecutionOrderId=@key", orderId);

    private static async Task<OrderRow?> ReadOrderRowAsync(db24804Context db, string where, int key)
    {
        return await WithConnectionAsync(db, async (conn, tx) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
SELECT ExecutionOrderId, TransactionId, BranchId, Status, ReviewPhase, ReviewRoundNo,
       FactoryCloseKind, ProductionCloseKind, DesignEmployeeId, ExecutionEmployeeId,
       BranchApprovedBy, BranchApprovedAt, DueDate
FROM dbo.ExecutionOrders WHERE {where} AND OrderKind=@kind";
            Add(cmd, "@key", key);
            Add(cmd, "@kind", KindInternal);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;
            return new OrderRow
            {
                OrderId = reader.GetInt32(0),
                TransactionId = reader.GetInt32(1),
                BranchId = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                Status = reader.GetString(3),
                Phase = reader.IsDBNull(4) ? PhaseReviewing : reader.GetString(4),
                RoundNo = reader.IsDBNull(5) ? 1 : reader.GetInt32(5),
                FactoryCloseKind = reader.IsDBNull(6) ? null : reader.GetString(6),
                ProductionCloseKind = reader.IsDBNull(7) ? null : reader.GetString(7),
                DesignEmployeeId = reader.IsDBNull(8) ? null : reader.GetInt32(8),
                ExecutionEmployeeId = reader.IsDBNull(9) ? null : reader.GetInt32(9),
                BranchApprovedBy = reader.IsDBNull(10) ? null : reader.GetString(10),
                BranchApprovedAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
                DueDate = reader.GetDateTime(12)
            };
        });
    }

    private static async Task<List<ReviewEntry>> ReadReviewsAsync(db24804Context db, int orderId)
    {
        return await WithConnectionAsync(db, async (conn, tx) =>
        {
            var list = new List<ReviewEntry>();
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT RoundNo, Kind, Body, CreatedBy, CreatedAt
FROM dbo.InternalOrderReviews WHERE ExecutionOrderId=@id ORDER BY ReviewId";
            Add(cmd, "@id", orderId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var kind = reader.GetString(1);
                list.Add(new ReviewEntry
                {
                    RoundNo = reader.GetInt32(0),
                    Kind = kind,
                    KindText = kind switch
                    {
                        ReviewFinish => "إنهاء مراجعة مهندس التنفيذ",
                        ReviewFactoryClose => "اعتماد مبدئي — مدير المصنع",
                        ReviewProductionClose => "اعتماد مبدئي — مدير الإنتاج",
                        ReviewFactoryChange => "طلب تعديل — مدير المصنع",
                        ReviewProductionChange => "طلب تعديل — مدير الإنتاج",
                        ReviewBranchApproved => "اعتماد الفرع الطالب",
                        ReviewBranchChange => "طلب تعديل — الفرع الطالب",
                        ReviewReset => "إعادة جولة المراجعة",
                        _ => "ملاحظة"
                    },
                    Body = reader.GetString(2),
                    CreatedBy = reader.GetString(3),
                    CreatedAt = reader.GetDateTime(4)
                });
            }
            return list;
        });
    }

    private static async Task InsertReviewAsync(
        db24804Context db, int orderId, int round, string kind, string body, string by)
    {
        await ExecAsync(db, @"
INSERT INTO dbo.InternalOrderReviews (ExecutionOrderId, RoundNo, Kind, Body, CreatedBy)
VALUES (@id, @round, @kind, @body, @by)",
            ("@id", orderId), ("@round", round), ("@kind", kind),
            ("@body", body), ("@by", by));
    }

    private static async Task<string> BranchNameAsync(db24804Context db, int branchId) =>
        await db.Branches.AsNoTracking().Where(b => b.BranchId == branchId)
            .Select(b => b.BranchNameAr).FirstOrDefaultAsync() ?? "فرع";

    private static async Task<string?> EmployeeNameAsync(db24804Context db, int? employeeId) =>
        employeeId is > 0
            ? await db.Employees.AsNoTracking().Where(e => e.EmployeeId == employeeId)
                .Select(e => e.FullName).FirstOrDefaultAsync()
            : null;

    private static async Task<string?> UsernameOfEmployeeAsync(db24804Context db, int? employeeId) =>
        employeeId is > 0
            ? await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == employeeId && u.IsActive != false)
                .Select(u => u.Username).FirstOrDefaultAsync()
            : null;

    private async Task NotifyRoleAsync(string role, string title, string message, int transactionId)
    {
        try
        {
            await _notify.NotifyRoleAsync(title, message, role, Username,
                $"sales/invoices/{transactionId}/job-order", "Transactions", transactionId);
        }
        catch { /* الإجراء محفوظ حتى لو فشل الإشعار */ }
    }

    private async Task NotifyUserAsync(string username, string title, string message, int transactionId)
    {
        try
        {
            await _notify.AddAsync(title, message, username, Username,
                $"sales/invoices/{transactionId}/job-order", "Transactions", transactionId);
        }
        catch { /* الإجراء محفوظ حتى لو فشل الإشعار */ }
    }

    private async Task NotifyBranchAsync(
        db24804Context db, Transaction invoice, int branchId, string title, string message, int transactionId)
    {
        var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(invoice.CreatedBy))
            recipients.Add(invoice.CreatedBy);
        var branchEmployeeIds = await db.Employees.AsNoTracking()
            .Where(e => e.BranchId == branchId).Select(e => e.EmployeeId).ToListAsync();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null && u.EmployeeId != null
                        && branchEmployeeIds.Contains(u.EmployeeId.Value))
            .Select(u => new { u.Username, u.Role }).ToListAsync();
        foreach (var user in users.Where(u =>
                     (u.Role ?? "").Replace(" ", "") is var role
                     && (role.Equals(SystemRoles.Sales, StringComparison.OrdinalIgnoreCase)
                         || role.Equals(SystemRoles.SalesManager, StringComparison.OrdinalIgnoreCase))))
            recipients.Add(user.Username!);
        var managerId = await db.Branches.AsNoTracking()
            .Where(b => b.BranchId == branchId).Select(b => b.ManagerEmployeeId)
            .FirstOrDefaultAsync();
        var manager = await UsernameOfEmployeeAsync(db, managerId);
        if (!string.IsNullOrWhiteSpace(manager))
            recipients.Add(manager);
        recipients.RemoveWhere(u => string.Equals(u, Username, StringComparison.OrdinalIgnoreCase));
        foreach (var recipient in recipients)
            await NotifyUserAsync(recipient, title, message, transactionId);
    }

    // ============================================================
    //  SQL خام — نفس نمط خدمة مراجعة الجوب أوردر
    // ============================================================
    private static async Task<T?> ScalarAsync<T>(
        db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async (conn, tx) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value)
                return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        });
    }

    private static async Task<int> ExecAsync(
        db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async (conn, tx) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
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

    private static async Task<T> WithConnectionAsync<T>(
        db24804Context db, Func<DbConnection, DbTransaction?, Task<T>> action)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await connection.OpenAsync();
        try
        {
            // الأمر الخام داخل معاملة EF القائمة حتمًا: بلا إسناد المعاملة
            // يخرج عنها أو يفشل، فتنكسر ذرّية الاعتماد والإلغاء والتعديل.
            var transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            return await action(connection, transaction);
        }
        finally
        {
            if (opened && db.Database.CurrentTransaction == null)
                await connection.CloseAsync();
        }
    }
}
