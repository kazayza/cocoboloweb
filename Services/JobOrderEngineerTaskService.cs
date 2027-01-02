using System.Data;
using System.Data.Common;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// مركز مراجعة أوامر التشغيل وصور الجوب أوردر الخاصة بكل فاتورة (قرار المالك 2026-12-25):
/// مهندس التنفيذ ومهندس التصميم يعملان على أوامرهما المسندة فقط (مقعدا
/// العميل في JobOrderEngineers)، ومدير المصنع ومدير الإنتاج والأدمن على
/// الكل، والمبيعات لا تعدّل. صلاحية frm_EngineerTasks:View وحدها عرضٌ
/// للكل دون تعديل، و:Edit وحدها لا تتجاوز الإسناد. لا أسعار في أي مخرج.
///
/// الصور لكل بند فاتورة (تصحيح المالك 2026-12-26):
/// للمنتج صورة 3D مطلوبة تُقترح من صورته الرئيسية أو معرضه في الكتالوج
/// وصور معرض إضافية اختيارية، ولكل قطعة
/// (أو للمنتج بالكامل إن لم تكن له مكونات) رسم 2D وتصميم مصنع مطلوبان
/// وصورة نهائية اختيارية يقترحها الكتالوج. اكتمال المطلوب بوابة إنهاء
/// مراجعة مهندس التنفيذ واعتماد أمر التنفيذ. كل خانة بنسخ: الجديد يحل
/// محل الحيّ (Superseded) دون حذف، وموافقة العميل تجمّد الجاهز معتمدًا
/// وطلب تعديله يفك التجميد. مقترح الكتالوج يُتبنّى نسخًا إلى خانة
/// الفاتورة (محتوى الملف نفسه في قاعدة البيانات) دون تغيير الكتالوج.
/// توافقًا مع نسخة وسيطة قصيرة: صف Main الحيّ هو صورة 3D نفسها،
/// وصف Reference الحيّ صورة معرض إضافية غير مطلوبة.
/// </summary>
public class JobOrderEngineerTaskService
{
    public const string Model3D = "Model3D";
    public const string Gallery = "Gallery";
    public const string Drawing = "Drawing";
    public const string Manufacturing = "Manufacturing";
    public const string Final = "Final";
    // أنواع وسيطة/قديمة تُقرأ فقط ولا تُكتب: Main هي 3D، وReference معرض.
    public const string Main = "Main";
    public const string Reference = "Reference";

    /// <summary>النوع المعتمد لأي صف مخزّن: Main صورة 3D، وReference معرض.</summary>
    public static string NormalizeKind(string? kind) => (kind ?? "").Trim() switch
    {
        Main => Model3D,
        Reference => Gallery,
        var k => k
    };

    /// <summary>صور المنتج (3D/معرض) للتصميم أو التنفيذ؛ صور القطعة للتنفيذ.</summary>
    public static bool IsProductKind(string kind) => kind is Model3D or Gallery;

    public const string StatusMissing = "Missing";
    public const string StatusReady = "Ready";
    public const string StatusApproved = "Approved";
    public const string StatusNotApplicable = "NotApplicable";
    public const string StatusExceptionApproved = "ExceptionApproved";
    public const string StatusSuperseded = "Superseded";

    public const string SourceUpload = "Upload";
    public const string SourceCatalogProduct = "CatalogProduct";
    public const string SourceCatalogComponent = "CatalogComponent";
    public const string SourceNotApplicable = "NotApplicable";
    public const string SourceException = "Exception";

    private const long MaxUploadBytes = 20L * 1024 * 1024;
    private static readonly SemaphoreSlim ImageConstraintLock = new(1, 1);
    private static bool _imageConstraintsVerified;
    private static DateTime _imageConstraintRetryAfterUtc;

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<JobOrderEngineerTaskService> _logger;
    private readonly IAuditService _audit;

    public JobOrderEngineerTaskService(IDbContextFactory<db24804Context> dbFactory, IWebHostEnvironment env,
        ILogger<JobOrderEngineerTaskService> logger, IAuditService audit)
    {
        _dbFactory = dbFactory;
        _env = env;
        _logger = logger;
        _audit = audit;
    }

    /// <summary>
    /// فشل حفظ صورة لا يصل المستخدم خامًا ولا يضيع سببه: يُسجَّل في سجل
    /// التدقيق برقم الخطأ واسم القيد وحدهما (بلا محتوى الصورة)، ويعود
    /// للمستخدم سبب عربي محدد قدر الإمكان.
    /// </summary>
    private async Task<string> ImageSaveFailureAsync(Exception ex, string stage, string kind,
        int invoiceId, int detailId, int? componentId, string username)
    {
        var sql = ex as Microsoft.Data.SqlClient.SqlException
            ?? ex.InnerException as Microsoft.Data.SqlClient.SqlException;
        var constraint = sql == null ? null
            : System.Text.RegularExpressions.Regex.Match(sql.Message,
                @"(?:constraint|index) ""([^""]+)""|(?:constraint|index) '([^']+)'",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m
                ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                : null;
        _logger.LogError(ex,
            "JobOrder image save failed stage={Stage} kind={Kind} invoice={Invoice} detail={Detail} component={Component} sql={SqlNumber} constraint={Constraint}",
            stage, kind, invoiceId, detailId, componentId, sql?.Number, constraint);
        await _audit.LogAsync("JobOrderImages", "JobOrderImageSaveFailed",
            invoiceId.ToString(), null,
            new
            {
                Stage = stage,
                Kind = kind,
                DetailId = detailId,
                ComponentId = componentId,
                SqlNumber = sql?.Number,
                Constraint = constraint,
                ErrorType = ex.GetType().Name
            }, username);
        return sql?.Number switch
        {
            2601 or 2627 => $"توجد صورة حيّة أخرى لخانة {KindText(kind)} نفسها. حدّث الشاشة ثم حاول مرة أخرى.",
            547 => $"رفض النظام حفظ {KindText(kind)} لتعارض في بيانات الخانة. حدّث الشاشة، وإن تكرر أبلغ مدير النظام برقم الفاتورة.",
            207 or 208 => "حفظ الصور غير متاح حاليًا. تواصل مع مدير النظام.",
            -2 => "تأخر حفظ الصورة عن المعتاد. حاول مرة أخرى بصورة أصغر إن أمكن.",
            _ => $"تعذر حفظ {KindText(kind)}. حاول مرة أخرى، وإن تكرر أبلغ مدير النظام برقم الفاتورة."
        };
    }

    // ---------------------------------------------------------------- list

    public async Task<EngineerTaskList> GetTasksAsync(ClaimsPrincipal user)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        var result = new EngineerTaskList
        {
            ActorLabel = actor.Label,
            IsManager = actor.IsManager
        };
        if (!actor.IsInternal)
        {
            result.Message = "الدخول للمستخدمين الداخليين فقط.";
            return result;
        }
        if (!await ImagesTableReadyAsync(db))
        {
            result.Message = "مركز مراجعة أوامر التشغيل وصور الجوب أوردر غير متاح حاليًا. تواصل مع مدير النظام.";
            return result;
        }
        var hasSeat = actor.EmployeeId is int seatEmployeeId
            && await TableExistsAsync(db, "JobOrderEngineers")
            && ((await SeatPartyIdsAsync(db, "DesignEmployeeId", seatEmployeeId)).Count > 0
                || (await SeatPartyIdsAsync(db, "ExecutionEmployeeId", seatEmployeeId)).Count > 0);
        if (!actor.IsManager && !actor.HasView && !actor.IsExecutionRole && !actor.IsDesignRole && !hasSeat)
        {
            result.Message = "هذه الشاشة لمهندس التنفيذ ومهندس التصميم ومدير المصنع ومدير الإنتاج والأدمن، أو لمن له صلاحية عرضها.";
            return result;
        }

        var invoices = await ScopedInvoicesAsync(db, actor);
        var contexts = await LoadContextsAsync(db, invoices);
        result.Ready = true;
        result.Orders = contexts
            .Select(c => ToOrder(c))
            .OrderBy(o => o.Closed)
            .ThenByDescending(o => o.MissingCount)
            .ThenByDescending(o => o.OpenInquiries)
            .ThenBy(o => o.DueDate ?? DateTime.MaxValue)
            .ThenByDescending(o => o.InvoiceId)
            .ToList();
        return result;
    }


