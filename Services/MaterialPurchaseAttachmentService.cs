using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// مرفقات فواتير شراء الخامات على نمط مرفقات الشكاوى (ملف على القرص + صف في
/// قاعدة البيانات)، مع فارق مقصود: المجلد خارج مجلد الويب (App_Data) حتى لا
/// يفتح الملف برابط مباشر؛ الفتح الوحيد من نقطة تنزيل تفحص بوابة رؤية
/// فواتير شراء الخامات. المعرض لا يرى المرفق ولا يعرف بوجوده.
/// </summary>
public class MaterialPurchaseAttachmentService : IMaterialPurchaseAttachmentService
{
    /// <summary>الحد الأقصى لحجم المرفق الواحد — نفس حد مرفقات الشكاوى.</summary>
    public const long MaxFileSize = 10 * 1024 * 1024;

    private const int MaxAttachmentsPerInvoice = 20;

    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".pdf"] = "application/pdf",
    };

    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;
    private readonly IWebHostEnvironment _env;

    public MaterialPurchaseAttachmentService(
        db24804Context db, IHttpContextAccessor http, IWebHostEnvironment env)
    {
        _db = db;
        _http = http;
        _env = env;
    }

    private ClaimsPrincipal? CurrentUser => _http.HttpContext?.User;

    private string FolderFor(int invoiceId) => Path.Combine(
        _env.ContentRootPath, "App_Data", "material-purchase-attachments", invoiceId.ToString());

    public async Task<List<MaterialPurchaseAttachmentDto>> GetAttachmentsAsync(int invoiceId)
    {
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser))
            return new List<MaterialPurchaseAttachmentDto>();

        return await _db.MaterialPurchaseInvoiceAttachments.AsNoTracking()
            .Where(a => a.InvoiceId == invoiceId)
            .OrderBy(a => a.UploadedAt)
            .Select(a => new MaterialPurchaseAttachmentDto
            {
                AttachmentId = a.AttachmentId,
                InvoiceId = a.InvoiceId,
                OriginalFileName = a.OriginalFileName,
                FileSize = a.FileSize,
                MimeType = a.MimeType,
                UploadedBy = a.UploadedBy,
                UploadedAt = a.UploadedAt
            })
            .ToListAsync();
    }

    public async Task<(bool Success, string Message, int? AttachmentId)> UploadAttachmentAsync(
        int invoiceId, string originalFileName, byte[] content, string currentUserName)
    {
        // الرفع لمن يرى الفاتورة أصلًا (المصنع ومدير الحسابات والمحاسب والأدمن)،
        // ويجوز بعد الاستلام لأن ورقة المورّد قد تصل متأخرة.
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser))
            return (false, MaterialGates.DeniedMessage, null);

        if (content == null || content.Length == 0)
            return (false, "الملف فارغ.", null);
        if (content.Length > MaxFileSize)
            return (false, "حجم المرفق يتجاوز 10 ميجابايت.", null);

        var safeOriginal = Path.GetFileName(originalFileName ?? "").Trim();
        var ext = Path.GetExtension(safeOriginal);
        if (string.IsNullOrWhiteSpace(safeOriginal) || !AllowedTypes.TryGetValue(ext, out var mimeType))
            return (false, "نوع المرفق غير مسموح. المسموح: صورة JPG أو PNG أو WebP، أو ملف PDF.", null);
        if (!ContentMatchesType(content, ext))
            return (false, "محتوى الملف لا يطابق نوعه. أعد رفع صورة أو ملف PDF صحيح.", null);

        var invoiceExists = await _db.MaterialPurchaseInvoices
            .AnyAsync(i => i.InvoiceId == invoiceId);
        if (!invoiceExists)
            return (false, "فاتورة شراء الخامات غير موجودة.", null);

        var count = await _db.MaterialPurchaseInvoiceAttachments
            .CountAsync(a => a.InvoiceId == invoiceId);
        if (count >= MaxAttachmentsPerInvoice)
            return (false, $"بلغت الفاتورة الحد الأقصى للمرفقات ({MaxAttachmentsPerInvoice}).", null);

        var storedName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var folder = FolderFor(invoiceId);
        Directory.CreateDirectory(folder);
        var fullPath = Path.Combine(folder, storedName);
        await File.WriteAllBytesAsync(fullPath, content);

        try
        {
            var attachment = new MaterialPurchaseInvoiceAttachment
            {
                InvoiceId = invoiceId,
                FileName = storedName,
                OriginalFileName = safeOriginal.Length > 300 ? safeOriginal[..300] : safeOriginal,
                FileSize = content.Length,
                MimeType = mimeType,
                UploadedBy = currentUserName,
                UploadedAt = DateTime.Now
            };
            _db.MaterialPurchaseInvoiceAttachments.Add(attachment);
            await _db.SaveChangesAsync();
            return (true, "تم رفع المرفق بنجاح.", attachment.AttachmentId);
        }
        catch
        {
            try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { }
            throw;
        }
    }

    public async Task<(bool Success, string Message)> DeleteAttachmentAsync(int attachmentId)
    {
        if (!MaterialGates.CanDeletePurchaseAttachment(CurrentUser))
            return (false, "حذف مرفق فاتورة شراء الخامات للأدمن فقط.");

        var attachment = await _db.MaterialPurchaseInvoiceAttachments
            .FirstOrDefaultAsync(a => a.AttachmentId == attachmentId);
        if (attachment == null)
            return (false, "المرفق غير موجود.");

        var fullPath = Path.Combine(FolderFor(attachment.InvoiceId), attachment.FileName);
        _db.MaterialPurchaseInvoiceAttachments.Remove(attachment);
        await _db.SaveChangesAsync();
        try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { }
        return (true, "تم حذف المرفق.");
    }

    public async Task<(byte[] Content, string MimeType, string FileName)?> GetAttachmentFileAsync(int attachmentId)
    {
        // البوابة نفسها على التنزيل والمعاينة — لا فتح برابط مباشر.
        if (!MaterialGates.CanViewPurchaseInvoices(CurrentUser))
            return null;

        var attachment = await _db.MaterialPurchaseInvoiceAttachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.AttachmentId == attachmentId);
        if (attachment == null)
            return null;

        // اسم الملف المحفوظ مولَّد من النظام؛ التحقق يمنع أي خروج عن المجلد.
        var storedName = Path.GetFileName(attachment.FileName);
        var fullPath = Path.Combine(FolderFor(attachment.InvoiceId), storedName);
        if (!File.Exists(fullPath))
            return null;

        var content = await File.ReadAllBytesAsync(fullPath);
        return (content, attachment.MimeType, attachment.OriginalFileName);
    }

    /// <summary>فحص بصمة بداية الملف حتى لا يُرفع ملف متنكّر في صورة أو PDF.</summary>
    private static bool ContentMatchesType(byte[] content, string ext)
    {
        return ext.ToLowerInvariant() switch
        {
            ".pdf" => content.Length >= 4
                      && content[0] == (byte)'%' && content[1] == (byte)'P'
                      && content[2] == (byte)'D' && content[3] == (byte)'F',
            ".jpg" or ".jpeg" => content.Length >= 3
                      && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF,
            ".png" => content.Length >= 8
                      && content[0] == 0x89 && content[1] == (byte)'P'
                      && content[2] == (byte)'N' && content[3] == (byte)'G',
            ".webp" => content.Length >= 12
                      && content[0] == (byte)'R' && content[1] == (byte)'I'
                      && content[2] == (byte)'F' && content[3] == (byte)'F'
                      && content[8] == (byte)'W' && content[9] == (byte)'E'
                      && content[10] == (byte)'B' && content[11] == (byte)'P',
            _ => false
        };
    }
}
