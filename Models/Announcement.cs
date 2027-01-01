using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace COCOBOLOERPNEW.Models;

/// <summary>
/// إعلان «ما الجديد» أو تهنئة مناسبة يديره المالك من شاشة الإدارة.
/// الجدول يُنشأ تلقائيًا بأمان عند أول استخدام إن غاب (أو بسكربت
/// Database/WhatsNewOccasions20270101.sql قبل النشر)، وغيابه لا يكسر شيئًا.
/// </summary>
[Table("Announcements")]
public class Announcement
{
    [Key]
    [Column("AnnouncementID")]
    public int AnnouncementId { get; set; }

    /// <summary>WhatsNew أو Occasion.</summary>
    [Required, MaxLength(20)]
    public string Kind { get; set; } = "WhatsNew";

    /// <summary>NewYear / Ramadan / Eid / Birthday / Custom — للتهنئات فقط.</summary>
    [MaxLength(30)]
    public string? OccasionType { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = "";

    [MaxLength(1000)]
    public string? Body { get; set; }

    [MaxLength(300)]
    public string? Benefit1 { get; set; }

    [MaxLength(300)]
    public string? Benefit2 { get; set; }

    /// <summary>رابط الشاشة المرتبطة داخل النظام، مثل /factory/reports.</summary>
    [MaxLength(300)]
    public string? TargetUrl { get; set; }

    /// <summary>
    /// FormName صلاحية الشاشة المرتبطة؛ إن وُجد لا يظهر الإعلان ولا الشارة
    /// إلا لمن يحق له فتح الشاشة أصلًا بنفس بوابات القائمة.
    /// </summary>
    [MaxLength(100)]
    public string? TargetFormName { get; set; }

    /// <summary>All / Role / Branch / Permission.</summary>
    [Required, MaxLength(20)]
    public string AudienceType { get; set; } = "All";

    /// <summary>اسم الدور أو رقم الفرع أو FormName بحسب نوع الجمهور.</summary>
    [MaxLength(100)]
    public string? AudienceValue { get; set; }

    public DateTime StartDate { get; set; } = DateTime.Today;

    public DateTime? EndDate { get; set; }

    /// <summary>مدة الظهور بالأيام من تاريخ البدء؛ يحددها المالك وتغلب تاريخ الانتهاء.</summary>
    public int? DurationDays { get; set; }

    public bool IsActive { get; set; } = true;

    [MaxLength(100)]
    public string? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? UpdatedAt { get; set; }

    [NotMapped]
    public DateTime EffectiveEndDate =>
        DurationDays is > 0
            ? StartDate.Date.AddDays(DurationDays.Value - 1)
            : (EndDate?.Date ?? StartDate.Date.AddDays(13));
}

/// <summary>مشاهدة مستخدم لإعلان أو تهنئة؛ تمنع تكرار النافذة وتُسقط الشارة عند فتح الشاشة.</summary>
[Table("AnnouncementViews")]
public class AnnouncementView
{
    [Key]
    [Column("AnnouncementViewID")]
    public int AnnouncementViewId { get; set; }

    [Column("AnnouncementID")]
    public int? AnnouncementId { get; set; }

    /// <summary>مفتاح المناسبة التلقائية مثل Birthday:2027 عندما لا إعلان محفوظ.</summary>
    [MaxLength(60)]
    public string? OccasionKey { get; set; }

    [Column("UserID")]
    public int UserId { get; set; }

    public DateTime SeenAt { get; set; } = DateTime.Now;

    /// <summary>متى فتح المستخدم الشاشة المرتبطة؛ عندها تختفي شارة «جديد».</summary>
    public DateTime? OpenedAt { get; set; }
}
