using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// صور المراحل: «إرفاق صورة المرحلة» في كل مرحلة، لكل مكوّن أو قطعة
/// داخل المنتج، ومسؤول المرحلة هو من يرفعها.
/// التخزين على نمط مرفقات فواتير شراء الخامات: ملف خارج مجلد الويب
/// (App_Data) + صف في قاعدة البيانات، والفتح الوحيد من نقطة تنزيل
/// محروسة ببوابة الرؤية (طاقم الخطة والأدوار المُشعَرة).
///
/// الإشعارات عند مرحلتين فقط: النجارة (تحصيل) والجودة-البروفا
/// (تحصيل + متابعة تسليم)، عند الاعتماد والإنهاء والصور مرفقة، مرة
/// واحدة لكل مرحلة وبلا أي مبالغ. باقي المراحل صور فقط.
/// </summary>
public class ProductionStageImageService : IProductionStageImageService
{
    public const string CarpentryKind = "Carpentry";
    public const string FinalKind = "Final";
    public const string StageKind = "Stage";
    public const long MaxFileSize = 10 * 1024 * 1024;
    private const int MaxImagesPerStage = 100;

    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
    };

    // من يرى صور المرحلة: طاقم الخطة والأدوار التي يصلها إشعارها.
    private static readonly string[] ViewRoles =
    {
        SystemRoles.Admin, "factory", SystemRoles.FactoryManager,
        SystemRoles.ProductionManager, SystemRoles.ProductionOfficer,
        SystemRoles.PlanningManager, SystemRoles.DesignEngineer,
        SystemRoles.ExecutionEngineer, SystemRoles.Sales,
        SystemRoles.SalesManager, SystemRoles.AccountManager,
        SystemRoles.Account, SystemRoles.DeliveryOfficer,
        SystemRoles.HrManager, SystemRoles.GeneralManager
    };

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationService _notify;
    private readonly IHttpContextAccessor _http;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<ProductionStageImageService> _logger;
    private bool? _tableReady;

    public ProductionStageImageService(
        IDbContextFactory<db24804Context> dbFactory,
        NotificationService notify,
        IHttpContextAccessor http,
        IWebHostEnvironment env,
        ILogger<ProductionStageImageService> logger)
    {
        _dbFactory = dbFactory;
        _notify = notify;
        _http = http;
        _env = env;
        _logger = logger;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;

    private int CurrentUserId =>
        int.TryParse(CurrentUser?.FindFirst("UserId")?.Value, out var id) ? id : 0;

    private bool IsAdmin => CurrentUser?.IsInRole(SystemRoles.Admin) == true;

    private string FolderFor(int stageId) => Path.Combine(
        _env.ContentRootPath, "App_Data", "stage-images", stageId.ToString());

    public static bool IsCarpentryStage(ProductionStage stage) =>
        string.Equals(stage.StageKind, "Carpentry", StringComparison.OrdinalIgnoreCase)
        || string.Equals(stage.StageName?.Trim(), "نجارة", StringComparison.Ordinal);

    // مرحلة الجودة-البروفا هي مرحلة صور المنتج النهائي وإشعاراته
    // (بدل التغليف بقرار المالك).
    public static bool IsQualityProvaStage(ProductionStage stage) =>
        (stage.StageName ?? "").Contains("بروفا", StringComparison.Ordinal);

    // كل مرحلة لها صورها: النجارة بنوعها، والجودة-البروفا بنوع المنتج
    // النهائي، وباقي المراحل بنوع عام.
    public static string KindForStage(ProductionStage stage) =>
        IsCarpentryStage(stage) ? CarpentryKind
        : IsQualityProvaStage(stage) ? FinalKind
        : StageKind;

    public async Task<bool> TableReadyAsync()
    {
        // تُخزَّن «جاهز» فقط؛ «غير جاهز» يُعاد فحصه كل مرة حتى لا تبقى
        // الرسالة بعد تشغيل السكربت. الفحص عبر EF نفسه (لا اتصال يدوي
        // يُفتح ويُغلق حول اتصال EF) وعلى الجدولين معًا.
        if (_tableReady == true) return true;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var count = await db.Database
                .SqlQueryRaw<int>(
                    "SELECT (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES "
                    + "WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME IN "
                    + "(N'ProductionStageImages', N'ProductionStageImageNotices')) "
                    + "+ CASE WHEN COL_LENGTH(N'dbo.ProductionStageImages', N'ImageContent') "
                    + "IS NULL THEN 0 ELSE 1 END AS Value")
                .SingleAsync();
            if (count == 3) _tableReady = true;
            else _logger.LogWarning(
                "Stage images tables not ready: found {Count}/3 in database {Database}.",
                count, db.Database.GetDbConnection().Database);
        }
        catch (Exception ex)
        {
            // لا ابتلاع صامت ولا تخزين للفشل؛ الفحص التالي يعيد المحاولة.
            _logger.LogError(ex, "Stage images readiness check failed.");
        }
        return _tableReady == true;
    }

    private async Task<bool> CanViewStageAsync(db24804Context db, int stageId)
    {
        var user = CurrentUser;
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (ViewRoles.Any(role => user.IsInRole(role))) return true;
        var userId = CurrentUserId;
        if (userId <= 0) return false;
        return await db.ProductionStages.AsNoTracking()
            .AnyAsync(s => s.StageId == stageId
                           && (s.WorkerUserId == userId || s.QualityUserId == userId));
    }

    public async Task<List<StageImagePieceDto>> GetPiecesAsync(
        int stageId, int executionOrderId, string imageKind)
    {
        var pieces = new List<StageImagePieceDto>();
        if (!await TableReadyAsync()) return pieces;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await CanViewStageAsync(db, stageId)) return pieces;

        var lines = await db.ExecutionOrderLines.AsNoTracking()
            .Where(l => l.ExecutionOrderId == executionOrderId)
            .OrderBy(l => l.LineId)
            .Select(l => new { l.ProductId, l.ProductName })
            .ToListAsync();
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        // القطع والمكونات داخل المنتج — الخامات (Material) ليست قطعًا تُصوَّر.
        // ComponentKind غير مربوط في EF (Ignore) فلا يدخل أي استعلام LINQ؛
        // يُقرأ بSQL خام محروس بوجود العمود ثم يُصفّى في الذاكرة.
        var components = productIds.Count == 0
            ? new List<ProductComponent>()
            : await db.ProductComponents.AsNoTracking()
                .Where(c => productIds.Contains(c.ProductId))
                .OrderBy(c => c.ComponentId)
                .ToListAsync();
        if (components.Count > 0)
        {
            try
            {
                // فحص العمود أولًا في استعلام مستقل؛ وضعه شرطًا داخل
                // الاستعلام نفسه لا يمنع خطأ الترجمة عند غياب العمود.
                var hasKindColumn = await db.Database
                    .SqlQueryRaw<int>(
                        "SELECT CASE WHEN COL_LENGTH(N'dbo.ProductComponents', N'ComponentKind') "
                        + "IS NULL THEN 0 ELSE 1 END AS Value")
                    .SingleAsync() == 1;
                var kinds = hasKindColumn
                    ? await db.Database
                        .SqlQueryRaw<ComponentKindRow>(
                            "SELECT ComponentID AS ComponentId, ComponentKind AS Kind "
                            + "FROM dbo.ProductComponents")
                        .ToListAsync()
                    : new List<ComponentKindRow>();
                var kindById = kinds.ToDictionary(k => k.ComponentId, k => k.Kind);
                components = components
                    .Where(c => !kindById.TryGetValue(c.ComponentId, out var kind)
                                || !string.Equals(kind, ComponentKinds.Material,
                                    StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            catch (Exception ex)
            {
                // عمود غير موجود بعد: كل المكونات قطع تُصوَّر، ولا انهيار.
                _logger.LogWarning(ex, "ComponentKind read failed; including all components.");
            }
        }

        foreach (var line in lines)
        {
            var own = components.Where(c => c.ProductId == line.ProductId).ToList();
            if (own.Count == 0)
            {
                pieces.Add(new StageImagePieceDto
                {
                    ProductId = line.ProductId,
                    ProductName = line.ProductName,
                    ComponentId = null,
                    ComponentName = "المنتج بالكامل",
                    Quantity = 1
                });
            }
            else
            {
                foreach (var component in own)
                {
                    pieces.Add(new StageImagePieceDto
                    {
                        ProductId = line.ProductId,
                        ProductName = line.ProductName,
                        ComponentId = component.ComponentId,
                        ComponentName = component.ComponentName,
                        Quantity = component.Quantity
                    });
                }
            }
        }

        if (pieces.Count == 0)
        {
            // خطة صيانة بلا أمر تنفيذ: خانة واحدة لمنتج أمر الصيانة،
            // بنفس تعريف واجهة الموبايل.
            var stage = await db.ProductionStages.AsNoTracking()
                .FirstOrDefaultAsync(x => x.StageId == stageId);
            var plan = stage == null ? null : await db.ProductionPlans.AsNoTracking()
                .FirstOrDefaultAsync(x => x.PlanId == stage.PlanId);
            if (plan?.MaintenanceId != null)
            {
                var item = await db.DeliveryMaintenanceItems.AsNoTracking()
                    .Where(m => m.MaintenanceId == plan.MaintenanceId && !m.IsVoided)
                    .Select(m => new { m.ProductId })
                    .FirstOrDefaultAsync();
                if (item?.ProductId > 0)
                {
                    var productName = await db.Products.AsNoTracking()
                        .Where(x => x.ProductId == item.ProductId)
                        .Select(x => x.ProductName).FirstOrDefaultAsync();
                    pieces.Add(new StageImagePieceDto
                    {
                        ProductId = item.ProductId.Value,
                        ProductName = string.IsNullOrWhiteSpace(productName) ? "منتج الصيانة" : productName,
                        ComponentId = null,
                        ComponentName = "المنتج بالكامل",
                        Quantity = 1
                    });
                }
            }
        }

        var images = await db.ProductionStageImages.AsNoTracking()
            .Where(i => i.StageId == stageId && i.ImageKind == imageKind)
            .OrderBy(i => i.UploadedAt)
            .Select(i => new
            {
                i.ImageId, i.ProductId, i.ProductName, i.ComponentId, i.ComponentName,
                i.OriginalFileName, i.FileSize, i.MimeType, i.UploadedBy, i.UploadedAt
            })
            .ToListAsync();
        foreach (var image in images)
        {
            var piece = pieces.FirstOrDefault(p =>
                p.ProductId == image.ProductId && p.ComponentId == image.ComponentId)
                ?? pieces.FirstOrDefault(p => p.ProductId == image.ProductId);
            if (piece == null)
            {
                // صورة مسجلة لمنتج لم يعد في بنود الأمر: تبقى ظاهرة بخانتها.
                piece = new StageImagePieceDto
                {
                    ProductId = image.ProductId,
                    ProductName = image.ProductName,
                    ComponentId = image.ComponentId,
                    ComponentName = image.ComponentName,
                    Quantity = 1
                };
                pieces.Add(piece);
            }
            piece.Images.Add(new StageImageDto
            {
                ImageId = image.ImageId,
                OriginalFileName = image.OriginalFileName,
                FileSize = image.FileSize,
                MimeType = image.MimeType,
                UploadedBy = image.UploadedBy,
                UploadedAt = image.UploadedAt
            });
        }
        return pieces;
    }

    public async Task<(bool Success, string Message)> UploadAsync(
        int stageId, string imageKind, int productId, string productName,
        int? componentId, string componentName,
        string originalFileName, byte[] content, string currentUserName)
    {
        if (!await TableReadyAsync())
            return (false, "شغّل سكربت ProductionStageImages.sql مرة واحدة على قاعدة البيانات.");
        if (imageKind is not (CarpentryKind or FinalKind or StageKind))
            return (false, "نوع صور المرحلة غير معروف.");
        if (content == null || content.Length == 0)
            return (false, "الملف فارغ.");
        if (content.Length > MaxFileSize)
            return (false, "حجم الصورة يتجاوز 10 ميجابايت.");

        var safeOriginal = Path.GetFileName(originalFileName ?? "").Trim();
        var ext = Path.GetExtension(safeOriginal);
        if (string.IsNullOrWhiteSpace(safeOriginal) || !AllowedTypes.TryGetValue(ext, out var mimeType))
            return (false, "صورة المرحلة تكون JPG أو PNG أو WebP.");
        if (!ContentMatchesType(content, ext))
            return (false, "محتوى الملف لا يطابق نوعه. أعد رفع صورة صحيحة.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.");
        if (!string.Equals(KindForStage(stage), imageKind, StringComparison.Ordinal))
            return (false, "نوع صور المرحلة لا يطابق المرحلة.");
        // أي صورة في المرحلة مسؤولية مسؤول المرحلة نفسه.
        if (!IsAdmin && stage.WorkerUserId != CurrentUserId)
            return (false, "إرفاق صور المرحلة لمسؤول المرحلة نفسه فقط.");

        var count = await db.ProductionStageImages
            .CountAsync(i => i.StageId == stageId && i.ImageKind == imageKind);
        if (count >= MaxImagesPerStage)
            return (false, $"بلغت المرحلة الحد الأقصى للصور ({MaxImagesPerStage}).");

        var storedName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(FolderFor(stageId), storedName);
        try
        {
            db.ProductionStageImages.Add(new ProductionStageImage
            {
                StageId = stageId,
                ImageKind = imageKind,
                ProductId = productId,
                ProductName = Trim200(productName),
                ComponentId = componentId,
                ComponentName = Trim200(componentName),
                FileName = storedName,
                OriginalFileName = safeOriginal.Length > 300 ? safeOriginal[..300] : safeOriginal,
                FileSize = content.Length,
                ImageContent = content,
                MimeType = mimeType,
                UploadedBy = currentUserName,
                UploadedAt = DateTime.Now
            });
            await db.SaveChangesAsync();
        }
        catch
        {
            throw;
        }
        // نسخة ملف محلية اختيارية للتوافق القديم؛ قاعدة البيانات هي الأصل
        // المشترك، وفشل القرص المحلي لا يُسقط صورة محفوظة فيها.
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllBytesAsync(fullPath, content);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Stage image local copy failed for stage {StageId}.", stageId);
        }

        // صورة رُفعت بعد اكتمال الاعتمادات: الإشعار يخرج الآن، ومرة واحدة.
        await NotifyIfCompleteAsync(stageId, currentUserName);
        return (true, "تم إرفاق صورة المرحلة.");
    }

    public async Task<(bool Success, string Message)> DeleteAsync(int imageId)
    {
        if (!await TableReadyAsync())
            return (false, "شغّل سكربت ProductionStageImages.sql مرة واحدة على قاعدة البيانات.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var image = await db.ProductionStageImages
            .FirstOrDefaultAsync(i => i.ImageId == imageId);
        if (image == null) return (false, "الصورة غير موجودة.");
        var stage = await db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StageId == image.StageId);
        if (!IsAdmin && stage?.WorkerUserId != CurrentUserId)
            return (false, "حذف صورة المرحلة لمسؤول المرحلة أو الأدمن فقط.");

        var fullPath = Path.Combine(FolderFor(image.StageId), image.FileName);
        db.ProductionStageImages.Remove(image);
        await db.SaveChangesAsync();
        try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { }
        return (true, "تم حذف الصورة.");
    }

    public async Task<(byte[] Content, string MimeType, string FileName)?> GetImageFileAsync(int imageId)
    {
        if (!await TableReadyAsync()) return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var image = await db.ProductionStageImages.AsNoTracking()
            .FirstOrDefaultAsync(i => i.ImageId == imageId);
        if (image == null) return null;
        if (!await CanViewStageAsync(db, image.StageId)) return null;
        if (image.ImageContent is { Length: > 0 })
            return (image.ImageContent, image.MimeType, image.OriginalFileName);
        var fullPath = Path.Combine(FolderFor(image.StageId), image.FileName);
        if (!File.Exists(fullPath)) return null;
        var content = await File.ReadAllBytesAsync(fullPath);
        // ترحيل صورة قديمة من قرص هذا الخادم إلى قاعدة البيانات المشتركة.
        try
        {
            var tracked = await db.ProductionStageImages.FirstAsync(i => i.ImageId == imageId);
            tracked.ImageContent = content;
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Stage image backfill failed for image {ImageId}.", imageId);
        }
        return (content, image.MimeType, image.OriginalFileName);
    }

    public async Task NotifyIfCompleteAsync(int stageId, string createdBy)
    {
        try
        {
            if (!await TableReadyAsync()) return;
            await using var db = await _dbFactory.CreateDbContextAsync();
            var stage = await db.ProductionStages.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StageId == stageId);
            if (stage == null) return;
            var kind = KindForStage(stage);
            // الإشعارات للنجارة والجودة-البروفا فقط؛ باقي المراحل صور بلا إشعار.
            if (kind == StageKind) return;
            // الاعتماد والإنهاء: منتهية والاعتمادات الأربعة كاملة.
            var fullyClosed = stage.Status == "Done"
                && stage.QualityStatus == "Approved"
                && stage.ProductionApprovedAt.HasValue
                && stage.FactoryApprovedAt.HasValue
                && stage.ExecutionApprovedAt.HasValue;
            if (!fullyClosed) return;
            var hasImages = await db.ProductionStageImages
                .AnyAsync(i => i.StageId == stageId && i.ImageKind == kind);
            if (!hasImages) return;

            var plan = await db.ProductionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId);
            if (plan == null) return;
            var order = await db.ExecutionOrders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.ExecutionOrderId == plan.ExecutionOrderId);
            var invoice = order == null ? null : await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == order.TransactionId)
                .Select(t => new { t.PartyId, t.ReferenceNumber })
                .FirstOrDefaultAsync();
            var client = invoice == null ? "العميل" : await db.Parties.AsNoTracking()
                .Where(p => p.PartyId == invoice.PartyId)
                .Select(p => p.PartyName)
                .FirstOrDefaultAsync() ?? "العميل";
            var invoiceText = string.IsNullOrWhiteSpace(invoice?.ReferenceNumber)
                ? "" : $" · فاتورة {invoice.ReferenceNumber}";
            var orderText = $"EXE-{plan.ExecutionOrderId:D5}";
            // رابط الإشعار: مسار الخطة يقبل رقم أمر التنفيذ، ومسار خطة
            // الصيانة يقبل رقم الخطة — لا رقم المرحلة في أيٍّ منهما.
            var isMaintenance = plan.PlanKind == MaintenanceStagePlanService.KindMaintenance;
            var noticeForm = isMaintenance ? "factory/maintenance-plans" : "factory/production-plans";
            var noticeTable = isMaintenance ? "ProductionPlans" : "ExecutionOrders";
            var noticeId = isMaintenance ? plan.PlanId : plan.ExecutionOrderId;

            // التحصيل: المبيعات والمحاسب ومدير الحسابات — مرة واحدة.
            if (await ClaimNoticeAsync(db, stageId, "Collection", createdBy))
            {
                var message = kind == CarpentryKind
                    ? $"تم إرفاق صور مرحلة النجارة، برجاء متابعة العميل للتحصيل. العميل {client}{invoiceText} · أمر تنفيذ {orderText}."
                    : $"تم إرفاق صور المنتج النهائي، برجاء متابعة العميل للتحصيل. العميل {client}{invoiceText} · أمر تنفيذ {orderText}.";
                var title = kind == CarpentryKind ? "صور مرحلة النجارة" : "صور المنتج النهائي";
                foreach (var role in new[]
                         {
                             SystemRoles.Sales, SystemRoles.SalesManager,
                             SystemRoles.Account, SystemRoles.AccountManager
                         })
                {
                    await _notify.NotifyRoleAsync(title, message, role, createdBy,
                        noticeForm, noticeTable, noticeId);
                }
            }

            // التسليم عند الجودة-البروفا: مسؤول التسليمات ومدير الإنتاج ومدير المصنع.
            if (kind == FinalKind && await ClaimNoticeAsync(db, stageId, "Delivery", createdBy))
            {
                var message = $"تم إرفاق صور المنتج النهائي واعتماد مرحلة الجودة-البروفا، برجاء متابعة التسليم. العميل {client}{invoiceText} · أمر تنفيذ {orderText}.";
                foreach (var role in new[]
                         {
                             SystemRoles.DeliveryOfficer,
                             SystemRoles.ProductionManager,
                             SystemRoles.FactoryManager
                         })
                {
                    await _notify.NotifyRoleAsync("متابعة التسليم", message, role, createdBy,
                        noticeForm, noticeTable, noticeId);
                }
            }
        }
        catch
        {
            // إشعار الصور لا يُسقط الاعتماد نفسه أبدًا.
        }
    }

    // حجز الإشعار قبل إرساله: القيد الفريد على (المرحلة + النوع) يجعل
    // الإرسال مرة واحدة حتى مع إعادة الاعتماد أو رفع صور إضافية.
    private static async Task<bool> ClaimNoticeAsync(
        db24804Context db, int stageId, string noticeKind, string createdBy)
    {
        var exists = await db.ProductionStageImageNotices
            .AnyAsync(n => n.StageId == stageId && n.NoticeKind == noticeKind);
        if (exists) return false;
        db.ProductionStageImageNotices.Add(new ProductionStageImageNotice
        {
            StageId = stageId,
            NoticeKind = noticeKind,
            SentAt = DateTime.Now,
            SentBy = createdBy
        });
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    private static string Trim200(string? value)
    {
        var text = (value ?? "").Trim();
        return text.Length > 200 ? text[..200] : text;
    }

    private static bool ContentMatchesType(byte[] content, string ext)
    {
        if (content.Length < 12) return false;
        return ext.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF,
            ".png" => content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47,
            ".webp" => content[0] == 0x52 && content[1] == 0x49 && content[2] == 0x46 && content[3] == 0x46
                       && content[8] == 0x57 && content[9] == 0x45 && content[10] == 0x42 && content[11] == 0x50,
            _ => false
        };
    }
}

// صف قراءة ComponentKind الخام (غير مربوط في EF).
public class ComponentKindRow
{
    public int ComponentId { get; set; }
    public string? Kind { get; set; }
}
