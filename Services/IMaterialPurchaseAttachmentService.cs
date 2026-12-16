using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// مرفقات فواتير شراء الخامات (صورة فاتورة المورّد).
/// بوابة كل عملية هي بوابة عرض فواتير شراء الخامات نفسها، والحذف للأدمن فقط.
/// الملفات خارج مجلد الويب، ولا تُفتح إلا من نقطة التنزيل المحروسة.
/// </summary>
public interface IMaterialPurchaseAttachmentService
{
    Task<List<MaterialPurchaseAttachmentDto>> GetAttachmentsAsync(int invoiceId);

    Task<(bool Success, string Message, int? AttachmentId)> UploadAttachmentAsync(
        int invoiceId, string originalFileName, byte[] content, string currentUserName);

    Task<(bool Success, string Message)> DeleteAttachmentAsync(int attachmentId);

    /// <summary>محتوى المرفق للمعاينة أو التنزيل — يرجع لا شيء لغير المصرَّح له.</summary>
    Task<(byte[] Content, string MimeType, string FileName)?> GetAttachmentFileAsync(int attachmentId);
}
