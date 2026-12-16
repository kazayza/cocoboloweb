using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IProductionStageImageService
{
    // خانات القطع (مكوّن/قطعة داخل كل منتج في أمر التنفيذ) مع صورها في
    // هذه المرحلة. قائمة فارغة إن لم تُشغَّل سكربتات البرنامج بعد.
    Task<List<StageImagePieceDto>> GetPiecesAsync(int stageId, int executionOrderId, string imageKind);

    Task<bool> TableReadyAsync();

    // الرفع لمسؤول المرحلة نفسه (أو الأدمن) فقط.
    Task<(bool Success, string Message)> UploadAsync(
        int stageId, string imageKind, int productId, string productName,
        int? componentId, string componentName,
        string originalFileName, byte[] content, string currentUserName);

    // الحذف لمسؤول المرحلة أو الأدمن فقط.
    Task<(bool Success, string Message)> DeleteAsync(int imageId);

    // فتح الصورة من نقطة التنزيل المحروسة — بوابة الرؤية داخل الخدمة.
    Task<(byte[] Content, string MimeType, string FileName)?> GetImageFileAsync(int imageId);

    // عند اعتماد المرحلة وإنهائها (الاعتمادات الأربعة كاملة) والصور
    // مرفقة: إشعار التحصيل للمبيعات والمحاسب ومدير الحسابات، وعند
    // التغليف إشعار تسليم إضافي. مرة واحدة لكل مرحلة، وبلا مبالغ.
    Task NotifyIfCompleteAsync(int stageId, string createdBy);
}
