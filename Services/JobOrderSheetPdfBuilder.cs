using System.Globalization;
using Cocobolo.JobOrderSheet;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// Builds the أمر تشغيل PDF on the server with QuestPDF, from the same SheetModel the screen
/// renders, in the owner-approved design (2026-12-11): navy/gold/cream, logo and client address
/// in the header/footer of every page, index cover, per-product pages, one approval page.
/// Page size is the sheet's own 540 x 780 pt so the PDF matches the screen page for page.
/// Font: Arial on the server (DESIGN_RULES PDF rule; Tajawal is not in wwwroot/fonts).
/// No prices or costs anywhere.
/// </summary>
public static class JobOrderSheetPdfBuilder
{
    private const double PageW = 540;
    private const double PageH = 780;
    private const double Inset = 22;
    private const double BodyW = PageW - Inset * 2;

    private const string Navy = "#081426";
    private const string Ink = "#14243C";
    private const string Gold = "#C9A227";
    private const string GoldLight = "#E3C878";
    private const string Cream = "#FAF6ED";
    private const string CreamDeep = "#F3EDDD";
    private const string Border = "#E5D9BE";
    private const string Muted = "#6B7A90";
    private const string Label = "#8A7A52";
    private const string Body = "#43536B";
    private const string White = "#FFFFFF";
    private const string Red = "#B42318";
    private const string RedBg = "#FEF3F2";
    private const string Green = "#027A48";
    private const string GreenBg = "#ECFDF3";

    private static readonly object FontLock = new();
    private static string? _fontFamily;

    public static byte[] Create(SheetModel model, string webRoot, IReadOnlyDictionary<int, byte[]>? productImages = null)
    {
        var font = EnsureFont();
        var images = new ImageStore(webRoot, productImages);
        var logo = images.Load(model.Assets.LogoUrl);

        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(document =>
        {
            foreach (var page in model.Pages)
            {
                document.Page(pdf =>
                {
                    pdf.Size((float)PageW, (float)PageH, Unit.Point);
                    pdf.Margin(0);
                    pdf.PageColor(Colors.White);
                    pdf.ContentFromRightToLeft();
                    pdf.DefaultTextStyle(t => t.FontFamily(font).FontSize(10).FontColor(Ink).DirectionFromRightToLeft());
                    pdf.Content().Layers(layers =>
                    {
                        layers.PrimaryLayer().Element(c => At(c, 0, 0, PageW, PageH));
                        Header(layers, page, model, logo);
                        layers.Layer().Element(c => At(c, Inset, 106, BodyW, PageH - 106 - 34)
                            .Column(col => BodyColumn(col, page, model, images)));
                        Footer(layers, page, model);
                    });
                });
            }
        }).GeneratePdf();
    }

    // ------------------------------------------------------------------ chrome

    private static void Header(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo)
    {
        layers.Layer().Element(c => At(c, 0, 0, PageW, 92).Background(Navy));
        layers.Layer().Element(c => At(c, 0, 89.5, PageW, 2.5).Background(Gold));
        if (logo != null)
            layers.Layer().Element(c => At(c, PageW - 18 - 104, 14, 104, 58).Image(logo).FitArea());
        layers.Layer().Element(c => At(c, Inset, 12, PageW - Inset - 140, 72).Column(col =>
        {
            col.Item().AlignRight().Text(BandTitle(page, model)).FontSize(19).Bold().FontColor(White).LineHeight(1.15f);
            var sub = BandSub(page, model);
            if (!string.IsNullOrWhiteSpace(sub))
                col.Item().PaddingTop(2).AlignRight().Text(sub).FontSize(10.5f).FontColor(GoldLight);
            var client = "العميل: " + model.CustomerName
                + (string.IsNullOrWhiteSpace(model.Address) ? "" : " · العنوان: " + model.Address)
                + (string.IsNullOrWhiteSpace(model.InvoiceRef) ? "" : " · " + model.InvoiceRef)
                + (string.IsNullOrWhiteSpace(model.DeliveryDate) ? "" : " · التسليم " + model.DeliveryDate);
            col.Item().PaddingTop(3).AlignRight().Text(client).FontSize(9.5f).FontColor("#D8E2F0");
        }));
    }

