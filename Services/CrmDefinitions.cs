using COCOBOLOERPNEW.Helpers;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// حالات الـ Lead المعتمدة وحرّاس تغييرها يدويًا (خطوة CRM 3).
/// الحالات نصوص حرة في قاعدة البيانات، فهذا هو المرجع الوحيد للقيم المقبولة.
/// </summary>
public static class LeadStatuses
{
    public const string New = "جديد";
    public const string Assigned = "تم الإسناد";
    public const string Contacted = "تم التواصل";
    public const string Qualified = "مؤهل"; // حالة قديمة — تبقى مقبولة للبيانات الموجودة
    public const string Converted = "محول";
    public const string Rejected = "مرفوض";

    /// <summary>كل الحالات المعروفة في النظام.</summary>
    public static readonly string[] All = { New, Assigned, Contacted, Qualified, Converted, Rejected };

    /// <summary>حالات يجوز للمستخدم اختيارها يدويًا (‏«محول» ليست منها).</summary>
    public static readonly string[] Manual = { New, Assigned, Contacted, Qualified, Rejected };

    /// <summary>
    /// فحص تغيير حالة يدوي قبل الحفظ. يُرجع رسالة الخطأ العربية، أو null إن كان مسموحًا.
    /// القواعد:
    ///  - ‏«محول» لا تُضبط يدويًا أبدًا؛ لا تأتي إلا من التحويل الفعلي لعميل.
    ///  - أي قيمة خارج القائمة المعتمدة مرفوضة.
    ///  - الـ Lead المحوَّل فعلًا (IsConverted) لا يرجع إلى «جديد» أو «مرفوض» يدويًا،
    ///    ولا يُعاد إسناده لموظف آخر من شاشة التحديث.
    /// ملحوظة: مسارات النظام الداخلية (خسارة الفرصة المرتبطة مثلًا) لا تمر من هنا.
    /// </summary>
    public static string? ValidateManualChange(
        bool isConverted, string? currentStatus, string? newStatus,
        bool assignmentChanging = false)
    {
        var requested = string.IsNullOrWhiteSpace(newStatus) ? null : newStatus.Trim();

        if (requested != null)
        {
            if (requested == Converted)
                return "لا يمكن ضبط حالة الـ Lead إلى «محول» يدويًا؛ التحويل يتم فقط من إجراء تحويل الـ Lead إلى عميل.";

            if (!Manual.Contains(requested))
                return $"حالة الـ Lead «{requested}» غير معتمدة. الحالات المسموحة: {string.Join("، ", Manual)}.";

            if (isConverted && (requested == New || requested == Rejected))
                return "هذا الـ Lead محوَّل إلى عميل بالفعل، فلا يمكن إرجاعه يدويًا إلى «جديد» أو «مرفوض».";
        }

        if (isConverted && assignmentChanging)
            return "هذا الـ Lead محوَّل إلى عميل بالفعل، فلا يمكن إعادة إسناده من هنا؛ الإسناد يُدار من الفرصة المرتبطة.";

        return null;
    }
}

/// <summary>
/// حارس تكرار رقم الهاتف (خطوة CRM 3): يقارن الرقم المُطبَّع (Phone وPhone2 معًا)
/// ضد الـ Leads الموجودة وضد العملاء (Parties)، مع قبول كل الصيغ التاريخية
/// للرقم نفسه (+20 / 0020 / 20 / 0). لا حذف ولا تعديل لأي بيانات موجودة.
/// </summary>
public static class LeadPhoneDuplicateGuard
{
    /// <summary>
    /// يُرجع رسالة عربية واضحة إن كان الرقم مكررًا، أو null إن كان متاحًا.
    /// </summary>
    public static async Task<string?> FindDuplicateMessageAsync(
        db24804Context db, string? phone, string? phone2, int? excludeLeadId = null)
    {
        var variants = PhoneNormalizer.EgyptianVariants(phone)
            .Concat(PhoneNormalizer.EgyptianVariants(phone2))
            .Distinct().ToList();
        if (variants.Count == 0) return null;

        var leadQuery = db.LeadsCRMs.AsNoTracking()
            .Where(l => variants.Contains(l.Phone)
                        || (l.Phone2 != null && variants.Contains(l.Phone2)));
        if (excludeLeadId.HasValue)
            leadQuery = leadQuery.Where(l => l.LeadId != excludeLeadId.Value);

        var existingLead = await leadQuery
            .Select(l => new { l.LeadId, l.FullName, l.LeadStatus })
            .FirstOrDefaultAsync();
        if (existingLead != null)
            return $"رقم الهاتف موجود بالفعل في الـ Leads (‏{existingLead.FullName} — الحالة: {existingLead.LeadStatus}). لم يُنشأ سجل مكرر.";

        var existingParty = await db.Parties.AsNoTracking()
            .Where(p => (p.Phone != null && variants.Contains(p.Phone))
                        || (p.Phone2 != null && variants.Contains(p.Phone2)))
            .Select(p => new { p.PartyId, p.PartyName })
            .FirstOrDefaultAsync();
        if (existingParty != null)
            return $"رقم الهاتف مسجل بالفعل لعميل موجود (‏{existingParty.PartyName}). لم يُنشأ Lead مكرر؛ تابع من ملف العميل.";

        return null;
    }
}
