namespace COCOBOLOERPNEW.DTOs;

// خانة قطعة واحدة داخل منتج في قسم «إرفاق صورة المرحلة».
public class StageImagePieceDto
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int? ComponentId { get; set; }
    public string ComponentName { get; set; } = "";
    public int Quantity { get; set; }
    public List<StageImageDto> Images { get; set; } = new();
    public string Label => ComponentId.HasValue
        ? $"{ProductName} — {ComponentName}"
        : ProductName;
}

public class StageImageDto
{
    public int ImageId { get; set; }
    public string OriginalFileName { get; set; } = "";
    public long FileSize { get; set; }
    public string MimeType { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}