    private static void Footer(LayersDescriptor layers, SheetPage page, SheetModel model)
    {
        layers.Layer().Element(c => At(c, Inset, PageH - 34, BodyW, 26)
            .BorderTop(0.8f).BorderColor(Gold).PaddingTop(5).Row(row =>
            {
                row.RelativeItem().AlignRight().Text(
                    "أمر تشغيل" + (string.IsNullOrWhiteSpace(model.InvoiceRef) ? "" : " · " + model.InvoiceRef))
                    .FontSize(9).FontColor(Muted);
                row.RelativeItem().AlignCenter().Text(
                    model.CustomerName + (string.IsNullOrWhiteSpace(model.Address) ? "" : " — " + model.Address))
                    .FontSize(9).FontColor(Muted);
                row.RelativeItem().AlignLeft().Text("صفحة " + page.Number + " / " + page.Total)
                    .FontSize(9).FontColor(Muted);
            }));
    }

    private static string BandTitle(SheetPage page, SheetModel model) => page.Kind switch
    {
        SheetPageKind.Index => model.CustomerName,
        SheetPageKind.Spec => page.ProductTitle,
        SheetPageKind.Details => "تفاصيل القطع والمتغيرات",
        SheetPageKind.Drawing => page.DrawingKind,
        SheetPageKind.Approval => "اعتماد أمر التشغيل",
        _ => page.ProductTitle
    };

    private static string BandSub(SheetPage page, SheetModel model) => page.Kind switch
    {
        SheetPageKind.Index => "أمر تشغيل · فهرس المنتجات والمكونات",
        SheetPageKind.Spec => string.Join(" · ", new[] { "أمر تشغيل", model.CustomerName, page.SubLine }
            .Where(x => !string.IsNullOrWhiteSpace(x))),
        SheetPageKind.Details => string.Join(" · ", new[] { page.ProductTitle, model.CustomerName }
            .Where(x => !string.IsNullOrWhiteSpace(x))),
        SheetPageKind.Drawing => string.Join(" · ", new[] { page.ProductTitle,
            page.MetaCells.Count > 0 ? "كود " + page.MetaCells[0].Value : "" }
            .Where(x => !string.IsNullOrWhiteSpace(x))),
        SheetPageKind.Approval => "الشروط والتوقيعات"
            + (string.IsNullOrWhiteSpace(model.InvoiceRef) ? "" : " · " + model.InvoiceRef),
        _ => page.SubLine
    };

    // ------------------------------------------------------------------ body

    private static void BodyColumn(ColumnDescriptor col, SheetPage page, SheetModel model, ImageStore images)
    {
        switch (page.Kind)
        {
            case SheetPageKind.Index: IndexBody(col, page); break;
            case SheetPageKind.Spec: SpecBody(col, page, images); break;
            case SheetPageKind.Details: DetailsBody(col, page, images); break;
            case SheetPageKind.Drawing: DrawingBody(col, page, images); break;
            case SheetPageKind.Approval: ApprovalBody(col, page, model); break;
            default:
                foreach (var slot in page.Slots)
                {
                    var img = images.Load(slot.Url);
                    if (img != null)
                        col.Item().PaddingBottom(8).Element(x => RoundedImage(x, BodyW, 252, img, 10, White));
                }
                break;
        }
    }

    private static void IndexBody(ColumnDescriptor col, SheetPage page)
    {
        Cells(col, page.IndexCells, 3);
        Heading(col, "فهرس أمر التشغيل", IndexCountText(page));
        foreach (var product in page.IndexProducts)
        {
            col.Item().PaddingBottom(10).Border(0.8f).BorderColor(Border).Background(White)
                .Padding(10).Column(box =>
                {
                    box.Item().Row(row =>
                    {
                        row.AutoItem().Element(x => Disc(x, product.No.ToString(), Gold, Navy));
                        row.RelativeItem().PaddingRight(9).AlignMiddle()
                            .Text(product.Name).FontSize(14).Bold().FontColor(Ink);
                        row.AutoItem().AlignMiddle().Element(x => Pill(x, product.CountText));
                    });
                    box.Item().PaddingTop(3).PaddingRight(31).Text(
                        "كود " + product.Code + " · كمية " + product.Qty
                        + (string.IsNullOrWhiteSpace(product.PageRange) ? "" : " · " + product.PageRange))
                        .FontSize(9.5f).FontColor(Muted);
                    for (var i = 0; i < product.Components.Count; i++)
                    {
                        var comp = product.Components[i];
                        var number = (i + 1).ToString();
                        box.Item().PaddingTop(4).BorderTop(0.6f).BorderColor("#F0E7D2").PaddingTop(4).Row(row =>
                        {
                            row.AutoItem().Element(x => Disc(x, number, Navy, GoldLight, 16));
                            row.RelativeItem().PaddingRight(9).AlignMiddle()
                                .Text(comp.Name + " — " + comp.Qty).FontSize(11.5f).Bold().FontColor(Ink);
                            if (!string.IsNullOrWhiteSpace(comp.Size))
                                row.AutoItem().AlignMiddle().Text("\u202A" + comp.Size + "\u202C").FontSize(11).FontColor(Body).DirectionFromLeftToRight();
                        });
                    }
                });
        }
        if (page.SheetPagesList.Count > 0)
        {
            col.Item().Border(0.8f).BorderColor(Border).Background(Cream).Padding(10).Column(box =>
            {
                box.Item().Text("صفحات الورقة").FontSize(12.5f).Bold().FontColor(Ink);
                box.Item().PaddingTop(5).Text(string.Join("   ·   ", page.SheetPagesList))
                    .FontSize(10.5f).FontColor(Body);
            });
        }
        col.Item().PaddingTop(14).Text("التوقيعات").FontSize(15).Bold().FontColor(Ink);
        col.Item().PaddingTop(8).Row(row =>
        {
            foreach (var name in page.IndexNames)
                row.RelativeItem().PaddingLeft(8).Element(x => Sign(x, name.Label, name.Value, card: false, signature: name.HasSignature));
        });
    }