    /// <summary>صلاحية تعديل مكونات منتج من داخل الجوب أوردر: مقعد مهندس التنفيذ
    /// المسند لهذا العميل فقط، أو الإدارة، والمنتج على الفاتورة، وقبل التجميد.</summary>
    public async Task<bool> CanEditComponentsAsync(ClaimsPrincipal user, int invoiceId, int productId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal) return false;
        var invoice = await LoadInvoiceAsync(db, invoiceId);
        if (invoice == null) return false;
        var contexts = await LoadContextsAsync(db, new List<InvoiceRow> { invoice });
        var ctx = contexts[0];
        if (ctx.Closed) return false;
        if (!ctx.Details.Any(d => d.ProductId == productId)) return false;
        return AccessFor(actor, ctx).CanEditExecutionKinds;
    }

    // -------------------------------------------------------------- detail

    public async Task<EngineerTaskDetail> GetDetailAsync(int invoiceId, ClaimsPrincipal user)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        var result = new EngineerTaskDetail { IsManager = actor.IsManager };
        if (!actor.IsInternal)
        {
            result.Message = "الدخول للمستخدمين الداخليين فقط.";
            return result;
        }
        if (!await ImagesTableReadyAsync(db))
        {
            result.Message = "مركز مراجعة أوامر التشغيل وصور الجوب أوردر غير متاح حاليًا. تواصل مع مدير النظام.";
            return result;
        }
        var invoice = await LoadInvoiceAsync(db, invoiceId);
        if (invoice == null)
        {
            result.Message = "الفاتورة غير موجودة أو ليست فاتورة بيع قائمة.";
            return result;
        }
        var contexts = await LoadContextsAsync(db, new List<InvoiceRow> { invoice });
        var ctx = contexts[0];
        var access = AccessFor(actor, ctx);
        if (!access.CanView)
        {
            result.Message = "هذا الأمر ليس مسندًا إليك.";
            return result;
        }

        var proposals = await LoadProposalsAsync(db, ctx);
        var catalogGallery = await LoadCatalogGalleryAsync(db, ctx);
        result.Ready = true;
        result.Order = ToOrder(ctx);
        result.IsExecution = access.IsExecution;
        result.IsDesign = access.IsDesign;
        result.CanEditImages = !ctx.Closed && access.CanEditExecutionKinds;
        result.CanEditDesignImages = !ctx.Closed && access.CanEditDesignKinds;
        result.CanApproveImages = !ctx.Closed && actor.IsManager;
        result.CanApproveException = !ctx.Closed && actor.IsManager;
        result.KindsReady = await EnsureImageConstraintsAsync(db);
        result.ExecutionOrderId = ctx.ExecutionOrderId;
        result.PlanId = ctx.PlanId;
        result.Events = await LoadEventsAsync(db, invoiceId, ctx);

        EngineerTaskSlot BuildSlot(SlotDef def)
        {
            var image = ctx.ActiveImages.GetValueOrDefault(SlotKey(def.DetailId, def.ComponentId, def.Kind));
            var proposal = proposals.GetValueOrDefault(ProposalKey(def));
            var canEditKind = IsProductKind(def.Kind)
                ? access.CanEditDesignKinds
                : access.CanEditExecutionKinds;
            return new EngineerTaskSlot
            {
                DetailId = def.DetailId,
                ProductId = def.ProductId,
                ComponentId = def.ComponentId,
                ComponentName = def.ComponentName,
                Quantity = def.Quantity,
                ImageKind = def.Kind,
                KindText = KindText(def.Kind),
                Required = def.Required,
                Status = image?.Status ?? StatusMissing,
                StatusText = StatusText(image?.Status),
                ImageId = image?.Id,
                VersionNo = image?.VersionNo ?? 0,
                Source = image?.Source ?? "",
                UploadedBy = image?.UploadedBy ?? "",
                UploadedAt = image?.UploadedAt,
                Note = image?.Note ?? "",
                ProposalUrl = proposal?.Url,
                ProposalLabel = proposal?.Label ?? "",
                CanAdopt = !ctx.Closed && canEditKind && proposal != null
            };
        }

        result.Products = ctx.Details.Select(detail =>
        {
            var defs = SlotDefs(ctx, detail);
            var gallery = ctx.GalleryImages
                .Where(g => g.DetailId == detail.DetailId)
                .OrderBy(g => g.Id)
                .Select(g => new EngineerTaskGalleryImage
                {
                    ImageId = g.Id,
                    DetailId = g.DetailId,
                    VersionNo = g.VersionNo,
                    Status = g.Status,
                    StatusText = StatusText(g.Status),
                    Source = g.Source,
                    UploadedBy = g.UploadedBy,
                    UploadedAt = g.UploadedAt
                }).ToList();
            var adoptedCatalogIds = ctx.GalleryImages
                .Where(g => g.DetailId == detail.DetailId && g.SourceRefId is > 0)
                .Select(g => g.SourceRefId!.Value).ToHashSet();
            var product = new EngineerTaskProduct
            {
                DetailId = detail.DetailId,
                ProductId = detail.ProductId,
                ProductName = detail.ProductName,
                Quantity = detail.Quantity,
                Model3D = BuildSlot(defs.First(d => d.Kind == Model3D)),
                Gallery = gallery,
                CatalogGallery = catalogGallery.GetValueOrDefault(detail.ProductId, new List<EngineerTaskCatalogImage>())
                    .Select(c => new EngineerTaskCatalogImage
                    {
                        ProductImageId = c.ProductImageId,
                        Url = c.Url,
                        IsPrimary = c.IsPrimary,
                        AlreadyAdopted = adoptedCatalogIds.Contains(c.ProductImageId)
                    }).ToList(),
                Components = defs.Where(d => d.Kind != Model3D)
                    .GroupBy(d => d.ComponentId)
                    .Select(g => new EngineerTaskComponent
                    {
                        ComponentId = g.Key,
                        ComponentName = g.First().ComponentName,
                        Quantity = g.First().Quantity,
                        Slots = g.Select(BuildSlot).ToList()
                    }).ToList()
            };
            var required = product.AllSlots.Where(x => x.Required).ToList();
            product.RequiredTotal = required.Count;
            product.RequiredReady = required.Count(x => !IsMissing(x));
            return product;
        }).ToList();
        return result;
    }

    private static bool IsMissing(EngineerTaskSlot slot) =>
        slot.Required && slot.Status is not (StatusReady or StatusApproved or StatusNotApplicable or StatusExceptionApproved);

    // ------------------------------------------------------------ mutations

    public async Task<(bool Ok, string Message)> UploadAsync(
        int invoiceId, int detailId, int? componentId, string kind,
        string fileName, string mimeType, byte[] content, ClaimsPrincipal user)
    {
        if (content == null || content.Length == 0)
            return (false, "اختر ملف الصورة أولًا.");
        if (content.Length > MaxUploadBytes)
            return (false, "حجم الملف أكبر من 20 ميجابايت.");
        var mime = NormalizeMime(mimeType, fileName);
        if (mime == null)
            return (false, "نوع الملف غير مسموح. الصور وملفات PDF فقط.");
        var name = SafeFileName(fileName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await MutationGateAsync(db, invoiceId, detailId, componentId, kind, user, managerOnly: false);
        if (gate.Error != null)
            return (false, gate.Error);
        var ctx = gate.Context!;
        var def = gate.Def!;
        int newId;
        try
        {
            newId = await ReplaceSlotAsync(db, ctx, def, StatusReady, SourceUpload,
                sourceRefId: null, sourcePath: null, fileName: name, mimeType: mime,
                content: content, note: null, actor: gate.Actor!.Username, action: "Upload");
        }
        catch (Exception ex)
        {
            return (false, await ImageSaveFailureAsync(ex, "UploadSlot", NormalizeKind(kind),
                invoiceId, detailId, componentId, gate.Actor!.Username));
        }
        var synced = await SyncUploadedToCatalogAsync(db, def, content, mime, gate.Actor!.Username);
        return (true, $"تم حفظ {KindText(NormalizeKind(kind))} (نسخة {gate.NextVersion})"
            + (synced ? "، وتظهر الآن في شاشة المنتجات والمكونات." : "."));
    }

    public async Task<(bool Ok, string Message)> AdoptProposalAsync(
        int invoiceId, int detailId, int? componentId, string kind, ClaimsPrincipal user)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await MutationGateAsync(db, invoiceId, detailId, componentId, kind, user, managerOnly: false);
        if (gate.Error != null)
            return (false, gate.Error);
        var ctx = gate.Context!;
        var def = gate.Def!;
        var proposals = await LoadProposalsAsync(db, ctx);
        if (!proposals.TryGetValue(ProposalKey(def), out var proposal))
            return (false, "لا يوجد مقترح من الكتالوج لهذه الخانة.");

        byte[]? content = null;
        string? sourcePath = null;
        string? fileName = null;
        string? mime = null;
        if (proposal.ProductImageId is int productImageId)
        {
            var row = await db.ProductImages.AsNoTracking()
                .Where(p => p.ProductImagesId == productImageId)
                .Select(p => new { p.ImagePath, p.ImageProduct })
                .FirstOrDefaultAsync();
            if (row == null)
                return (false, "صورة الكتالوج المقترحة لم تعد موجودة.");
            if (row.ImageProduct is { Length: > 0 })
            {
                content = row.ImageProduct;
                mime = DetectMime(content) ?? "image/jpeg";
                fileName = $"catalog-product-{def.ProductId}{ExtensionForMime(mime)}";
            }
            else if (!string.IsNullOrWhiteSpace(row.ImagePath))
            {
                sourcePath = NormalizeStoredPath(row.ImagePath);
                fileName = SafeFileName(Path.GetFileName(sourcePath));
                content = await TryCopyCatalogFileAsync(sourcePath);
                if (content == null)
                    return (false, "صورة الكتالوج غير متاحة. ارفع صورة خاصة بهذا الأمر بدلًا منها.");
                mime = DetectMime(content) ?? MimeFromExtension(sourcePath);
            }
            else
            {
                return (false, "صورة الكتالوج المقترحة بلا ملف.");
            }
        }
        else
        {
            sourcePath = proposal.StoredPath;
            if (string.IsNullOrWhiteSpace(sourcePath))
                return (false, "صورة الكتالوج المقترحة بلا ملف.");
            fileName = SafeFileName(Path.GetFileName(sourcePath));
            // صورة مكون منسوخة من مركز المراجعة محتواها في قاعدة البيانات
            // لا ملفًا في wwwroot؛ تُنسخ من صفها مباشرة.
            if (sourcePath.StartsWith("api/component-images/", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(Path.GetFileName(sourcePath), out var componentImageId)
                && await ColumnExistsAsync(db, "ComponentImages", "ImageContent"))
            {
                content = await ScalarAsync<byte[]>(db,
                    "SELECT ImageContent FROM dbo.ComponentImages WHERE ComponentImageId = @id",
                    ("@id", componentImageId));
                if (content is { Length: > 0 })
                    mime = DetectMime(content) ?? "image/jpeg";
            }
            content ??= await TryCopyCatalogFileAsync(sourcePath);
            if (content == null)
                return (false, "صورة الكتالوج غير متاحة. ارفع صورة خاصة بهذا الأمر بدلًا منها.");
            mime = DetectMime(content) ?? MimeFromExtension(sourcePath);
        }

        await ReplaceSlotAsync(db, ctx, def, StatusReady,
            def.ComponentId.HasValue ? SourceCatalogComponent : SourceCatalogProduct,
            sourceRefId: proposal.SourceRefId, sourcePath: sourcePath,
            fileName: fileName, mimeType: mime, content: content,
            note: proposal.Label, actor: gate.Actor!.Username, action: "Adopt");
        return (true, $"تم استخدام صورة الكتالوج لهذا الأمر ({KindText(NormalizeKind(kind))}) دون تغيير الكتالوج.");
    }

    public async Task<(bool Ok, string Message)> AdoptAllProposalsAsync(int invoiceId, int? detailId, ClaimsPrincipal user)
    {
        var detail = await GetDetailAsync(invoiceId, user);
        if (!detail.Ready)
            return (false, detail.Message);
        var slots = detail.Products
            .Where(p => !detailId.HasValue || p.DetailId == detailId.Value)
            .SelectMany(p => p.AllSlots)
            .Where(s => IsProductKind(s.ImageKind) && s.CanAdopt && !string.IsNullOrWhiteSpace(s.ProposalUrl)
                        && !(s.ImageId is int id && id > 0))
            .ToList();
        if (slots.Count == 0)
            return (false, "لا توجد صور كتالوج قابلة للاستخدام في هذا النطاق.");
        var adopted = 0;
        var failed = new List<string>();
        foreach (var slot in slots)
        {
            var (ok, message) = await AdoptProposalAsync(invoiceId, slot.DetailId, slot.ComponentId, slot.ImageKind, user);
            if (ok) adopted++;
            else failed.Add($"{slot.ComponentName} — {slot.KindText}: {message}");
        }
        return failed.Count == 0
            ? (true, $"تم استخدام {adopted} صورة من الكتالوج لهذا الأمر دون تغيير الكتالوج.")
            : (adopted > 0, $"تم استخدام {adopted} من {slots.Count}. تعذر: {string.Join("؛ ", failed.Take(3))}");
    }


    /// <summary>بعد حفظ تبويب المكونات المدمج: صور المكونات الأصلية تصبح
    /// صور هذا الأمر تلقائيًا حتى تتحدث أعداد الناقص والورقة والاعتماد،
    /// دون خطوة «استخدام صورة الكتالوج» يدوية لكل خانة.</summary>
    public async Task SyncEmbeddedComponentsAsync(int invoiceId, int productId, ClaimsPrincipal user)
    {
        try
        {
            var detail = await GetDetailAsync(invoiceId, user);
            if (!detail.Ready) return;
            var slots = detail.Products.Where(p => p.ProductId == productId)
                .SelectMany(p => p.AllSlots)
                .Where(s => s.ComponentId.HasValue && s.CanAdopt
                    && !string.IsNullOrWhiteSpace(s.ProposalUrl)
                    && !(s.ImageId is int id && id > 0
                         && s.Status is StatusReady or StatusApproved
                         && s.Source is SourceCatalogComponent))
                .ToList();
            foreach (var slot in slots)
                await AdoptProposalAsync(invoiceId, slot.DetailId, slot.ComponentId, slot.ImageKind, user);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Embedded components sync to order failed invoice={Invoice} product={Product}", invoiceId, productId);
        }
    }

    // ------------------------------------------------- catalog sync

    /// <summary>
    /// قرار المالك 2027-01-02: الصورة المرفوعة من مركز المراجعة تظهر
    /// أيضًا في شاشة المنتجات والمكونات. صورة القطعة تُنسخ محتوًى إلى
    /// صور المكون بنوعها، وصورة المنتج (3D) إلى معرض صور المنتج دون
    /// أن تصبح الرئيسية. النسخ مكرر المحتوى لا يتكرر، وفشل المزامنة
    /// لا يُسقط حفظ صورة الأمر نفسه بل يُسجَّل.
    /// </summary>
    private async Task<bool> SyncUploadedToCatalogAsync(
        db24804Context db, SlotDef def, byte[] content, string mime, string username)
    {
        try
        {
            if (def.ComponentId is int componentId)
                return await SyncComponentImageToCatalogAsync(db, componentId, def.Kind, content, mime);
            return await SyncProductImageToCatalogAsync(db, def.ProductId, content, username);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JobOrder image catalog sync failed kind={Kind} product={Product} component={Component}",
                def.Kind, def.ProductId, def.ComponentId);
            await _audit.LogAsync("JobOrderImages", "JobOrderImageCatalogSyncFailed",
                def.ProductId.ToString(), null,
                new { def.Kind, def.ComponentId, ErrorType = ex.GetType().Name }, username);
            return false;
        }
    }

    private async Task<bool> SyncComponentImageToCatalogAsync(
        db24804Context db, int componentId, string kind, byte[] content, string mime)
    {
        if (!await TableExistsAsync(db, "ComponentImages"))
            return false;
        if (!await ColumnExistsAsync(db, "ComponentImages", "ImageContent"))
            await ExecAsync(db, "ALTER TABLE dbo.ComponentImages ADD ImageContent VARBINARY(MAX) NULL");
        if (!await ColumnExistsAsync(db, "ComponentImages", "MimeType"))
            await ExecAsync(db, "ALTER TABLE dbo.ComponentImages ADD MimeType NVARCHAR(100) NULL");
        var exists = await ScalarAsync<int>(db, @"
SELECT COUNT(1) FROM dbo.ComponentImages
WHERE ComponentId = @component AND ImageKind = @kind
  AND ImageContent IS NOT NULL
  AND DATALENGTH(ImageContent) = DATALENGTH(@content)
  AND HASHBYTES('SHA2_256', ImageContent) = HASHBYTES('SHA2_256', @content)",
            ("@component", componentId), ("@kind", kind), ("@content", content));
        if (exists > 0)
            return true;
        var hasCreatedAt = await ColumnExistsAsync(db, "ComponentImages", "CreatedAt");
        var newId = await ScalarAsync<int>(db, @"
INSERT INTO dbo.ComponentImages (ComponentId, ImagePath, ImageKind, ImageContent, MimeType"
            + (hasCreatedAt ? ", CreatedAt" : "") + @")
OUTPUT INSERTED.ComponentImageId
VALUES (@component, N'', @kind, @content, @mime"
            + (hasCreatedAt ? ", GETDATE()" : "") + ")",
            ("@component", componentId), ("@kind", kind),
            ("@content", content), ("@mime", mime));
        await ExecAsync(db,
            "UPDATE dbo.ComponentImages SET ImagePath = @path WHERE ComponentImageId = @id",
            ("@path", $"/api/component-images/{newId}"), ("@id", newId));
        return true;
    }

    private async Task<bool> SyncProductImageToCatalogAsync(
        db24804Context db, int productId, byte[] content, string username)
    {
        try
        {
            var exists = await ScalarAsync<int>(db, @"
SELECT COUNT(1) FROM dbo.ProductImages
WHERE ProductID = @product AND ImageProduct IS NOT NULL
  AND DATALENGTH(ImageProduct) = DATALENGTH(@content)
  AND HASHBYTES('SHA2_256', ImageProduct) = HASHBYTES('SHA2_256', @content)",
                ("@product", productId), ("@content", content));
            if (exists > 0)
                return true;
            await ExecAsync(db, @"
INSERT INTO dbo.ProductImages (ProductID, ImagePath, ImageProduct, ImageNote, CreatedAt, IsPrimary)
VALUES (@product, N'', @content, N'من مركز مراجعة أوامر التشغيل', GETDATE(), 0)",
                ("@product", productId), ("@content", content));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JobOrder product image catalog sync failed product={Product}", productId);
            await _audit.LogAsync("JobOrderImages", "JobOrderImageCatalogSyncFailed",
                productId.ToString(), null,
                new { Kind = Gallery, ErrorType = ex.GetType().Name }, username);
            return false;
        }
    }

    /// <summary>محتوى صورة مكون منسوخة من مركز المراجعة، لمستخدم داخلي فقط.</summary>
    public async Task<(byte[] Content, string MimeType)?> GetComponentImageAsync(int imageId, ClaimsPrincipal user)
    {
        if (imageId <= 0 || !AppAuthorization.IsInternalUser(user))
            return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableExistsAsync(db, "ComponentImages")
            || !await ColumnExistsAsync(db, "ComponentImages", "ImageContent"))
            return null;
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = Command(db, conn);
            cmd.CommandText = @"
SELECT ImageContent, MimeType FROM dbo.ComponentImages
WHERE ComponentImageId = @id AND ImageContent IS NOT NULL";
            Add(cmd, "@id", imageId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return ((byte[], string)?)null;
            var bytes = (byte[])reader.GetValue(0);
            var mime = reader.IsDBNull(1) ? DetectMime(bytes) ?? "image/jpeg" : reader.GetString(1);
            return (bytes, mime);
        });
    }

    // ------------------------------------------------------------ gallery

    /// <summary>بوابة صور المعرض: بند من الفاتورة، تصميم/تنفيذ مسند أو إدارة، لا تجميد.</summary>
    private async Task<(string? Error, Actor? Actor, OrderContext? Context, DetailRow? Detail)>
        GalleryGateAsync(db24804Context db, int invoiceId, int detailId, ClaimsPrincipal user)
    {
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal)
            return ("الدخول للمستخدمين الداخليين فقط.", null, null, null);
        if (!await ImagesTableReadyAsync(db))
            return ("مركز مراجعة أوامر التشغيل غير متاح حاليًا. تواصل مع مدير النظام.", null, null, null);
        if (!await EnsureImageConstraintsAsync(db))
            return ("صور المعرض غير متاحة حاليًا. تواصل مع مدير النظام.", null, null, null);
        var invoice = await LoadInvoiceAsync(db, invoiceId);
        if (invoice == null)
            return ("الفاتورة غير موجودة أو ليست فاتورة بيع قائمة.", null, null, null);
        var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
        if (ctx.Closed)
            return ("العميل وافق والصور مجمّدة. التعديل يبدأ بعد طلب تعديل من العميل.", null, null, null);
        if (!AccessFor(actor, ctx).CanEditDesignKinds)
            return ("صور المعرض لمهندس التصميم أو التنفيذ المسند أو الإدارة.", null, null, null);
        var detail = ctx.Details.FirstOrDefault(d => d.DetailId == detailId);
        if (detail == null)
            return ("البند ليس من بنود هذه الفاتورة.", null, null, null);
        return (null, actor, ctx, detail);
    }

    public async Task<(bool Ok, string Message)> UploadGalleryAsync(
        int invoiceId, int detailId, string fileName, string mimeType, byte[] content, ClaimsPrincipal user)
    {
        if (content == null || content.Length == 0)
            return (false, "اختر ملف الصورة أولًا.");
        if (content.Length > MaxUploadBytes)
            return (false, "حجم الملف أكبر من 20 ميجابايت.");
        var mime = NormalizeMime(mimeType, fileName);
        if (mime == null)
            return (false, "نوع الملف غير مسموح. الصور وملفات PDF فقط.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await GalleryGateAsync(db, invoiceId, detailId, user);
        if (gate.Error != null)
            return (false, gate.Error);
        try
        {
            await InsertGalleryAsync(db, gate.Context!, gate.Detail!, SourceUpload,
                sourceRefId: null, sourcePath: null, fileName: SafeFileName(fileName),
                mimeType: mime, content: content, note: null, actor: gate.Actor!.Username, action: "Upload");
        }
        catch (Exception ex)
        {
            return (false, await ImageSaveFailureAsync(ex, "UploadGallery", Gallery,
                invoiceId, detailId, null, gate.Actor!.Username));
        }
        var synced = await SyncProductImageToCatalogAsync(db, gate.Detail!.ProductId, content, gate.Actor!.Username);
        return (true, "تمت إضافة الصورة إلى معرض هذا الأمر"
            + (synced ? "، وتظهر الآن في صور المنتج." : "."));
    }

    /// <summary>استخدام صورة معرض من كتالوج المنتج لهذا الأمر، نسخًا في قاعدة البيانات.</summary>
    public async Task<(bool Ok, string Message)> AdoptGalleryAsync(
        int invoiceId, int detailId, int productImageId, ClaimsPrincipal user)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await GalleryGateAsync(db, invoiceId, detailId, user);
        if (gate.Error != null)
            return (false, gate.Error);
        var detail = gate.Detail!;
        var row = await db.ProductImages.AsNoTracking()
            .Where(p => p.ProductImagesId == productImageId && p.ProductId == detail.ProductId)
            .Select(p => new { p.ImagePath, p.ImageProduct })
            .FirstOrDefaultAsync();
        if (row == null)
            return (false, "صورة الكتالوج ليست من صور هذا المنتج.");
        if (gate.Context!.GalleryImages.Any(g => g.DetailId == detailId && g.SourceRefId == productImageId))
            return (false, "هذه الصورة مستخدمة بالفعل في معرض هذا الأمر.");

        byte[]? content = null;
        string? sourcePath = null;
        string fileName;
        string? mime;
        if (row.ImageProduct is { Length: > 0 })
        {
            content = row.ImageProduct;
            mime = DetectMime(content) ?? "image/jpeg";
            fileName = $"catalog-product-{detail.ProductId}{ExtensionForMime(mime)}";
        }
        else if (!string.IsNullOrWhiteSpace(row.ImagePath))
        {
            sourcePath = NormalizeStoredPath(row.ImagePath);
            fileName = SafeFileName(Path.GetFileName(sourcePath));
            content = await TryCopyCatalogFileAsync(sourcePath);
            if (content == null)
                return (false, "صورة الكتالوج غير متاحة. ارفع صورة خاصة بالعميل بدلًا منها.");
            mime = DetectMime(content) ?? MimeFromExtension(sourcePath);
        }
        else
        {
            return (false, "صورة الكتالوج بلا ملف.");
        }
        await InsertGalleryAsync(db, gate.Context!, detail, SourceCatalogProduct,
            sourceRefId: productImageId, sourcePath: sourcePath, fileName: fileName,
            mimeType: mime, content: content, note: "صورة معرض من كتالوج المنتج",
            actor: gate.Actor!.Username, action: "Adopt");
        return (true, "تم استخدام صورة الكتالوج في معرض هذا الأمر دون تغيير الكتالوج.");
    }


    /// <summary>استخدام أي صورة من معرض كتالوج المنتج صورةَ 3D مطلوبة لهذا الأمر.</summary>
    public async Task<(bool Ok, string Message)> AdoptCatalogGalleryAsModel3DAsync(
        int invoiceId, int detailId, int productImageId, ClaimsPrincipal user)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await MutationGateAsync(db, invoiceId, detailId, null, Model3D, user, managerOnly: false);
        if (gate.Error != null)
            return (false, gate.Error);
        var detail = gate.Context!.Details.First(d => d.DetailId == detailId);
        var row = await db.ProductImages.AsNoTracking()
            .Where(p => p.ProductImagesId == productImageId && p.ProductId == detail.ProductId)
            .Select(p => new { p.ImagePath, p.ImageProduct, p.IsPrimary })
            .FirstOrDefaultAsync();
        if (row == null)
            return (false, "صورة الكتالوج ليست من صور هذا المنتج.");
        byte[]? content = null;
        string? sourcePath = null;
        string fileName;
        string? mime;
        if (row.ImageProduct is { Length: > 0 })
        {
            content = row.ImageProduct;
            mime = DetectMime(content) ?? "image/jpeg";
            fileName = $"catalog-product-{detail.ProductId}{ExtensionForMime(mime)}";
        }
        else if (!string.IsNullOrWhiteSpace(row.ImagePath))
        {
            sourcePath = NormalizeStoredPath(row.ImagePath);
            fileName = SafeFileName(Path.GetFileName(sourcePath));
            content = await TryCopyCatalogFileAsync(sourcePath);
            if (content == null)
                return (false, "صورة الكتالوج غير متاحة. ارفع صورة 3D خاصة بالعميل بدلًا منها.");
            mime = DetectMime(content) ?? MimeFromExtension(sourcePath);
        }
        else
        {
            return (false, "صورة الكتالوج بلا ملف.");
        }
        await ReplaceSlotAsync(db, gate.Context!, gate.Def!, StatusReady, SourceCatalogProduct,
            sourceRefId: productImageId, sourcePath: sourcePath, fileName: fileName,
            mimeType: mime, content: content,
            note: row.IsPrimary ? "صورة 3D من الصورة الرئيسية للمنتج في الكتالوج" : "صورة 3D من معرض المنتج في الكتالوج",
            actor: gate.Actor!.Username, action: "Adopt");
        return (true, "تم استخدام صورة الكتالوج صورةَ 3D لهذا الأمر دون تغيير الكتالوج.");
    }

    public async Task<(bool Ok, string Message)> RemoveGalleryAsync(int imageId, ClaimsPrincipal user)
    {
        if (imageId <= 0)
            return (false, "الصورة غير محددة.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal || !await ImagesTableReadyAsync(db))
            return (false, "الدخول للمستخدمين الداخليين فقط.");
        var row = await ReadImageRowAsync(db, imageId);
        if (row == null || row.NormalizedKind != Gallery || row.Status == StatusSuperseded)
            return (false, "صورة المعرض غير موجودة.");
        var invoice = await LoadInvoiceAsync(db, row.TransactionId);
        if (invoice == null)
            return (false, "فاتورة الصورة غير موجودة.");
        var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
        if (ctx.Closed)
            return (false, "العميل وافق والصور مجمّدة.");
        if (!AccessFor(actor, ctx).CanEditDesignKinds)
            return (false, "صور المعرض لمهندس التصميم أو التنفيذ المسند أو الإدارة.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @superseded, SupersededAt = GETDATE()
WHERE JobOrderImageId = @id AND Status <> @superseded",
            ("@superseded", StatusSuperseded), ("@id", imageId));
        await InsertEventAsync(db, imageId, ctx, row.DetailId, null, Gallery,
            "Remove", row.Status, StatusSuperseded, null, actor.Username);
        await tx.CommitAsync();
        return (true, "حُذفت صورة المعرض من هذا الأمر.");
    }

    private static async Task InsertGalleryAsync(
        db24804Context db, OrderContext ctx, DetailRow detail, string source,
        int? sourceRefId, string? sourcePath, string? fileName, string? mimeType,
        byte[]? content, string? note, string actor, string action)
    {
        try
        {
            await InsertGalleryOnceAsync(db, ctx, detail, source, sourceRefId, sourcePath,
                fileName, mimeType, content, note, actor, action);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await InsertGalleryOnceAsync(db, ctx, detail, source, sourceRefId, sourcePath,
                fileName, mimeType, content, note, actor, action);
        }
    }

    private static async Task InsertGalleryOnceAsync(
        db24804Context db, OrderContext ctx, DetailRow detail, string source,
        int? sourceRefId, string? sourcePath, string? fileName, string? mimeType,
        byte[]? content, string? note, string actor, string action)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var version = await ScalarAsync<int>(db, @"
SELECT ISNULL(MAX(VersionNo), 0) + 1 FROM dbo.JobOrderImages
WHERE TransactionId = @invoice AND DetailId = @detail AND ComponentId IS NULL
  AND ImageKind IN (N'Gallery', N'Reference')",
            ("@invoice", ctx.Invoice.InvoiceId), ("@detail", detail.DetailId));
        var newId = await ScalarAsync<int>(db, @"
INSERT INTO dbo.JobOrderImages
    (PartyId, TransactionId, DetailId, ProductId, ComponentId, ImageKind, Status, VersionNo,
     Source, SourceRefId, SourcePath, FileName, MimeType, ImageContent, Note,
     UploadedBy, ApprovedBy, ApprovedAt)
OUTPUT INSERTED.JobOrderImageId
VALUES
    (@party, @invoice, @detail, @product, NULL, @kind, @status, @version,
     @source, @sourceRef, @sourcePath, @fileName, @mime, @content, @note,
     @by, NULL, NULL)",
            ("@party", ctx.Invoice.PartyId), ("@invoice", ctx.Invoice.InvoiceId),
            ("@detail", detail.DetailId), ("@product", detail.ProductId),
            ("@kind", Gallery), ("@status", StatusReady), ("@version", version),
            ("@source", source), ("@sourceRef", (object?)sourceRefId ?? DBNull.Value),
            ("@sourcePath", (object?)sourcePath ?? DBNull.Value),
            ("@fileName", (object?)fileName ?? DBNull.Value),
            ("@mime", (object?)mimeType ?? DBNull.Value),
            ("@content", (object?)content ?? DBNull.Value),
            ("@note", (object?)note ?? DBNull.Value), ("@by", actor));
        await InsertEventAsync(db, newId, ctx, detail.DetailId, null, Gallery,
            action, null, StatusReady, note, actor);
        await tx.CommitAsync();
    }

    /// <summary>نسخ ملف صورة كتالوج من wwwroot إلى محتوى قاعدة البيانات؛ null إن غاب الملف.</summary>
    private async Task<byte[]?> TryCopyCatalogFileAsync(string storedPath)
    {
        var fullPath = ResolveWebRootPath(storedPath);
        if (fullPath == null || !File.Exists(fullPath))
            return null;
        var bytes = await File.ReadAllBytesAsync(fullPath);
        return bytes.Length > 0 && bytes.Length <= MaxUploadBytes ? bytes : null;
    }

    public async Task<(bool Ok, string Message)> MarkNotApplicableAsync(
        int invoiceId, int detailId, int? componentId, string kind, string reason, ClaimsPrincipal user)
    {
        var text = (reason ?? "").Trim();
        if (string.IsNullOrWhiteSpace(text))
            return (false, "اكتب سبب عدم الانطباق.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await MutationGateAsync(db, invoiceId, detailId, componentId, kind, user, managerOnly: false);
        if (gate.Error != null)
            return (false, gate.Error);
        await ReplaceSlotAsync(db, gate.Context!, gate.Def!, StatusNotApplicable, SourceNotApplicable,
            sourceRefId: null, sourcePath: null, fileName: null, mimeType: null,
            content: null, note: Truncate(text, 1000), actor: gate.Actor!.Username, action: "NotApplicable");
        return (true, $"سُجّل أنه لا توجد صورة ({KindText(NormalizeKind(kind))}) بالسبب المكتوب.");
    }

    public async Task<(bool Ok, string Message)> ApproveExceptionAsync(
        int invoiceId, int detailId, int? componentId, string kind, string reason, ClaimsPrincipal user)
    {
        var text = (reason ?? "").Trim();
        if (string.IsNullOrWhiteSpace(text))
            return (false, "اكتب سبب الاستثناء.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var gate = await MutationGateAsync(db, invoiceId, detailId, componentId, kind, user, managerOnly: true);
        if (gate.Error != null)
            return (false, gate.Error);
        await ReplaceSlotAsync(db, gate.Context!, gate.Def!, StatusExceptionApproved, SourceException,
            sourceRefId: null, sourcePath: null, fileName: null, mimeType: null,
            content: null, note: Truncate(text, 1000), actor: gate.Actor!.Username, action: "Exception",
            approvedBy: gate.Actor.Username);
        return (true, $"اعتُمد إعفاء المدير ({KindText(NormalizeKind(kind))}) بالسبب المكتوب.");
    }

    public async Task<(bool Ok, string Message)> ApproveSlotAsync(int imageId, ClaimsPrincipal user)
    {
        if (imageId <= 0)
            return (false, "الصورة غير محددة.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal || !actor.IsManager)
            return (false, "اعتماد الصورة لمدير المصنع أو مدير الإنتاج أو الأدمن.");
        if (!await ImagesTableReadyAsync(db))
            return (false, "صور الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");
        var row = await ReadImageRowAsync(db, imageId);
        if (row == null)
            return (false, "الصورة غير موجودة.");
        if (row.Status == StatusSuperseded)
            return (false, "هذه نسخة قديمة حلّت محلها نسخة أحدث.");
        if (row.Status == StatusApproved)
            return (true, "الصورة معتمدة بالفعل.");
        if (row.Status != StatusReady)
            return (false, "لا اعتماد إلا لصورة جاهزة.");
        var invoice = await LoadInvoiceAsync(db, row.TransactionId);
        if (invoice == null)
            return (false, "فاتورة الصورة غير موجودة.");
        var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
        if (ctx.Closed)
            return (false, "العميل وافق والصور مجمّدة معتمدة.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var changed = await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @approved, ApprovedBy = @by, ApprovedAt = GETDATE()
WHERE JobOrderImageId = @id AND Status = @ready",
            ("@approved", StatusApproved), ("@by", actor.Username),
            ("@id", imageId), ("@ready", StatusReady));
        if (changed != 1)
        {
            await tx.RollbackAsync();
            return (false, "تغيّرت حالة الصورة. حدّث الشاشة وحاول مرة أخرى.");
        }
        await InsertEventAsync(db, imageId, ctx, row.DetailId, row.ComponentId, row.Kind,
            "Approve", StatusReady, StatusApproved, null, actor.Username);
        await tx.CommitAsync();
        return (true, "اعتُمدت الصورة.");
    }

    // ---------------------------------------------------------------- image

    public async Task<(byte[] Content, string MimeType, string FileName)?> GetImageAsync(int imageId, ClaimsPrincipal user)
    {
        if (imageId <= 0)
            return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal || !await ImagesTableReadyAsync(db))
            return null;
        var row = await ReadImageRowAsync(db, imageId, withContent: true);
        if (row == null)
            return null;
        var invoice = await LoadInvoiceAsync(db, row.TransactionId);
        if (invoice == null)
        {
            // ليست فاتورة بيع: صورة طلب فرع داخلي تُفتح برؤية الجوب أوردر
            // الداخلي نفسه (مصنع/إدارة/محاسب/مقعدان/فرع طالب).
            if (!await InternalBranchOrderService.CanViewInternalAsync(db, user, row.TransactionId))
                return null;
        }
        else
        {
            var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
            if (!AccessFor(actor, ctx).CanView)
                return null;
        }

        var fileName = SafeFileName(row.FileName ?? $"job-order-image-{imageId}");
        if (row.Content is { Length: > 0 })
            return (row.Content, row.MimeType ?? DetectMime(row.Content) ?? "application/octet-stream", fileName);
        var fullPath = ResolveWebRootPath(row.SourcePath);
        if (fullPath == null || !File.Exists(fullPath))
            return null;
        var bytes = await File.ReadAllBytesAsync(fullPath);
        return (bytes, row.MimeType ?? MimeFromExtension(fullPath) ?? DetectMime(bytes) ?? "application/octet-stream", fileName);
    }

    // ------------------------------------------------------------ gate (static)

    /// <summary>
    /// بوابة اكتمال الصور المطلوبة لفاتورة بعينها: صورة رئيسية لكل منتج
    /// (ويكفيها صف Main الوسيط) ورسم 2D وتصميم مصنع لكل قطعة أو
    /// للمنتج بالكامل إن لا مكونات؛ المعرض والصورة النهائية اختياريان.
    /// تتحقق الخانة بصورة جاهزة أو معتمدة أو «غير منطبق» بسبب
    /// أو استثناء معتمد من مدير. تُستدعى خادميًا عند إنهاء المراجعة
    /// وعند اعتماد أمر التنفيذ، فلا يكفي إخفاء زر في الشاشة.
    /// </summary>
    public static async Task<(bool Ok, string Message)> ValidateImagesAsync(db24804Context db, int partyId, int invoiceId)
    {
        if (partyId <= 0 || invoiceId <= 0)
            return (false, "لا يمكن الإنهاء. الفاتورة أو العميل غير محدد.");
        if (!await ImagesTableReadyAsync(db))
            return (false, "لا يمكن الإنهاء. صور الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");
        var invoice = await LoadInvoiceAsync(db, invoiceId);
        if (invoice == null || invoice.PartyId != partyId)
            return (false, "لا يمكن الإنهاء. الفاتورة ليست فاتورة بيع قائمة لهذا العميل.");
        var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
        var missing = MissingRequired(ctx);
        if (missing.Count == 0)
            return (true, "");
        var shown = string.Join("، ", missing.Take(6).Select(m =>
            (m.ComponentId.HasValue
                ? $"{KindText(m.Kind)} قطعة «{m.ComponentName}» في «{m.ProductName}»"
                : $"{KindText(m.Kind)} لمنتج «{m.ProductName}»")
            + (m.Kind == Model3D
                ? $" (المسؤول: مهندس التصميم{(ctx.DesignName.Length > 0 ? $" — {ctx.DesignName}" : " — غير مسند")})"
                : $" (المسؤول: مهندس التنفيذ{(ctx.ExecutionName.Length > 0 ? $" — {ctx.ExecutionName}" : " — غير مسند")})")));
        var more = missing.Count > 6 ? $" وغيرها ({missing.Count - 6})" : "";
        return (false, $"لا يمكن الإنهاء. صور مطلوبة ناقصة ({missing.Count}): {shown}{more}. أكملها من زر «المكونات والمتغيرات والصور» داخل الجوب أوردر، وصورة 3D من مركز المراجعة، أو إعفاءً من مدير.");
    }

    /// <summary>تجميد/فك تجميد صور فاتورة عند موافقة العميل أو طلب تعديله؛ لا شيء إن لم يوجد الجدول بعد.</summary>
    internal static async Task SetFrozenAsync(db24804Context db, int partyId, int invoiceId, bool frozen, string actor)
    {
        if (!await ImagesTableReadyAsync(db))
            return;
        var from = frozen ? StatusReady : StatusApproved;
        var to = frozen ? StatusApproved : StatusReady;
        var action = frozen ? "Freeze" : "Unfreeze";
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderImageEvents
    (JobOrderImageId, PartyId, TransactionId, DetailId, ComponentId, ImageKind, Action, FromStatus, ToStatus, CreatedBy)
SELECT JobOrderImageId, PartyId, TransactionId, DetailId, ComponentId, ImageKind, @action, @from, @to, @by
FROM dbo.JobOrderImages
WHERE TransactionId = @invoice AND Status = @from",
            ("@action", action), ("@from", from), ("@to", to),
            ("@by", string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim()),
            ("@invoice", invoiceId));
        if (frozen)
        {
            await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @to, ApprovedBy = COALESCE(ApprovedBy, @by), ApprovedAt = COALESCE(ApprovedAt, GETDATE())
WHERE TransactionId = @invoice AND Status = @from",
                ("@to", to), ("@by", string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim()),
                ("@invoice", invoiceId), ("@from", from));
        }
        else
        {
            await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @to
WHERE TransactionId = @invoice AND Status = @from",
                ("@to", to), ("@invoice", invoiceId), ("@from", from));
        }
    }

    // ------------------------------------------------------------- actor/access

    private sealed class Actor
    {
        public bool IsInternal { get; init; }
        public string Username { get; init; } = "";
        public int? EmployeeId { get; init; }
        public string Role { get; init; } = "";
        public bool IsAdmin { get; init; }
        public bool IsManager { get; init; }
        public bool IsExecutionRole { get; init; }
        public bool IsDesignRole { get; init; }
        public bool HasView { get; init; }
        public bool HasEdit { get; init; }
        public string Label { get; init; } = "";
    }

    private sealed class Access
    {
        public bool IsExecution { get; init; }
        public bool IsDesign { get; init; }
        public bool CanView { get; init; }
        public bool CanEditExecutionKinds { get; init; }
        public bool CanEditDesignKinds { get; init; }
    }

    private static async Task<Actor> ActorAsync(db24804Context db, ClaimsPrincipal? user)
    {
        var username = user?.Identity?.Name?.Trim() ?? "";
        var isInternal = AppAuthorization.IsInternalUser(user) && username.Length > 0;
        string? role = null;
        int? employeeId = null;
        var fullName = "";
        if (isInternal)
        {
            var row = await db.Users.AsNoTracking()
                .Where(u => u.Username == username && u.IsActive != false)
                .Select(u => new { u.Role, u.EmployeeId, u.FullName })
                .FirstOrDefaultAsync();
            if (row == null)
                isInternal = false;
            else
            {
                role = row.Role;
                employeeId = row.EmployeeId;
                fullName = row.FullName ?? "";
            }
        }
        var normalized = (role ?? "").Replace(" ", "").Replace("_", "").Replace("-", "");
        bool Is(string wanted) => normalized.Equals(wanted.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
        var isAdmin = Is(SystemRoles.Admin);
        var isManager = isAdmin || Is(SystemRoles.FactoryManager) || Is(SystemRoles.ProductionManager);
        var roleLabel = isAdmin ? "أدمن"
            : Is(SystemRoles.FactoryManager) ? "مدير المصنع"
            : Is(SystemRoles.ProductionManager) ? "مدير الإنتاج"
            : Is(SystemRoles.ExecutionEngineer) ? "مهندس تنفيذ"
            : Is(SystemRoles.DesignEngineer) ? "مهندس تصميم"
            : "عرض فقط";
        return new Actor
        {
            IsInternal = isInternal,
            Username = username,
            EmployeeId = employeeId,
            Role = role ?? "",
            IsAdmin = isAdmin,
            IsManager = isManager,
            IsExecutionRole = Is(SystemRoles.ExecutionEngineer)
                || normalized.Equals("مهندستنفيذ", StringComparison.Ordinal)
                || normalized.Equals("مهندسالتنفيذ", StringComparison.Ordinal),
            IsDesignRole = Is(SystemRoles.DesignEngineer)
                || normalized.Equals("مهندستصميم", StringComparison.Ordinal),
            HasView = ScreenPermissions.Has(user, ScreenPermissions.EngineerTasksView)
                || ScreenPermissions.Has(user, ScreenPermissions.EngineerTasksEdit),
            HasEdit = ScreenPermissions.Has(user, ScreenPermissions.EngineerTasksEdit),
            Label = fullName.Length > 0 ? $"{roleLabel} — {fullName}" : roleLabel
        };
    }

    private static Access AccessFor(Actor actor, OrderContext ctx)
    {
        // الإسناد الصريح حكم الرؤية والتعديل؛ دور الحساب لا يحجب
        // صاحب المقعد المسند ولا يفتح لغيره.
        var isExecution = actor.EmployeeId.HasValue
            && actor.EmployeeId == ctx.ExecutionEmployeeId;
        var isDesign = actor.EmployeeId.HasValue
            && actor.EmployeeId == ctx.DesignEmployeeId;
        return new Access
        {
            IsExecution = isExecution,
            IsDesign = isDesign,
            CanView = actor.IsManager || actor.HasView || isExecution || isDesign,
            // التعديل بالإسناد أو الإدارة فقط: صلاحية :Edit وحدها لا تتجاوز
            // الإسناد، والمبيعات لا تعدّل ولو حملت صلاحية العرض.
            CanEditExecutionKinds = actor.IsManager || isExecution,
            CanEditDesignKinds = actor.IsManager || isDesign
        };
    }

    // ------------------------------------------------------------- loading

    private sealed class InvoiceRow
    {
        public int InvoiceId { get; init; }
        public int PartyId { get; init; }
        public string PartyName { get; init; } = "";
        public string InvoiceNumber { get; init; } = "";
        public DateTime? DueDate { get; init; }
    }

    private sealed class DetailRow
    {
        public int DetailId { get; init; }
        public int InvoiceId { get; init; }
        public int ProductId { get; init; }
        public string ProductName { get; init; } = "";
        public decimal Quantity { get; init; }
    }

    private sealed class ComponentRow
    {
        public int ComponentId { get; init; }
        public int ProductId { get; init; }
        public string ComponentName { get; init; } = "";
        public int Quantity { get; init; }
    }

    private sealed class ImageRow
    {
        public int Id { get; init; }
        public int TransactionId { get; init; }
        public int DetailId { get; init; }
        public int? ComponentId { get; init; }
        public string Kind { get; init; } = "";
        public string Status { get; init; } = "";
        public int VersionNo { get; init; }
        public string Source { get; init; } = "";
        public int? SourceRefId { get; init; }
        public string? SourcePath { get; init; }
        public string NormalizedKind => NormalizeKind(Kind);
        public string? FileName { get; init; }
        public string? MimeType { get; init; }
        public string? Note { get; init; }
        public string UploadedBy { get; init; } = "";
        public DateTime? UploadedAt { get; init; }
        public byte[]? Content { get; init; }
    }

    private sealed class OrderContext
    {
        public required InvoiceRow Invoice { get; init; }
        public List<DetailRow> Details { get; set; } = new();
        public Dictionary<int, List<ComponentRow>> ComponentsByProduct { get; set; } = new();
        public Dictionary<string, ImageRow> ActiveImages { get; set; } = new();
        public List<ImageRow> AllActiveImages { get; set; } = new();
        public List<ImageRow> GalleryImages { get; set; } = new();
        public int? DesignEmployeeId { get; set; }
        public int? ExecutionEmployeeId { get; set; }
        public string DesignName { get; set; } = "";
        public string ExecutionName { get; set; } = "";
        public string Phase { get; set; } = JobOrderReviewService.PhaseReviewing;
        public int RoundNo { get; set; } = 1;
        public bool Closed { get; set; }
        public int OpenInquiries { get; set; }
        public int? ExecutionOrderId { get; set; }
        public int? PlanId { get; set; }
        public DateTime? DueDate { get; set; }
    }

    private sealed class SlotDef
    {
        public int DetailId { get; init; }
        public int ProductId { get; init; }
        public string ProductName { get; init; } = "";
        public int? ComponentId { get; init; }
        public string ComponentName { get; init; } = "";
        public decimal Quantity { get; init; }
        public string Kind { get; init; } = "";
        public bool Required { get; init; }
    }

    private static string SlotKey(int detailId, int? componentId, string kind)
        => $"{detailId}|{componentId?.ToString() ?? ""}|{kind}";

    private static async Task<List<InvoiceRow>> ScopedInvoicesAsync(db24804Context db, Actor actor)
    {
        // قائمة عمل جارية لا أرشيف كل فواتير البيع: غير المسلّم، أو حديث
        // التسليم/الإنشاء خلال ستة أشهر حتى يظهر المنتهي القريب للمراجعة.
        var cutoff = DateTime.Today.AddDays(-180);
        var query = from t in db.Transactions.AsNoTracking()
                    join p in db.Parties.AsNoTracking() on t.PartyId equals p.PartyId
                    where t.TransactionType == TransactionTypes.Sale
                          && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                          && (t.IsDelivered != true || t.DueDate >= cutoff || t.TransactionDate >= cutoff)
                          && db.TransactionDetails.Any(d => d.TransactionId == t.TransactionId)
                    select new InvoiceRow
                    {
                        InvoiceId = t.TransactionId,
                        PartyId = t.PartyId,
                        PartyName = p.PartyName,
                        InvoiceNumber = t.ReferenceNumber ?? "",
                        DueDate = t.DueDate
                    };
        if (actor.IsManager || actor.HasView)
            return await query.ToListAsync();

        var partyIds = new HashSet<int>();
        if (actor.EmployeeId is int employeeId && await TableExistsAsync(db, "JobOrderEngineers"))
        {
            partyIds.UnionWith(await SeatPartyIdsAsync(db, "ExecutionEmployeeId", employeeId));
            partyIds.UnionWith(await SeatPartyIdsAsync(db, "DesignEmployeeId", employeeId));
        }
        if (partyIds.Count == 0)
            return new List<InvoiceRow>();
        var ids = partyIds.ToList();
        return await query.Where(i => ids.Contains(i.PartyId)).ToListAsync();
    }

    private static async Task<InvoiceRow?> LoadInvoiceAsync(db24804Context db, int invoiceId)
    {
        if (invoiceId <= 0)
            return null;
        return await (from t in db.Transactions.AsNoTracking()
                      join p in db.Parties.AsNoTracking() on t.PartyId equals p.PartyId
                      where t.TransactionId == invoiceId
                            && t.TransactionType == TransactionTypes.Sale
                            && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                      // لا نشترط بنودًا: مهمة تعيين مهندس التنفيذ قد تصل
                      // قبل ترميز منتجات الفاتورة، وصفحة التفاصيل يجب أن
                      // تفتح للإسناد ولو بلا منتجات بعد. تعديل الصور نفسه
                      // يبقى مشروطًا بوجود البند في بواباته.
                      select new InvoiceRow
                      {
                          InvoiceId = t.TransactionId,
                          PartyId = t.PartyId,
                          PartyName = p.PartyName,
                          InvoiceNumber = t.ReferenceNumber ?? "",
                          DueDate = t.DueDate
                      }).FirstOrDefaultAsync();
    }

    private static async Task<List<OrderContext>> LoadContextsAsync(db24804Context db, List<InvoiceRow> invoices)
    {
        var contexts = invoices.Select(i => new OrderContext { Invoice = i, DueDate = i.DueDate }).ToList();
        if (contexts.Count == 0)
            return contexts;
        var byInvoice = contexts.ToDictionary(c => c.Invoice.InvoiceId);
        var invoiceIds = byInvoice.Keys.ToList();
        var partyIds = contexts.Select(c => c.Invoice.PartyId).Distinct().ToList();

        var details = await db.TransactionDetails.AsNoTracking()
            .Where(d => invoiceIds.Contains(d.TransactionId))
            .OrderBy(d => d.DetailId)
            .Select(d => new DetailRow
            {
                DetailId = d.DetailId,
                InvoiceId = d.TransactionId,
                ProductId = d.ProductId,
                ProductName = d.Product.ProductName,
                Quantity = d.Quantity
            })
            .ToListAsync();
        foreach (var detail in details)
            if (byInvoice.TryGetValue(detail.InvoiceId, out var ctx))
                ctx.Details.Add(detail);

        var productIds = details.Select(d => d.ProductId).Distinct().ToList();
        var components = productIds.Count == 0
            ? new List<ComponentRow>()
            : await db.ProductComponents.AsNoTracking()
                .Where(c => productIds.Contains(c.ProductId))
                .OrderBy(c => c.ComponentId)
                .Select(c => new ComponentRow
                {
                    ComponentId = c.ComponentId,
                    ProductId = c.ProductId,
                    ComponentName = c.ComponentName,
                    Quantity = c.Quantity
                })
                .ToListAsync();
        if (components.Count > 0 && await ColumnExistsAsync(db, "ProductComponents", "ComponentKind"))
        {
            // الخامات ليست قطعًا تُرسم أو تُصوَّر؛ ComponentKind غير مربوط
            // في EF فيُقرأ خامًا لمعرّفات المكونات المحمّلة فقط.
            var materialIds = new HashSet<int>();
            await WithConnectionAsync(db, async conn =>
            {
                await using var cmd = Command(db, conn);
                cmd.CommandText = "SELECT ComponentID FROM dbo.ProductComponents "
                    + "WHERE ComponentKind = @kind AND ComponentID IN ("
                    + string.Join(",", components.Select(c => c.ComponentId).Distinct()) + ")";
                Add(cmd, "@kind", ComponentKinds.Material);
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    materialIds.Add(reader.GetInt32(0));
                return true;
            });
            if (materialIds.Count > 0)
                components = components.Where(c => !materialIds.Contains(c.ComponentId)).ToList();
        }
        var componentsByProduct = components
            .GroupBy(c => c.ProductId)
            .ToDictionary(g => g.Key, g => g.ToList());
        foreach (var ctx in contexts)
            ctx.ComponentsByProduct = componentsByProduct;

        var images = await ReadActiveImagesAsync(db, invoiceIds);
        foreach (var image in images)
        {
            if (!byInvoice.TryGetValue(image.TransactionId, out var ctx))
                continue;
            ctx.AllActiveImages.Add(image);
            if (image.NormalizedKind == Gallery)
            {
                ctx.GalleryImages.Add(image);
                continue;
            }
            // صف Model3D وصف Main الوسيط حيّان معًا لا يحدثان إلا قبل ترحيل
            // الأنواع؛ المعتمد للعرض هو Model3D إن وُجد، وإلا الأحدث.
            var key = SlotKey(image.DetailId, image.ComponentId, image.NormalizedKind);
            if (!ctx.ActiveImages.TryGetValue(key, out var current)
                || (current.Kind != image.NormalizedKind && image.Kind == image.NormalizedKind)
                || (current.Kind == image.Kind && image.Id > current.Id))
                ctx.ActiveImages[key] = image;
        }

        if (await TableExistsAsync(db, "JobOrderEngineers"))
        {
            var seats = await ReadSeatsAsync(db, partyIds);
            var employeeIds = seats.Values
                .SelectMany(s => new[] { s.Design, s.Execution })
                .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            var names = employeeIds.Count == 0
                ? new Dictionary<int, string>()
                : await db.Employees.AsNoTracking()
                    .Where(e => employeeIds.Contains(e.EmployeeId))
                    .GroupBy(e => e.EmployeeId)
                    .Select(g => new { EmployeeId = g.Key, FullName = g.Select(e => e.FullName).FirstOrDefault() })
                    .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName ?? "");
            foreach (var ctx in contexts)
            {
                if (!seats.TryGetValue(ctx.Invoice.PartyId, out var seat))
                    continue;
                ctx.DesignEmployeeId = seat.Design;
                ctx.ExecutionEmployeeId = seat.Execution;
                ctx.DesignName = seat.Design is int d && names.TryGetValue(d, out var dn) ? dn : "";
                ctx.ExecutionName = seat.Execution is int x && names.TryGetValue(x, out var xn) ? xn : "";
            }
        }

        var orders = await db.ExecutionOrders.AsNoTracking()
            .Where(o => invoiceIds.Contains(o.TransactionId))
            .OrderByDescending(o => o.Status == "Approved")
            .ThenByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.ExecutionOrderId)
            .Select(o => new { o.ExecutionOrderId, o.TransactionId, o.Status, o.DueDate })
            .ToListAsync();
        var orderIds = orders.Select(o => o.ExecutionOrderId).Distinct().ToList();
        var plans = orderIds.Count == 0
            ? new Dictionary<int, int>()
            : (await db.ProductionPlans.AsNoTracking()
                .Where(p => orderIds.Contains(p.ExecutionOrderId))
                .OrderByDescending(p => p.PlanId)
                .Select(p => new { p.PlanId, p.ExecutionOrderId })
                .ToListAsync())
                .GroupBy(p => p.ExecutionOrderId)
                .ToDictionary(g => g.Key, g => g.First().PlanId);
        foreach (var group in orders.GroupBy(o => o.TransactionId))
        {
            if (!byInvoice.TryGetValue(group.Key, out var ctx))
                continue;
            var latest = group.First();
            ctx.ExecutionOrderId = latest.ExecutionOrderId;
            ctx.DueDate = latest.DueDate;
            if (plans.TryGetValue(latest.ExecutionOrderId, out var planId))
                ctx.PlanId = planId;
            if (group.Any(o => o.Status == "Approved"))
                ctx.Closed = true;
        }

        if (await TableExistsAsync(db, "JobOrderReviewStates")
            && await ColumnExistsAsync(db, "JobOrderReviewStates", "TransactionId"))
        {
            var states = await ReadReviewStatesAsync(db, invoiceIds);
            foreach (var (invoiceId, state) in states)
                if (byInvoice.TryGetValue(invoiceId, out var ctx))
                {
                    ctx.Phase = state.Phase;
                    ctx.RoundNo = state.RoundNo;
                }
            if (await TableExistsAsync(db, "JobOrderReviews")
                && await ColumnExistsAsync(db, "JobOrderReviews", "TransactionId"))
            {
                var entries = await ReadReviewSignalsAsync(db, invoiceIds);
                foreach (var ctx in contexts)
                {
                    var mine = entries.Where(e => e.InvoiceId == ctx.Invoice.InvoiceId && e.RoundNo == ctx.RoundNo).ToList();
                    ctx.OpenInquiries = mine.Count(e => e.Kind == JobOrderReviewService.KindInquiry);
                    var lastClientKind = mine
                        .Where(e => e.Kind is JobOrderReviewService.KindClientApproved or JobOrderReviewService.KindClientChange)
                        .OrderByDescending(e => e.ReviewId)
                        .Select(e => e.Kind)
                        .FirstOrDefault();
                    if (lastClientKind == JobOrderReviewService.KindClientApproved)
                        ctx.Closed = true;
                }
            }
        }
        return contexts;
    }

    private static List<SlotDef> SlotDefs(OrderContext ctx, DetailRow detail)
    {
        // صورة 3D مطلوبة للمنتج، ولكل قطعة رسم
        // 2D وتصميم مصنع مطلوبان وصورة نهائية اختيارية. المعرض الإضافي
        // ليس خانة واحدة فلا يدخل هنا؛ صوره في GalleryImages.
        var defs = new List<SlotDef>
        {
            new() { DetailId = detail.DetailId, ProductId = detail.ProductId, ProductName = detail.ProductName,
                    ComponentName = detail.ProductName,
                    Quantity = detail.Quantity, Kind = Model3D, Required = true }
        };
        var components = ctx.ComponentsByProduct.GetValueOrDefault(detail.ProductId) ?? new List<ComponentRow>();
        if (components.Count == 0)
        {
            foreach (var (kind, required) in new[] { (Drawing, true), (Manufacturing, true), (Final, false) })
                defs.Add(new SlotDef { DetailId = detail.DetailId, ProductId = detail.ProductId, ProductName = detail.ProductName,
                    ComponentName = detail.ProductName,
                    Quantity = detail.Quantity, Kind = kind, Required = required });
        }
        else
        {
            foreach (var component in components)
            {
                var qty = component.Quantity * detail.Quantity;
                foreach (var (kind, required) in new[] { (Drawing, true), (Manufacturing, true), (Final, false) })
                    defs.Add(new SlotDef { DetailId = detail.DetailId, ProductId = detail.ProductId, ProductName = detail.ProductName,
                        ComponentId = component.ComponentId, ComponentName = component.ComponentName,
                        Quantity = qty, Kind = kind, Required = required });
            }
        }
        return defs;
    }

    private static List<SlotDef> MissingRequired(OrderContext ctx)
    {
        var missing = new List<SlotDef>();
        foreach (var detail in ctx.Details)
            foreach (var def in SlotDefs(ctx, detail).Where(d => d.Required))
            {
                var image = ctx.ActiveImages.GetValueOrDefault(SlotKey(def.DetailId, def.ComponentId, def.Kind));
                if (image == null || image.Status is not (StatusReady or StatusApproved or StatusNotApplicable or StatusExceptionApproved))
                    missing.Add(def);
            }
        return missing;
    }

    private static EngineerTaskOrder ToOrder(OrderContext ctx)
    {
        var requiredTotal = 0;
        var requiredReady = 0;
        var pieceCount = 0;
        var kindTotals = new Dictionary<string, (int Ready, int Total)>();
        foreach (var detail in ctx.Details)
        {
            var components = ctx.ComponentsByProduct.GetValueOrDefault(detail.ProductId);
            pieceCount += components is { Count: > 0 } ? components.Count : 1;
            foreach (var def in SlotDefs(ctx, detail).Where(d => d.Required))
            {
                requiredTotal++;
                var image = ctx.ActiveImages.GetValueOrDefault(SlotKey(def.DetailId, def.ComponentId, def.Kind));
                var ready = image != null && image.Status is StatusReady or StatusApproved or StatusNotApplicable or StatusExceptionApproved;
                if (ready)
                    requiredReady++;
                var current = kindTotals.GetValueOrDefault(def.Kind);
                kindTotals[def.Kind] = (current.Ready + (ready ? 1 : 0), current.Total + 1);
            }
        }
        var finalTotals = (Ready: 0, Total: 0);
        foreach (var detail in ctx.Details)
            foreach (var def in SlotDefs(ctx, detail).Where(d => d.Kind == Final))
            {
                finalTotals.Total++;
                var image = ctx.ActiveImages.GetValueOrDefault(SlotKey(def.DetailId, def.ComponentId, def.Kind));
                if (image != null && image.Status is StatusReady or StatusApproved)
                    finalTotals.Ready++;
            }
        var missing = requiredTotal - requiredReady;
        string nextAction, nextTab, nextOwner;
        if (ctx.Closed)
        {
            nextAction = "معتمد ومنتهى";
            nextTab = "sheet";
            nextOwner = "لا أحد — الأمر منتهٍ";
        }
        else if (missing > 0)
        {
            var missingModel3D = kindTotals.GetValueOrDefault(Model3D).Total - kindTotals.GetValueOrDefault(Model3D).Ready;
            var missingExecution = missing - missingModel3D;
            var parts = new List<string>();
            if (missingModel3D > 0) parts.Add($"صورة 3D ({missingModel3D})");
            if (missingExecution > 0) parts.Add($"رسم 2D وتصميم المصنع ({missingExecution})");
            nextAction = $"أكمل الصور المطلوبة الناقصة: {string.Join("، ", parts)}";
            nextTab = "images";
            var owners = new List<string>();
            if (missingModel3D > 0)
                owners.Add("مهندس التصميم" + (ctx.DesignName.Length > 0 ? $" — {ctx.DesignName}" : " — غير مسند"));
            if (missingExecution > 0)
                owners.Add("مهندس التنفيذ" + (ctx.ExecutionName.Length > 0 ? $" — {ctx.ExecutionName}" : " — غير مسند"));
            nextOwner = string.Join("، ", owners);
        }
        else if (ctx.OpenInquiries > 0)
        {
            nextAction = $"استفسارات مفتوحة ({ctx.OpenInquiries})";
            nextTab = "inquiries";
            nextOwner = "صاحب الاستفسار المفتوح";
        }
        else if (ctx.Phase == JobOrderReviewService.PhaseReviewing)
        {
            nextAction = "الصور مكتملة — إنهاء المراجعة";
            nextTab = "review";
            nextOwner = "مهندس التنفيذ" + (ctx.ExecutionName.Length > 0 ? $" — {ctx.ExecutionName}" : "");
        }
        else if (ctx.Phase == JobOrderReviewService.PhaseWaiting)
        {
            nextAction = "بانتظار مدير المصنع ومدير الإنتاج";
            nextTab = "review";
            nextOwner = "مدير المصنع ومدير الإنتاج";
        }
        else
        {
            nextAction = "بانتظار متابعة العميل";
            nextTab = "review";
            nextOwner = "المبيعات ومهندس التصميم" + (ctx.DesignName.Length > 0 ? $" — {ctx.DesignName}" : "");
        }
        return new EngineerTaskOrder
        {
            PartyId = ctx.Invoice.PartyId,
            PartyName = ctx.Invoice.PartyName,
            InvoiceId = ctx.Invoice.InvoiceId,
            InvoiceNumber = ctx.Invoice.InvoiceNumber.Length > 0 ? ctx.Invoice.InvoiceNumber : $"#{ctx.Invoice.InvoiceId}",
            DueDate = ctx.DueDate,
            ProductCount = ctx.Details.Count,
            PieceCount = pieceCount,
            Phase = ctx.Phase,
            PhaseText = ctx.Closed ? "معتمد ومنتهى" : ctx.Phase switch
            {
                JobOrderReviewService.PhaseWaiting => "بانتظار مدير المصنع ومدير الإنتاج",
                JobOrderReviewService.PhaseFollowUp => "بانتظار متابعة المبيعات والتصميم مع العميل",
                _ => "بانتظار مراجعة مهندس التنفيذ"
            },
            RoundNo = ctx.RoundNo,
            Closed = ctx.Closed,
            DesignName = ctx.DesignName,
            ExecutionName = ctx.ExecutionName,
            RequiredTotal = requiredTotal,
            RequiredReady = requiredReady,
            MissingCount = missing,
            OpenInquiries = ctx.OpenInquiries,
            NextAction = nextAction,
            NextTab = nextTab,
            NextOwner = nextOwner,
            Model3DReady = kindTotals.GetValueOrDefault(Model3D).Ready,
            Model3DTotal = kindTotals.GetValueOrDefault(Model3D).Total,
            DrawingReady = kindTotals.GetValueOrDefault(Drawing).Ready,
            DrawingTotal = kindTotals.GetValueOrDefault(Drawing).Total,
            ManufacturingReady = kindTotals.GetValueOrDefault(Manufacturing).Ready,
            ManufacturingTotal = kindTotals.GetValueOrDefault(Manufacturing).Total,
            FinalReady = finalTotals.Ready,
            FinalTotal = finalTotals.Total
        };
    }

    // ------------------------------------------------------------- proposals

    private sealed class Proposal
    {
        public string Url { get; init; } = "";
        public string Label { get; init; } = "";
        public int SourceRefId { get; init; }
        public int? ProductImageId { get; init; }
        public string? StoredPath { get; init; }
    }

    private static string ProposalKey(SlotDef def)
        => def.ComponentId.HasValue ? $"c|{def.ComponentId}|{def.Kind}" : $"p|{def.ProductId}|{def.Kind}";

    private static async Task<Dictionary<string, Proposal>> LoadProposalsAsync(db24804Context db, OrderContext ctx)
    {
        var result = new Dictionary<string, Proposal>();
        var productIds = ctx.Details.Select(d => d.ProductId).Distinct().ToList();
        if (productIds.Count > 0)
        {
            var primaries = await db.ProductImages.AsNoTracking()
                .Where(p => productIds.Contains(p.ProductId))
                .OrderByDescending(p => p.IsPrimary)
                .ThenByDescending(p => p.CreatedAt)
                .ThenByDescending(p => p.ProductImagesId)
                .Select(p => new { p.ProductImagesId, p.ProductId, p.ImagePath, HasBlob = p.ImageProduct != null })
                .ToListAsync();
            foreach (var group in primaries.GroupBy(p => p.ProductId))
            {
                var primary = group.FirstOrDefault(p => p.HasBlob || !string.IsNullOrWhiteSpace(p.ImagePath));
                if (primary == null)
                    continue;
                result[$"p|{group.Key}|{Model3D}"] = new Proposal
                {
                    Url = $"/api/product-image-by-id/{primary.ProductImagesId}",
                    Label = "صورة 3D مقترحة من الصورة الرئيسية للمنتج في الكتالوج",
                    SourceRefId = primary.ProductImagesId,
                    ProductImageId = primary.ProductImagesId
                };
            }
        }

        var componentIds = ctx.ComponentsByProduct.Values
            .SelectMany(list => list.Select(c => c.ComponentId)).Distinct().ToList();
        if (componentIds.Count > 0 && await TableExistsAsync(db, "ComponentImages"))
        {
            var rows = await ReadComponentProposalsAsync(db, componentIds);
            foreach (var row in rows)
            {
                if (row.Kind is not (Drawing or Manufacturing or Final) || string.IsNullOrWhiteSpace(row.Path))
                    continue;
                var stored = NormalizeStoredPath(row.Path);
                result[$"c|{row.ComponentId}|{row.Kind}"] = new Proposal
                {
                    Url = "/" + stored,
                    Label = $"صورة الكتالوج: {KindText(row.Kind)} القطعة",
                    SourceRefId = row.ComponentImageId,
                    StoredPath = stored
                };
            }
        }
        return result;
    }

    /// <summary>كل صور معرض المنتج في الكتالوج (الرئيسية أولًا) لاختيار إضافية منها لهذا الأمر.</summary>
    private static async Task<Dictionary<int, List<EngineerTaskCatalogImage>>> LoadCatalogGalleryAsync(
        db24804Context db, OrderContext ctx)
    {
        var productIds = ctx.Details.Select(d => d.ProductId).Distinct().ToList();
        if (productIds.Count == 0)
            return new Dictionary<int, List<EngineerTaskCatalogImage>>();
        var rows = await db.ProductImages.AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId))
            .OrderByDescending(p => p.IsPrimary)
            .ThenBy(p => p.ProductImagesId)
            .Select(p => new { p.ProductImagesId, p.ProductId, p.IsPrimary, p.ImagePath, HasBlob = p.ImageProduct != null })
            .ToListAsync();
        return rows
            .Where(r => r.HasBlob || !string.IsNullOrWhiteSpace(r.ImagePath))
            .GroupBy(r => r.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(r => new EngineerTaskCatalogImage
            {
                ProductImageId = r.ProductImagesId,
                Url = $"/api/product-image-by-id/{r.ProductImagesId}",
                IsPrimary = r.IsPrimary
            }).ToList());
    }

    /// <summary>
    /// يتحقق من قيدي أنواع الصور وموضعها قبل أي كتابة. القيد الحي القديم
    /// كان يسمح بصور المنتج Main/Gallery فقط ويرفض Model3D رغم أنها صورة
    /// المنتج المطلوبة، فكان اعتماد صورة الكتالوج يفشل. الإصلاح توسيع فقط:
    /// لا يغيّر أي صف قائم، ويُضاف WITH NOCHECK حتى لا تمنع صفوف قديمة
    /// بأنواع وسيطة إنشاء القيد، بينما تُفرض القاعدة على كل كتابة جديدة.
    /// </summary>
    private async Task<bool> EnsureImageConstraintsAsync(db24804Context db)
    {
        if (_imageConstraintsVerified)
            return true;
        if (DateTime.UtcNow < _imageConstraintRetryAfterUtc)
            return false;
        if (!await ImagesTableReadyAsync(db))
            return false;

        await ImageConstraintLock.WaitAsync();
        try
        {
            if (_imageConstraintsVerified)
                return true;
            if (!await EnsureImageColumnsAsync(db))
            {
                _imageConstraintRetryAfterUtc = DateTime.UtcNow.AddMinutes(5);
                return false;
            }
            // فشل إعادة بناء فهرس لا يحجب رفع خانة لا تحتاجه؛ يُسجَّل فقط.
            await EnsureImageIndexesAsync(db);

            // حاسم: لا نثق بتحليل نص القيد القائم لتقرير سلامته. تعريف
            // SQL Server يرجع بأقواس مربعة ([ComponentId] IS NULL) ففشل
            // فحص سابق في مطابقة "ComponentId IS NULL"، وحُكم على القيد
            // القديم الرافض لرسم 2D بلا مكوّن بأنه سليم، وخزّن الكاش
            // الحكم طوال عمر العملية (تدقيق 210005: خطأ 547 على
            // CK_JobOrderImages_WholeKinds بعد نشر 10e7e9d). لذلك تُعاد
            // كتابة القيدين المعروفين دائمًا مرة واحدة لكل عملية، وتُسقط
            // أي قيود ImageKind أخرى، ثم تُقرأ التعريفات وتُتحقق.
            var definitions = await ReadImageConstraintDefinitionsAsync(db);
            var stale = definitions.Keys
                .Where(name => name is not ("CK_JobOrderImages_Kind" or "CK_JobOrderImages_WholeKinds"))
                .ToList();
            _logger.LogInformation(
                "JobOrder image constraints rebuild starting; existing={Existing} stale={Stale}",
                string.Join(",", definitions.Keys), string.Join(",", stale));
            try
            {
                await ExecAsync(db, @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
" + string.Concat(stale.Select(name =>
                    $"ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT [{name.Replace("]", "]]")}];\n"))
                + @"
IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = N'CK_JobOrderImages_Kind'
             AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT CK_JobOrderImages_Kind;
ALTER TABLE dbo.JobOrderImages WITH NOCHECK
    ADD CONSTRAINT CK_JobOrderImages_Kind
    CHECK (ImageKind IN (N'Main', N'Gallery', N'Reference', N'Model3D',
                         N'Drawing', N'Manufacturing', N'Final',
                         N'Component', N'Detail', N'DetailComponent', N'Extra'));
IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = N'CK_JobOrderImages_WholeKinds'
             AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT CK_JobOrderImages_WholeKinds;
ALTER TABLE dbo.JobOrderImages WITH NOCHECK
    ADD CONSTRAINT CK_JobOrderImages_WholeKinds
    CHECK ((ComponentId IS NULL AND ImageKind IN
                (N'Main', N'Gallery', N'Reference', N'Model3D'))
           OR (ComponentId IS NOT NULL AND ImageKind IN
                (N'Drawing', N'Manufacturing', N'Final')));
COMMIT TRANSACTION;");
            }
            catch (Exception ex)
            {
                // لا ابتلاع صامت: نسخة أخرى قد تكون أصلحت القيد في اللحظة
                // نفسها، فتُسجَّل الخطوة والاستثناء ثم تحسم إعادة القراءة.
                _logger.LogError(ex,
                    "JobOrder image constraint rebuild step failed; verifying by read-back");
            }

            definitions = await ReadImageConstraintDefinitionsAsync(db);
            var kindOk = ContainsAll(definitions.GetValueOrDefault("CK_JobOrderImages_Kind"),
                Main, Gallery, Reference, Model3D, Drawing, Manufacturing, Final);
            var wholeOk = WholeKindsOk(definitions.GetValueOrDefault("CK_JobOrderImages_WholeKinds"));
            var remainingStale = definitions.Keys
                .Where(name => name is not ("CK_JobOrderImages_Kind" or "CK_JobOrderImages_WholeKinds"))
                .ToList();
            if (!kindOk || !wholeOk || remainingStale.Count > 0)
            {
                _logger.LogError(
                    "JobOrder image constraint verify failed kindOk={KindOk} wholeOk={WholeOk} stale={Stale} wholeDefinition={WholeDefinition}",
                    kindOk, wholeOk, string.Join(",", remainingStale),
                    definitions.GetValueOrDefault("CK_JobOrderImages_WholeKinds") ?? "<missing>");
                _imageConstraintRetryAfterUtc = DateTime.UtcNow.AddMinutes(5);
                return false;
            }
            _logger.LogInformation(
                "JobOrder image constraints rebuilt and verified; wholeDefinition={WholeDefinition}",
                definitions.GetValueOrDefault("CK_JobOrderImages_WholeKinds"));
            _imageConstraintsVerified = true;
            return true;
        }
        finally
        {
            ImageConstraintLock.Release();
        }
    }

    /// <summary>
    /// انحراف مخطط حيّ كان يُسقط الحفظ برسالة عامة: أعمدة أضيفت في
    /// نسخ لاحقة قد تغيب، وفهرس الخانة الحيّة القديم كان يرفض صورة
    /// معرض ثانية. الإصلاح إضافة/توسيع فقط، ولا يمس أي صف قائم.
    /// </summary>
    private async Task<bool> EnsureImageColumnsAsync(db24804Context db)
    {
        var columns = new (string Table, string Column, string Definition)[]
        {
            ("JobOrderImages", "SourceRefId", "INT NULL"),
            ("JobOrderImages", "SourcePath", "NVARCHAR(500) NULL"),
            ("JobOrderImages", "FileName", "NVARCHAR(260) NULL"),
            ("JobOrderImages", "MimeType", "NVARCHAR(100) NULL"),
            ("JobOrderImages", "ImageContent", "VARBINARY(MAX) NULL"),
            ("JobOrderImages", "Note", "NVARCHAR(1000) NULL"),
            ("JobOrderImages", "ApprovedBy", "NVARCHAR(100) NULL"),
            ("JobOrderImages", "ApprovedAt", "DATETIME2 NULL"),
            ("JobOrderImages", "SupersededAt", "DATETIME2 NULL"),
            ("JobOrderImageEvents", "Note", "NVARCHAR(1000) NULL")
        };
        foreach (var (table, column, definition) in columns)
        {
            try
            {
                if (!await ColumnExistsAsync(db, table, column))
                    await ExecAsync(db, $"ALTER TABLE dbo.{table} ADD {column} {definition}");
            }
            catch (Exception ex)
            {
                // نسخة أخرى قد أضافت العمود في اللحظة نفسها؛ إعادة الفحص تحسم.
                if (await ColumnExistsAsync(db, table, column))
                    continue;
                _logger.LogError(ex, "JobOrder image column ensure failed {Table}.{Column}", table, column);
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// فهرسا الخانة الحيّة يجب أن يستثنيا المعرض المتعدد. الفشل هنا لا
    /// يحجب الرفع كله (كان يحجبه: أي خطأ في إعادة البناء يجعل الحفظ
    /// «غير متاح» لكل الخانات). يُعالج سببان حقيقيان: فهرس مقيد بقيد
    /// فريد لا يُسقط بـ DROP INDEX، وصفوف حيّة مكررة ترفض إنشاء الفهرس
    /// الفريد فتُستبدل الأقدم ويبقى الأحدث (النسخ محفوظة).
    /// </summary>
    private async Task EnsureImageIndexesAsync(db24804Context db)
    {
        foreach (var (index, keys, partition, filter) in new[]
        {
            ("UX_JobOrderImages_ActiveWhole", "TransactionId, DetailId, ImageKind",
                "TransactionId, DetailId, ImageKind",
                "ComponentId IS NULL AND Status <> N'Superseded' AND ImageKind NOT IN (N'Gallery', N'Reference')"),
            ("UX_JobOrderImages_ActiveComponent", "TransactionId, DetailId, ComponentId, ImageKind",
                "TransactionId, DetailId, ComponentId, ImageKind",
                "ComponentId IS NOT NULL AND Status <> N'Superseded' AND ImageKind NOT IN (N'Gallery', N'Reference')")
        })
        {
            try
            {
                var currentFilter = await ScalarAsync<string>(db, @"
SELECT filter_definition FROM sys.indexes
WHERE name = @index AND object_id = OBJECT_ID(N'dbo.JobOrderImages')",
                    ("@index", index));
                if (currentFilter != null
                    && currentFilter.Contains("Gallery", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (currentFilter != null || await IndexExistsAsync(db, index))
                {
                    var constraintBacked = await ScalarAsync<int>(db, @"
SELECT COUNT(1) FROM sys.key_constraints
WHERE name = @index AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')",
                        ("@index", index)) > 0;
                    await ExecAsync(db, constraintBacked
                        ? $"ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT {index}"
                        : $"DROP INDEX {index} ON dbo.JobOrderImages");
                }
                // صفوف حيّة مكررة للخانة نفسها ترفض الفهرس الفريد؛ الأحدث يبقى.
                await ExecAsync(db, $@"
UPDATE i SET Status = N'Superseded', SupersededAt = GETDATE()
FROM dbo.JobOrderImages i
WHERE {filter}
  AND EXISTS (SELECT 1 FROM dbo.JobOrderImages n
              WHERE {string.Join(" AND ", partition.Split(", ").Select(k => $"n.{k} = i.{k}"))}
                AND {filter.Replace("ComponentId", "n.ComponentId").Replace("Status", "n.Status").Replace("ImageKind", "n.ImageKind")}
                AND n.JobOrderImageId > i.JobOrderImageId)");
                await ExecAsync(db,
                    $"CREATE UNIQUE INDEX {index} ON dbo.JobOrderImages ({keys}) WHERE {filter}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JobOrder image index ensure failed {Index}; uploads continue", index);
            }
        }
    }

    private static async Task<bool> IndexExistsAsync(db24804Context db, string index)
        => await ScalarAsync<int>(db, @"
SELECT COUNT(1) FROM sys.indexes
WHERE name = @index AND object_id = OBJECT_ID(N'dbo.JobOrderImages')",
            ("@index", index)) > 0;

    private static bool ContainsAll(string? definition, params string[] values)
        => definition != null && values.All(v =>
            definition.Contains(v, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// قيد WholeKinds القديم كان يسمح برسم/تصنيع/نهائية للمكونات فقط
    /// (ComponentId NOT NULL) ويرفضها لمنتج بلا مكونات (ComponentId NULL)
    /// بخطأ 547، رغم أن نص القيد يذكر الأنواع كلها. الفحص إذن على فرع
    /// NULL نفسه لا على النص كله.
    /// </summary>
    private static bool WholeKindsOk(string? definition)
    {
        if (definition == null)
            return false;
        // SQL Server يطبع التعريف بأقواس مربعة: [ComponentId] IS NULL.
        // إزالتها شرط لمطابقة أي فرع (غيابها كان سبب الحكم الخاطئ).
        var text = definition.Replace("[", "").Replace("]", "");
        var nullAt = text.IndexOf("ComponentId IS NULL", StringComparison.OrdinalIgnoreCase);
        var notNullAt = text.IndexOf("ComponentId IS NOT NULL", StringComparison.OrdinalIgnoreCase);
        if (nullAt < 0 || notNullAt < 0)
            return false;
        var nullBranch = nullAt < notNullAt ? text[nullAt..notNullAt] : text[nullAt..];
        var notNullBranch = notNullAt < nullAt ? text[notNullAt..nullAt] : text[notNullAt..];
        // قرار المالك: رسم/تصنيع/نهائية للمكوّن فقط؛ بلا مكوّن يُمنع الرفع
        // ويُشعر من كوّد المنتج. للمنتج بالكامل 3D والمعرض فقط.
        return ContainsAll(nullBranch, Main, Gallery, Reference, Model3D)
               && !ContainsAll(nullBranch, Drawing)
               && !ContainsAll(nullBranch, Manufacturing)
               && !ContainsAll(nullBranch, Final)
               && ContainsAll(notNullBranch, Drawing, Manufacturing, Final);
    }

    private static async Task<Dictionary<string, string>> ReadImageConstraintDefinitionsAsync(
        db24804Context db)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var definitions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using var cmd = Command(db, conn);
            cmd.CommandText = @"
SELECT name, definition FROM sys.check_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
  AND definition LIKE N'%ImageKind%'";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                definitions[reader.GetString(0)] = reader.GetString(1);
            return definitions;
        });
    }

    /// <summary>آخر أحداث صور هذه الفاتورة لتبويب السجل، الأحدث أولًا.</summary>
    private static async Task<List<EngineerTaskEvent>> LoadEventsAsync(db24804Context db, int invoiceId, OrderContext ctx)
    {
        var productByDetail = ctx.Details.ToDictionary(d => d.DetailId, d => d.ProductName);
        var componentNames = ctx.ComponentsByProduct.Values
            .SelectMany(list => list)
            .GroupBy(c => c.ComponentId)
            .ToDictionary(g => g.Key, g => g.First().ComponentName);
        return await WithConnectionAsync(db, async conn =>
        {
            var rows = new List<EngineerTaskEvent>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = @"
SELECT TOP 100 DetailId, ComponentId, ImageKind, Action, Note, CreatedBy, CreatedAt
FROM dbo.JobOrderImageEvents
WHERE TransactionId = @invoice
ORDER BY EventId DESC";
            Add(cmd, "@invoice", invoiceId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var detailId = reader.GetInt32(0);
                var componentId = reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1);
                var kind = NormalizeKind(reader.GetString(2));
                var action = reader.GetString(3);
                rows.Add(new EngineerTaskEvent
                {
                    ProductName = productByDetail.GetValueOrDefault(detailId, ""),
                    ComponentName = componentId is int cid ? componentNames.GetValueOrDefault(cid, "") : "",
                    KindText = KindText(kind),
                    ActionText = ActionText(action),
                    Note = reader.IsDBNull(4) ? "" : reader.GetString(4),
                    CreatedBy = reader.GetString(5),
                    CreatedAt = reader.GetDateTime(6)
                });
            }
            return rows;
        });
    }

    private static string ActionText(string action) => action switch
    {
        "Upload" => "رفع صورة",
        "Adopt" => "استخدام صورة الكتالوج",
        "NotApplicable" => "لا توجد صورة",
        "Exception" => "إعفاء المدير",
        "Approve" => "اعتماد الصورة",
        "Supersede" => "استبدال نسخة سابقة",
        "Remove" => "حذف صورة معرض",
        "Freeze" => "تجميد عند موافقة العميل",
        "Unfreeze" => "فك التجميد لطلب تعديل",
        _ => action
    };

    // ------------------------------------------------------------- mutation core

    private sealed class Gate
    {
        public string? Error { get; init; }
        public Actor? Actor { get; init; }
        public OrderContext? Context { get; init; }
        public SlotDef? Def { get; init; }
        public int NextVersion { get; init; }
    }

    /// <summary>
    /// منتج بلا مكونات حاول أحدهم رفع صورة قطعة له: يُشعر من كوّد
    /// المنتج (Products.CreatedBy، اسم مستخدم) ليضيف مكوّنًا من شاشة
    /// المنتجات والمكونات. إن غاب المكوّد أو لم يعد مستخدمًا نشطًا،
    /// يُشعر الأدمن ومدير الحسابات. إزالة التكرار: إشعار غير مقروء
    /// واحد لكل بند/نوع/مستلم (RelatedTable يحمل النوع، RelatedId البند)،
    /// فلا تتكرر الإشعارات مع كل محاولة، وتعود بعد قراءتها إن تكررت.
    /// يرجع true إن وصل الإشعار لمن كوّد المنتج نفسه.
    /// </summary>
    private async Task<bool> NotifyProductCoderNoComponentAsync(
        db24804Context db, OrderContext ctx, DetailRow detail, string kind, string actorUsername)
    {
        try
        {
            var creator = await db.Products.AsNoTracking()
                .Where(p => p.ProductId == detail.ProductId)
                .Select(p => p.CreatedBy)
                .FirstOrDefaultAsync();
            var recipients = new List<string>();
            var notifiedCreator = false;
            if (!string.IsNullOrWhiteSpace(creator))
            {
                var activeCreator = await db.Users.AsNoTracking()
                    .Where(u => u.Username == creator && u.IsActive != false)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(activeCreator))
                {
                    recipients.Add(activeCreator);
                    notifiedCreator = true;
                }
            }
            if (recipients.Count == 0)
            {
                var users = await db.Users.AsNoTracking()
                    .Where(u => u.IsActive != false && u.Username != null && u.Role != null)
                    .Select(u => new { u.Username, u.Role })
                    .ToListAsync();
                recipients = users
                    .Where(u =>
                    {
                        var role = (u.Role ?? "").Replace(" ", "").Replace("_", "").Replace("-", "");
                        return role.Equals(SystemRoles.Admin, StringComparison.OrdinalIgnoreCase)
                            || role.Equals(SystemRoles.AccountManager, StringComparison.OrdinalIgnoreCase);
                    })
                    .Select(u => u.Username!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            var marker = $"JobOrderNoComponent:{kind}";
            foreach (var recipient in recipients)
            {
                var already = await db.Notifications.AsNoTracking().AnyAsync(n =>
                    !n.IsRead && n.RecipientUser == recipient
                    && n.RelatedTable == marker && n.RelatedId == detail.DetailId);
                if (already)
                    continue;
                db.Notifications.Add(new Notification
                {
                    Title = "منتج بلا مكونات يحتاج إضافة مكوّن",
                    Message = $"المنتج «{detail.ProductName}» في فاتورة {ctx.Invoice.InvoiceNumber} للعميل {ctx.Invoice.PartyName} "
                        + $"ليس له مكونات، فتعذر رفع {KindText(kind)} له. "
                        + "أضف مكوّنًا للمنتج من زر «المكونات والمتغيرات والصور» داخل الجوب أوردر حتى يمكن رفع صور القطعة.",
                    RecipientUser = recipient,
                    CreatedBy = actorUsername,
                    RelatedTable = marker,
                    RelatedId = detail.DetailId,
                    CreatedAt = DateTime.Now
                });
            }
            await db.SaveChangesAsync();
            return notifiedCreator;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "JobOrder no-component coder notification failed product={ProductId} detail={DetailId} kind={Kind}",
                detail.ProductId, detail.DetailId, kind);
            return false;
        }
    }

    private async Task<Gate> MutationGateAsync(
        db24804Context db, int invoiceId, int detailId, int? componentId, string kind,
        ClaimsPrincipal user, bool managerOnly)
    {
        kind = NormalizeKind(kind);
        if (kind is not (Model3D or Drawing or Manufacturing or Final))
            return new Gate { Error = "نوع الصورة غير معروف." };
        if (kind == Model3D && componentId.HasValue)
            return new Gate { Error = "صورة 3D للمنتج بالكامل لا لقطعة." };
        var actor = await ActorAsync(db, user);
        if (!actor.IsInternal)
            return new Gate { Error = "الدخول للمستخدمين الداخليين فقط." };
        if (!await ImagesTableReadyAsync(db))
            return new Gate { Error = "صور الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام." };
        if (!await EnsureImageConstraintsAsync(db))
            return new Gate { Error = "صور الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام." };
        var invoice = await LoadInvoiceAsync(db, invoiceId);
        if (invoice == null)
            return new Gate { Error = "الفاتورة غير موجودة أو ليست فاتورة بيع قائمة." };
        var ctx = (await LoadContextsAsync(db, new List<InvoiceRow> { invoice }))[0];
        if (ctx.Closed)
            return new Gate { Error = "العميل وافق والصور مجمّدة. التعديل يبدأ بعد طلب تعديل من العميل." };
        var access = AccessFor(actor, ctx);
        if (managerOnly)
        {
            if (!actor.IsManager)
                return new Gate { Error = "الاستثناء لمدير المصنع أو مدير الإنتاج أو الأدمن." };
        }
        else
        {
            var canEdit = IsProductKind(kind)
                ? access.CanEditDesignKinds
                : access.CanEditExecutionKinds;
            if (!canEdit)
                return new Gate
                {
                    Error = IsProductKind(kind)
                        ? "صورة 3D والمعرض لمهندس التصميم أو التنفيذ المسند أو الإدارة."
                        : "صور القطعة لمهندس التنفيذ المسند أو الإدارة."
                };
        }
        var detail = ctx.Details.FirstOrDefault(d => d.DetailId == detailId);
        if (detail == null)
            return new Gate { Error = "البند ليس من بنود هذه الفاتورة." };
        var def = SlotDefs(ctx, detail)
            .FirstOrDefault(d => d.Kind == kind && d.ComponentId == componentId);
        if (def == null)
            return new Gate { Error = "هذه الخانة غير موجودة لهذا البند. صور القطعة لكل قطعة إن كان للمنتج مكونات." };
        if (kind is Drawing or Manufacturing or Final && !componentId.HasValue)
        {
            // قرار المالك: المنتج يجب أن يكون له مكوّن أولًا. لا تُحفظ
            // صورة قطعة بلا مكوّن، ويُشعر من كوّد المنتج ليضيف المكوّن.
            var notifiedCreator = await NotifyProductCoderNoComponentAsync(db, ctx, detail, kind, actor.Username);
            return new Gate
            {
                Error = $"لا يمكن رفع {KindText(kind)} لهذا المنتج قبل إضافة مكوّن له. "
                    + "أضف المكوّن أولًا من زر «المكونات والمتغيرات والصور» داخل الجوب أوردر، ثم ارفع الصورة على المكوّن. "
                    + (notifiedCreator
                        ? "وقد أُرسل إشعار إلى من كوّد المنتج."
                        : "وقد أُرسل إشعار إلى الإدارة لمتابعة تكويد المنتج.")
            };
        }
        var nextVersion = await NextVersionAsync(db, invoiceId, detailId, componentId, kind);
        return new Gate { Actor = actor, Context = ctx, Def = def, NextVersion = nextVersion };
    }

    /// <summary>النسخة التالية للخانة عبر تصنيفها الجديد والقديم معًا.</summary>
    private static async Task<int> NextVersionAsync(
        db24804Context db, int invoiceId, int detailId, int? componentId, string kind)
    {
        var variants = kind == Model3D ? new[] { Model3D, Main } : new[] { kind };
        return await ScalarAsync<int>(db, @"
SELECT ISNULL(MAX(VersionNo), 0) + 1 FROM dbo.JobOrderImages
WHERE TransactionId = @invoice AND DetailId = @detail
  AND ImageKind IN (" + string.Join(",", variants.Select(v => $"N'{v}'")) + @")
  AND ((@component IS NULL AND ComponentId IS NULL) OR ComponentId = @component)",
            ("@invoice", invoiceId), ("@detail", detailId),
            ("@component", (object?)componentId ?? DBNull.Value));
    }

    private static async Task<int> ReplaceSlotAsync(
        db24804Context db, OrderContext ctx, SlotDef def, string status, string source,
        int? sourceRefId, string? sourcePath, string? fileName, string? mimeType,
        byte[]? content, string? note, string actor, string action, string? approvedBy = null)
    {
        try
        {
            return await ReplaceSlotOnceAsync(db, ctx, def, status, source, sourceRefId,
                sourcePath, fileName, mimeType, content, note, actor, action, approvedBy);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 2601 or 2627)
        {
            // صف حيّ ظهر بين القراءة والحفظ؛ المحاولة الثانية تستبدله من
            // قاعدة البيانات نفسها ثم تُدخل، مرة واحدة فقط.
            return await ReplaceSlotOnceAsync(db, ctx, def, status, source, sourceRefId,
                sourcePath, fileName, mimeType, content, note, actor, action, approvedBy);
        }
    }

    private static async Task<int> ReplaceSlotOnceAsync(
        db24804Context db, OrderContext ctx, SlotDef def, string status, string source,
        int? sourceRefId, string? sourcePath, string? fileName, string? mimeType,
        byte[]? content, string? note, string actor, string action, string? approvedBy = null)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        // الحيّ السابق قد يكون صفًا وسيطًا Main لصورة 3D؛ يُستبدل كله
        // حتى لا يبقى صفان حيّان للخانة نفسها بتصنيفين.
        var previousRows = ctx.AllActiveImages
            .Where(r => r.DetailId == def.DetailId && r.ComponentId == def.ComponentId
                        && r.NormalizedKind == def.Kind)
            .ToList();
        var previous = ctx.ActiveImages.GetValueOrDefault(SlotKey(def.DetailId, def.ComponentId, def.Kind));
        foreach (var row in previousRows)
        {
            await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @superseded, SupersededAt = GETDATE()
WHERE JobOrderImageId = @id AND Status <> @superseded",
                ("@superseded", StatusSuperseded), ("@id", row.Id));
            await InsertEventAsync(db, row.Id, ctx, def.DetailId, def.ComponentId, def.Kind,
                "Supersede", row.Status, StatusSuperseded, null, actor);
        }
        // أي صف حيّ للخانة نفسها في قاعدة البيانات، ولو لم يظهر في قراءة
        // الشاشة (قديمة أو بتصنيف وسيط)، يُستبدل قبل الإدخال مع بقاء تاريخه.
        var variants = def.Kind == Model3D ? new[] { Model3D, Main } : new[] { def.Kind };
        await ExecAsync(db, @"
UPDATE dbo.JobOrderImages
SET Status = @superseded, SupersededAt = GETDATE()
WHERE TransactionId = @invoice AND DetailId = @detail
  AND ImageKind IN (" + string.Join(",", variants.Select(v => $"N'{v}'")) + @")
  AND ((@component IS NULL AND ComponentId IS NULL) OR ComponentId = @component)
  AND Status <> @superseded",
            ("@superseded", StatusSuperseded), ("@invoice", ctx.Invoice.InvoiceId),
            ("@detail", def.DetailId),
            ("@component", (object?)def.ComponentId ?? DBNull.Value));
        var version = await NextVersionAsync(db, ctx.Invoice.InvoiceId, def.DetailId, def.ComponentId, def.Kind);
        var newId = await ScalarAsync<int>(db, @"
INSERT INTO dbo.JobOrderImages
    (PartyId, TransactionId, DetailId, ProductId, ComponentId, ImageKind, Status, VersionNo,
     Source, SourceRefId, SourcePath, FileName, MimeType, ImageContent, Note,
     UploadedBy, ApprovedBy, ApprovedAt)
OUTPUT INSERTED.JobOrderImageId
VALUES
    (@party, @invoice, @detail, @product, @component, @kind, @status, @version,
     @source, @sourceRef, @sourcePath, @fileName, @mime, @content, @note,
     @by, @approvedBy, CASE WHEN @approvedBy IS NULL THEN NULL ELSE GETDATE() END)",
            ("@party", ctx.Invoice.PartyId), ("@invoice", ctx.Invoice.InvoiceId),
            ("@detail", def.DetailId), ("@product", def.ProductId),
            ("@component", (object?)def.ComponentId ?? DBNull.Value),
            ("@kind", def.Kind), ("@status", status), ("@version", version),
            ("@source", source), ("@sourceRef", (object?)sourceRefId ?? DBNull.Value),
            ("@sourcePath", (object?)sourcePath ?? DBNull.Value),
            ("@fileName", (object?)fileName ?? DBNull.Value),
            ("@mime", (object?)mimeType ?? DBNull.Value),
            ("@content", (object?)content ?? DBNull.Value),
            ("@note", (object?)note ?? DBNull.Value),
            ("@by", actor), ("@approvedBy", (object?)approvedBy ?? DBNull.Value));
        await InsertEventAsync(db, newId, ctx, def.DetailId, def.ComponentId, def.Kind,
            action, previous?.Status, status, note, actor);
        await tx.CommitAsync();
        return newId;
    }

    private static async Task InsertEventAsync(
        db24804Context db, int? imageId, OrderContext ctx, int detailId, int? componentId,
        string kind, string action, string? fromStatus, string? toStatus, string? note, string actor)
    {
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderImageEvents
    (JobOrderImageId, PartyId, TransactionId, DetailId, ComponentId, ImageKind, Action, FromStatus, ToStatus, Note, CreatedBy)
VALUES (@image, @party, @invoice, @detail, @component, @kind, @action, @from, @to, @note, @by)",
            ("@image", (object?)imageId ?? DBNull.Value),
            ("@party", ctx.Invoice.PartyId), ("@invoice", ctx.Invoice.InvoiceId),
            ("@detail", detailId), ("@component", (object?)componentId ?? DBNull.Value),
            ("@kind", kind), ("@action", action),
            ("@from", (object?)fromStatus ?? DBNull.Value),
            ("@to", (object?)toStatus ?? DBNull.Value),
            ("@note", (object?)note ?? DBNull.Value), ("@by", actor));
    }

    // ------------------------------------------------------------- raw readers

    private static async Task<bool> ImagesTableReadyAsync(db24804Context db)
        => await TableExistsAsync(db, "JobOrderImages") && await TableExistsAsync(db, "JobOrderImageEvents");

    private static async Task<bool> TableExistsAsync(db24804Context db, string name)
        => await ScalarAsync<int>(db,
            "SELECT CASE WHEN OBJECT_ID(@name, N'U') IS NULL THEN 0 ELSE 1 END",
            ("@name", "dbo." + name)) == 1;

    private static async Task<bool> ColumnExistsAsync(db24804Context db, string table, string column)
        => await ScalarAsync<int>(db,
            "SELECT CASE WHEN COL_LENGTH(@table, @column) IS NULL THEN 0 ELSE 1 END",
            ("@table", "dbo." + table), ("@column", column)) == 1;

    private static async Task<List<int>> SeatPartyIdsAsync(db24804Context db, string column, int employeeId)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var ids = new List<int>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $"SELECT PartyId FROM dbo.JobOrderEngineers WHERE {column} = @employee";
            Add(cmd, "@employee", employeeId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                ids.Add(reader.GetInt32(0));
            return ids;
        });
    }

    private static async Task<Dictionary<int, (int? Design, int? Execution)>> ReadSeatsAsync(
        db24804Context db, List<int> partyIds)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var result = new Dictionary<int, (int?, int?)>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT PartyId, DesignEmployeeId, ExecutionEmployeeId
