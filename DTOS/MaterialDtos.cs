namespace COCOBOLOERPNEW.DTOs;

// ============================================================
// وحدة الخامات — المرحلة الأولى: نماذج النقل
// ============================================================

public class MaterialDto
{
    public int MaterialId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    /// <summary>الحد الأدنى (نقطة إعادة الطلب) — اختياري.</summary>
    public decimal? MinLevel { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

// إضافة مورد سريع من شاشة فاتورة شراء الخامات
public class QuickMaterialSupplierDto
{
    public string PartyName { get; set; } = "";
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? TaxNumber { get; set; }
    public decimal? OpeningBalance { get; set; }
    // D مدين / C دائن — كما في نموذج الأطراف
    public string? BalanceType { get; set; }
}

public class MaterialWarehouseDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = "";
    public string? Location { get; set; }
    public bool IsActive { get; set; }
    public bool IsDesignated { get; set; }
    public string? DesignatedBy { get; set; }
    public DateTime? DesignatedAt { get; set; }
}

public class MaterialStockLevelDto
{
    public int MaterialId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string Unit { get; set; } = "";
    public int WarehouseId { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>الحد الأدنى المضبوط للخامة (إن وُجد) — لمقارنة الرصيد به.</summary>
    public decimal? MinLevel { get; set; }
    /// <summary>الرصيد منخفض: حد أدنى مضبوط والكمية الحالية دونه.</summary>
    public bool IsLow => MinLevel.HasValue && Quantity < MinLevel.Value;
    public DateTime LastUpdatedAt { get; set; }
}

public class MaterialStockMovementDto
{
    public int MovementId { get; set; }
    public int MaterialId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string Unit { get; set; } = "";
    public int WarehouseId { get; set; }
    public string TransactionType { get; set; } = "";
    public decimal Quantity { get; set; }
    public DateTime MovementDate { get; set; }
    public int? ReferenceId { get; set; }
    public string? ReferenceType { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? TotalAmount { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
}

public class MaterialPurchaseLineDto
{
    public int LineId { get; set; }
    public int MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string? MaterialName { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public string? Notes { get; set; }
    /// <summary>توزيع طلب الشراء المعتمد (جوب أوردر/مخزون عام) — فارغ في الشراء المباشر.</summary>
    public int? PurchaseRequestAllocationId { get; set; }
    public string? AllocationLabel { get; set; }
    /// <summary>المتبقي من سقف هذا التوزيع قبل هذه الفاتورة — للعرض فقط، والفرض في الخدمة.</summary>
    public decimal? AllocationRemainingCap { get; set; }
}

/// <summary>بند استلام — كميات فقط، بلا أي سعر (شاشة الاستلام).</summary>
public class MaterialReceiptLineDto
{
    public int MaterialId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
}

public class MaterialPurchaseInvoiceListDto
{
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public int PartyId { get; set; }
    public string? PartyName { get; set; }
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public DateTime InvoiceDate { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Open";
    public bool IsReceived { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public int LinesCount { get; set; }
    /// <summary>عدد مرفقات فاتورة المورّد — مؤشر «مرفق» في القائمة.</summary>
    public int AttachmentsCount { get; set; }
    /// <summary>رُحّلت محاسبيًا عند الاستلام على فرع المصنع.</summary>
    public bool IsAccountingPosted { get; set; }
    /// <summary>رقم طلب شراء الخامات المرتبطة به الفاتورة (إن وُجد).</summary>
    public string? PurchaseRequestNumber { get; set; }
}

public class MaterialPurchaseInvoiceDto
{
    public int InvoiceId { get; set; }
    public string? InvoiceNumber { get; set; }
    public int PartyId { get; set; }
    public string? PartyName { get; set; }
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public DateTime InvoiceDate { get; set; } = DateTime.Today;
    public string? SupplierInvoiceNumber { get; set; }
    public DateTime? DueDate { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Open";
    public bool IsReceived { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string? ReceivedBy { get; set; }
    public string? ReceivedNotes { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? AccountingBranchId { get; set; }
    public string? AccountingBranchName { get; set; }
    public DateTime? AccountingPostedAt { get; set; }
    public string? AccountingPostedBy { get; set; }
    public int? PurchaseRequestId { get; set; }
    public string? PurchaseRequestNumber { get; set; }
    public List<MaterialPurchaseLineDto> Lines { get; set; } = new();
}

/// <summary>مرفق فاتورة شراء خامات — بيانات العرض فقط، بلا مسار قرص.</summary>
public class MaterialPurchaseAttachmentDto
{
    public int AttachmentId { get; set; }
    public int InvoiceId { get; set; }
    public string OriginalFileName { get; set; } = "";
    public long FileSize { get; set; }
    public string MimeType { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
    public bool IsImage => MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    public bool IsPdf => string.Equals(MimeType, "application/pdf", StringComparison.OrdinalIgnoreCase);
}

/// <summary>فاتورة بانتظار الاستلام — كميات فقط، بلا أي سعر ولا إجمالي.</summary>
public class MaterialReceiptDto
{
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public string? PartyName { get; set; }
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public DateTime InvoiceDate { get; set; }
    public int LinesCount { get; set; }
    public List<MaterialReceiptLineDto> Lines { get; set; } = new();
}

// ============================================================
// صرف الخامات: طلب صاحب المرحلة ← تسليم أمين المخزن ← مرتجع
// كميات فقط في كل هذه النماذج — لا أسعار إطلاقًا.
// ============================================================

public class MaterialIssueRequestDto
{
    public int IssueRequestId { get; set; }
    public int StageId { get; set; }
    public string? StageName { get; set; }
    public int? ExpectedRequestId { get; set; }
    public int MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string MaterialName { get; set; } = "";
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
    public string Status { get; set; } = "Pending";
    public string? Note { get; set; }
    public string RequestedBy { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public int? IssueId { get; set; }
    /// <summary>أمر التنفيذ والعميل — لعرض الطلب في قائمة أمين المخزن.</summary>
    public int? ExecutionOrderId { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
    /// <summary>الرصيد المتاح من الخامة في مخزن الطلب وقت العرض.</summary>
    public decimal AvailableQuantity { get; set; }
}

/// <summary>خامة متوقعة في خطة مرحلة — خيار ربط عند طلب الصرف.</summary>
public class MaterialExpectedOptionDto
{
    public int ExpectedRequestId { get; set; }
    public string MaterialName { get; set; } = "";
    public int? MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public decimal ExpectedQuantity { get; set; }
    public string? Unit { get; set; }
    public int? StageId { get; set; }
    public string? StageName { get; set; }
    /// <summary>المصروف الصافي حتى الآن (المصروف − المرتجع).</summary>
    public decimal IssuedNetQuantity { get; set; }
    public decimal RemainingQuantity => ExpectedQuantity - IssuedNetQuantity;
}

public class MaterialStockOptionDto
{
    public int MaterialId { get; set; }
    public int WarehouseId { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>خيارات نموذج طلب الصرف لمرحلة: المتوقع والكتالوج والمخازن والأرصدة.</summary>
public class MaterialIssueOptionsDto
{
    public List<MaterialExpectedOptionDto> Expected { get; set; } = new();
    public List<MaterialDto> Materials { get; set; } = new();
    public List<MaterialWarehouseDto> Warehouses { get; set; } = new();
    public List<MaterialStockOptionDto> Stock { get; set; } = new();
}

/// <summary>صف تقرير صرف الخامات: متوقع ومصروف ومتبقٍّ ومرتجع لكل أمر ومرحلة.</summary>
public class MaterialIssueReportRowDto
{
    public int ExpectedRequestId { get; set; }
    public int? ExecutionOrderId { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
    public int? StageId { get; set; }
    public string? StageName { get; set; }
    public string MaterialName { get; set; } = "";
    public int? MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string? CatalogMaterialName { get; set; }
    public decimal ExpectedQuantity { get; set; }
    public string? Unit { get; set; }
    public string? OwnerName { get; set; }
    public decimal IssuedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal IssuedNetQuantity => IssuedQuantity - ReturnedQuantity;
    public decimal RemainingQuantity => ExpectedQuantity - IssuedNetQuantity;
    public int PendingRequestsCount { get; set; }
}

/// <summary>سجل صرف مسلَّم قابل للارتجاع.</summary>
public class MaterialDeliveredIssueDto
{
    public int IssueId { get; set; }
    public int StageId { get; set; }
    public string? StageName { get; set; }
    public string MaterialName { get; set; } = "";
    public int? MaterialId { get; set; }
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal ReturnableQuantity => Quantity - ReturnedQuantity;
    public string IssuedBy { get; set; } = "";
    public DateTime IssuedAt { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
}

/// <summary>صرف سابق غير مرتبط بخامة متوقعة (السجل الحر قبل هذا البرنامج).</summary>
public class MaterialLegacyIssueDto
{
    public int IssueId { get; set; }
    public int StageId { get; set; }
    public string? StageName { get; set; }
    public string MaterialName { get; set; } = "";
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
    public string IssuedBy { get; set; } = "";
    public DateTime IssuedAt { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
}


// ============================================================
// طلب شراء الخامات — كميات فقط، لا أسعار في أي نموذج هنا.
// ============================================================

public class MaterialPurchaseRequestAllocationDto
{
    public int AllocationId { get; set; }
    public int? ExecutionOrderId { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
    public decimal RequestedQuantity { get; set; }
    public decimal? ApprovedQuantity { get; set; }
    public decimal InvoicedQuantity { get; set; }
    public decimal RemainingApproved => (ApprovedQuantity ?? 0) - InvoicedQuantity;
    public string Label => ExecutionOrderId.HasValue
        ? $"جوب أوردر {CustomerName} (EXE-{ExecutionOrderId.Value:D5})"
        : "مخزون عام";
}

public class MaterialPurchaseRequestLineDto
{
    public int RequestLineId { get; set; }
    public int MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string? MaterialName { get; set; }
    public decimal RequestedQuantity { get; set; }
    public decimal? ApprovedQuantity { get; set; }
    public decimal InvoicedQuantity { get; set; }
    public decimal RemainingApproved => (ApprovedQuantity ?? 0) - InvoicedQuantity;
    public string Unit { get; set; } = "";
    public string? Notes { get; set; }
    public string? RejectionReason { get; set; }
    public List<MaterialPurchaseRequestAllocationDto> Allocations { get; set; } = new();
}

public class MaterialPurchaseRequestDto
{
    public int RequestId { get; set; }
    public string RequestNumber { get; set; } = "";
    public string RequestingDepartment { get; set; } = "";
    public string? Reason { get; set; }
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public string Status { get; set; } = "Draft";
    public string RequestedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? FactoryReviewedBy { get; set; }
    public DateTime? FactoryReviewedAt { get; set; }
    public string? FactoryReviewNote { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
    public List<MaterialPurchaseRequestLineDto> Lines { get; set; } = new();
    public List<int> LinkedInvoiceIds { get; set; } = new();
}

public class MaterialPurchaseRequestListDto
{
    public int RequestId { get; set; }
    public string RequestNumber { get; set; } = "";
    public string RequestingDepartment { get; set; } = "";
    public string Status { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int LinesCount { get; set; }
    public decimal RequestedTotal { get; set; }
    public decimal ApprovedTotal { get; set; }
    public decimal RemainingApprovedTotal { get; set; }
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
}

/// <summary>جوب أوردر متاح لتوزيع بند الطلب عليه.</summary>
public class MaterialJobOrderOptionDto
{
    public int ExecutionOrderId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? InvoiceNumber { get; set; }
    public string Label => $"EXE-{ExecutionOrderId:D5} — {CustomerName}" + (string.IsNullOrWhiteSpace(InvoiceNumber) ? "" : $" ({InvoiceNumber})");
}

public class MaterialPurchaseRequestOptionsDto
{
    public List<MaterialDto> Materials { get; set; } = new();
    public List<MaterialWarehouseDto> Warehouses { get; set; } = new();
    public List<MaterialJobOrderOptionDto> JobOrders { get; set; } = new();
}