    private static void SpecBody(ColumnDescriptor col, SheetPage page, ImageStore images)
    {
        Cells(col, page.MetaCells, 4);
        var hero = images.Load(page.HeroUrl);
        if (hero != null)
        {
            col.Item().Layers(layers =>
            {
                layers.PrimaryLayer().Element(x => RoundedImage(x, BodyW, 252, hero, 10, White, CreamDeep));
                layers.Layer().AlignCenter().AlignBottom().PaddingBottom(10)
                    .Background(Navy).PaddingHorizontal(14).PaddingVertical(3)
                    .Text("صورة المنتج").FontSize(10).Bold().FontColor(White);
            });
        }
        else
        {
            col.Item().Height(252).Border(0.8f).BorderColor(Border).Background(CreamDeep)
                .AlignCenter().AlignMiddle().Text("لا توجد صورة للمنتج").FontSize(12).FontColor(Label);
        }
        Heading(col, "المكونات", ComponentsText(page.Components.Count));
        foreach (var comp in page.Components)
        {
            col.Item().PaddingBottom(8).Border(0.8f).BorderColor(Border).BorderRight(3.5f).BorderColor(Gold)
                .Background(White).Padding(8).Column(box =>
                {
                    box.Item().Row(row =>
                    {
                        row.AutoItem().Element(x => Disc(x, comp.No.ToString(), Navy, GoldLight));
                        row.RelativeItem().PaddingRight(9).AlignMiddle()
                            .Text(comp.Name).FontSize(13.5f).Bold().FontColor(Ink);
                        row.AutoItem().AlignMiddle().Element(x => Pill(x, comp.Qty));
                    });
                    if (!string.IsNullOrWhiteSpace(comp.Size))
                        box.Item().PaddingTop(4).PaddingRight(31)
                            .Element(x => SizeLine(x, "المقاس: ", comp.Size, 12, bold: true));
                    if (!string.IsNullOrWhiteSpace(comp.Variables))
                        box.Item().PaddingTop(2).PaddingRight(31)
                            .Text("المتغيرات: " + comp.Variables).FontSize(10.5f).FontColor(Body);
                    if (!string.IsNullOrWhiteSpace(comp.Exclusions))
                        box.Item().PaddingTop(4).PaddingRight(31)
                            .Text("الاستبعادات: " + comp.Exclusions).FontSize(9.5f).FontColor(Label);
                    if (!string.IsNullOrWhiteSpace(comp.PendingValues))
                        box.Item().PaddingTop(5).PaddingRight(31).Border(0.8f).BorderColor(Red)
                            .Background(RedBg).Padding(5)
                            .Text("تنبيه: بانتظار تحديد قيمة: " + comp.PendingValues + " — ليست قيمة نهائية")
                            .FontSize(10).Bold().FontColor(Red);
                });
        }
        if (!string.IsNullOrWhiteSpace(page.ManufacturingNotes))
            col.Item().Border(0.8f).BorderColor(Border).Background(Cream).Padding(8)
                .Text("ملاحظات التصنيع: " + page.ManufacturingNotes).FontSize(11).FontColor(Ink);
    }

