using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// صرف خامات المراحل: صاحب المرحلة يطلب، وأمين مخزن الخامات يسلّم فيُخصم
/// الرصيد، والفائض يُرتجع فيُضاف. كل النماذج كميات فقط — لا أسعار.
/// </summary>
public interface IMaterialIssueService
{
    /// <summary>خيارات نموذج طلب الصرف لمرحلة (المتوقع والكتالوج والمخازن والأرصدة).</summary>
    Task<MaterialIssueOptionsDto> GetRequestOptionsAsync(int stageId);

    /// <summary>إنشاء طلب صرف — صاحب المرحلة أو طاقم إدارة الإنتاج.</summary>
    Task<(bool Success, string Message, int? IssueRequestId)> CreateRequestAsync(
        int stageId, int? expectedRequestId, int materialId, int warehouseId,
        decimal quantity, string? note, string currentUserName);

    /// <summary>طلبات الصرف (المعلّقة أولًا) لقائمة أمين المخزن والتقرير.</summary>
    Task<List<MaterialIssueRequestDto>> GetRequestsAsync(string? status = null);

    /// <summary>طلبات صرف مرحلة واحدة لعرضها على بطاقة المرحلة في الخطة.</summary>
    Task<List<MaterialIssueRequestDto>> GetStageRequestsAsync(int stageId);

    /// <summary>تسليم أمين المخزن: خصم الرصيد وكتابة حركة الخروج وسجل الصرف في عملية واحدة.</summary>
    Task<(bool Success, string Message)> DeliverRequestAsync(int issueRequestId, string currentUserName);

    Task<(bool Success, string Message)> RejectRequestAsync(
        int issueRequestId, string? note, string currentUserName);

    Task<(bool Success, string Message)> CancelRequestAsync(int issueRequestId, string currentUserName);

    /// <summary>ارتجاع فائض إلى مخزن الخامات — أمين المخزن والمصنع والأدمن.</summary>
    Task<(bool Success, string Message)> ReturnIssueAsync(
        int issueId, decimal quantity, string? note, string currentUserName);

    /// <summary>تقرير المتوقع والمصروف والمتبقي والمرتجع لكل أمر ومرحلة.</summary>
    Task<List<MaterialIssueReportRowDto>> GetReportAsync(int? executionOrderId = null);

    /// <summary>سجلات الصرف المسلَّمة القابلة للارتجاع (الأحدث أولًا).</summary>
    Task<List<MaterialDeliveredIssueDto>> GetDeliveredIssuesAsync(int max = 100);

    /// <summary>صرف سابق غير مرتبط بخامة متوقعة — للعرض في التقرير دون خلطه بالمرتبط.</summary>
    Task<List<MaterialLegacyIssueDto>> GetLegacyIssuesAsync(int max = 100);

    /// <summary>ربط يدوي لخامة متوقعة غير مرتبطة بخامة من الكتالوج.</summary>
    Task<(bool Success, string Message)> MapExpectedMaterialAsync(
        int expectedRequestId, int materialId, string currentUserName);
}