FROM dbo.JobOrderEngineers WHERE PartyId IN ({string.Join(",", partyIds)})";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                result[reader.GetInt32(0)] = (
                    reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    reader.IsDBNull(2) ? null : reader.GetInt32(2));
            return result;
        });
    }

    private static async Task<List<ImageRow>> ReadActiveImagesAsync(db24804Context db, List<int> invoiceIds)
    {
        if (!await ImagesTableReadyAsync(db))
            return new List<ImageRow>();
        return await WithConnectionAsync(db, async conn =>
        {
            var rows = new List<ImageRow>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT JobOrderImageId, TransactionId, DetailId, ComponentId, ImageKind, Status, VersionNo,
       Source, SourcePath, FileName, MimeType, Note, UploadedBy, UploadedAt, SourceRefId
FROM dbo.JobOrderImages
WHERE TransactionId IN ({string.Join(",", invoiceIds)}) AND Status <> @superseded
ORDER BY JobOrderImageId";
            Add(cmd, "@superseded", StatusSuperseded);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                rows.Add(ReadImageRow(reader, withContent: false));
            return rows;
        });
    }

    private static async Task<ImageRow?> ReadImageRowAsync(db24804Context db, int imageId, bool withContent = false)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT JobOrderImageId, TransactionId, DetailId, ComponentId, ImageKind, Status, VersionNo,
       Source, SourcePath, FileName, MimeType, Note, UploadedBy, UploadedAt, SourceRefId
       {(withContent ? ", ImageContent" : "")}
