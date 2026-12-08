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
    public List<MaterialPurchaseLineDto> Lines { get; set; } = new();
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
