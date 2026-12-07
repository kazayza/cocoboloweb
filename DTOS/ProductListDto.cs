namespace COCOBOLOERPNEW.DTOs;

public class ProductListDto
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string ProductDescription { get; set; } = "";
    public string? CustomerName { get; set; }
    public int? Customer { get; set; }
    public int? PricingStatusId { get; set; }
    public string? PricingType { get; set; }
    public decimal? SuggestedSalePrice { get; set; }
    public decimal? SuggestedSalePriceCClass { get; set; }
    public decimal? SuggestedSalePriceElite { get; set; }
    public string? PdfPath { get; set; }
    public bool IsWebsite { get; set; }   // 🌐 منتج موقع — لفلتر «منتجات الموقع»
    public bool HasOldPdf { get; set; } = false;
    public int StockQuantity { get; set; }

    // ⭐ تواريخ وأوقات التسجيل والتسعير
    public DateTime? CreatedAt { get; set; }
    public DateTime? FactoryPricedAt { get; set; }
    public string? ResponseTimeText { get; set; }
    public string? ResponseTimeClass { get; set; }
}

/// <summary>إحصائيات قائمة المنتجات — تُحسب بتجميع واحد داخل قاعدة البيانات (نطاق الفرع/المخزن فقط، بلا فلاتر الشاشة).</summary>
public class ProductListStatsDto
{
    public int Total { get; set; }
    public int Priced { get; set; }
    public int NoPrice { get; set; }
    public int Showroom { get; set; }
    public int LinkedToCustomer { get; set; }
    public int Website { get; set; }
}

/// <summary>صفحة منتجات من الخادم: عناصر الصفحة + إجمالي المطابق للفلاتر (للمصفّح).</summary>
public class ProductsPageResultDto
{
    public List<ProductListDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
}

public class ProductStockLocationDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = "";
    public int? BranchId { get; set; }
    public string? BranchNameAr { get; set; }
    public int Quantity { get; set; }
}