FROM dbo.JobOrderImages WHERE JobOrderImageId = @id";
            Add(cmd, "@id", imageId);
            await using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? ReadImageRow(reader, withContent) : null;
        });
    }

    private static ImageRow ReadImageRow(DbDataReader reader, bool withContent) => new()
    {
        Id = reader.GetInt32(0),
        TransactionId = reader.GetInt32(1),
        DetailId = reader.GetInt32(2),
        ComponentId = reader.IsDBNull(3) ? null : reader.GetInt32(3),
        Kind = reader.GetString(4),
        Status = reader.GetString(5),
        VersionNo = reader.GetInt32(6),
        Source = reader.GetString(7),
        SourcePath = reader.IsDBNull(8) ? null : reader.GetString(8),
        FileName = reader.IsDBNull(9) ? null : reader.GetString(9),
        MimeType = reader.IsDBNull(10) ? null : reader.GetString(10),
        Note = reader.IsDBNull(11) ? null : reader.GetString(11),
        UploadedBy = reader.GetString(12),
        UploadedAt = reader.IsDBNull(13) ? null : reader.GetDateTime(13),
        SourceRefId = reader.IsDBNull(14) ? null : reader.GetInt32(14),
        Content = withContent && !reader.IsDBNull(15) ? (byte[])reader.GetValue(15) : null
    };

    private static async Task<Dictionary<int, (string Phase, int RoundNo)>> ReadReviewStatesAsync(
        db24804Context db, List<int> invoiceIds)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var result = new Dictionary<int, (string, int)>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT TransactionId, Phase, RoundNo FROM dbo.JobOrderReviewStates
