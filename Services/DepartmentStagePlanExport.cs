using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace COCOBOLOERPNEW.Services;

// خطة قسم واحد (مرحلة واحدة عبر كل العملاء) بنفس تصميم ملف المالك:
// اسم العميل / أمر الشغل / البيان ثم أعمدة أيام، وشريط ملوّن بحالة المرحلة.
// لا أسعار ولا تكاليف ولا خامات في أي تصدير.
public sealed class DepartmentPlanRow
{
    public string CustomerName { get; set; } = "";
    public int OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string Summary { get; set; } = "";
    public string? Responsible { get; set; }
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }
    // late | running | upcoming | waiting | done
    public string State { get; set; } = "upcoming";
    public List<DepartmentSubBar> SubStages { get; set; } = new();
    public string StateLabel => State switch
    {
        "late" => "متأخرة",
        "running" => "جارية",
        "waiting" => "بانتظار الاعتماد",
        "done" => "معتمدة",
        _ => "قادمة"
    };
}

public sealed class DepartmentSubBar
{
    public string Name { get; set; } = "";
    public bool Salon { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
}

public sealed class DepartmentPlanSheet
{
    public string StageName { get; set; } = "";
    public List<DepartmentPlanRow> Rows { get; set; } = new();
}

public static class DepartmentStagePlanExport
{
    private const string Navy = "0A1628";
    private const string Gold = "D4AF37";
    private const string Cream = "F7F0DC";

    private static string StateColor(string state) => state switch
    {
        "late" => "DC2626",
        "running" => "2563EB",
        "waiting" => "D97706",
        "done" => "16A34A",
        _ => "94A3B8"
    };

    private static readonly string[] MonthNames =
        { "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };

    public static string MonthLabel(DateTime date) => $"{MonthNames[date.Month - 1]} {date.Year}";

    // ---------- Excel (ClosedXML) ----------
    public static byte[] Excel(IReadOnlyList<DepartmentPlanSheet> sheets, DateTime from, DateTime to)
    {
        using var workbook = new XLWorkbook();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in sheets)
            BuildSheet(workbook, sheet, from, to, usedNames);
        if (workbook.Worksheets.Count == 0)
            workbook.Worksheets.Add("خطة القسم");
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void BuildSheet(XLWorkbook workbook, DepartmentPlanSheet plan, DateTime from, DateTime to, HashSet<string> usedNames)
    {
        var name = SheetName(plan.StageName, usedNames);
        var ws = workbook.Worksheets.Add(name);
        ws.RightToLeft = true;
        var days = (to.Date - from.Date).Days + 1;
        var lastCol = 3 + days;

        ws.Column(1).Width = 27;
        ws.Column(2).Width = 12;
        ws.Column(3).Width = 46;
        for (var c = 4; c <= lastCol; c++) ws.Column(c).Width = 3.8;

        // العنوان
        ws.Range(1, 1, 1, lastCol).Merge();
        var title = ws.Cell(1, 1);
        title.Value = $"خطة قسم {plan.StageName}";
        title.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + Navy));
        title.Style.Font.SetBold().Font.SetFontSize(18).Font.SetFontColor(XLColor.FromHtml("#" + Gold));
        title.Style.Font.SetFontName("Tajawal");
        title.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        ws.Row(1).Height = 36;