    private static void DetailsBody(ColumnDescriptor col, SheetPage page, ImageStore images)
    {
        foreach (var block in page.Blocks)
        {
            if (block.IsSection)
            {
                Heading(col, block.Title, block.Note);
                foreach (var line in block.Lines)
                {
                    col.Item().PaddingBottom(7).Border(0.8f).BorderColor(Border).Background(Cream)
                        .Padding(8).Row(row =>
                        {
                            row.AutoItem().AlignMiddle().Text(line.Label).FontSize(11).Bold().FontColor(Ink);
                            row.RelativeItem().PaddingRight(12).AlignMiddle()
                                .Text(line.Value).FontSize(11).FontColor(line.IsPending ? Red : Body);
                            var shot = images.Load(line.ImageUrl);
                            if (shot != null)
                                row.AutoItem().Element(x => RoundedImage(x, 58, 44, shot, 6, Cream));
                        });
                }
            }
            else
            {
                col.Item().PaddingBottom(10).Border(0.8f).BorderColor(Border).Background(White)
                    .Padding(10).Column(box =>
                    {
                        box.Item().Row(row =>
                        {
                            if (block.No > 0)
                                row.AutoItem().Element(x => Disc(x, block.No.ToString(), Gold, Navy));
                            row.RelativeItem().PaddingRight(9).AlignMiddle()
                                .Text(block.Title).FontSize(14).Bold().FontColor(Ink);
                            if (!string.IsNullOrWhiteSpace(block.Note))
                                row.AutoItem().AlignMiddle().Element(x => Pill(x, block.Note!));
                        });
                        if (!string.IsNullOrWhiteSpace(block.Size))
                            box.Item().PaddingTop(4).PaddingBottom(8)
                                .Element(x => SizeLine(x, "المقاس: ", block.Size, 12, bold: true));
                        box.Item().Row(body =>
                        {
                            body.RelativeItem().Column(lines =>
                            {
                                foreach (var line in block.Lines)
                                {
                                    lines.Item().PaddingBottom(6).Border(0.8f).BorderColor(Border)
                                        .Background(Cream).Padding(6).Row(row =>
                                        {
                                            row.RelativeItem().Column(text =>
                                            {
                                                text.Item().Text(line.Label).FontSize(9).FontColor(Label);
                                                text.Item().Text(line.Value).FontSize(12).Bold().FontColor(line.IsPending ? Red : Ink);
                                            });
                                            var shot = images.Load(line.ImageUrl);
                                            if (shot != null)
                                                row.AutoItem().Element(x => RoundedImage(x, 66, 50, shot, 6, Cream));
                                        });
                                }
                                if (!string.IsNullOrWhiteSpace(block.Exclusions))
                                    lines.Item().PaddingTop(4)
                                        .Text("الاستبعادات: " + block.Exclusions).FontSize(9.5f).FontColor(Label);
                                if (!string.IsNullOrWhiteSpace(block.PendingValues))
                                    lines.Item().PaddingTop(5).Border(0.8f).BorderColor(Red)
                                        .Background(RedBg).Padding(5)
                                        .Text("تنبيه: بانتظار تحديد قيمة: " + block.PendingValues + " — ليست قيمة نهائية")
                                        .FontSize(10).Bold().FontColor(Red);
                            });
                            var photo = images.Load(block.PiecePhotoUrl) ?? images.Load(block.ImageUrl);
                            if (photo != null)
                            {
                                body.ConstantItem(150).PaddingRight(12)
                                    .Element(x => RoundedImage(x, 138, 150, photo, 8, White, CreamDeep));
                            }
                        });
                    });
            }
        }
    }

