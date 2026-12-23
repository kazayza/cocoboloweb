using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// PDF كشف الحساب وتقرير الأرصدة — الخلفية الرسمية نفسها للفاتورة
/// وعرض السعر (قرار المالك 2026-12-22): A4 طولي، الخلفية في كل صفحة،
/// المحتوى داخل المنطقة الآمنة (42مم أعلى و38مم أسفل و12مم جانبان
/// كما في طباعة الفاتورة)، ويطبع النتيجة الظاهرة المصفاة فقط.
/// </summary>
public static class PartyStatementPdfBuilder
{
    private static readonly object FontLock = new();
    private static string? FontFamily;
    private const string Navy = "#0A1628";
    private const string Slate = "#1E293B";
    private const string Gold = "#D4AF37";
    private const string Grey = "#64748B";

    public static byte[] CreateStatement(string webRoot, PartyStatementDto s, string printedBy)
    {
        var title = $"كشف حساب {(s.Kind == PartyStatementService.Supplier ? "مورد" : "عميل")}: {s.PartyName}";
        var summary = new[]
        {
            ("الرصيد الافتتاحي", Signed(s.OpeningBalance)),
            ("إجمالي مدين", PartyStatementService.Money(s.TotalDebit)),
            ("إجمالي دائن", PartyStatementService.Money(s.TotalCredit)),
            ("الرصيد الختامي", Signed(s.ClosingBalance)),
            ("المتأخر", PartyStatementService.Money(s.Overdue)),
            ("عدد الفواتير", $"{s.Invoices.Count} (مفتوحة {s.Invoices.Count(i => !i.IsSettled)}، مسددة {s.Invoices.Count(i => i.IsSettled)})"),
            ("الحركات المعروضة", s.Movements.Count.ToString())
        };
        var rows = new List<string[]>();
        if (string.IsNullOrWhiteSpace(s.FilterLabel))
            rows.Add(new[]
            {
                s.From?.ToString("yyyy/MM/dd") ?? "—", "رصيد افتتاحي", "—",
                s.OpeningBalance > 0 ? PartyStatementService.Money(s.OpeningBalance) : "—",
                s.OpeningBalance < 0 ? PartyStatementService.Money(-s.OpeningBalance) : "—",
                Signed(s.OpeningBalance)
            });
        rows.AddRange(s.Movements.Select(m => new[]
        {
            m.Date.ToString("yyyy/MM/dd"),
            m.Kind + (string.IsNullOrWhiteSpace(m.Notes) ? "" : $" — {m.Notes}"),
            m.Reference ?? "—",
            m.Debit != 0 ? PartyStatementService.Money(m.Debit) : "—",
            m.Credit != 0 ? PartyStatementService.Money(m.Credit) : "—",
            Signed(m.RunningBalance)
        }));
        return Build(webRoot, title, PartyStatementService.PeriodLine(s), summary,
            new[] { "التاريخ", "البيان", "المرجع", "مدين", "دائن", "الرصيد" },
            new[] { 1.1f, 3.2f, 1.4f, 1.2f, 1.2f, 1.5f }, rows, printedBy);
    }

    public static byte[] CreateBalances(string webRoot, string kind,
        List<PartyBalanceRowDto> rows, string printedBy)
    {
        var title = kind == PartyStatementService.Supplier ? "أرصدة الموردين" : "أرصدة العملاء";
        var summary = new[]
        {
            ("عدد الأطراف", rows.Count.ToString()),
            ("إجمالي الرصيد", Signed(rows.Sum(r => r.Balance))),
            ("إجمالي المتأخر", PartyStatementService.Money(rows.Sum(r => r.Overdue)))
        };
        var data = rows.Select(r => new[]
        {
            r.Name, r.Phone ?? "—", Signed(r.Balance),
            r.Overdue != 0 ? PartyStatementService.Money(r.Overdue) : "—",
            r.LastMovementDate?.ToString("yyyy/MM/dd") ?? "—"
        }).ToList();
        return Build(webRoot, title, $"بتاريخ {DateTime.Today:yyyy/MM/dd}", summary,
            new[] { "الاسم", "الهاتف", "الرصيد", "المتأخر", "آخر حركة" },
            new[] { 3f, 1.6f, 1.8f, 1.4f, 1.2f }, data, printedBy);
    }

    private static string Signed(decimal balance)
        => balance == 0
            ? "0.00 مسدد"
            : $"{PartyStatementService.Money(Math.Abs(balance))} {PartyStatementService.BalanceLabel(balance)}";

    private static byte[] Build(string webRoot, string title, string filterLine,
        (string Label, string Value)[] summary, string[] headers, float[] widths,
        List<string[]> rows, string printedBy)
    {
        var font = EnsureFont();
        var background = TryRead(Path.Combine(webRoot, "images", "design-background.png"));
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginTop(42, Unit.Millimetre);
                page.MarginBottom(38, Unit.Millimetre);
                page.MarginLeft(12, Unit.Millimetre);
                page.MarginRight(12, Unit.Millimetre);
                page.PageColor(Colors.White);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(font).FontSize(9).FontColor(Slate).DirectionFromRightToLeft());
                if (background != null)
                    page.Background().Image(background).FitArea();
                page.Content().Column(col =>
                {
                    col.Item().Text(title).FontSize(16).Bold().FontColor(Navy);
                    col.Item().PaddingTop(4).Height(2).Background(Gold);
                    col.Item().PaddingTop(6).Text(filterLine).FontSize(9).FontColor(Grey);
                    col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(1.2f); cols.RelativeColumn(1.6f);
                            cols.RelativeColumn(1.2f); cols.RelativeColumn(1.6f);
                        });
                        for (var i = 0; i < summary.Length; i += 2)
                        {
                            SummaryCell(table, summary[i]);
                            if (i + 1 < summary.Length) SummaryCell(table, summary[i + 1]);
                            else { table.Cell(); table.Cell(); }
                        }
                    });
                    col.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            foreach (var w in widths) cols.RelativeColumn(w);
                        });
                        table.Header(header =>
                        {
                            foreach (var h in headers)
                                header.Cell().Background(Navy).Padding(5)
                                    .Text(h).FontSize(8).Bold().FontColor(Colors.White);
                        });
                        var index = 0;
                        foreach (var r in rows)
                        {
                            var shade = index % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            foreach (var cell in r)
                                table.Cell().Background(shade).BorderBottom(0.4f).BorderColor("#E2E8F0")
                                    .Padding(4).Text(cell).FontSize(8);
                            index++;
                        }
                    });
                    col.Item().PaddingTop(10).Row(row =>
                    {
                        row.RelativeItem()
                            .Text($"التاريخ: {DateTime.Now:yyyy/MM/dd HH:mm}    المستخدم: {printedBy}")
                            .FontSize(8).FontColor(Grey);
                        row.ConstantItem(90).AlignLeft().Text(text =>
                        {
                            text.DefaultTextStyle(t => t.FontFamily(font).FontSize(8).FontColor(Grey));
                            text.Span("صفحة ");
                            text.CurrentPageNumber();
                            text.Span(" من ");
                            text.TotalPages();
                        });
                    });
                });
            });
        }).GeneratePdf();
    }

    private static void SummaryCell(TableDescriptor table, (string Label, string Value) item)
    {
        table.Cell().Border(1).BorderColor("#E2E8F0").Background("#F8FAFC")
            .Padding(6).Text(item.Label).FontSize(8).FontColor(Grey);
        table.Cell().Border(1).BorderColor("#E2E8F0").Background(Colors.White)
            .Padding(6).AlignLeft().Text(item.Value).Bold().FontColor(Navy);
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
