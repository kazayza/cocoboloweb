using System.Security.Claims;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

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

    /// <summary>
    /// مهام مهندسي الجوب أوردر وصوره (2026-12-25): العرض وحده يفتح كل
    /// الأوامر قراءة فقط، والتعديل وحده لا يتجاوز إسناد المهندس؛ التعديل
    /// الفعلي للمسند أو مدير المصنع أو مدير الإنتاج أو الأدمن خادميًا.
    /// لا أسعار في الشاشة بأي صلاحية.
    /// </summary>
    public const string EngineerTasksView = "frm_EngineerTasks:View";
    public const string EngineerTasksEdit = "frm_EngineerTasks:Edit";

    /// <summary>صيانة التسليمات — العرض يفتح الشاشة فقط؛ التكلفة والجزاء وتجاوز السداد لأصحابها.</summary>
    public const string DeliveryMaintenanceView = "frmDeliveryMaintenance:View";

    /// <summary>إدارة «ما الجديد والمناسبات» — العرض يفتح شاشة الإدارة، والتعديل ينشئ ويوقف الإعلانات والتهنئات.</summary>
    public const string AnnouncementsView = "frm_Announcements:View";
    public const string AnnouncementsEdit = "frm_Announcements:Edit";

    /// <summary>
    /// استخدام المساعد الذكي زكي — العرض يفتح الزر واللوحة والسؤال ضمن
    /// صلاحيات المستخدم الأصلية. التعديل محفوظ لتنفيذ مستقبلي بعد تأكيد
    /// المستخدم، ولا يمنح الآن أي تنفيذ أو أداة إضافية؛ ومن مُنح التعديل
    /// وحده يستطيع السؤال كالعرض حتى لا يحتاج منحين لاستخدام واحد.
    /// </summary>
    public const string ZakiAssistantView = "frm_ZakiAssistant:View";
    public const string ZakiAssistantEdit = "frm_ZakiAssistant:Edit";

    /// <summary>الأدمن يستخدم زكي بدوره؛ غيره يحتاج عرضًا أو تعديلًا صريحًا.</summary>
    public static bool CanUseZaki(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true
           && (user.IsInRole("Admin") || Has(user, ZakiAssistantView) || Has(user, ZakiAssistantEdit));

    public static bool Has(ClaimsPrincipal? user, string claim)
        => user?.Identity?.IsAuthenticated == true && user.HasClaim("Permission", claim);

    /// <summary>
    /// يضمن وجود صلاحية مركز تقارير المصنع في جدول الصلاحيات حتى تظهر في
    /// شاشة الربط وتُمنح لمستخدمين محددين (عرض فقط: frm_FactoryReports:View).
    /// إضافة فقط وآمن للتكرار، ولا يمنحها لأي مستخدم تلقائيًا.
    /// </summary>
    public static async Task EnsureFactoryReportsPermissionAsync(db24804Context db)
    {
        var byForm = await db.Permissions.FirstOrDefaultAsync(p => p.FormName == "frm_FactoryReports");
        if (byForm != null) return;

        var byName = await db.Permissions.FirstOrDefaultAsync(p => p.PermissionName == "مركز تقارير المصنع");
        if (byName != null)
        {
            byName.FormName = "frm_FactoryReports";
            byName.Category = "Reports";
            byName.Description = "التقارير التشغيلية فقط — الربحية والتكلفة والجزاءات وأسعار الخامات لأصحابها";
        }
        else
        {
            db.Permissions.Add(new Permission
            {
                PermissionName = "مركز تقارير المصنع",
                Description = "التقارير التشغيلية فقط — الربحية والتكلفة والجزاءات وأسعار الخامات لأصحابها",
                Category = "Reports",
                FormName = "frm_FactoryReports",
                CreatedBy = "system",
                CreatedAt = DateTime.Now
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// يضمن وجود صلاحية شاشة «صيانة التسليمات» في جدول الصلاحيات حتى تظهر
    /// في شاشة الربط وتُمنح لمستخدمين محددين (عرض: frmDeliveryMaintenance:View،
    /// وتعديلها يفتح انتقالات الصيانة ببوابتها القائمة). نفس صف سكربت
    /// Database/DeliveryMaintenancePermission.sql حرفيًا، إضافة فقط وآمن
    /// للتكرار، ولا يمنحها لأي مستخدم تلقائيًا.
    /// </summary>
    public static async Task EnsureDeliveryMaintenancePermissionAsync(db24804Context db)
    {
        var byForm = await db.Permissions.FirstOrDefaultAsync(p => p.FormName == "frmDeliveryMaintenance");
        if (byForm != null) return;

        var byName = await db.Permissions.FirstOrDefaultAsync(p => p.PermissionName == "صيانة التسليمات");
        if (byName != null)
        {
            byName.FormName = "frmDeliveryMaintenance";
            byName.Category = "Forms";
            byName.Description = "عرض شاشة صيانة التسليمات فقط — التكلفة والجزاء وتجاوز السداد لأصحابها";
        }
        else
        {
            db.Permissions.Add(new Permission
            {
                PermissionName = "صيانة التسليمات",
                Description = "عرض شاشة صيانة التسليمات فقط — التكلفة والجزاء وتجاوز السداد لأصحابها",
                Category = "Forms",
                FormName = "frmDeliveryMaintenance",
                CreatedBy = "system",
                CreatedAt = DateTime.Now
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// يضمن وجود صلاحية إدارة «ما الجديد والمناسبات» (frm_Announcements)
    /// حتى تظهر في شاشة الربط وتُمنح لمستخدمين محددين. إضافة فقط وآمن
    /// للتكرار، ولا يمنحها لأي مستخدم تلقائيًا؛ الأدمن يديرها بدوره.
    /// </summary>
    public static async Task EnsureAnnouncementsPermissionAsync(db24804Context db)
    {
        var byForm = await db.Permissions.FirstOrDefaultAsync(p => p.FormName == "frm_Announcements");
        if (byForm != null) return;

        var byName = await db.Permissions.FirstOrDefaultAsync(p => p.PermissionName == "ما الجديد والمناسبات");
        if (byName != null)
        {
            byName.FormName = "frm_Announcements";
            byName.Category = "Forms";
            byName.Description = "إدارة إعلانات ما الجديد وتهنئات المناسبات وعيد ميلاد الموظف";
        }
        else
        {
            db.Permissions.Add(new Permission
            {
                PermissionName = "ما الجديد والمناسبات",
                Description = "إدارة إعلانات ما الجديد وتهنئات المناسبات وعيد ميلاد الموظف",
                Category = "Forms",
                FormName = "frm_Announcements",
                CreatedBy = "system",
                CreatedAt = DateTime.Now
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// يضمن وجود صلاحية «المساعد الذكي زكي» (frm_ZakiAssistant) حتى تظهر
    /// في شاشة الربط وتُمنح لمستخدمين محددين. إضافة فقط وآمن للتكرار،
    /// ولا يمنحها لأي مستخدم تلقائيًا؛ الأدمن يستخدم زكي بدوره.
    /// </summary>
    public static async Task EnsureZakiAssistantPermissionAsync(db24804Context db)
    {
        var byForm = await db.Permissions.FirstOrDefaultAsync(p => p.FormName == "frm_ZakiAssistant");
        if (byForm != null)
        {
            // توحيد الاسم الظاهر للصف الموجود أصلًا (كان «Zaki مساعد الشركة الزكى»
            // فلا يجده بحث «المساعد الذكي زكي») — الاسم والوصف فقط،
            // بلا مساس بـFormName أو أي منح قائم.
            if (byForm.PermissionName != "المساعد الذكي زكي")
            {
                byForm.PermissionName = "المساعد الذكي زكي";
                byForm.Description = "استخدام المساعد الذكي زكي والسؤال ضمن صلاحيات المستخدم الأصلية؛ التعديل محفوظ لتنفيذ مستقبلي بعد التأكيد";
                await db.SaveChangesAsync();
            }
            return;
        }

        var byName = await db.Permissions.FirstOrDefaultAsync(p => p.PermissionName == "المساعد الذكي زكي");
        if (byName != null)
        {
            byName.FormName = "frm_ZakiAssistant";
            byName.Category = "Forms";
            byName.Description = "استخدام المساعد الذكي زكي والسؤال ضمن صلاحيات المستخدم الأصلية؛ التعديل محفوظ لتنفيذ مستقبلي بعد التأكيد";
        }
        else
        {
            db.Permissions.Add(new Permission
            {
                PermissionName = "المساعد الذكي زكي",
                Description = "استخدام المساعد الذكي زكي والسؤال ضمن صلاحيات المستخدم الأصلية؛ التعديل محفوظ لتنفيذ مستقبلي بعد التأكيد",
                Category = "Forms",
                FormName = "frm_ZakiAssistant",
                CreatedBy = "system",
                CreatedAt = DateTime.Now
            });
        }
        await db.SaveChangesAsync();
    }
}