    private static void DrawingBody(ColumnDescriptor col, SheetPage page, ImageStore images)
    {
        if (page.DrawingSections.Any(s => string.IsNullOrWhiteSpace(s.Size)))
        {
            col.Item().PaddingBottom(10).Border(1).BorderColor(Red).Background(RedBg).Padding(8).Column(box =>
            {
                box.Item().Text("تنبيه مقاس").FontSize(12).Bold().FontColor(Red);
                box.Item().PaddingTop(2)
                    .Text("قطعة بلا مقاس في ملف العميل — راجع مهندس التنفيذ قبل التنفيذ")
                    .FontSize(11).FontColor(Red);
            });
        }
        foreach (var section in page.DrawingSections)
        {
            col.Item().PaddingBottom(12).Column(box =>
            {
                box.Item().Border(0.8f).BorderColor(Border).Background(Cream).Padding(7).Column(title =>
                {
                    title.Item().Text(section.No + " · " + section.Name
                        + (page.DrawingKind == "تصميم مصنع" ? " — تصميم مصنع" : ""))
                        .FontSize(13).Bold().FontColor(Ink);
                    title.Item().PaddingTop(1).Text(text =>
                    {
                        text.Span("الكمية: " + section.Qty
                            + (string.IsNullOrWhiteSpace(section.Size) ? "" : " · مقاس الملف: "))
                            .FontSize(10.5f).FontColor(Body);
                        if (!string.IsNullOrWhiteSpace(section.Size))
                            text.Span("\u202A" + section.Size + "\u202C").FontSize(10.5f).FontColor(Body).DirectionFromLeftToRight();
                    });
                });
                var drawing = images.Load(section.ImageUrl);
                if (drawing != null)
                {
                    box.Item().PaddingTop(7).Element(x => RoundedImage(x, BodyW, 192, drawing, 8, White));
                }
                else
                {
                    box.Item().PaddingTop(7).Height(192).Border(0.8f).BorderColor(Border)
                        .Background(Cream).AlignCenter().AlignMiddle()
                        .Text("لا يوجد " + page.DrawingKind + " مرفق لهذه القطعة")
                        .FontSize(11.5f).FontColor(Label);
                }
                if (!string.IsNullOrWhiteSpace(section.Variables))
                    box.Item().PaddingTop(5)
                        .Text("الخامات والمتغيرات: " + section.Variables).FontSize(10.5f).FontColor(Body);
                if (!string.IsNullOrWhiteSpace(section.PendingValues))
                    box.Item().PaddingTop(5).Border(0.8f).BorderColor(Red)
                        .Background(RedBg).Padding(5)
                        .Text("تنبيه: بانتظار تحديد قيمة: " + section.PendingValues + " — ليست قيمة نهائية")
                        .FontSize(10).Bold().FontColor(Red);
            });
        }
    }

    private static void ApprovalBody(ColumnDescriptor col, SheetPage page, SheetModel model)
    {
        col.Item().Border(0.8f).BorderColor(Border).Background(Cream).Padding(12).Column(box =>
        {
            box.Item().Text("اسم العميل: " + model.CustomerName).FontSize(14).Bold().FontColor(Ink);
            box.Item().PaddingTop(3).Text("عنوان الاستلام: " + model.ReceiveAddress
                + (string.IsNullOrWhiteSpace(model.DeliveryDate) ? "" : " · تاريخ التسليم: " + model.DeliveryDate))
                .FontSize(11).FontColor(Body);
        });
        col.Item().PaddingTop(16).Text("الشروط").FontSize(15).Bold().FontColor(Ink);
        // Fixed approval text — owner: keep it exactly as it is, word for word.
        col.Item().PaddingTop(8).Text(
            "تم الاطلاع و الموافقة علي امر التشغيل ورقيا او pdf و لا يحق للعميل اجراء أي تعديل بعد الموافق علي ال job order")
            .FontSize(13).FontColor(Ink).LineHeight(1.9f);
        col.Item().PaddingTop(8).Text(
            "ينطبق على job order  الشروط و الاحكام المرفقة في التعاقد")
            .FontSize(13).FontColor(Ink).LineHeight(1.9f);
        col.Item().PaddingTop(18).Text("التوقيعات").FontSize(15).Bold().FontColor(Ink);
        col.Item().PaddingTop(8).Row(row =>
        {
            row.RelativeItem().PaddingLeft(6).Element(x => Sign(x, "توقيع العميل", model.CustomerName, card: true));
            row.RelativeItem().PaddingRight(6).Element(x => Sign(x, "مهندس التصميم", model.DesignName, card: true));
        });
        col.Item().PaddingTop(12).Row(row =>
        {
            // Execution engineer is listed only — no signature (owner 2026-12-11).
            row.RelativeItem().PaddingLeft(6).Element(x => Sign(x, "مهندس التنفيذ", model.ExecutionName, card: true, signature: false));
            row.RelativeItem().PaddingRight(6).Element(x => Sign(x, "موظف المبيعات", model.SalesName, card: true));
        });
        col.Item().PaddingTop(16).Text("تاريخ الاعتماد: ........ / ........ / ........")
            .FontSize(11.5f).FontColor(Body);
    }

    // ------------------------------------------------------------------ pieces

