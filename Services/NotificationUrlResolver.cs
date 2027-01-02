using COCOBOLOERPNEW.Models;

namespace COCOBOLOERPNEW.Services;

/// <summary>وجهة الإشعار واحدة للجرس وصفحة الإشعارات حتى لا يفتح
/// الإشعار نفسه شاشتين مختلفتين بحسب مكان الضغط.</summary>
public static class NotificationUrlResolver
{
    public static string? Resolve(Notification notif)
    {
        if (string.Equals(notif.RelatedTable, "LeadsCRM", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(notif.FormName, "crm/leads/details", StringComparison.OrdinalIgnoreCase) && notif.RelatedId.HasValue)
                return $"/crm/leads/{notif.RelatedId.Value}";

            if (string.Equals(notif.FormName, "crm/leads/my", StringComparison.OrdinalIgnoreCase))
                return "/crm/leads/my";

            return "/crm/leads";
        }

        // 🗂️ التكليفات العامة تفتح في «مهامي» على تبويب التكليفات العامة
        // وحوار التكليف نفسه. الإشعارات القديمة المخزنة على مسار التكليفات
        // العامة السابق تصل إلى الوجهة نفسها.
        if ((string.Equals(notif.RelatedTable, "CRM_Tasks", StringComparison.OrdinalIgnoreCase)
                || string.Equals(notif.FormName, "crm/general-tasks", StringComparison.OrdinalIgnoreCase)
                || string.Equals(notif.FormName, "my-tasks", StringComparison.OrdinalIgnoreCase))
            && notif.RelatedId.HasValue)
            return $"/my-tasks?tab=general&taskId={notif.RelatedId.Value}";

        if (string.Equals(notif.RelatedTable, "PayrollRuns", StringComparison.OrdinalIgnoreCase) && notif.RelatedId.HasValue)
            return $"/hr/payroll/run/{notif.RelatedId.Value}";

        if (string.Equals(notif.RelatedTable, "AdditionalCharges", StringComparison.OrdinalIgnoreCase) && notif.RelatedId.HasValue)
            return $"/additional-charges/{notif.RelatedId.Value}/edit";

        if (string.Equals(notif.RelatedTable, "Payments", StringComparison.OrdinalIgnoreCase))
        {
            if ((notif.Title?.Contains("إلغاء") ?? false) || (notif.Message?.Contains("إلغاء") ?? false))
                return "/payments";

            if (notif.RelatedId.HasValue)
                return $"/payments/{notif.RelatedId.Value}/receipt";

            return "/payments";
        }

        if (string.Equals(notif.RelatedTable, "Payroll", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(notif.FormName, "frm_PayrollPayment", StringComparison.OrdinalIgnoreCase))
                return "/hr/payroll/bonuses";

            if (string.Equals(notif.FormName, "frm_Payroll", StringComparison.OrdinalIgnoreCase))
                return "/hr/payroll";
        }

        if (string.Equals(notif.RelatedTable, "OpportunityClosureApprovalRequests", StringComparison.OrdinalIgnoreCase)
            || string.Equals(notif.FormName, "crm/opportunities/closure-requests", StringComparison.OrdinalIgnoreCase))
            return "/crm/opportunities/closure-requests";

        // (12-H21) قرار اعتماد/رفض طلب الموظف → صفحة طلباتي (صاحب الطلب)
        if (string.Equals(notif.FormName, "my-exemptions", StringComparison.OrdinalIgnoreCase))
            return "/my-exemptions";

        // (12-H21) الاستثناءات: إشعارات المديرين (طلب جديد / اعتماد مباشر) → شاشة الاستثناءات
        if (string.Equals(notif.RelatedTable, "DailyExemptions", StringComparison.OrdinalIgnoreCase)
            || string.Equals(notif.FormName, "frmDailyExemptions", StringComparison.OrdinalIgnoreCase))
            return "/hr/exemptions";

        // الجزاءات: إشعارات الاعتماد/الرفض/الجزاء المعلق وجزاء تأخر
        // المرحلة (حتى القديمة المخزنة على مسار الخطة) → شاشة الجزاءات
        if (string.Equals(notif.RelatedTable, "EmployeePenalties", StringComparison.OrdinalIgnoreCase)
            || string.Equals(notif.FormName, "frm_EmployeePenalties", StringComparison.OrdinalIgnoreCase)
            || (notif.Title?.Contains("جزاء") ?? false))
            return "/hr/penalties";

        if (string.IsNullOrWhiteSpace(notif.FormName))
            return null;

        var form = notif.FormName.Trim().TrimStart('/');

        // شاشة مركز المراجعة أُلغيت: إشعاراتها القديمة تذهب إلى صفحة
        // التحويل التي تحسم العميل من الفاتورة وتفتح الجوب أوردر نفسه.
        if (form.StartsWith("factory/job-order-review-center", StringComparison.OrdinalIgnoreCase)
            || form.StartsWith("factory/engineer-tasks", StringComparison.OrdinalIgnoreCase))
        {
            var tail = form.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (tail.Length >= 3 && int.TryParse(tail[2], out var legacyInvoiceId) && legacyInvoiceId > 0)
                return $"/factory/job-order-review-center/{legacyInvoiceId}";
            return notif.RelatedId.HasValue
                ? $"/factory/job-order-review-center/{notif.RelatedId.Value}"
                : "/job-spec";
        }

        // 🏭 روابط التصنيع: رقم المرحلة لا يدخل مسار الخطة أبدًا (معامله رقم
        // أمر التنفيذ، فيفتح خطة عميل آخر)، ومتابعة المراحل بلا معامل أصلًا.
        // الإشعارات القديمة المخزنة برقم مرحلة تذهب لمتابعة المراحل، والمسار
        // المدمج فيه الرقم يُستخدم كما هو دون إلحاق رقم ثانٍ.
        if (string.Equals(form, "factory/stage-follow", StringComparison.OrdinalIgnoreCase))
            return "/factory/stage-follow";
        if ((string.Equals(form, "factory/production-plans", StringComparison.OrdinalIgnoreCase)
                || string.Equals(form, "factory/maintenance-plans", StringComparison.OrdinalIgnoreCase))
            && string.Equals(notif.RelatedTable, "ProductionStages", StringComparison.OrdinalIgnoreCase))
            return "/factory/stage-follow";
        if (form.StartsWith("factory/production-plans/", StringComparison.OrdinalIgnoreCase)
            || form.StartsWith("factory/maintenance-plans/", StringComparison.OrdinalIgnoreCase))
            return $"/{form}";

        // 📋 شاشات القوائم (لا تقبل id في المسار) — نتجاهل RelatedId نهائياً
        if (string.Equals(form, "production/job-orders", StringComparison.OrdinalIgnoreCase))
            return "/production/job-orders";

        if (string.Equals(form, "purchase-receipt-status", StringComparison.OrdinalIgnoreCase))
            return "/purchase-receipt-status";

        if (string.Equals(form, "delivery-maintenance", StringComparison.OrdinalIgnoreCase))
            return string.Equals(notif.RelatedTable, "DeliveryMaintenanceItems", StringComparison.OrdinalIgnoreCase)
                   && notif.RelatedId.HasValue
                ? $"/delivery-maintenance?maintenanceId={notif.RelatedId.Value}"
                : "/delivery-maintenance";

        // 🧾 فواتير المبيعات — القائمة أو تفاصيل فاتورة محددة
        if (string.Equals(form, "sales/invoices", StringComparison.OrdinalIgnoreCase))
            return notif.RelatedId.HasValue ? $"/sales/invoices/{notif.RelatedId.Value}" : "/sales";

        // 🏭 أمر التصنيع: المسار مدمج كامل داخل FormName (sales/invoices/{id}/job-order)
        // يجب ألا نضيف RelatedId بعده — وإلا أصبح رابطاً مكسوراً بمفتاح مكرر
        if (form.StartsWith("sales/invoices/", StringComparison.OrdinalIgnoreCase)
            && (form.EndsWith("/job-order", StringComparison.OrdinalIgnoreCase)
                || form.EndsWith("/execution", StringComparison.OrdinalIgnoreCase)))
            return $"/{form}";

        if (string.Equals(form, "payments", StringComparison.OrdinalIgnoreCase))
        {
            if ((notif.Title?.Contains("إلغاء") ?? false) || (notif.Message?.Contains("إلغاء") ?? false))
                return "/payments";

            if (notif.RelatedId.HasValue)
                return $"/payments/{notif.RelatedId.Value}/receipt";

            return "/payments";
        }

        if (notif.RelatedId.HasValue)
            return $"/{form}/{notif.RelatedId.Value}";

        return $"/{form}";
    }
}