WHERE TransactionId IN ({string.Join(",", invoiceIds)})";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                if (!reader.IsDBNull(0))
                    result[reader.GetInt32(0)] = (reader.GetString(1), reader.GetInt32(2));
            return result;
        });
    }

    private static async Task<List<(int InvoiceId, int RoundNo, string Kind, int ReviewId)>> ReadReviewSignalsAsync(
        db24804Context db, List<int> invoiceIds)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var rows = new List<(int, int, string, int)>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT TransactionId, RoundNo, Kind, ReviewId FROM dbo.JobOrderReviews
WHERE TransactionId IN ({string.Join(",", invoiceIds)})
  AND Kind IN (@inquiry, @approved, @change)";
            Add(cmd, "@inquiry", JobOrderReviewService.KindInquiry);
            Add(cmd, "@approved", JobOrderReviewService.KindClientApproved);
            Add(cmd, "@change", JobOrderReviewService.KindClientChange);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                if (!reader.IsDBNull(0))
                    rows.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetInt32(3)));
            return rows;
        });
    }

    private static async Task<List<(int ComponentImageId, int ComponentId, string Kind, string Path)>> ReadComponentProposalsAsync(
        db24804Context db, List<int> componentIds)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var latest = new Dictionary<(int, string), (int, int, string, string)>();
            await using var cmd = Command(db, conn);
            cmd.CommandText = $@"