    private static void Cells(ColumnDescriptor col, List<SheetMetaCell> cells, int perRow)
    {
        for (var start = 0; start < cells.Count; start += perRow)
        {
            var slice = cells.Skip(start).Take(perRow).ToList();
            col.Item().PaddingBottom(8).Row(row =>
            {
                foreach (var cell in slice)
                {
                    row.RelativeItem().PaddingLeft(4).Border(0.8f).BorderColor(Border)
                        .Background(Cream).Padding(7).Column(box =>
                        {
                            box.Item().Text(cell.Label).FontSize(9).FontColor(Label);
                            box.Item().PaddingTop(1)
                                .Text(string.IsNullOrWhiteSpace(cell.Value) ? "—" : cell.Value)
                                .FontSize(13).Bold().FontColor(Ink);
                        });
                }
            });
        }
        col.Item().PaddingBottom(4);
    }

    private static void Heading(ColumnDescriptor col, string title, string? pill)
    {
        col.Item().PaddingTop(10).PaddingBottom(8).Row(row =>
        {
            row.RelativeItem().AlignMiddle().Text(title).FontSize(15).Bold().FontColor(Ink);
            if (!string.IsNullOrWhiteSpace(pill))
                row.AutoItem().AlignMiddle().Element(x => Pill(x, pill!));
        });
    }

    private static void Pill(IContainer container, string text)
        => container.Border(0.8f).BorderColor(Border).Background(CreamDeep)
            .PaddingHorizontal(10).PaddingVertical(2)
            .Text(text).FontSize(9.5f).Bold().FontColor("#6E5A1E");

    private static void Disc(IContainer container, string number, string fill, string textColor, float size = 22)
        => container.Width(size).Height(size).Layers(layers =>
        {
            layers.PrimaryLayer().Svg(
                "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + size + "\" height=\"" + size
                + "\" viewBox=\"0 0 " + size + " " + size + "\"><circle cx=\"" + size / 2 + "\" cy=\"" + size / 2
                + "\" r=\"" + size / 2 + "\" fill=\"" + fill + "\"/></svg>");
            layers.Layer().AlignCenter().AlignMiddle()
                .Text(number).FontSize(size >= 22 ? 11 : 9).Bold().FontColor(textColor);
        });

    private static void Sign(IContainer container, string label, string value, bool card, bool signature = true)
    {
        var box = card
            ? container.Border(0.8f).BorderColor(Border).Background(White).Padding(10)
            : container;
        box.Column(col =>
        {
            col.Item().Text(label).FontSize(9.5f).FontColor(Label);
            col.Item().PaddingTop(2).MinHeight(16).Text(value ?? "").FontSize(12.5f).Bold().FontColor(Ink);
            if (signature)
            {
                col.Item().Height(26).BorderBottom(1.2f).BorderColor(Gold);
                col.Item().PaddingTop(3).Text("التوقيع").FontSize(8.5f).FontColor(Muted);
            }
        });
    }

