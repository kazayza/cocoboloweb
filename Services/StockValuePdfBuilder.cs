using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace COCOBOLOERPNEW.Services;

public static class StockValuePdfBuilder
{
    private static readonly object FontLock = new();
    private static string? FontFamily;
    private const string Navy = "#0A1628";
    private const string Slate = "#1E293B";
    private const string Gold = "#D4AF37";

    public static byte[] Create(string webRoot, StockValueReport report)
    {
        var font = EnsureFont();
        var logo = TryRead(Path.Combine(webRoot, "logo.png"));
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(12, Unit.Millimetre);
                page.PageColor(Colors.White);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(font).FontSize(9).FontColor(Slate).DirectionFromRightToLeft());
                page.Header().Element(c => BuildHeader(c, logo));
                page.Content().Element(c => BuildBody(c, report));
                page.Footer().Element(c => BuildFooter(c, report, font));
            });
        }).GeneratePdf();
    }

    private static void BuildHeader(IContainer container, byte[]? logo)
    {
        container.Column(col =>
        {
            col.Item().Background(Navy).PaddingVertical(12).PaddingHorizontal(16).Row(row =>
            {
                row.RelativeItem().AlignMiddle().Text("تقرير قيمة المخزون").FontSize(16).Bold().FontColor(Colors.White);
                if (logo != null)
                    row.ConstantItem(48).Height(48).Image(logo).FitArea();
            });
            col.Item().Height(3).Background(Gold);
        });
    }

    private static void BuildBody(IContainer container, StockValueReport report)
    {
        container.PaddingTop(10).Column(col =>
        {
            col.Item().Text(report.FilterLine).FontSize(9).FontColor("#64748B");
            col.Item().PaddingTop(2).Text("أصناف المخازن فقط. المنتجات المرتبطة بعميل غير مشمولة.").FontSize(8).FontColor("#64748B");

            col.Item().PaddingTop(8).Row(row =>
            {
                Summary(row, "التكلفة", report.Cost);
                Summary(row, "البيع", report.Sale);
                Summary(row, "الربح", report.Profit);
                Summary(row, "الكمية", report.Quantity);
            });

            col.Item().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(2.2f);
                    cols.RelativeColumn(1.4f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(0.7f);
                    cols.RelativeColumn(1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.1f);
                });

                table.Header(header =>
                {
                    foreach (var title in new[] { "الصنف", "المخزن", "الفرع", "الكمية", "تكلفة الوحدة", "قيمة التكلفة", "سعر البيع", "قيمة البيع", "الربح" })
                        header.Cell().Background(Navy).Padding(5).Text(title).FontSize(8).Bold().FontColor(Colors.White);
                });

                var index = 0;
                foreach (var row in report.Rows)
                {
                    var shade = index % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                    Cell(table, shade, row.Product);
                    Cell(table, shade, row.Warehouse);
                    Cell(table, shade, row.Branch);
                    Cell(table, shade, row.Quantity);
                    Cell(table, shade, row.UnitCost);
                    Cell(table, shade, row.Cost);
                    Cell(table, shade, row.UnitSale);
                    Cell(table, shade, row.Sale);
                    Cell(table, shade, row.Profit);
                    index++;
                }
            });
        });
    }

    private static void Summary(RowDescriptor row, string label, string value)
    {
        row.RelativeItem().PaddingLeft(6).Border(1).BorderColor("#E2E8F0").Background("#F8FAFC").Padding(6).Row(inner =>
        {
            inner.RelativeItem().Text(label).FontSize(8).FontColor("#64748B");
            inner.ConstantItem(78).AlignLeft().Text(value).Bold().FontColor(Navy);
        });
    }

    private static void Cell(TableDescriptor table, string shade, string text)
    {
        table.Cell().Background(shade).BorderBottom(0.4f).BorderColor("#E2E8F0").Padding(4)
            .Text(string.IsNullOrWhiteSpace(text) ? "—" : text).FontSize(8);
    }

    private static void BuildFooter(IContainer container, StockValueReport report, string font)
    {
        container.BorderTop(1).BorderColor(Gold).PaddingTop(6).Row(row =>
        {
            row.RelativeItem().AlignMiddle().Text($"التاريخ: {report.PrintedAt:yyyy/MM/dd HH:mm}    المستخدم: {report.PrintedBy}")
                .FontFamily(font).FontSize(8).FontColor("#64748B");
            row.ConstantItem(90).AlignMiddle().AlignLeft().Text(text =>
            {
                text.DefaultTextStyle(t => t.FontFamily(font).FontSize(8).FontColor("#64748B"));
                text.Span("صفحة ");
                text.CurrentPageNumber();
                text.Span(" من ");
                text.TotalPages();
            });
        });
    }

    private static string EnsureFont()
    {
        if (!string.IsNullOrWhiteSpace(FontFamily)) return FontFamily;
        lock (FontLock)
        {
            if (!string.IsNullOrWhiteSpace(FontFamily)) return FontFamily;
            var regular = new[]
            {
                @"C:\Windows\Fonts\arial.ttf",
                @"C:\Windows\Fonts\Arial.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"
            };
            var bold = new[]
            {
                @"C:\Windows\Fonts\arialbd.ttf",
                @"C:\Windows\Fonts\Arialbd.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"
            };
            var chosen = regular.FirstOrDefault(File.Exists);
            if (chosen == null)
                throw new InvalidOperationException("تعذر إنشاء الملف لأن خط Arial غير موجود.");
            Register(chosen);
            var boldFile = bold.FirstOrDefault(File.Exists);
            if (boldFile != null) Register(boldFile);
            FontFamily = "Arial";
            return FontFamily;
        }
    }

    private static void Register(string path)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            QuestPDF.Drawing.FontManager.RegisterFont(stream);
        }
        catch { }
    }

    private static byte[]? TryRead(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
}

public sealed class StockValueReport
{
    public DateTime PrintedAt { get; set; }
    public string PrintedBy { get; set; } = "";
    public string FilterLine { get; set; } = "";
    public string Cost { get; set; } = "";
    public string Sale { get; set; } = "";
    public string Profit { get; set; } = "";
    public string Quantity { get; set; } = "";
    public List<StockValueReportRow> Rows { get; set; } = new();
}

public sealed class StockValueReportRow
{
    public string Product { get; set; } = "";
    public string Warehouse { get; set; } = "";
    public string Branch { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string UnitCost { get; set; } = "";
    public string Cost { get; set; } = "";
    public string UnitSale { get; set; } = "";
    public string Sale { get; set; } = "";
    public string Profit { get; set; } = "";
}
