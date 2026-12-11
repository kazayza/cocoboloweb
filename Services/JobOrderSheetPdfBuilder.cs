using System.Globalization;
using Cocobolo.JobOrderSheet;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// Builds the أمر تشغيل PDF on the server with QuestPDF, from the same SheetModel the screen renders.
/// No HTML, no printer dialog: the caller downloads the returned bytes with window.downloadFile.
/// Page size is the sheet's own 540 x 780 pt, so the PDF matches the approved print design page for page.
/// </summary>
public static class JobOrderSheetPdfBuilder
{
    private const double PageW = 540;
    private const double PageH = 780;
    private const double Inset = 14;

    private const string Navy = "#04263C";
    private const string Gold = "#E2C58A";
    private const string Cream = "#FBF7EF";
    private const string CreamText = "#EFE3C6";
    private const string Border = "#E6DCC6";
    private const string Muted = "#7A6A45";
    private const string Ink = "#0B2A43";
    private const string Rule = "#E9E0CC";
    private const string White = "#FFFFFF";

    /// <summary>The numbered disc on the index page: cream fill, gold ring, 18 x 18 pt.</summary>
    private const string Disc =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"18\" height=\"18\" viewBox=\"0 0 18 18\">" +
        "<circle cx=\"9\" cy=\"9\" r=\"8.5\" fill=\"#FBF7EF\" stroke=\"#E2C58A\" stroke-width=\"0.6\"/></svg>";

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
            for (var pageIndex = 0; pageIndex < model.Pages.Count; pageIndex++)
            {
                var page = model.Pages[pageIndex];
                document.Page(pdf =>
                {
                    pdf.Size((float)PageW, (float)PageH, Unit.Point);
                    pdf.Margin(0);
                    pdf.PageColor(Colors.White);
                    pdf.ContentFromRightToLeft();
                    pdf.DefaultTextStyle(t => t.FontFamily(font).FontSize(9.5f).FontColor(Ink).DirectionFromRightToLeft());
                    pdf.Content().Layers(layers =>
                    {
                        switch (page.Kind)
                        {
                            case SheetPageKind.Index:
                                BuildIndex(layers, page, model, logo, images);
                                break;
                            case SheetPageKind.Spec:
                                BuildSpec(layers, page, model, logo, images);
                                break;
                            case SheetPageKind.Drawing:
                                BuildDrawing(layers, page, model, logo, images);
                                break;
                            case SheetPageKind.Approval:
                                BuildApproval(layers, page, model, logo, images);
                                break;
                            default:
                                BuildDetails(layers, page, model, logo, images);
                                break;
                        }

                        // Drawing pages carry their number in the header strip, as the screen does; the rest carry it here.
                        if (pageIndex > 0 && page.Kind != SheetPageKind.Drawing)
                            PageNumber(layers, pageIndex + 1, model.Pages.Count);
                    });
                });
            }
        }).GeneratePdf();
    }

    // ------------------------------------------------------------------ pages

    /// <summary>
    /// The index page: the customer as the heading in the navy band, the job-order line under it,
    /// the address, every product with its own components, and the three names at the foot.
    /// Three layers only (band, body, foot), each laid out top to bottom, so the page reads the same
    /// way the screen does. Every number here is the number job-order-sheet.css uses.
    /// </summary>
    private static void BuildIndex(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo, ImageStore images)
    {
        // ---- the band: logo on the left, the customer and the job-order line on the right ----
        layers.PrimaryLayer().Element(c => At(c, 0, 0, PageW, 96).Background(Navy));
        layers.Layer().Element(c => At(c, 0, 0, 1, 96).Background(Gold));
        layers.Layer().Element(c => At(c, PageW - 1, 0, 1, 96).Background(Gold));
        if (logo != null)
            layers.Layer().Element(c => At(c, PageW - 24 - 110, 17, 110, 62).Image(logo).FitArea());
        layers.Layer().Element(c => At(c, 26, 18, 380, 60).Column(col =>
        {
            col.Item().AlignRight().Text(page.IndexHeading).FontSize(19).Bold().FontColor(White).LineHeight(1.1f);
            if (!string.IsNullOrWhiteSpace(page.IndexMeta))
                col.Item().PaddingTop(6).AlignRight().Text(page.IndexMeta).FontSize(10).FontColor(Gold).LineHeight(1.1f);
        }));

        // ---- the body: the address, then every product with its own components ----
        //      the padding below lands the gold rule at 146pt and the first product at 184pt,
        //      the two positions job-order-sheet.css uses, so the paper and the screen line up
        layers.Layer().Element(c => At(c, 28, 106, 484, 560).Column(col =>
        {
            if (!string.IsNullOrWhiteSpace(page.IndexAddress))
            {
                col.Item().AlignRight().Text("العنوان").FontSize(8.5f).FontColor(Muted).LineHeight(1.1f);
                col.Item().PaddingTop(1).AlignRight().Text(page.IndexAddress).FontSize(11).FontColor(Navy).LineHeight(1.1f);
            }
            col.Item().PaddingTop(19).LineHorizontal(0.6f).LineColor(Gold);

            foreach (var product in page.IndexProducts)
            {
                var firstProduct = product.No == page.IndexProducts[0].No;
                col.Item().PaddingTop(firstProduct ? 33 : 16).PaddingBottom(4).Row(row =>
                {
                    row.AutoItem().PaddingLeft(7).AlignMiddle().Text(product.No.ToString()).FontSize(11).FontColor(Muted);
                    row.RelativeItem().AlignRight().AlignMiddle().Text(product.Name).FontSize(14).Bold().FontColor(Navy);
                    if (!string.IsNullOrWhiteSpace(product.CountText))
                        row.AutoItem().AlignLeft().AlignMiddle().Text(product.CountText).FontSize(9).FontColor(Muted);
                });
                col.Item().LineHorizontal(0.8f).LineColor(Gold);

                for (var i = 0; i < product.Components.Count; i++)
                {
                    var component = product.Components[i];
                    var number = (i + 1).ToString();
                    var meta = string.Join(" · ", new[] { component.Qty, component.Size }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    col.Item().Height(23).BorderBottom(0.4f).BorderColor(Rule).Row(row =>
                    {
                        row.AutoItem().Width(18).Height(18).Layers(inner =>
                        {
                            inner.PrimaryLayer().Svg(Disc);
                            inner.Layer().AlignCenter().AlignMiddle().Text(number).FontSize(8.5f).Bold().FontColor(Navy);
                        });
                        row.RelativeItem().Height(23).PaddingRight(11).AlignMiddle().Text(component.Name).FontSize(11.5f).FontColor(Navy);
                        row.AutoItem().Height(23).AlignMiddle().Text(meta).FontSize(8.5f).FontColor(Muted);
                    });
                }
            }
        }));

        // ---- the foot: the three names on a gold hairline ----
        layers.Layer().Element(c => At(c, 28, 690, 484, 60).Column(col =>
        {
            col.Item().LineHorizontal(0.9f).LineColor(Gold);
            col.Item().PaddingTop(5).Row(row =>
            {
                foreach (var name in page.IndexNames)
                    row.RelativeItem().Column(cell =>
                    {
                        cell.Item().AlignRight().Text(name.Label).FontSize(8.5f).FontColor(Muted);
                        cell.Item().PaddingTop(3).AlignRight().Text(name.Value).FontSize(10.5f).FontColor(Navy);
                    });
            });
        }));
    }

    private static void BuildSpec(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo, ImageStore images)
    {
        Base(layers);
        var bandHeight = page.Continuation ? 52.0 : 168.0;
        Header(layers, page, bandHeight, logo, page.Continuation ? 0 : 4);

        var heroTop = bandHeight + Inset;
        var heroHeight = 300.0;
        var hero = images.Load(page.HeroUrl);
        if (hero != null)
            layers.Layer().Element(c => At(c, Inset, heroTop, PageW - Inset * 2, heroHeight).Image(hero).FitArea());

        var columnsTop = hero != null ? heroTop + heroHeight + 16 : bandHeight + Inset;
        var columnsHeight = PageH - columnsTop - (page.NoteLines.Count > 0 ? 96 : 40);
        var columnWidth = (PageW - Inset * 2 - 16) / 2;

        // المقاسات on the right, الخامات on the left
        layers.Layer().Element(c => At(c, Inset, columnsTop, columnWidth, columnsHeight)
            .Column(col => SizeColumn(col, "المقاسات", page.SizeCards)));
        layers.Layer().Element(c => At(c, Inset + columnWidth + 16, columnsTop, columnWidth, columnsHeight)
            .Column(col => MaterialColumn(col, "الخامات", page.MaterialCards)));

        if (page.NoteLines.Count > 0)
        {
            layers.Layer().Element(c => At(c, Inset, PageH - 96, PageW - Inset * 2, 66)
                .Column(col =>
                {
                    col.Item().Element(x => SectionTitle(x, "ملاحظات"));
                    foreach (var line in page.NoteLines)
                        col.Item().PaddingTop(1.5f).Text(line).FontSize(9.5f).FontColor(Ink);
                }));
        }
    }

    private static void BuildDetails(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo, ImageStore images)
    {
        Base(layers);
        var bandHeight = page.Continuation ? 52.0 : 113.0;
        Header(layers, page, bandHeight, logo, 0);

        var top = bandHeight + (page.Continuation ? 14 : 13);
        var height = PageH - top - 44;

        layers.Layer().Element(c => At(c, Inset, top, PageW - Inset * 2, height)
            .Column(col =>
            {
                var first = true;
                foreach (var block in page.Blocks)
                {
                    var top = first ? 0f : (block.IsSection ? 8f : 7f);
                    first = false;
                    if (block.IsSection)
                    {
                        col.Item().PaddingTop(first ? 0f : 8f).Element(x => SectionTitle(x, block.Title));
                        foreach (var line in block.Lines)
                            col.Item().Element(x => PlainLine(x, line, images));
                    }
                    else
                    {
                        col.Item().PaddingTop(top).Element(x => Card(x, block, images));
                    }
                }
            }));

        Footer(layers, page);
    }

    private static void BuildDrawing(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo, ImageStore images)
    {
        Base(layers);
        // The screen's drawing page carries a compact strip, not the full band: product name on the right,
        // invoice and page number on the left. The paper says the same thing in the same place.
        layers.Layer().Element(c => At(c, 0, 0, PageW, 52).Background(Navy));
        layers.Layer().Element(c => At(c, 0, 0, 1, 52).Background(Gold));
        layers.Layer().Element(c => At(c, PageW - 1, 0, 1, 52).Background(Gold));
        layers.Layer().Element(c => At(c, 16, 15, PageW - 32, 26)
            .AlignRight().Text(page.ProductTitle).FontSize(15).Bold().FontColor(White));
        if (!string.IsNullOrWhiteSpace(page.CompactMeta))
            layers.Layer().Element(c => At(c, 16, 18, PageW - 32, 20)
                .AlignLeft().Text(page.CompactMeta).FontSize(11).FontColor(Gold));

        if (!string.IsNullOrWhiteSpace(page.HeaderNote))
            layers.Layer().Element(c => At(c, 16, 33, 300, 14).AlignLeft()
                .Text(page.HeaderNote).FontSize(8.5f).FontColor(Gold).LineHeight(1.1f));

        layers.Layer().Element(c => At(c, 28, 62, PageW - 56, 30)
            .Column(col => col.Item().AlignRight().Text(text =>
            {
                text.Span(page.DrawingTitle).FontSize(15).Bold().FontColor(Navy);
                text.Span("   ");
                text.Span(page.DrawingKind).FontSize(11).FontColor(Muted);
            })));

        var drawing = images.Load(page.DrawingUrl);
        layers.Layer().Element(c => At(c, 28, 92, PageW - 56, PageH - 92 - 44)
            .Border(0.5f).BorderColor(Border)
            .Padding(2)
            .Element(box =>
            {
                if (drawing != null) box.Image(drawing).FitArea();
            }));

        Footer(layers, page);
    }

    private static void BuildApproval(LayersDescriptor layers, SheetPage page, SheetModel model, byte[]? logo, ImageStore images)
    {
        Base(layers);
        var background = images.Load(model.Assets.ApprovalBackgroundUrl);
        if (background != null)
            layers.Layer().Element(c => At(c, 0, 120.4, 543, 665.2).Image(background).FitArea());

        layers.Layer().Element(c => At(c, 0, 0, PageW, 149).Background(Navy));

        // the mark keeps the middle of the band to itself; the two lines live in the side margins and never run into it
        if (logo != null)
            layers.Layer().Element(c => At(c, 186, 8, 168, 94).Image(logo).FitArea());

        layers.Layer().Element(c => At(c, 9, 26, 164, 84)
            .Element(box => box.AlignMiddle().Column(col => col.Item().AlignRight()
                .Text("اسم العميل: " + model.CustomerName).FontSize(13).FontColor(Gold))));
        layers.Layer().Element(c => At(c, 367, 26, 164, 84)
            .Element(box => box.AlignMiddle().Column(col => col.Item().AlignRight()
                .Text("عنوان الاستلام: " + model.ReceiveAddress).FontSize(11).Bold().FontColor(White))));

        layers.Layer().Element(c => At(c, 49, 312, PageW - 98, 140).Column(col =>
        {
            col.Item().AlignRight().Text("تم الاطلاع و الموافقة علي امر التشغيل ورقيا او pdf و لا").FontSize(12).FontColor(Ink);
            col.Item().PaddingTop(12).AlignRight().Text("يحق للعميل اجراء أي تعديل بعد الموافق علي ال").FontSize(12).FontColor(Ink);
            col.Item().PaddingTop(18).AlignCenter().Text("job order").FontSize(12).Bold().FontColor(Navy);
            col.Item().PaddingTop(13).AlignRight().Text("ينطبق على job order  الشروط و الاحكام المرفقة في التعاقد").FontSize(12).FontColor(Ink);
        }));

        layers.Layer().Element(c => At(c, PageW - 47 - 120, 480, 120, 80).Column(col =>
        {
            col.Item().AlignLeft().Text("Client Name").FontSize(8.5f).FontColor(Muted);
            col.Item().PaddingTop(4).AlignLeft().Text("……………………..").FontSize(9).FontColor(Ink);
            col.Item().PaddingTop(2).AlignLeft().Text(model.ClientNameLatin).FontSize(11).FontColor(Ink);
        }));
        layers.Layer().Element(c => At(c, 47, 480, 120, 80).Column(col =>
        {
            col.Item().AlignLeft().Text("Eng. Name").FontSize(8.5f).FontColor(Muted);
            col.Item().PaddingTop(4).AlignLeft().Text("……………………..").FontSize(9).FontColor(Ink);
            if (!string.IsNullOrWhiteSpace(model.EngineerName))
                col.Item().PaddingTop(2).AlignLeft().Text(model.EngineerName).FontSize(11).FontColor(Ink);
        }));
    }

    // ------------------------------------------------------------------ header and footer

    /// <summary>QuestPDF needs exactly one primary layer: a blank full-page base.</summary>
    private static void Base(LayersDescriptor layers)
        => layers.PrimaryLayer().Element(c => At(c, 0, 0, PageW, PageH));

    private static void Header(LayersDescriptor layers, SheetPage page, double height, byte[]? logo, int metaCells)
    {
        layers.Layer().Element(c => At(c, 0, 0, PageW, height).Background(Navy));
        layers.Layer().Element(c => At(c, 0, 0, 1, height).Background(Gold));
        layers.Layer().Element(c => At(c, PageW - 1, 0, 1, height).Background(Gold));

        if (logo != null && height >= 100)
            layers.Layer().Element(c => At(c, PageW - 16 - 150, 12, 150, 84).Image(logo).FitArea());

        var textTop = height >= 100 ? 11.0 : 14.0;
        var textWidth = PageW - 16 - 150;
        layers.Layer().Element(c => At(c, 16, textTop, textWidth, height - textTop - 8).Column(col =>
        {
            if (!string.IsNullOrWhiteSpace(page.TopLine))
                col.Item().AlignRight().Text(page.TopLine).FontSize(11).FontColor(Gold);
            col.Item().PaddingTop(3).AlignRight().Text(page.ProductTitle).FontSize(height >= 100 ? 24 : 15).Bold().FontColor(White);
            if (!string.IsNullOrWhiteSpace(page.SubLine))
                col.Item().PaddingTop(3).AlignRight().Text(page.SubLine).FontSize(11).FontColor(CreamText);
        }));

        // the running header on every page after the index: address and delivery date.
        // On a full band it sits just above the meta strip; on the compact strip, under the page meta.
        if (!string.IsNullOrWhiteSpace(page.HeaderNote))
        {
            if (height >= 100)
            {
                var noteTop = page.MetaCells.Count > 0 && metaCells > 0 ? height - 74 : height - 29;
                layers.Layer().Element(c => At(c, 16, noteTop, PageW - 32, 16).AlignRight()
                    .Text(page.HeaderNote).FontSize(9).FontColor(CreamText).LineHeight(1.1f));
            }
            else
            {
                layers.Layer().Element(c => At(c, 16, 33, 300, 14).AlignLeft()
                    .Text(page.HeaderNote).FontSize(8.5f).FontColor(Gold).LineHeight(1.1f));
            }
        }

        if (metaCells > 0 && page.MetaCells.Count > 0)
        {
            layers.Layer().Element(c => At(c, Inset, height - 56, PageW - Inset * 2, 50)
                .Row(row =>
                {
                    for (var i = 0; i < page.MetaCells.Count; i++)
                    {
                        var cell = page.MetaCells[i];
                        var item = row.RelativeItem().BorderTop(0.6f).BorderColor(Gold).PaddingTop(6).PaddingHorizontal(8);
                        if (i > 0) item = item.BorderRight(0.6f).BorderColor(Gold);
                        item.Column(col =>
                        {
                            col.Item().AlignRight().Text(cell.Label).FontSize(8.5f).FontColor(Gold);
                            col.Item().PaddingTop(2).AlignRight().Text(cell.Value).FontSize(14).Bold().FontColor(White);
                        });
                    }
                }));
        }

        if (page.Continuation && !string.IsNullOrWhiteSpace(page.CompactMeta))
            layers.Layer().Element(c => At(c, 16, 15, PageW - 32, 24)
                .AlignLeft().Text(page.CompactMeta).FontSize(11).FontColor(Gold));
    }

    /// <summary>Page number on every page after the first, in the sheet's own words: صفحة k / N.</summary>
    private static void PageNumber(LayersDescriptor layers, int number, int total)
    {
        layers.Layer().Element(c => At(c, PageW - 16 - 52, PageH - 30, 52, 16)
            .AlignLeft().Text("صفحة " + number + " / " + total).FontSize(9).FontColor(Muted));
    }

    private static void Footer(LayersDescriptor layers, SheetPage page)
    {
        var kind = page.Kind;
        var drawingLabel = kind == SheetPageKind.Drawing && !string.IsNullOrWhiteSpace(page.DrawingKind)
            ? page.DrawingKind
            : null;
        layers.Layer().Element(c => At(c, Inset, PageH - 34, PageW - Inset * 2, 26)
            .BorderTop(0.6f).BorderColor(Gold)
            .Row(row =>
            {
                var cells = new[]
                {
                    (Label: "المواصفات · 1", On: kind == SheetPageKind.Spec),
                    (Label: drawingLabel ?? "التفاصيل · 2", On: kind == SheetPageKind.Details || kind == SheetPageKind.Drawing),
                    (Label: "الاعتماد · 3", On: kind == SheetPageKind.Approval)
                };
                foreach (var cell in cells)
                {
                    var item = row.RelativeItem().PaddingTop(5).AlignCenter();
                    if (cell.On) item = item.Background(Cream);
                    var label = item.Text(cell.Label).FontSize(10.5f).FontColor(cell.On ? Navy : Muted);
                    if (cell.On) label.Bold();
                }
            }));
    }

    // ------------------------------------------------------------------ body pieces

    private static void SectionTitle(IContainer container, string title)
    {
        container.Row(row =>
        {
            row.AutoItem().Text(title).FontSize(14).Bold().FontColor(Navy);
            row.RelativeItem().PaddingRight(8).PaddingTop(9).LineHorizontal(0.8f).LineColor(Gold);
        });
    }

    private static void SizeColumn(ColumnDescriptor col, string title, List<SheetPieceCard> cards)
    {
        col.Item().Element(x => SectionTitle(x, title));
        foreach (var card in cards)
        {
            col.Item().PaddingTop(6).Border(0.7f).BorderColor(Border).BorderRight(3).BorderColor(Navy)
                .Background(Cream).Padding(7).Column(box =>
                {
                    box.Item().Row(row =>
                    {
                        row.AutoItem().Text(card.Name).FontSize(14).Bold().FontColor(Navy);
                        if (!string.IsNullOrWhiteSpace(card.Qty))
                            row.AutoItem().PaddingRight(5).Text(card.Qty).FontSize(9).FontColor(Muted);
                    });
                    if (!string.IsNullOrWhiteSpace(card.Value))
                        box.Item().PaddingTop(2).Text(card.Value).FontSize(14.5f).FontColor(Ink);
                });
        }
    }

    private static void MaterialColumn(ColumnDescriptor col, string title, List<SheetPieceCard> cards)
    {
        col.Item().Element(x => SectionTitle(x, title));
        foreach (var card in cards)
        {
            col.Item().PaddingTop(6).Border(0.7f).BorderColor(Border).BorderRight(3).BorderColor(Gold)
                .Background(Cream).Padding(7).Column(box =>
                {
                    box.Item().Text(card.Name).FontSize(14).Bold().FontColor(Navy);
                    if (card.Chips.Count > 0)
                        box.Item().PaddingTop(3).Row(row =>
                        {
                            foreach (var chip in card.Chips)
                                row.AutoItem().PaddingLeft(4).Border(0.7f).BorderColor(Gold)
                                    .Padding(2.5f).Text(chip).FontSize(10.5f).FontColor(Ink);
                        });
                });
        }
    }

    private static void PlainLine(IContainer container, SheetDetailLine line, ImageStore images)
    {
        container.BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3.4f).Row(row =>
        {
            row.ConstantItem(132).AlignRight().Text(line.Label).FontSize(11.5f).FontColor(Muted);
            row.RelativeItem().PaddingRight(10).Row(value =>
            {
                value.AutoItem().AlignRight().Text(line.Value).FontSize(12.5f).FontColor(Navy);
                var shot = images.Load(line.ImageUrl);
                if (shot != null)
                    value.AutoItem().PaddingRight(7).Width(40).Height(30).Image(shot).FitArea();
                value.RelativeItem();
            });
        });
    }

    private static void Card(IContainer container, SheetDetailBlock block, ImageStore images)
    {
        container.Border(0.7f).BorderColor(Border).BorderRight(3).BorderColor(Navy)
            .Background(Cream).Padding(7).Column(col =>
            {
                col.Item().Row(head =>
                {
                    var photo = images.Load(block.ImageUrl);
                    if (photo != null)
                        head.ConstantItem(66).PaddingLeft(10).Column(pic =>
                        {
                            pic.Item().Height(48).Image(photo).FitArea();
                            if (!string.IsNullOrWhiteSpace(block.ImageCaption))
                                pic.Item().PaddingTop(1).AlignCenter().Text(block.ImageCaption).FontSize(8.5f).FontColor(Muted);
                        });
                    head.RelativeItem().Row(titles =>
                    {
                        titles.AutoItem().Text(block.Title).FontSize(14).Bold().FontColor(Navy);
                        if (!string.IsNullOrWhiteSpace(block.Note))
                            titles.AutoItem().PaddingRight(9).Text(block.Note).FontSize(10.5f).FontColor(Muted);
                    });
                });

                var piecePhoto = images.Load(block.PiecePhotoUrl);
                if (piecePhoto != null)
                {
                    col.Item().PaddingTop(4).Row(body =>
                    {
                        body.RelativeItem().Column(lines =>
                        {
                            foreach (var line in block.Lines) lines.Item().Element(x => CardLine(x, line, images));
                        });
                        body.ConstantItem(152).PaddingRight(12).Column(pic =>
                        {
                            pic.Item().Border(0.6f).BorderColor(Gold).Background(Cream).Padding(3)
                                .Height(110).Image(piecePhoto).FitArea();
                        });
                    });
                }
                else
                {
                    foreach (var line in block.Lines)
                        col.Item().Element(x => CardLine(x, line, images));
                }

            });
    }

    private static void CardLine(IContainer container, SheetDetailLine line, ImageStore images)
    {
        container.BorderBottom(0.5f).BorderColor("#EFE7D6").PaddingVertical(3).Row(row =>
        {
            row.ConstantItem(96).AlignRight().Text(line.Label).FontSize(11).FontColor(Muted);
            row.RelativeItem().PaddingRight(10).Row(value =>
            {
                value.AutoItem().AlignRight().Text(line.Value).FontSize(12).FontColor(Navy);
                var shot = images.Load(line.ImageUrl);
                if (shot != null)
                    value.AutoItem().PaddingRight(7).Width(44).Height(32).Image(shot).FitArea();
                value.RelativeItem();
            });
        });
    }

    // ------------------------------------------------------------------ layout helpers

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
                throw new InvalidOperationException("تعذر إنشاء ملف PDF لأن خط Arial غير موجود على السيرفر.");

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
                // Product photos come from the app's own image route, not from a file on disk: the caller
                // resolves those ids from the database and hands the bytes in, as the job-spec builder does.
                const string marker = "/api/product-image-by-id/";
                var markerAt = file.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerAt >= 0)
                {
                    var idText = file[(markerAt + marker.Length)..].Trim('/');
                    var query = idText.IndexOf('?');
                    if (query >= 0) idText = idText[..query];
                    if (int.TryParse(idText, out var imageId) && _productImages != null
                        && _productImages.TryGetValue(imageId, out var fromDb)
                        && fromDb.Length > 64 && IsSupported(fromDb))
                    {
                        _cache[path] = fromDb;
                        return fromDb;
                    }
                    _cache[path] = null;
                    return null;
                }
                if (file.Contains("://", StringComparison.Ordinal))
                {
                    _cache[path] = null;   // remote URLs are not fetched here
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
            if (b[0] == 0xFF && b[1] == 0xD8) return true;          // jpeg
            if (b[0] == 0x89 && b[1] == 0x50) return true;          // png
            if (b[0] == 0x47 && b[1] == 0x49) return true;          // gif
            if (b[0] == 0x42 && b[1] == 0x4D) return true;          // bmp
            return false;
        }
    }

    public static string FormatQty(decimal value) =>
        value.ToString(value == decimal.Truncate(value) ? "0" : "0.##", CultureInfo.InvariantCulture);
}