    /// <summary>
    /// Image with the screen's rounded corners. QuestPDF 2024.12 has no corner-radius/clip for
    /// images (that is why the PDF came out square while the screen, with CSS border-radius +
    /// overflow:hidden, is rounded), so: a rounded frame is drawn as SVG, the image is placed
    /// centred at its true aspect size inside it, and an SVG mask paints the image's four
    /// corners back to the frame colour with a rounded border stroke on top.
    /// Radii match the CSS: hero 10, piece/drawing 8, variant 6.
    /// </summary>
    private static void RoundedImage(IContainer container, double width, double height, byte[] image,
        double radius, string outside, string? inside = null)
    {
        inside ??= outside;
        var (iw, ih) = ImageSize(image);
        var scale = iw > 0 && ih > 0 ? Math.Min(width / iw, height / ih) : 1;
        var dw = iw > 0 ? iw * scale : width;
        var dh = ih > 0 ? ih * scale : height;
        var ir = Math.Min(radius, Math.Min(dw, dh) / 2);
        container.Width((float)width).Height((float)height).Layers(layers =>
        {
            layers.PrimaryLayer().Svg(RoundedFrameSvg(width, height, radius, outside, inside));
            layers.Layer().AlignCenter().AlignMiddle().Width((float)dw).Height((float)dh)
                .Image(image).FitArea();
            layers.Layer().AlignCenter().AlignMiddle().Width((float)dw).Height((float)dh)
                .Svg(CornerMaskSvg(dw, dh, ir, inside));
        });
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Rounded frame: corners painted back to the surrounding colour, inside filled, border stroked.</summary>
    private static string RoundedFrameSvg(double w, double h, double r, string outside, string inside)
        => "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + N(w) + "\" height=\"" + N(h)
            + "\" viewBox=\"0 0 " + N(w) + " " + N(h) + "\">"
            + "<path fill-rule=\"evenodd\" fill=\"" + outside + "\" d=\"" + OutsideRoundedPath(w, h, r) + "\"/>"
            + "<rect x=\"0.4\" y=\"0.4\" width=\"" + N(w - 0.8) + "\" height=\"" + N(h - 0.8)
            + "\" rx=\"" + N(r) + "\" fill=\"" + inside + "\" stroke=\"" + Border
            + "\" stroke-width=\"0.8\"/></svg>";

    /// <summary>Paints an image's square corners back to the frame colour and strokes its rounded border.</summary>
    private static string CornerMaskSvg(double w, double h, double r, string inside)
        => "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + N(w) + "\" height=\"" + N(h)
            + "\" viewBox=\"0 0 " + N(w) + " " + N(h) + "\">"
            + "<path fill-rule=\"evenodd\" fill=\"" + inside + "\" d=\"" + OutsideRoundedPath(w, h, r) + "\"/>"
            + "<rect x=\"0.4\" y=\"0.4\" width=\"" + N(w - 0.8) + "\" height=\"" + N(h - 0.8)
            + "\" rx=\"" + N(r) + "\" fill=\"none\" stroke=\"" + Border
            + "\" stroke-width=\"0.8\"/></svg>";

    private static string OutsideRoundedPath(double w, double h, double r)
        => "M0 0H" + N(w) + "V" + N(h) + "H0Z"
            + "M" + N(r) + " 0H" + N(w - r) + "A" + N(r) + " " + N(r) + " 0 0 1 " + N(w) + " " + N(r)
            + "V" + N(h - r) + "A" + N(r) + " " + N(r) + " 0 0 1 " + N(w - r) + " " + N(h)
            + "H" + N(r) + "A" + N(r) + " " + N(r) + " 0 0 1 0 " + N(h - r)
            + "V" + N(r) + "A" + N(r) + " " + N(r) + " 0 0 1 " + N(r) + " 0Z";

    /// <summary>Pixel size from the image header (PNG/JPEG/GIF/BMP); (0,0) when unknown.</summary>
    private static (int W, int H) ImageSize(byte[] b)
    {
        try
        {
            if (b.Length > 24 && b[0] == 0x89 && b[1] == 0x50) // PNG IHDR
                return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19],
                        (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
            if (b.Length > 10 && b[0] == 0x47 && b[1] == 0x49) // GIF
                return (b[6] | (b[7] << 8), b[8] | (b[9] << 8));
            if (b.Length > 26 && b[0] == 0x42 && b[1] == 0x4D) // BMP
                return (BitConverter.ToInt32(b, 18), Math.Abs(BitConverter.ToInt32(b, 22)));
            if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8) // JPEG: walk segments to a SOF marker
            {
                var i = 2;
                while (i + 9 < b.Length)
                {
                    if (b[i] != 0xFF) { i++; continue; }
                    var marker = b[i + 1];
                    if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                        return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                    var len = (b[i + 2] << 8) | b[i + 3];
                    if (len < 2) break;
                    i += 2 + len;
                }
            }
        }
        catch { }
        return (0, 0);
    }

    /// <summary>Size line with the dimension sequence kept left-to-right inside the Arabic line.</summary>
    private static void SizeLine(IContainer container, string prefix, string size, float fontSize, bool bold)
    {
        container.Text(text =>
        {
            var head = text.Span(prefix).FontSize(fontSize).FontColor(Ink);
            if (bold) head.Bold();
            var dims = text.Span("\u202A" + size + "\u202C").FontSize(fontSize).FontColor(Ink).DirectionFromLeftToRight();
            if (bold) dims.Bold();
        });
    }

    private static string ComponentsText(int count) => count switch
    {
        0 => "بدون مكونات",
        1 => "مكون واحد",
        2 => "مكونان",
        _ => count + " مكونات"
    };

    private static string IndexCountText(SheetPage page)
    {
        var products = page.IndexProducts.Count;
        var components = page.IndexProducts.Sum(p => p.Components.Count);
        var productText = products switch { 1 => "منتج واحد", 2 => "منتجان", _ => products + " منتجات" };
        return productText + " · " + ComponentsText(components);
    }

    /// <summary>Places a fixed box on the page: x measured from the right edge, y from the top, in points.</summary>
    private static IContainer At(IContainer page, double xFromRight, double y, double width, double height)
    {
        var left = Math.Max(0, PageW - xFromRight - width);
        var bottom = Math.Max(0, PageH - y - height);
        return page
            .PaddingRight((float)Math.Round(Math.Max(0, xFromRight), 2))
            .PaddingLeft((float)Math.Round(left, 2))
            .PaddingTop((float)Math.Round(Math.Max(0, y), 2))
            .PaddingBottom((float)Math.Round(bottom, 2));
    }