SELECT ComponentImageId, ComponentId, ImageKind, ImagePath FROM dbo.ComponentImages
WHERE ComponentId IN ({string.Join(",", componentIds)})
  AND ImageKind IN (@drawing, @manufacturing, @final)
ORDER BY ComponentImageId";
            Add(cmd, "@drawing", Drawing);
            Add(cmd, "@manufacturing", Manufacturing);
            Add(cmd, "@final", Final);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (reader.IsDBNull(3))
                    continue;
                var row = (reader.GetInt32(0), reader.GetInt32(1),
                    reader.IsDBNull(2) ? "" : reader.GetString(2), reader.GetString(3));
                latest[(row.Item2, row.Item3)] = row;
            }
            return latest.Values.ToList();
        });
    }

    // ------------------------------------------------------------- text/files

    public static string KindText(string kind) => NormalizeKind(kind) switch
    {
        Model3D => "صورة 3D",
        Main => "صورة 3D",
        Gallery => "صورة معرض إضافية",
        Drawing => "رسم 2D",
        Manufacturing => "تصميم المصنع",
        Final => "الصورة النهائية",
        _ => kind
    };

    public static string StatusText(string? status) => status switch
    {
        StatusReady => "جاهزة",
        StatusApproved => "معتمدة",
        StatusNotApplicable => "غير منطبق",
        StatusExceptionApproved => "استثناء معتمد",
        StatusSuperseded => "نسخة قديمة",
        _ => "ناقصة"
    };

    private static string Truncate(string text, int max) => text.Length > max ? text[..max] : text;

    private static string SafeFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? "").Trim());
        foreach (var invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        if (name.Length == 0)
            name = "job-order-image";
        return Truncate(name, 260);
    }

    private static string? NormalizeMime(string? mimeType, string? fileName)
    {
        var mime = (mimeType ?? "").Trim().ToLowerInvariant();
        if (mime is "image/png" or "image/jpeg" or "image/webp" or "image/gif"
            or "image/bmp" or "image/svg+xml" or "application/pdf")
            return mime;
        return MimeFromExtension(fileName);
    }

    private static string? MimeFromExtension(string? path) =>
        Path.GetExtension(path ?? "").ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            _ => null
        };

    private static string ExtensionForMime(string mime) => mime switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        "image/bmp" => ".bmp",
        "image/svg+xml" => ".svg",
        "application/pdf" => ".pdf",
        _ => ".jpg"
    };

    private static string? DetectMime(byte[] content)
    {
        if (content.Length >= 4 && content[0] == 0x89 && content[1] == 0x50) return "image/png";
        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8) return "image/jpeg";
        if (content.Length >= 4 && content[0] == (byte)'G' && content[1] == (byte)'I') return "image/gif";
        if (content.Length >= 4 && content[0] == (byte)'%' && content[1] == (byte)'P') return "application/pdf";
        if (content.Length >= 12 && content[8] == (byte)'W' && content[9] == (byte)'E') return "image/webp";
        return null;
    }

    /// <summary>مسار مخزّن من الكتالوج بصورة نسبية نظيفة داخل wwwroot.</summary>
    private static string NormalizeStoredPath(string path)
        => path.Trim().Replace('\\', '/').TrimStart('/');

    /// <summary>حلّ مسار مخزّن داخل wwwroot فقط؛ أي خروج منه يُرفض.</summary>
    private string? ResolveWebRootPath(string? storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath) || string.IsNullOrWhiteSpace(_env.WebRootPath))
            return null;
        var relative = NormalizeStoredPath(storedPath);
        if (relative.Length == 0 || Path.IsPathRooted(relative))
            return null;
        var root = Path.GetFullPath(_env.WebRootPath);
        var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full
            : null;
    }

    // ------------------------------------------------------------- raw SQL core

    private static async Task<T?> ScalarAsync<T>(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = Command(db, conn);
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value)
                return default;
            if (value is T typed)
                return typed;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        });
    }

    private static async Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = Command(db, conn);
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            return await cmd.ExecuteNonQueryAsync();
        });
    }

    /// <summary>أمر خام مشارك في معاملة EF الحالية إن وجدت، وإلا رفضه SqlClient.</summary>
    private static DbCommand Command(db24804Context db, DbConnection connection)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        // محتوى صورة حتى 5MB على استضافة مشتركة قد يتجاوز مهلة 30 ثانية.
        cmd.CommandTimeout = 120;
        return cmd;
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
}