        ws.Range(2, 1, 2, lastCol).Merge();
        var sub = ws.Cell(2, 1);
        sub.Value = $"الفترة: من {from:yyyy/MM/dd} إلى {to:yyyy/MM/dd}   ·   أوامر الشغل: {plan.Rows.Count}   ·   جارية: {plan.Rows.Count(r => r.State == "running")}   ·   متأخرة: {plan.Rows.Count(r => r.State == "late")}   ·   قادمة: {plan.Rows.Count(r => r.State == "upcoming")}   ·   تاريخ التصدير: {DateTime.Today:yyyy/MM/dd}";
        sub.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + Cream));
        sub.Style.Font.SetFontSize(10).Font.SetFontName("Tajawal").Font.SetFontColor(XLColor.FromHtml("#64748B"));
        sub.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        ws.Row(2).Height = 24;

        // رأس الأعمدة + الشهور
        var headRow = 3;
        string[] heads = { "اسم العميل", "أمر الشغل", "البيان" };
        for (var c = 1; c <= 3; c++)
        {
            var cell = ws.Cell(headRow, c);
            cell.Value = heads[c - 1];
            StyleHeader(cell);
            ws.Range(headRow, c, headRow + 1, c).Merge();
        }
        var col = 4;
        var cursor = from.Date;
        while (cursor <= to.Date)
        {
            var monthEnd = new DateTime(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
            if (monthEnd > to.Date) monthEnd = to.Date;
            var span = (monthEnd - cursor).Days + 1;
            ws.Range(headRow, col, headRow, col + span - 1).Merge();
            var cell = ws.Cell(headRow, col);
            cell.Value = MonthLabel(cursor);
            cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + Navy));
            cell.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#" + Gold)).Font.SetFontName("Tajawal").Font.SetFontSize(11);
            cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            cursor = monthEnd.AddDays(1);
            col += span;
        }
        ws.Row(headRow).Height = 22;

        // أرقام الأيام
        var dayRow = headRow + 1;
        for (var i = 0; i < days; i++)
        {
            var date = from.Date.AddDays(i);
            var cell = ws.Cell(dayRow, 4 + i);
            cell.Value = date.Day;
            cell.Style.Font.SetBold().Font.SetFontSize(9).Font.SetFontName("Tajawal");
            cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml(date == DateTime.Today ? "#" + Gold : date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday ? "#EFE7CF" : "#" + Cream));
            cell.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(XLColor.FromHtml("#E5DCC3"));
        }

        // الصفوف
        var row = dayRow + 1;
        foreach (var item in plan.Rows)
        {
            ws.Row(row).Height = 44;
            var customer = ws.Cell(row, 1);
            customer.Value = $"{item.CustomerName}\nمسؤول المرحلة: {(string.IsNullOrWhiteSpace(item.Responsible) ? "غير معيّن" : item.Responsible)}";
            customer.Style.Font.SetBold().Font.SetFontName("Tajawal").Font.SetFontSize(11);
            customer.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            var order = ws.Cell(row, 2);
            order.Value = string.IsNullOrWhiteSpace(item.OrderNumber) ? item.OrderId.ToString() : item.OrderNumber;
            order.Style.Font.SetFontName("Tajawal").Font.SetFontSize(11);
            order.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            var summary = ws.Cell(row, 3);
            summary.Value = item.Start.HasValue && item.End.HasValue
                ? $"{item.Summary}\nالمدة {(item.End.Value.Date - item.Start.Value.Date).Days + 1} يوم · من {item.Start.Value:yyyy/MM/dd} إلى {item.End.Value:yyyy/MM/dd}"
                : $"{item.Summary}\nالمدة والمواعيد غير محددة";
            summary.Style.Font.SetFontName("Tajawal").Font.SetFontSize(10);
            summary.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            for (var c = 1; c <= lastCol; c++)
            {
                var cell = ws.Cell(row, c);
                cell.Style.Border.SetBottomBorder(XLBorderStyleValues.Thin).Border.SetBottomBorderColor(XLColor.FromHtml("#EDE6D2"));
                cell.Style.Border.SetLeftBorder(XLBorderStyleValues.Thin).Border.SetLeftBorderColor(XLColor.FromHtml("#F3EDDD"));
                if (row % 2 == 0) cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FCFAF3"));
                if (c >= 4 && from.Date.AddDays(c - 4) == DateTime.Today)
                    cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FBF3D5"));
            }

            // شريط المرحلة
            if (item.Start.HasValue && item.End.HasValue)
            {
                var start = item.Start.Value.Date < from.Date ? from.Date : item.Start.Value.Date;
                var end = item.End.Value.Date > to.Date ? to.Date : item.End.Value.Date;
                if (end >= start && item.End.Value.Date >= from.Date && item.Start.Value.Date <= to.Date)
                {
                    var c1 = 4 + (start - from.Date).Days;
                    var c2 = 4 + (end - from.Date).Days;
                    if (c2 > c1) ws.Range(row, c1, row, c2).Merge();
                    var bar = ws.Cell(row, c1);
                    bar.Value = $"{item.StateLabel} · {(item.End!.Value.Date - item.Start!.Value.Date).Days + 1} يوم";
                    bar.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + StateColor(item.State)));
                    bar.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontName("Tajawal").Font.SetFontSize(9);
                    bar.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }
            }
            else
            {
                ws.Range(row, 4, row, lastCol).Merge();
                var none = ws.Cell(row, 4);
                none.Value = "المواعيد غير محددة";
                none.Style.Font.SetFontName("Tajawal").Font.SetFontSize(9).Font.SetFontColor(XLColor.FromHtml("#94A3B8"));
                none.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            }
            row++;
            // فرعيتا النجارة: صف لكل فرعية بشريطها داخل مدة النجارة الأساسية
            foreach (var subStage in item.SubStages)
            {
                ws.Row(row).Height = 22;
                var lbl = ws.Cell(row, 3);
                lbl.Value = $"↳ فرعية {subStage.Name}: من {subStage.Start:yyyy/MM/dd} إلى {subStage.End:yyyy/MM/dd} ({(subStage.End.Date - subStage.Start.Date).Days + 1} يوم)";
                lbl.Style.Font.SetFontName("Tajawal").Font.SetFontSize(9).Font.SetItalic();
                lbl.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                var sStart = subStage.Start.Date < from.Date ? from.Date : subStage.Start.Date;
                var sEnd = subStage.End.Date > to.Date ? to.Date : subStage.End.Date;
                if (sEnd >= sStart && subStage.End.Date >= from.Date && subStage.Start.Date <= to.Date)
                {
                    var sc1 = 4 + (sStart - from.Date).Days;
                    var sc2 = 4 + (sEnd - from.Date).Days;
                    if (sc2 > sc1) ws.Range(row, sc1, row, sc2).Merge();
                    var sbar = ws.Cell(row, sc1);
                    sbar.Value = subStage.Name;
                    sbar.Style.Fill.SetBackgroundColor(XLColor.FromHtml(subStage.Salon ? "#7C5CBF" : "#" + Gold));
                    sbar.Style.Font.SetBold().Font.SetFontColor(subStage.Salon ? XLColor.White : XLColor.FromHtml("#" + Navy)).Font.SetFontName("Tajawal").Font.SetFontSize(8);
                    sbar.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }
                row++;
            }
        }
        if (plan.Rows.Count == 0)
        {
            ws.Range(row, 1, row, lastCol).Merge();
            var empty = ws.Cell(row, 1);
            empty.Value = "لا أوامر في هذا القسم خلال الفترة المختارة.";
            empty.Style.Font.SetFontName("Tajawal").Font.SetFontSize(11);
            empty.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            row++;
        }

        // مفتاح الألوان
        row++;
        var legend = ws.Cell(row, 1);
        legend.Value = "جارية = أزرق · قادمة = رمادي · متأخرة = أحمر · بانتظار الاعتماد = برتقالي · معتمدة = أخضر · العمود الذهبي = اليوم";
        legend.Style.Font.SetFontName("Tajawal").Font.SetFontSize(9).Font.SetFontColor(XLColor.FromHtml("#64748B"));
        ws.Range(row, 1, row, Math.Min(lastCol, 12)).Merge();

        var legendStates = new[] { ("جارية","running"), ("قادمة","upcoming"), ("متأخرة","late"), ("بانتظار الاعتماد","waiting"), ("معتمدة","done") };
        var lc = 1;
        foreach (var (label, state) in legendStates)
        {
            var cell = ws.Cell(row + 1, lc);
            cell.Value = label;
            cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + StateColor(state)));
            cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontName("Tajawal").Font.SetFontSize(9);
            cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            ws.Range(row + 1, lc, row + 1, lc + 1).Merge();
            lc += 2;
        }
        ws.Row(row + 1).Height = 20;
        ws.SheetView.FreezeColumns(3);
        ws.SheetView.FreezeRows(dayRow);
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PaperSize = XLPaperSize.A3Paper;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.Left = ws.PageSetup.Margins.Right = ws.PageSetup.Margins.Top = ws.PageSetup.Margins.Bottom = 0.25;
        ws.PageSetup.CenterHorizontally = true;
        ws.PageSetup.PrintAreas.Add($"A1:{ws.Cell(row + 1, lastCol).Address}");
        ws.PageSetup.Header.Center.AddText($"خطة قسم {plan.StageName}");
        ws.PageSetup.Footer.Center.AddText("صفحة &P من &N");
    }

    private static void StyleHeader(IXLCell cell)
    {
        cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#" + Cream));
        cell.Style.Font.SetBold().Font.SetFontName("Tajawal").Font.SetFontSize(11).Font.SetFontColor(XLColor.FromHtml("#" + Navy));
        cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        cell.Style.Border.SetBottomBorder(XLBorderStyleValues.Medium).Border.SetBottomBorderColor(XLColor.FromHtml("#" + Gold));
    }

    private static string SheetName(string stage, HashSet<string> used)
    {
        var clean = new string((stage ?? "قسم").Where(ch => !"[]:*?/\\".Contains(ch)).ToArray()).Trim();
        if (clean.Length == 0) clean = "قسم";
        if (clean.Length > 31) clean = clean[..31];
        var name = clean;
        var n = 2;
        while (!used.Add(name))
        {
            var suffix = $" ({n++})";
            name = clean[..Math.Min(clean.Length, 31 - suffix.Length)] + suffix;
        }
        return name;
    }

    // ---------- PDF (QuestPDF) ----------
    public static byte[] Pdf(string webRoot, DepartmentPlanSheet plan, DateTime from, DateTime to)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        EnsureFont();
        var logoPath = Path.Combine(webRoot ?? "", "logo.png");
        var logo = File.Exists(logoPath) ? File.ReadAllBytes(logoPath) : null;
        var days = (to.Date - from.Date).Days + 1;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(10, Unit.Millimetre);
                page.PageColor(Colors.White);
                page.ContentFromRightToLeft();
                // Arial حسب قواعد تقارير PDF (Tajawal غير موجود في wwwroot/fonts)
                page.DefaultTextStyle(t => t.FontFamily("Arial").FontSize(8).FontColor("#1E293B").DirectionFromRightToLeft());
                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().AlignMiddle().Text($"خطة قسم {plan.StageName} — {MonthLabel(from)} / {MonthLabel(to)}")
                            .FontSize(14).Bold().FontColor("#" + Navy);
                        if (logo != null)
                            row.ConstantItem(42).Height(42).Image(logo).FitArea();
                    });
                    col.Item().PaddingTop(2).Height(2).Background("#" + Gold);
                });
                page.Content().PaddingTop(8).Element(c => BuildPdfTable(c, plan, from, to, days));
                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"تاريخ التصدير: {DateTime.Today:yyyy/MM/dd}").FontSize(8).FontColor("#64748B");
                    row.RelativeItem().AlignLeft().Text(t =>
                    {
                        t.Span("صفحة ").FontSize(8).FontColor("#64748B");
                        t.CurrentPageNumber().FontSize(8).FontColor("#64748B");
                        t.Span(" من ").FontSize(8).FontColor("#64748B");
                        t.TotalPages().FontSize(8).FontColor("#64748B");
                    });
                });
            });
        }).GeneratePdf();
    }

    private static readonly object FontLock = new();
    private static bool FontReady;

    // Arial مسجل من ملفات النظام كما في تقارير PDF القائمة (StockValuePdfBuilder)
    private static void EnsureFont()
    {
        if (FontReady) return;
        lock (FontLock)
        {
            if (FontReady) return;
            foreach (var path in new[]
            {
                @"C:\Windows\Fonts\arial.ttf", @"C:\Windows\Fonts\Arial.ttf",
                @"C:\Windows\Fonts\arialbd.ttf", @"C:\Windows\Fonts\Arialbd.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"
            })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    using var stream = new MemoryStream(File.ReadAllBytes(path));
                    QuestPDF.Drawing.FontManager.RegisterFont(stream);
                }
                catch { }
            }
            FontReady = true;
        }
    }

    private static void BuildPdfTable(IContainer container, DepartmentPlanSheet plan, DateTime from, DateTime to, int days)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(30, Unit.Millimetre); // العميل
                columns.ConstantColumn(14, Unit.Millimetre); // أمر الشغل
                columns.ConstantColumn(42, Unit.Millimetre); // البيان
                for (var i = 0; i < days; i++) columns.RelativeColumn(1);
            });

            // رأس: الشهور
            table.Header(header =>
            {
                header.Cell().RowSpan(2).Background("#" + Cream).BorderBottom(1).BorderColor("#" + Gold)
                    .AlignCenter().AlignMiddle().Text("اسم العميل").Bold().FontSize(8);
                header.Cell().RowSpan(2).Background("#" + Cream).BorderBottom(1).BorderColor("#" + Gold)
                    .AlignCenter().AlignMiddle().Text("أمر الشغل").Bold().FontSize(8);
                header.Cell().RowSpan(2).Background("#" + Cream).BorderBottom(1).BorderColor("#" + Gold)
                    .AlignCenter().AlignMiddle().Text("البيان").Bold().FontSize(8);
                var cursor = from.Date;
                while (cursor <= to.Date)
                {
                    var monthEnd = new DateTime(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
                    if (monthEnd > to.Date) monthEnd = to.Date;
                    var span = (uint)((monthEnd - cursor).Days + 1);
                    header.Cell().ColumnSpan(span).Background("#" + Navy).AlignCenter().PaddingVertical(3)
                        .Text(MonthLabel(cursor)).Bold().FontSize(9).FontColor("#" + Gold);
                    cursor = monthEnd.AddDays(1);
                }
                for (var i = 0; i < days; i++)
                {
                    var date = from.Date.AddDays(i);
                    header.Cell().Background(date == DateTime.Today ? "#" + Gold : "#" + Cream)
                        .BorderBottom(1).BorderColor("#E5DCC3").AlignCenter().PaddingVertical(2)
                        .Text(date.Day.ToString()).Bold().FontSize(6);
                }
            });

            foreach (var item in plan.Rows)
            {
                table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").PaddingVertical(3).PaddingHorizontal(2)
                    .Column(col =>
                    {
                        col.Item().Text(item.CustomerName).Bold().FontSize(8);
                        col.Item().Text($"مسؤول المرحلة: {(string.IsNullOrWhiteSpace(item.Responsible) ? "غير معيّن" : item.Responsible)}").FontSize(7).FontColor("#64748B");
                    });
                table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").AlignCenter().AlignMiddle()
                    .Text(string.IsNullOrWhiteSpace(item.OrderNumber) ? item.OrderId.ToString() : item.OrderNumber).FontSize(8);
                table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").PaddingVertical(3).PaddingHorizontal(2)
                    .AlignMiddle().Column(col =>
                    {
                        col.Item().Text(item.Summary).FontSize(7.5f);
                        col.Item().Text(item.Start.HasValue && item.End.HasValue
                            ? $"المدة {(item.End.Value.Date - item.Start.Value.Date).Days + 1} يوم · من {item.Start.Value:yyyy/MM/dd} إلى {item.End.Value:yyyy/MM/dd}"
                            : "المدة والمواعيد غير محددة").FontSize(6.5f).FontColor("#64748B");
                    });

                if (!item.Start.HasValue || !item.End.HasValue)
                {
                    table.Cell().ColumnSpan((uint)days).BorderBottom(0.5f).BorderColor("#EDE6D2")
                        .AlignCenter().AlignMiddle().Text("المواعيد غير محددة").FontSize(7).FontColor("#94A3B8");
                    continue;
                }
                var startIdx = Math.Max(0, (item.Start.Value.Date - from.Date).Days);
                var endIdx = Math.Min(days - 1, (item.End.Value.Date - from.Date).Days);
                if (endIdx < 0 || startIdx > days - 1)
                {
                    table.Cell().ColumnSpan((uint)days).BorderBottom(0.5f).BorderColor("#EDE6D2")
                        .AlignCenter().AlignMiddle().Text("خارج الفترة").FontSize(7).FontColor("#94A3B8");
                    continue;
                }
                for (var i = 0; i < startIdx; i++) DayCell(table, from.Date.AddDays(i));
                table.Cell().ColumnSpan((uint)(endIdx - startIdx + 1))
                    .BorderBottom(0.5f).BorderColor("#EDE6D2").PaddingVertical(4).PaddingHorizontal(1)
                    .AlignMiddle().Background("#" + StateColor(item.State)).AlignCenter()
                    .Text(item.StateLabel).Bold().FontSize(6.5f).FontColor(Colors.White);
                for (var i = endIdx + 1; i < days; i++) DayCell(table, from.Date.AddDays(i));
                foreach (var sub in item.SubStages)
                {
                    table.Cell().ColumnSpan(2).BorderBottom(0.5f).BorderColor("#EDE6D2");
                    table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").PaddingVertical(2).PaddingHorizontal(2)
                        .Text($"↳ فرعية {sub.Name}: {sub.Start:yyyy/MM/dd} ← {sub.End:yyyy/MM/dd}").Italic().FontSize(6.5f);
                    var sIdx = Math.Max(0, (sub.Start.Date - from.Date).Days);
                    var eIdx = Math.Min(days - 1, (sub.End.Date - from.Date).Days);
                    if (eIdx < 0 || sIdx > days - 1)
                    {
                        table.Cell().ColumnSpan((uint)days).BorderBottom(0.5f).BorderColor("#EDE6D2")
                            .AlignCenter().Text("خارج الفترة").FontSize(6.5f).FontColor("#94A3B8");
                        continue;
                    }
                    for (var i = 0; i < sIdx; i++) DayCell(table, from.Date.AddDays(i));
                    table.Cell().ColumnSpan((uint)(eIdx - sIdx + 1))
                        .BorderBottom(0.5f).BorderColor("#EDE6D2").PaddingVertical(2).PaddingHorizontal(1)
                        .AlignMiddle().Background(sub.Salon ? "#7C5CBF" : "#" + Gold).AlignCenter()
                        .Text(sub.Name).Bold().FontSize(6f).FontColor(sub.Salon ? Colors.White : "#" + Navy);
                    for (var i = eIdx + 1; i < days; i++) DayCell(table, from.Date.AddDays(i));
                }
            }
            if (plan.Rows.Count == 0)
            {
                table.Cell().ColumnSpan((uint)(3 + days)).AlignCenter().PaddingVertical(12)
                    .Text("لا أوامر في هذا القسم خلال الفترة المختارة.").FontSize(9);
            }
        });
    }

    private static void DayCell(TableDescriptor table, DateTime date)
    {
        if (date == DateTime.Today)
            table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").Background("#FBF3D5").Text("");
        else
            table.Cell().BorderBottom(0.5f).BorderColor("#EDE6D2").Text("");
    }
}
