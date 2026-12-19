using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace COCOBOLOERPNEW.Models;

// ============================================================
// وحدة الخامات — المرحلة الأولى
// كيانات مستقلة تمامًا: لا صفوف في Products ولا في Transactions.
// ============================================================

[Table("Materials")]
public class Material
{
    [Key]
    public int MaterialId { get; set; }

    [MaxLength(50)]
    public string Code { get; set; } = "";

    [MaxLength(200)]
    public string Name { get; set; } = "";

    [MaxLength(50)]
    public string Unit { get; set; } = "";

    /// <summary>الحد الأدنى (نقطة إعادة الطلب) — اختياري؛ يُنبَّه عند نزول الرصيد عنه.</summary>
    [Column(TypeName = "decimal(18,3)")]
    public decimal? MinLevel { get; set; }

    public bool IsActive { get; set; } = true;

    [MaxLength(500)]
    public string? Notes { get; set; }

    [MaxLength(100)]
    public string CreatedBy { get; set; } = "";

    public DateTime CreatedAt { get; set; }
}

[Table("MaterialWarehouses")]
public class MaterialWarehouse
{
    [Key]
    public int WarehouseId { get; set; }

    [MaxLength(100)]
    public string CreatedBy { get; set; } = "";

    public DateTime CreatedAt { get; set; }
}

[Table("MaterialStockLevels")]
public class MaterialStockLevel
{
    [Key]
    public int MaterialStockLevelId { get; set; }

    public int MaterialId { get; set; }

    public int WarehouseId { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    public DateTime LastUpdatedAt { get; set; }

    [MaxLength(100)]
    public string CreatedBy { get; set; } = "";

    public DateTime CreatedAt { get; set; }
}

[Table("MaterialStockMovements")]
public class MaterialStockMovement
{
    [Key]
    public int MovementId { get; set; }

    public int MaterialId { get; set; }

    public int WarehouseId { get; set; }

    [MaxLength(10)]
    public string TransactionType { get; set; } = "In";

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    public DateTime MovementDate { get; set; }

    public int? ReferenceId { get; set; }

