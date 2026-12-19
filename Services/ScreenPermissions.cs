using System.Security.Claims;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// صلاحيات شاشات المصنع (قرار المالك 2026-12-19): تُمنح للشخص لا للدور من
/// شاشة ربط الصلاحيات، وتُولّد عند الدخول كمطالبات Permission مثل باقي
/// صلاحيات الشاشات. كلها عرض فقط، ولا تفتح أي مبلغ أو تكلفة أو جزاء:
/// تلك تبقى ببوابات أصحابها القائمة دون أي توسيع.
/// </summary>
public static class ScreenPermissions
{
    /// <summary>ورقة الجوب أوردر نفسها — مستقلة عن frm_JobOrders (قائمة أوامر التشغيل).</summary>
    public const string JobOrderSheetView = "frm_JobOrderSheet:View";

    /// <summary>خطط الإنتاج ومتابعة المراحل — عرض ومتابعة فقط.</summary>
    public const string ProductionPlansView = "frm_ProductionPlans:View";

    /// <summary>مركز تقارير المصنع — التقارير التشغيلية فقط؛ الربحية والتكلفة والجزاءات وأسعار الخامات لأصحابها.</summary>
    public const string FactoryReportsView = "frm_FactoryReports:View";

    public static bool Has(ClaimsPrincipal? user, string claim)
        => user?.Identity?.IsAuthenticated == true && user.HasClaim("Permission", claim);
}