// ------------------------------------------------------------------- DTOs

public sealed class EngineerTaskList
{
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public string ActorLabel { get; set; } = "";
    public bool IsManager { get; set; }
    public List<EngineerTaskOrder> Orders { get; set; } = new();
}

public sealed class EngineerTaskOrder
{
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public DateTime? DueDate { get; set; }
    public int ProductCount { get; set; }
    public int PieceCount { get; set; }
    public string Phase { get; set; } = JobOrderReviewService.PhaseReviewing;
    public string PhaseText { get; set; } = "";
    public int RoundNo { get; set; } = 1;
    public bool Closed { get; set; }
    public string DesignName { get; set; } = "";
    public string ExecutionName { get; set; } = "";
    public int RequiredTotal { get; set; }
    public int RequiredReady { get; set; }
    public int MissingCount { get; set; }
    public int OpenInquiries { get; set; }
    public string NextAction { get; set; } = "";
    public string NextTab { get; set; } = "images";
    public string NextOwner { get; set; } = "";
    public int Model3DReady { get; set; }
    public int Model3DTotal { get; set; }
    public int DrawingReady { get; set; }
    public int DrawingTotal { get; set; }
    public int ManufacturingReady { get; set; }
    public int ManufacturingTotal { get; set; }
    public int FinalReady { get; set; }
    public int FinalTotal { get; set; }
}

public sealed class EngineerTaskDetail
{
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public EngineerTaskOrder? Order { get; set; }
    public List<EngineerTaskProduct> Products { get; set; } = new();
    public List<EngineerTaskEvent> Events { get; set; } = new();
    public bool CanEditImages { get; set; }
    public bool CanEditDesignImages { get; set; }
    public bool CanApproveImages { get; set; }
    public bool CanApproveException { get; set; }
    public bool IsExecution { get; set; }
    public bool IsDesign { get; set; }
    public bool IsManager { get; set; }
    /// <summary>هل شُغّل سكربت الأنواع الجديد؟ بدونه تُعرض الصور ولا تُكتب الأنواع الجديدة.</summary>
    public bool KindsReady { get; set; }
    public int? ExecutionOrderId { get; set; }
    public int? PlanId { get; set; }
}

public sealed class EngineerTaskProduct
{
    public int DetailId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public decimal Quantity { get; set; }
    public EngineerTaskSlot Model3D { get; set; } = new();
    public List<EngineerTaskGalleryImage> Gallery { get; set; } = new();
    public List<EngineerTaskCatalogImage> CatalogGallery { get; set; } = new();
    public List<EngineerTaskComponent> Components { get; set; } = new();
    public int RequiredTotal { get; set; }
    public int RequiredReady { get; set; }
    public int MissingCount => RequiredTotal - RequiredReady;
    public List<EngineerTaskSlot> AllSlots =>
        new[] { Model3D }.Concat(Components.SelectMany(c => c.Slots)).ToList();
}

public sealed class EngineerTaskComponent
{
    public int? ComponentId { get; set; }
    public string ComponentName { get; set; } = "";
    public decimal Quantity { get; set; }
    public List<EngineerTaskSlot> Slots { get; set; } = new();
}

public sealed class EngineerTaskGalleryImage
{
    public int ImageId { get; set; }
    public int DetailId { get; set; }
    public int VersionNo { get; set; }
    public string Status { get; set; } = "";
    public string StatusText { get; set; } = "";
    public string Source { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime? UploadedAt { get; set; }
}

public sealed class EngineerTaskCatalogImage
{
    public int ProductImageId { get; set; }
    public string Url { get; set; } = "";
    public bool IsPrimary { get; set; }
    public bool AlreadyAdopted { get; set; }
}

public sealed class EngineerTaskEvent
{
    public string ProductName { get; set; } = "";
    public string ComponentName { get; set; } = "";
    public string KindText { get; set; } = "";
    public string ActionText { get; set; } = "";
    public string Note { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public sealed class EngineerTaskSlot
{
    public int DetailId { get; set; }
    public int ProductId { get; set; }
    public int? ComponentId { get; set; }
    public string ComponentName { get; set; } = "";
    public decimal Quantity { get; set; }
    public string ImageKind { get; set; } = "";
    public string KindText { get; set; } = "";
    public bool Required { get; set; }
    public string Status { get; set; } = JobOrderEngineerTaskService.StatusMissing;
    public string StatusText { get; set; } = "";
    public int? ImageId { get; set; }
    public int VersionNo { get; set; }
    public string Source { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime? UploadedAt { get; set; }
    public string Note { get; set; } = "";
    public string? ProposalUrl { get; set; }
    public string ProposalLabel { get; set; } = "";
    public bool CanAdopt { get; set; }
}