    [MaxLength(50)]
    public string? ReferenceType { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? UnitPrice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? TotalAmount { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    [MaxLength(100)]
    public string CreatedBy { get; set; } = "";

    public DateTime CreatedAt { get; set; }
}

[Table("MaterialPurchaseInvoices")]
public class MaterialPurchaseInvoice
{
    [Key]
    public int InvoiceId { get; set; }

    [MaxLength(20)]
    public string InvoiceNumber { get; set; } = "";

    public int PartyId { get; set; }

    public int WarehouseId { get; set; }

    public DateTime InvoiceDate { get; set; }

    [MaxLength(100)]
    public string? SupplierInvoiceNumber { get; set; }

    public DateTime? DueDate { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DiscountAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal GrandTotal { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal PaidAmount { get; set; }

    [MaxLength(20)]
    public string Status { get; set; } = "Open";

    public bool IsReceived { get; set; }

    public DateTime? ReceivedAt { get; set; }

    [MaxLength(100)]
    public string? ReceivedBy { get; set; }

    [MaxLength(500)]
    public string? ReceivedNotes { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    [MaxLength(100)]
    public string CreatedBy { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    [MaxLength(100)]
    public string? EditBy { get; set; }

    public DateTime? EditAt { get; set; }

    // الترحيل المحاسبي: يحدث عند الاستلام مرة واحدة، على فرع مخزن الخامات
    // (فرع المصنع). الختم يمنع الترحيل مرتين، وقائمة المركز المالي تقرأه.
    /// <summary>طلب شراء الخامات المعتمد المرتبطة به الفاتورة (إن وُجد) — كمياتها لا تتجاوز المعتمد.</summary>
    public int? PurchaseRequestId { get; set; }

    public int? AccountingBranchId { get; set; }

    public DateTime? AccountingPostedAt { get; set; }

    [MaxLength(100)]
    public string? AccountingPostedBy { get; set; }
}

[Table("MaterialPurchaseInvoiceLines")]
public class MaterialPurchaseInvoiceLine
{
    [Key]
    public int LineId { get; set; }

    public int InvoiceId { get; set; }

    public int MaterialId { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    [MaxLength(50)]
    public string Unit { get; set; } = "";

    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitPrice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal LineTotal { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    // توزيع طلب الشراء المعتمد الذي يغطي هذا البند (جوب أوردر أو مخزون عام) — فارغ في الشراء المباشر
    public int? PurchaseRequestAllocationId { get; set; }
}

/// <summary>أنواع مرجع حركات مخزون الخامات المعتمدة والمحجوزة.</summary>
public static class MaterialReferenceTypes
{
    // المرحلة الأولى
    public const string PurchaseReceipt = "MaterialPurchaseReceipt";
    public const string OpeningBalance = "MaterialOpeningBalance";

    // محجوزة للمرحلة الثانية — لا تُستخدم في المرحلة الأولى
    public const string Issue = "MaterialIssue";
    public const string Return = "MaterialReturn";
    public const string TransferOut = "MaterialTransferOut";
    public const string TransferIn = "MaterialTransferIn";
    public const string CountAdjustmentIn = "MaterialCountAdjustmentIn";
    public const string CountAdjustmentOut = "MaterialCountAdjustmentOut";
}

/// <summary>مرفق فاتورة شراء خامات (صورة فاتورة المورّد أو ملفها).</summary>
[Table("MaterialPurchaseInvoiceAttachments")]
public class MaterialPurchaseInvoiceAttachment
{
    [Key]
    public int AttachmentId { get; set; }

    public int InvoiceId { get; set; }

    /// <summary>اسم الملف المحفوظ على القرص (معرّف فريد، خارج مجلد الويب).</summary>
    [MaxLength(200)]
    public string FileName { get; set; } = "";

    [MaxLength(300)]
    public string OriginalFileName { get; set; } = "";

    public long FileSize { get; set; }

    [MaxLength(100)]
    public string MimeType { get; set; } = "";

    [MaxLength(100)]
    public string UploadedBy { get; set; } = "";

    public DateTime UploadedAt { get; set; }
}

/// <summary>طلب صرف خامة: صاحب المرحلة يطلب، وأمين مخزن الخامات يسلّم فيُخصم الرصيد.</summary>
[Table("MaterialIssueRequests")]
public class MaterialIssueRequest
{
    [Key]
    public int IssueRequestId { get; set; }

    public int StageId { get; set; }

    /// <summary>صف الخامة المتوقعة في الخطة المرتبط بهذا الطلب (إن وُجد).</summary>
    public int? ExpectedRequestId { get; set; }

    public int MaterialId { get; set; }

    public int WarehouseId { get; set; }

    [MaxLength(200)]
    public string MaterialName { get; set; } = "";

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    [MaxLength(50)]
    public string? Unit { get; set; }

    /// <summary>Pending / Delivered / Rejected / Cancelled</summary>
    [MaxLength(20)]
    public string Status { get; set; } = MaterialIssueRequestStatuses.Pending;

    [MaxLength(500)]
    public string? Note { get; set; }

    public int? RequestedByUserId { get; set; }

    [MaxLength(100)]
    public string RequestedBy { get; set; } = "";

    public DateTime RequestedAt { get; set; }

    [MaxLength(100)]
    public string? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    [MaxLength(500)]
    public string? DecisionNote { get; set; }

    /// <summary>سجل الصرف الناتج عند التسليم.</summary>
    public int? IssueId { get; set; }
}

public static class MaterialIssueRequestStatuses
{
    public const string Pending = "Pending";
    public const string Delivered = "Delivered";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

/// <summary>مرتجع فائض خامة مصروفة إلى مخزن الخامات.</summary>
[Table("MaterialIssueReturns")]
public class MaterialIssueReturn
{
    [Key]
    public int ReturnId { get; set; }

    public int IssueId { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    public int WarehouseId { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    [MaxLength(100)]
    public string ReturnedBy { get; set; } = "";

    public DateTime ReturnedAt { get; set; }
}


/// <summary>طلب شراء خامات: جهة طالبة ← مراجعة صلاحية المصنع فقط ← اعتماد كميات مدير الحسابات/الأدمن ← فاتورة.</summary>
[Table("MaterialPurchaseRequests")]
public class MaterialPurchaseRequest
{
    [Key] public int RequestId { get; set; }
    [MaxLength(20)] public string RequestNumber { get; set; } = "";
    /// <summary>الجهة الطالبة (قسم/إدارة) كما كتبها الطالب.</summary>
    [MaxLength(150)] public string RequestingDepartment { get; set; } = "";
    [MaxLength(1000)] public string? Reason { get; set; }
    public int? WarehouseId { get; set; }
    /// <summary>Draft / PendingFactoryReview / PendingApproval / Approved / PartiallyApproved / Rejected / Cancelled</summary>
    [MaxLength(30)] public string Status { get; set; } = MaterialPurchaseRequestStatuses.Draft;
    [MaxLength(100)] public string RequestedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    [MaxLength(100)] public string? FactoryReviewedBy { get; set; }
    public DateTime? FactoryReviewedAt { get; set; }
    [MaxLength(1000)] public string? FactoryReviewNote { get; set; }
    [MaxLength(100)] public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    [MaxLength(1000)] public string? RejectionReason { get; set; }
    [MaxLength(100)] public string? EditBy { get; set; }
    public DateTime? EditAt { get; set; }
}

public static class MaterialPurchaseRequestStatuses
{
    public const string Draft = "Draft";
    public const string PendingFactoryReview = "PendingFactoryReview";
    public const string PendingApproval = "PendingApproval";
    public const string Approved = "Approved";
    public const string PartiallyApproved = "PartiallyApproved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

[Table("MaterialPurchaseRequestLines")]
public class MaterialPurchaseRequestLine
{
    [Key] public int RequestLineId { get; set; }
    public int RequestId { get; set; }
    public int MaterialId { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal RequestedQuantity { get; set; }
    /// <summary>المعتمد تفصيليًا — قد يقل عن المطلوب، ولا تتجاوزه الفاتورة.</summary>
    [Column(TypeName = "decimal(18,3)")] public decimal? ApprovedQuantity { get; set; }
    [MaxLength(50)] public string Unit { get; set; } = "";
    [MaxLength(500)] public string? Notes { get; set; }
    [MaxLength(500)] public string? RejectionReason { get; set; }
}

/// <summary>توزيع بند الطلب على جوب أوردر عميل أو مخزون عام (ExecutionOrderId فارغ = مخزون عام).</summary>
[Table("MaterialPurchaseRequestAllocations")]
public class MaterialPurchaseRequestAllocation
{
    [Key] public int AllocationId { get; set; }
    public int RequestLineId { get; set; }
    public int? ExecutionOrderId { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal RequestedQuantity { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal? ApprovedQuantity { get; set; }
}
