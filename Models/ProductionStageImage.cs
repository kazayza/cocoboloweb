using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace COCOBOLOERPNEW.Models;

// صورة مرحلة (نجارة / منتج نهائي عند التغليف) لكل مكوّن أو قطعة داخل
// المنتج. مسؤول المرحلة هو من يرفعها، والملف خارج مجلد الويب ولا يُفتح
// إلا من نقطة تنزيل محروسة ببوابة الرؤية.
[Table("ProductionStageImages")]
public class ProductionStageImage
{
    [Key]
    public int ImageId { get; set; }
    public int StageId { get; set; }
    // Carpentry = صور مرحلة النجارة، Final = صور المنتج النهائي عند التغليف.
    [MaxLength(20)]
    public string ImageKind { get; set; } = "";
    public int ProductId { get; set; }
    [MaxLength(200)]
    public string ProductName { get; set; } = "";
    // المكوّن/القطعة داخل المنتج؛ فارغ يعني المنتج بالكامل (لا مكونات له).
    public int? ComponentId { get; set; }
    [MaxLength(200)]
    public string ComponentName { get; set; } = "";
    [MaxLength(200)]
    public string FileName { get; set; } = "";
    [MaxLength(300)]
    public string OriginalFileName { get; set; } = "";
    public long FileSize { get; set; }
    // محتوى الصورة في قاعدة البيانات المشتركة بين الويب وواجهة الموبايل؛
    // الملف المحلي وحده لا يصل الخادم الآخر. فارغ للصور القديمة حتى تُرحَّل.
    public byte[]? ImageContent { get; set; }
    [MaxLength(100)]
    public string MimeType { get; set; } = "";
    [MaxLength(100)]
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

// سجل إشعار صور المرحلة: مرة واحدة لكل مرحلة ونوع إشعار، حتى لا يتكرر
// إشعار التحصيل/التسليم مع إعادة الاعتماد أو رفع صور إضافية.
[Table("ProductionStageImageNotices")]
public class ProductionStageImageNotice
{
    [Key]
    public int NoticeId { get; set; }
    public int StageId { get; set; }
    // Collection = متابعة العميل للتحصيل، Delivery = متابعة التسليم.
    [MaxLength(20)]
    public string NoticeKind { get; set; } = "";
    public DateTime SentAt { get; set; }
    [MaxLength(100)]
    public string SentBy { get; set; } = "";
}