    private static string EnsureFont()
    {
        if (!string.IsNullOrWhiteSpace(_fontFamily)) return _fontFamily;
        lock (FontLock)
        {
            if (!string.IsNullOrWhiteSpace(_fontFamily)) return _fontFamily;
            // Arial carries Arabic on Windows; the Linux paths are for development hosts only.
            var regular = new[]
            {
                @"C:\Windows\Fonts\arial.ttf",
                @"C:\Windows\Fonts\Arial.ttf",
                "/usr/share/fonts/truetype/noto/NotoNaskhArabic-Regular.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
            };
            var bold = new[]
            {
                @"C:\Windows\Fonts\arialbd.ttf",
                @"C:\Windows\Fonts\Arialbd.ttf",
                "/usr/share/fonts/truetype/noto/NotoNaskhArabic-Bold.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
            };
            var chosen = regular.FirstOrDefault(File.Exists);
            if (chosen == null)
                throw new InvalidOperationException("تعذر إنشاء ملف PDF حاليًا. تواصل مع مدير النظام.");

            Register(chosen);
            var boldFile = bold.FirstOrDefault(File.Exists);
            if (boldFile != null) Register(boldFile);
            _fontFamily = chosen.Contains("arial", StringComparison.OrdinalIgnoreCase) ? "Arial"
                : chosen.Contains("NotoNaskhArabic", StringComparison.OrdinalIgnoreCase) ? "Noto Naskh Arabic"
                : "DejaVu Sans";
            return _fontFamily;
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

    /// <summary>Reads image bytes once per path: web paths are resolved against wwwroot.</summary>
    private sealed class ImageStore
    {
        private readonly string _webRoot;
        private readonly IReadOnlyDictionary<int, byte[]>? _productImages;
        private readonly Dictionary<string, byte[]?> _cache = new(StringComparer.OrdinalIgnoreCase);

        public ImageStore(string webRoot, IReadOnlyDictionary<int, byte[]>? productImages)
        {
            _webRoot = webRoot;
            _productImages = productImages;
        }

        public byte[]? Load(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (_cache.TryGetValue(path, out var cached)) return cached;
            byte[]? bytes = null;
            try
            {
                var file = path!;
                // صورتان من قاعدة البيانات: صورة كتالوج بمفتاحها الموجب،
                // وصورة جوب أوردر بمفتاح سالب (-رقمها) حتى لا تختلط بكتالوج.
                const string catalogMarker = "/api/product-image-by-id/";
                const string jobMarker = "/api/job-order-images/";
                var marker = file.Contains(jobMarker, StringComparison.OrdinalIgnoreCase)
                    ? jobMarker : catalogMarker;
                var markerAt = file.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerAt >= 0)
                {
                    var idText = file[(markerAt + marker.Length)..].Trim('/');
                    var query = idText.IndexOf('?');
                    if (query >= 0) idText = idText[..query];
                    if (int.TryParse(idText, out var parsedId) && _productImages != null
                        && _productImages.TryGetValue(
                            marker == jobMarker ? -parsedId : parsedId, out var imageBytes)
                        && imageBytes.Length > 64 && IsSupported(imageBytes))
                    {
                        _cache[path] = imageBytes;
                        return imageBytes;
                    }
                    _cache[path] = null;
                    return null;
                }
                if (file.Contains("://", StringComparison.Ordinal))
                {
                    _cache[path] = null;
                    return null;
                }
                if (file.Length > 0)
                {
                    var candidates = new List<string>();
                    if (!string.IsNullOrWhiteSpace(_webRoot))
                        candidates.Add(Path.Combine(_webRoot, file.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
                    if (Path.IsPathRooted(file)) candidates.Add(file);
                    foreach (var local in candidates.Where(File.Exists))
                    {
                        var raw = File.ReadAllBytes(local);
                        if (raw.Length > 64 && raw.Length <= 12_000_000 && IsSupported(raw)) { bytes = raw; break; }
                    }
                }
            }
            catch { bytes = null; }
            _cache[path] = bytes;
            return bytes;
        }

        private static bool IsSupported(byte[] b)
        {
            if (b.Length < 4) return false;
            if (b[0] == 0xFF && b[1] == 0xD8) return true;
            if (b[0] == 0x89 && b[1] == 0x50) return true;
            if (b[0] == 0x47 && b[1] == 0x49) return true;
            if (b[0] == 0x42 && b[1] == 0x4D) return true;
            return false;
        }
    }
}
