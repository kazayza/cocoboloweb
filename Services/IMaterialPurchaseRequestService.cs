using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// طلب شراء الخامات: جهة طالبة تنشئ بنودًا موزعة على جوب أوردرات/مخزون عام،
/// صلاحية المصنع فقط تراجع، ومدير الحسابات أو الأدمن يعتمد الكميات تفصيليًا
/// (قد تقل عن المطلوب)، ثم تُربط به فاتورة شراء الخامات بسقف المعتمد.
/// كميات فقط — لا أسعار هنا، والمعرض والمبيعات خارج كل بوابة.
/// </summary>
public interface IMaterialPurchaseRequestService
{
    Task<List<MaterialPurchaseRequestListDto>> GetRequestsAsync(string? status = null);
    Task<MaterialPurchaseRequestDto?> GetRequestAsync(int requestId);
    Task<MaterialPurchaseRequestOptionsDto> GetOptionsAsync();

    /// <summary>حفظ مسودة الطالب، أو تعديل المصنع أثناء المراجعة.</summary>
    Task<(bool Success, string Message, int? RequestId)> SaveAsync(MaterialPurchaseRequestDto dto, string currentUserName);
    /// <summary>إرسال المسودة إلى صلاحية المصنع.</summary>
    Task<(bool Success, string Message)> SubmitAsync(int requestId, string currentUserName);
    /// <summary>مراجعة المصنع: تمرير لاعتماد مدير الحسابات أو رفض بسبب.</summary>
    Task<(bool Success, string Message)> FactoryReviewAsync(int requestId, bool pass, string? note, string currentUserName);
    /// <summary>اعتماد الكميات تفصيليًا لكل توزيع (0 ≤ معتمد ≤ مطلوب) وسبب رفض البند الصفري.</summary>
    Task<(bool Success, string Message)> ApproveAsync(MaterialPurchaseRequestDto dto, string currentUserName);
    /// <summary>رفض الطلب كله بسبب — مدير الحسابات أو الأدمن.</summary>
    Task<(bool Success, string Message)> RejectAsync(int requestId, string reason, string currentUserName);
    Task<(bool Success, string Message)> CancelAsync(int requestId, string currentUserName);
}
