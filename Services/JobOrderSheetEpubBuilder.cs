using System.IO.Compression;
using System.Net;
using System.Text;
using Cocobolo.JobOrderSheet;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// Builds the أمر تشغيل as a designed EPUB e-book (owner 2026-12-16), beside the
/// PDF: a navy/gold cover, a contents page, the index chapter (الفهرس) with
/// links into each product, one chapter per product (spec, details, drawings,
/// photos), and the approval chapter last. Same SheetModel the screen and PDF
/// use; no prices or costs. Identity mirrors the approved sheet: navy
/// #081426, gold #C9A227, cream #FAF6ED, Tajawal with reader fallbacks.
/// Layout uses tables and block boxes only (no flex/grid/absolute), which is
/// what tablet readers render reliably. The print/PDF path is untouched.
/// </summary>
public static class JobOrderSheetEpubBuilder
{
    private sealed class Chapter
    {
        public string Id = "";
        public string Title = "";
        public string KindLabel = "";
        public string Body = "";
        public string BodyClass = "";
    }

    public static byte[] Create(SheetModel model, IReadOnlyDictionary<int, byte[]>? productImages = null)
    {
        var images = new Dictionary<int, string>(); // product-image id -> epub file name
        var chapters = BuildChapters(model, productImages, images);
        var title = "أمر تشغيل" + (string.IsNullOrWhiteSpace(model.CustomerName) ? "" : " · " + model.CustomerName)
                    + (string.IsNullOrWhiteSpace(model.InvoiceRef) ? "" : " · " + model.InvoiceRef);
        var uid = "urn:cocobolo:job-order:" + (string.IsNullOrWhiteSpace(model.InvoiceRef) ? Guid.NewGuid().ToString("N") : model.InvoiceRef);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            // EPUB rule: mimetype first, stored uncompressed.
            var mime = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var w = new StreamWriter(mime.Open(), new UTF8Encoding(false)))
                w.Write("application/epub+zip");

            Add(zip, "META-INF/container.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\">" +
                "<rootfiles><rootfile full-path=\"OEBPS/content.opf\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>");

            Add(zip, "OEBPS/style.css", Css);
            Add(zip, "OEBPS/cover.svg", CoverSvg(model));
            Add(zip, "OEBPS/nav.xhtml", Nav(model, title, chapters));
            foreach (var ch in chapters)
                Add(zip, "OEBPS/" + ch.Id + ".xhtml", Page(ch.Title, ch.Body, ch.BodyClass));
            if (productImages != null)
                foreach (var (id, file) in images)
                    if (productImages.TryGetValue(id, out var bytes) && bytes.Length > 0)
                    {
                        var entry = zip.CreateEntry("OEBPS/" + file, CompressionLevel.Optimal);
                        using var s = entry.Open();
                        s.Write(bytes, 0, bytes.Length);
                    }
            Add(zip, "OEBPS/content.opf", Opf(model, title, uid, chapters, images.Values));
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ cover

    private static Chapter CoverChapter(SheetModel model, int productCount, bool hasIndex, bool hasApproval)
    {
        var b = new StringBuilder();
        b.Append("<div class=\"cover\"><div class=\"cover-frame\"><div class=\"cover-inner\">");
        b.Append("<div class=\"brand\" dir=\"ltr\">COCOBOLO</div>");
        b.Append("<div class=\"cover-rule\"><span class=\"diamond\">◆</span></div>");
        b.Append("<h1 class=\"cover-title\">أمر تشغيل</h1>");
        b.Append("<p class=\"cover-sub\">فهرس المنتجات والمكونات وتفاصيل التصنيع</p>");
        if (!string.IsNullOrWhiteSpace(model.CustomerName))
            b.Append("<p class=\"cover-customer\">").Append(E(model.CustomerName)).Append("</p>");
        if (!string.IsNullOrWhiteSpace(model.InvoiceRef))
            b.Append("<p class=\"cover-invoice\"><span class=\"pill pill-gold\" dir=\"ltr\">")
             .Append(E(model.InvoiceRef)).Append("</span></p>");

        var rows = new List<(string, string?)>
        {
            ("رقم الفاتورة", model.InvoiceRef),
            ("تاريخ الاعتماد", model.ApprovalDate),
            ("تاريخ التسليم", model.DeliveryDate),
            ("العنوان", model.Address),
            ("الهاتف", model.Phone),
            ("عدد المنتجات", productCount > 0 ? productCount.ToString() : null)
        }.Where(r => !string.IsNullOrWhiteSpace(r.Item2)).ToList();
        if (rows.Count > 0)
        {
            b.Append("<table class=\"cover-meta\">");
            foreach (var (label, value) in rows)
                b.Append("<tr><th>").Append(E(label)).Append("</th><td class=\"bidi\">")
                 .Append(E(value)).Append("</td></tr>");
            b.Append("</table>");
        }

        var parts = new List<string>();
        if (hasIndex) parts.Add("الفهرس");
        if (productCount > 0) parts.Add("المنتجات ومكوناتها");
        if (productCount > 0) parts.Add("تفاصيل القطع والمتغيرات");
        if (productCount > 0) parts.Add("الرسومات");
        if (hasApproval) parts.Add("الاعتماد");
        if (parts.Count > 0)
            b.Append("<p class=\"cover-parts\">").Append(E(string.Join("  ·  ", parts))).Append("</p>");
        b.Append("</div></div></div>");
        return new Chapter { Id = "cover", Title = "الغلاف", KindLabel = "غلاف", Body = b.ToString(), BodyClass = "cover-page" };
    }

    /// <summary>Library thumbnail: navy/gold SVG in the same identity as the cover page.</summary>
    private static string CoverSvg(SheetModel model)
    {
        var customer = (model.CustomerName ?? "").Trim();
        var customerSize = customer.Length > 30 ? 42 : customer.Length > 20 ? 52 : 62;
        var b = new StringBuilder();
        b.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        b.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1200\" height=\"1600\" viewBox=\"0 0 1200 1600\">");
        b.Append("<rect width=\"1200\" height=\"1600\" fill=\"#081426\"/>");
        b.Append("<rect x=\"48\" y=\"48\" width=\"1104\" height=\"1504\" fill=\"none\" stroke=\"#C9A227\" stroke-width=\"3\"/>");
        b.Append("<rect x=\"72\" y=\"72\" width=\"1056\" height=\"1456\" fill=\"none\" stroke=\"#C9A227\" stroke-width=\"1\"/>");
        b.Append("<text x=\"600\" y=\"300\" text-anchor=\"middle\" font-family=\"Georgia,serif\" font-size=\"86\" letter-spacing=\"14\" fill=\"#E3C878\">COCOBOLO</text>");
        b.Append("<line x1=\"360\" y1=\"380\" x2=\"560\" y2=\"380\" stroke=\"#C9A227\" stroke-width=\"2\"/>");
        b.Append("<line x1=\"640\" y1=\"380\" x2=\"840\" y2=\"380\" stroke=\"#C9A227\" stroke-width=\"2\"/>");
        b.Append("<rect x=\"586\" y=\"366\" width=\"28\" height=\"28\" fill=\"#C9A227\" transform=\"rotate(45 600 380)\"/>");
        b.Append("<text x=\"600\" y=\"560\" text-anchor=\"middle\" font-family=\"Tajawal,'Noto Sans Arabic',sans-serif\" font-weight=\"bold\" font-size=\"150\" fill=\"#FFFFFF\">أمر تشغيل</text>");
        b.Append("<text x=\"600\" y=\"650\" text-anchor=\"middle\" font-family=\"Tajawal,'Noto Sans Arabic',sans-serif\" font-size=\"46\" fill=\"#E3C878\">فهرس المنتجات والمكونات وتفاصيل التصنيع</text>");
        if (customer.Length > 0)
            b.Append("<text x=\"600\" y=\"830\" text-anchor=\"middle\" font-family=\"Tajawal,'Noto Sans Arabic',sans-serif\" font-weight=\"bold\" font-size=\"")
             .Append(customerSize).Append("\" fill=\"#FFFFFF\">").Append(E(customer)).Append("</text>");
        if (!string.IsNullOrWhiteSpace(model.InvoiceRef))
        {
            b.Append("<rect x=\"400\" y=\"920\" width=\"400\" height=\"92\" rx=\"46\" fill=\"#C9A227\"/>");
            b.Append("<text x=\"600\" y=\"982\" text-anchor=\"middle\" font-family=\"Tajawal,Arial,sans-serif\" font-weight=\"bold\" font-size=\"48\" fill=\"#081426\">")
             .Append(E(model.InvoiceRef.Trim())).Append("</text>");
        }
        if (!string.IsNullOrWhiteSpace(model.DeliveryDate))
            b.Append("<text x=\"600\" y=\"1400\" text-anchor=\"middle\" font-family=\"Tajawal,'Noto Sans Arabic',sans-serif\" font-size=\"44\" fill=\"#D8E2F0\">تاريخ التسليم: ")
             .Append(E(model.DeliveryDate.Trim())).Append("</text>");
        b.Append("</svg>");
        return b.ToString();
    }

    // --------------------------------------------------------------- chapters

    private static List<Chapter> BuildChapters(SheetModel model, IReadOnlyDictionary<int, byte[]>? productImages,
        Dictionary<int, string> images)
    {
        var productNos = model.Pages.Where(p => p.ProductNo > 0).Select(p => p.ProductNo).Distinct().ToList();
        var indexPages = model.Pages.Where(p => p.Kind == SheetPageKind.Index).ToList();
        var hasApproval = model.Pages.Any(p => p.Kind == SheetPageKind.Approval);

        var chapters = new List<Chapter> { CoverChapter(model, productNos.Count, indexPages.Count > 0, hasApproval) };
        if (indexPages.Count > 0)
            chapters.Add(IndexChapter(model, indexPages, new HashSet<int>(productNos)));
        foreach (var group in model.Pages.Where(p => p.ProductNo > 0).GroupBy(p => p.ProductNo).OrderBy(g => g.Key))
            chapters.Add(ProductChapter(model, group.Key, group.ToList(), productImages, images));
        if (hasApproval)
            chapters.Add(ApprovalChapter(model));
        return chapters;
    }

    private static Chapter IndexChapter(SheetModel model, List<SheetPage> indexPages, HashSet<int> productNos)
    {
        var first = indexPages[0];
        var totalProducts = indexPages.Sum(p => p.IndexProducts.Count);
        var b = new StringBuilder();
        Band(b, "أمر تشغيل" + InvoiceSuffix(model), "الفهرس",
            string.IsNullOrWhiteSpace(first.IndexMeta) ? "فهرس المنتجات والمكونات" : first.IndexMeta,
            ClientLine(model));
        b.Append("<div class=\"content\">");

        var cells = first.IndexCells.Where(c => !string.IsNullOrWhiteSpace(c.Label)).ToList();
        if (cells.Count > 0) CellsTable(b, cells);
        else MetaTable(b, model);

        HeadingRow(b, "فهرس أمر التشغيل", ProductsText(totalProducts));

        foreach (var page in indexPages)
            foreach (var p in page.IndexProducts)
            {
                b.Append("<section class=\"card idxprod\">");
                var name = E(p.Name);
                if (productNos.Contains(p.No))
                    name = "<a class=\"prod-link\" href=\"product-" + p.No + ".xhtml\">" + name + "</a>";
                HeadRow(b, Disc(p.No.ToString(), dark: false), name, p.CountText);
                var meta = new List<string>();
                if (!string.IsNullOrWhiteSpace(p.Code)) meta.Add("كود " + p.Code.Trim());
                if (!string.IsNullOrWhiteSpace(p.Qty)) meta.Add("كمية " + p.Qty.Trim());
                if (!string.IsNullOrWhiteSpace(p.PageRange)) meta.Add(p.PageRange.Trim());
                if (meta.Count > 0)
                    b.Append("<p class=\"card-meta bidi\">").Append(E(string.Join("  ·  ", meta))).Append("</p>");
                if (p.Components.Count > 0)
                {
                    b.Append("<table class=\"rows\">");
                    for (var i = 0; i < p.Components.Count; i++)
                    {
                        var c = p.Components[i];
                        b.Append("<tr><td class=\"disc-cell\">").Append(Disc((i + 1).ToString(), dark: true)).Append("</td>");
                        b.Append("<td class=\"row-name\">").Append(E(c.Name));
                        if (!string.IsNullOrWhiteSpace(c.Qty))
                            b.Append(" <span class=\"row-qty\">— ").Append(E(c.Qty)).Append("</span>");
                        b.Append("</td><td class=\"row-size bidi\">").Append(E(c.Size)).Append("</td></tr>");
                    }
                    b.Append("</table>");
                }
                b.Append("</section>");
            }

        var sheetPages = indexPages.SelectMany(p => p.SheetPagesList).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (sheetPages.Count > 0)
        {
            b.Append("<section class=\"card cream-card\"><h2 class=\"card-title\">صفحات الورقة</h2><p class=\"pages-list\">");
            foreach (var item in sheetPages)
                b.Append("<span class=\"page-chip bidi\">").Append(E(item)).Append("</span> ");
            b.Append("</p></section>");
        }

        var names = first.IndexNames.Where(n => !string.IsNullOrWhiteSpace(n.Label)).ToList();
        if (names.Count > 0)
        {
            HeadingRow(b, "التوقيعات", null);
            b.Append("<table class=\"signs\"><tr>");
            foreach (var n in names)
            {
                b.Append("<td class=\"sign-cell\"><div class=\"sign-card\">");
                b.Append("<div class=\"k\">").Append(E(n.Label)).Append("</div>");
                b.Append("<div class=\"v\">").Append(E(string.IsNullOrWhiteSpace(n.Value) ? "—" : n.Value)).Append("</div>");
                if (n.HasSignature)
                    b.Append("<div class=\"sign-line\"></div><div class=\"cap\">التوقيع</div>");
                b.Append("</div></td>");
            }
            b.Append("</tr></table>");
        }

        Footer(b, model);
        b.Append("</div>");
        return new Chapter { Id = "index", Title = "الفهرس", KindLabel = "فهرس المنتجات والمكونات", Body = b.ToString() };
    }

    private static Chapter ProductChapter(SheetModel model, int productNo, List<SheetPage> pages,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var spec = pages.FirstOrDefault(p => p.Kind == SheetPageKind.Spec);
        var name = spec != null && !string.IsNullOrWhiteSpace(spec.ProductTitle)
            ? spec.ProductTitle.Trim()
            : pages.Select(p => p.ProductTitle).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim()
              ?? "منتج " + productNo;

        var b = new StringBuilder();
        var sub = Join("  ·  ", "أمر تشغيل", model.CustomerName, spec?.SubLine);
        Band(b, "منتج " + productNo + InvoiceSuffix(model), name, sub, ClientLine(model));
        b.Append("<div class=\"content\">");

        var firstSection = true;
        foreach (var page in pages)
        {
            b.Append(firstSection ? "<section class=\"sheet-section\">" : "<section class=\"sheet-section break-before\">");
            firstSection = false;
            HeadingRow(b, SectionTitle(page),
                page.Total > 0 ? "صفحة " + page.Number + " / " + page.Total : null);

            switch (page.Kind)
            {
                case SheetPageKind.Spec:
                    SpecBody(b, page, name, productImages, images);
                    break;
                case SheetPageKind.Details:
                    DetailsBody(b, page, productImages, images);
                    break;
                case SheetPageKind.Drawing:
                    DrawingBody(b, page, productImages, images);
                    break;
                default:
                    GenericBody(b, page, name, productImages, images);
                    break;
            }
            b.Append("</section>");
        }

        Footer(b, model);
        b.Append("</div>");
        return new Chapter
        {
            Id = "product-" + productNo,
            Title = productNo + ". " + name,
            KindLabel = "منتج",
            Body = b.ToString()
        };
    }

    private static void SpecBody(StringBuilder b, SheetPage page, string name,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var cells = page.MetaCells.Where(c => !string.IsNullOrWhiteSpace(c.Label)).ToList();
        if (cells.Count > 0) CellsTable(b, cells);

        if (!Img(b, page.HeroUrl, productImages, images, "صورة المنتج — " + name, hero: true))
            EmptyFrame(b, "لا توجد صورة للمنتج");

        if (!string.IsNullOrWhiteSpace(page.Description))
            b.Append("<p class=\"lead\">").Append(E(page.Description.Trim())).Append("</p>");

        if (page.Components.Count > 0)
        {
            HeadingRow(b, "المكونات", ComponentsText(page.Components.Count));
            foreach (var c in page.Components)
            {
                b.Append("<section class=\"card comp\">");
                HeadRow(b, Disc((c.No > 0 ? c.No : 1).ToString(), dark: true), E(c.Name), c.Qty);
                FieldRow(b, "المقاس", c.Size, "field-size");
                FieldRow(b, "المتغيرات", c.Variables, null);
                FieldRow(b, "الاستبعادات", c.Exclusions, "field-excl");
                PendingRow(b, c.PendingValues);
                b.Append("</section>");
            }
        }

        PieceCards(b, "المقاسات", page.SizeCards);
        PieceCards(b, "الخامات", page.MaterialCards);
        SheetLinesBlock(b, "المقاسات", page.Sizes, productImages, images);
        SheetLinesBlock(b, "الخامات", page.Materials, productImages, images);
        SheetLinesBlock(b, "ملاحظات", page.Notes, productImages, images);
        if (page.NoteLines.Any(n => !string.IsNullOrWhiteSpace(n)))
        {
            HeadingRow(b, "ملاحظات", null);
            b.Append("<ul class=\"note-list\">");
            foreach (var note in page.NoteLines.Where(n => !string.IsNullOrWhiteSpace(n)))
                b.Append("<li>").Append(E(note.Trim())).Append("</li>");
            b.Append("</ul>");
        }
        if (!string.IsNullOrWhiteSpace(page.ManufacturingNotes))
            b.Append("<div class=\"callout\"><strong>ملاحظات التصنيع:</strong> ")
             .Append(E(page.ManufacturingNotes.Trim())).Append("</div>");
    }

    private static void DetailsBody(StringBuilder b, SheetPage page,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        if (!string.IsNullOrWhiteSpace(page.DetailsTitle))
            b.Append("<p class=\"lead\">").Append(E(page.DetailsTitle.Trim()));
        if (!string.IsNullOrWhiteSpace(page.DetailsSubtitle))
            b.Append(" — ").Append(E(page.DetailsSubtitle.Trim()));
        if (!string.IsNullOrWhiteSpace(page.DetailsTitle))
            b.Append("</p>");

        foreach (var block in page.Blocks)
        {
            if (block.IsSection)
            {
                HeadingRow(b, block.Title, block.Note);
                DetailLines(b, block.Lines, productImages, images);
            }
            else
            {
                b.Append("<section class=\"card piece\">");
                HeadRow(b, block.No > 0 ? Disc(block.No.ToString(), dark: false) : "",
                    E(block.Title), block.Note);
                FieldRow(b, "المقاس", block.Size, "field-size");
                DetailLines(b, block.Lines, productImages, images);
                FieldRow(b, "الاستبعادات", block.Exclusions, "field-excl");
                PendingRow(b, block.PendingValues);
                if (!Img(b, block.PiecePhotoUrl, productImages, images, block.Title, hero: false))
                    Img(b, block.ImageUrl, productImages, images,
                        string.IsNullOrWhiteSpace(block.ImageCaption) ? block.Title : block.ImageCaption, hero: false);
                b.Append("</section>");
            }
            foreach (var group in block.Groups)
            {
                if (!string.IsNullOrWhiteSpace(group.Label))
                    b.Append("<h3 class=\"sub-title\">").Append(E(group.Label.Trim())).Append("</h3>");
                foreach (var url in group.Images)
                    Img(b, url, productImages, images, group.Label, hero: false);
            }
        }

        foreach (var row in page.Rows)
        {
            if (!string.IsNullOrWhiteSpace(row.Section))
                HeadingRow(b, row.Section, null);
            if (row.Span)
            {
                if (!string.IsNullOrWhiteSpace(row.Label) || !string.IsNullOrWhiteSpace(row.Value))
                    b.Append("<p class=\"lead\">").Append(E(Join(": ", row.Label, row.Value))).Append("</p>");
            }
            else if (!string.IsNullOrWhiteSpace(row.Label) || !string.IsNullOrWhiteSpace(row.Value))
            {
                b.Append("<table class=\"kv\"><tr><th>").Append(E(row.Label)).Append("</th><td class=\"bidi\">")
                 .Append(E(string.IsNullOrWhiteSpace(row.Value) ? "—" : row.Value)).Append("</td></tr></table>");
            }
            Img(b, row.ImageUrl, productImages, images,
                string.IsNullOrWhiteSpace(row.ImageCaption) ? row.Label : row.ImageCaption, hero: false);
            if (row.KindImages.Count > 0)
            {
                if (!string.IsNullOrWhiteSpace(row.KindLabel))
                    b.Append("<h3 class=\"sub-title\">").Append(E(row.KindLabel.Trim())).Append("</h3>");
                foreach (var url in row.KindImages)
                    Img(b, url, productImages, images, row.KindLabel, hero: false);
            }
        }

        if (!string.IsNullOrWhiteSpace(page.Description))
            b.Append("<p class=\"lead\">").Append(E(page.Description.Trim())).Append("</p>");
        if (!string.IsNullOrWhiteSpace(page.ManufacturingNotes))
            b.Append("<div class=\"callout\"><strong>ملاحظات التصنيع:</strong> ")
             .Append(E(page.ManufacturingNotes.Trim())).Append("</div>");
    }

    private static void DrawingBody(StringBuilder b, SheetPage page,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var kind = string.IsNullOrWhiteSpace(page.DrawingKind) ? "رسم" : page.DrawingKind.Trim();
        if (page.DrawingSections.Any(s => string.IsNullOrWhiteSpace(s.Size)))
            b.Append("<div class=\"alert\"><strong>تنبيه مقاس</strong>")
             .Append("قطعة بلا مقاس في ملف العميل — راجع مهندس التنفيذ قبل التنفيذ</div>");

        foreach (var sec in page.DrawingSections)
        {
            b.Append("<section class=\"card drawsec\">");
            var title = (sec.No > 0 ? sec.No + " · " : "") + sec.Name
                        + (kind == "تصميم مصنع" ? " — تصميم مصنع" : "");
            HeadRow(b, sec.No > 0 ? Disc(sec.No.ToString(), dark: false) : "", E(title), sec.Qty);
            FieldRow(b, "مقاس الملف", sec.Size, "field-size");
            if (!Img(b, sec.ImageUrl, productImages, images, kind + " — " + sec.Name, hero: true))
                EmptyFrame(b, "لا يوجد " + kind + " مرفق لهذه القطعة");
            FieldRow(b, "الخامات والمتغيرات", sec.Variables, null);
            PendingRow(b, sec.PendingValues);
            b.Append("</section>");
        }

        if (!string.IsNullOrWhiteSpace(page.DrawingUrl))
            Img(b, page.DrawingUrl, productImages, images,
                string.IsNullOrWhiteSpace(page.DrawingTitle) ? kind : page.DrawingTitle, hero: true);
    }

    private static void GenericBody(StringBuilder b, SheetPage page, string name,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var cells = page.MetaCells.Where(c => !string.IsNullOrWhiteSpace(c.Label)).ToList();
        if (cells.Count > 0) CellsTable(b, cells);
        Img(b, page.HeroUrl, productImages, images, name, hero: true);
        Img(b, page.DrawingUrl, productImages, images,
            string.IsNullOrWhiteSpace(page.DrawingTitle) ? name : page.DrawingTitle, hero: true);
        for (var i = 0; i < page.Slots.Count; i++)
            Img(b, page.Slots[i].Url, productImages, images,
                page.Slots.Count > 1 ? "صورة " + (i + 1) + " — " + name : "صورة — " + name, hero: true);
        if (!string.IsNullOrWhiteSpace(page.Description))
            b.Append("<p class=\"lead\">").Append(E(page.Description.Trim())).Append("</p>");
        if (!string.IsNullOrWhiteSpace(page.ManufacturingNotes))
            b.Append("<div class=\"callout\"><strong>ملاحظات التصنيع:</strong> ")
             .Append(E(page.ManufacturingNotes.Trim())).Append("</div>");
    }

    private static Chapter ApprovalChapter(SheetModel model)
    {
        var b = new StringBuilder();
        Band(b, "أمر تشغيل" + InvoiceSuffix(model), "اعتماد أمر التشغيل",
            "الشروط والتوقيعات" + InvoiceSuffix(model), ClientLine(model));
        b.Append("<div class=\"content\">");

        b.Append("<section class=\"card cream-card client-box\">");
        b.Append("<p class=\"client-name\">اسم العميل: ").Append(E(model.CustomerName)).Append("</p>");
        var sub = Join("  ·  ",
            string.IsNullOrWhiteSpace(model.ReceiveAddress) ? null : "عنوان الاستلام: " + model.ReceiveAddress.Trim(),
            string.IsNullOrWhiteSpace(model.DeliveryDate) ? null : "تاريخ التسليم: " + model.DeliveryDate.Trim());
        if (sub.Length > 0)
            b.Append("<p class=\"card-meta bidi\">").Append(E(sub)).Append("</p>");
        b.Append("</section>");

        HeadingRow(b, "الشروط", null);
        // Fixed approval text — owner: keep it exactly as it is, word for word.
        b.Append("<section class=\"card terms\">");
        b.Append("<p>تم الاطلاع و الموافقة علي امر التشغيل ورقيا او pdf و لا يحق للعميل اجراء أي تعديل بعد الموافق علي ال job order</p>");
        b.Append("<p>ينطبق على job order  الشروط و الاحكام المرفقة في التعاقد</p>");
        b.Append("</section>");

        HeadingRow(b, "التوقيعات", null);
        var signs = new List<(string Label, string? Value, bool Line)>
        {
            ("توقيع العميل", model.CustomerName, true),
            ("مهندس التصميم", model.DesignName, true),
            // Execution engineer is listed only — no signature (owner 2026-12-11).
            ("مهندس التنفيذ", model.ExecutionName, false),
            ("موظف المبيعات", model.SalesName, true)
        };
        b.Append("<table class=\"signs signs-2\">");
        for (var i = 0; i < signs.Count; i += 2)
        {
            b.Append("<tr>");
            for (var j = i; j < Math.Min(i + 2, signs.Count); j++)
            {
                var s = signs[j];
                b.Append("<td class=\"sign-cell\"><div class=\"sign-card\">");
                b.Append("<div class=\"k\">").Append(E(s.Label)).Append("</div>");
                b.Append("<div class=\"v\">").Append(E(string.IsNullOrWhiteSpace(s.Value) ? "—" : s.Value)).Append("</div>");
                if (s.Line)
                    b.Append("<div class=\"sign-line\"></div><div class=\"cap\">التوقيع</div>");
                b.Append("</div></td>");
            }
            b.Append("</tr>");
        }
        b.Append("</table>");
        b.Append("<p class=\"approval-date\">تاريخ الاعتماد: ........ / ........ / ........</p>");

        Footer(b, model);
        b.Append("</div>");
        return new Chapter { Id = "approval", Title = "الاعتماد", KindLabel = "الشروط والتوقيعات", Body = b.ToString() };
    }

    // ------------------------------------------------------------- fragments

    private static void Band(StringBuilder b, string eyebrow, string title, string? sub, string? clientLine)
    {
        b.Append("<header class=\"band\">");
        b.Append("<p class=\"band-eyebrow bidi\">").Append(E(eyebrow)).Append("</p>");
        b.Append("<h1 class=\"band-title\">").Append(E(title)).Append("</h1>");
        if (!string.IsNullOrWhiteSpace(sub))
            b.Append("<p class=\"band-sub bidi\">").Append(E(sub)).Append("</p>");
        if (!string.IsNullOrWhiteSpace(clientLine))
            b.Append("<p class=\"band-client bidi\">").Append(E(clientLine)).Append("</p>");
        b.Append("</header>");
    }

    private static void Footer(StringBuilder b, SheetModel model)
    {
        var left = "أمر تشغيل" + InvoiceSuffix(model);
        var right = Join(" — ", model.CustomerName, model.Address);
        b.Append("<footer class=\"chapter-foot\"><span class=\"bidi\">").Append(E(left)).Append("</span>");
        if (right.Length > 0)
            b.Append("<span class=\"foot-client bidi\">").Append(E(right)).Append("</span>");
        b.Append("</footer>");
    }

    private static string InvoiceSuffix(SheetModel model) =>
        string.IsNullOrWhiteSpace(model.InvoiceRef) ? "" : "  ·  " + model.InvoiceRef.Trim();

    private static string ClientLine(SheetModel model) => Join("  ·  ",
        string.IsNullOrWhiteSpace(model.CustomerName) ? null : "العميل: " + model.CustomerName.Trim(),
        string.IsNullOrWhiteSpace(model.Address) ? null : "العنوان: " + model.Address.Trim(),
        string.IsNullOrWhiteSpace(model.DeliveryDate) ? null : "التسليم " + model.DeliveryDate.Trim());

    private static void HeadingRow(StringBuilder b, string? title, string? pill)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(pill)) return;
        b.Append("<table class=\"headrow section-head\"><tr><td class=\"head-name\">");
        if (!string.IsNullOrWhiteSpace(title))
            b.Append("<h2 class=\"section-title\">").Append(E(title.Trim())).Append("</h2>");
        b.Append("</td><td class=\"pill-cell\">");
        if (!string.IsNullOrWhiteSpace(pill))
            b.Append(Pill(pill.Trim()));
        b.Append("</td></tr></table>");
    }

    private static void HeadRow(StringBuilder b, string discHtml, string nameHtml, string? pill)
    {
        b.Append("<table class=\"headrow\"><tr>");
        if (discHtml.Length > 0)
            b.Append("<td class=\"disc-cell\">").Append(discHtml).Append("</td>");
        b.Append("<td class=\"head-name\"><span class=\"head-title\">").Append(nameHtml).Append("</span></td>");
        b.Append("<td class=\"pill-cell\">");
        if (!string.IsNullOrWhiteSpace(pill))
            b.Append(Pill(pill.Trim()));
        b.Append("</td></tr></table>");
    }

    private static string Disc(string text, bool dark) =>
        "<span class=\"" + (dark ? "disc disc-dark" : "disc") + "\">" + E(text) + "</span>";

    private static string Pill(string text) =>
        "<span class=\"pill bidi\">" + E(text) + "</span>";

    private static void FieldRow(StringBuilder b, string label, string? value, string? cls)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        b.Append("<p class=\"field-row").Append(cls == null ? "" : " " + cls).Append("\">");
        b.Append("<span class=\"field-label\">").Append(E(label)).Append(": </span>");
        b.Append("<span class=\"bidi\">").Append(E(value.Trim())).Append("</span></p>");
    }

    private static void CellsTable(StringBuilder b, List<SheetMetaCell> cells)
    {
        b.Append("<table class=\"cells\">");
        for (var i = 0; i < cells.Count; i += 2)
        {
            b.Append("<tr>");
            for (var j = i; j < Math.Min(i + 2, cells.Count); j++)
            {
                b.Append("<td class=\"cell\"><div class=\"k\">").Append(E(cells[j].Label)).Append("</div>");
                b.Append("<div class=\"v bidi\">")
                 .Append(E(string.IsNullOrWhiteSpace(cells[j].Value) ? "—" : cells[j].Value.Trim()))
                 .Append("</div></td>");
            }
            if (cells.Count % 2 == 1 && i + 2 >= cells.Count)
                b.Append("<td class=\"cell cell-empty\"></td>");
            b.Append("</tr>");
        }
        b.Append("</table>");
    }

    private static void MetaTable(StringBuilder b, SheetModel model)
    {
        var cells = new List<SheetMetaCell>();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                cells.Add(new SheetMetaCell { Label = label, Value = value.Trim() });
        }
        Add("العميل", model.CustomerName);
        Add("رقم الفاتورة", model.InvoiceRef);
        Add("تاريخ الاعتماد", model.ApprovalDate);
        Add("تاريخ التسليم", model.DeliveryDate);
        Add("العنوان", model.Address);
        Add("الهاتف", model.Phone);
        if (cells.Count > 0) CellsTable(b, cells);
    }

    private static void PendingRow(StringBuilder b, string pendingValues)
    {
        if (string.IsNullOrWhiteSpace(pendingValues)) return;
        b.Append("<div class=\"pending-alert\">تنبيه: بانتظار تحديد قيمة: ")
         .Append(E(pendingValues.Trim())).Append(" — ليست قيمة نهائية</div>");
    }

    private static void DetailLines(StringBuilder b, List<SheetDetailLine> lines,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var rows = lines.Where(l => !string.IsNullOrWhiteSpace(l.Label) || !string.IsNullOrWhiteSpace(l.Value)).ToList();
        if (rows.Count > 0)
        {
            b.Append("<table class=\"kv\">");
            foreach (var line in rows)
            {
                b.Append("<tr><th>").Append(E(line.Label)).Append(line.IsPending ? "</th><td class=\"bidi field-pending\">" : "</th><td class=\"bidi\">")
                 .Append(E(string.IsNullOrWhiteSpace(line.Value) ? "—" : line.Value.Trim())).Append("</td></tr>");
            }
            b.Append("</table>");
        }
        foreach (var line in lines)
            Img(b, line.ImageUrl, productImages, images,
                string.IsNullOrWhiteSpace(line.ImageCaption) ? line.Label : line.ImageCaption, hero: false);
    }

    private static void PieceCards(StringBuilder b, string title, List<SheetPieceCard> cards)
    {
        var list = cards.Where(c => !string.IsNullOrWhiteSpace(c.Name) || !string.IsNullOrWhiteSpace(c.Value)
                                    || c.Chips.Any(ch => !string.IsNullOrWhiteSpace(ch))).ToList();
        if (list.Count == 0) return;
        HeadingRow(b, title, null);
        foreach (var card in list)
        {
            b.Append("<section class=\"card comp\">");
            HeadRow(b, "", E(card.Name), card.Qty);
            FieldRow(b, title == "المقاسات" ? "المقاس" : "الخامة", card.Value, "field-size");
            var chips = card.Chips.Where(ch => !string.IsNullOrWhiteSpace(ch)).ToList();
            if (chips.Count > 0)
            {
                b.Append("<p class=\"chips\">");
                foreach (var chip in chips)
                    b.Append("<span class=\"chip bidi\">").Append(E(chip.Trim())).Append("</span> ");
                b.Append("</p>");
            }
            b.Append("</section>");
        }
    }

    private static void SheetLinesBlock(StringBuilder b, string title, List<SheetLine> lines,
        IReadOnlyDictionary<int, byte[]>? productImages, Dictionary<int, string> images)
    {
        var list = lines.Where(l => !string.IsNullOrWhiteSpace(l.Text) || !string.IsNullOrWhiteSpace(l.ImageUrl)).ToList();
        if (list.Count == 0) return;
        HeadingRow(b, title, null);
        b.Append("<ul class=\"note-list\">");
        foreach (var line in list)
        {
            if (string.IsNullOrWhiteSpace(line.Text)) continue;
            var cls = (line.Color == SheetColor.Red ? " class=\"line-red\"" : "")
                      + (line.Highlight ? " class=\"line-highlight\"" : "");
            // A line can be both red and highlighted; keep one class attribute.
            if (line.Color == SheetColor.Red && line.Highlight) cls = " class=\"line-red line-highlight\"";
            b.Append("<li").Append(cls).Append("><span class=\"bidi\">").Append(E(line.Text.Trim())).Append("</span></li>");
        }
        b.Append("</ul>");
        foreach (var line in list)
            Img(b, line.ImageUrl, productImages, images, line.Text, hero: false);
    }

    private static void EmptyFrame(StringBuilder b, string text) =>
        b.Append("<div class=\"empty-frame\">").Append(E(text)).Append("</div>");

    private static string SectionTitle(SheetPage page) => page.Kind switch
    {
        SheetPageKind.Spec => "المنتج ومكوناته",
        SheetPageKind.Details => page.Continuation ? "تفاصيل القطع والمتغيرات (تابع)" : "تفاصيل القطع والمتغيرات",
        SheetPageKind.Drawing => string.IsNullOrWhiteSpace(page.DrawingKind) ? "رسم" : page.DrawingKind.Trim(),
        SheetPageKind.Images => "صور",
        _ => string.IsNullOrWhiteSpace(page.Section) ? "صفحة" : page.Section.Trim()
    };

    private static string ProductsText(int count) => count switch
    {
        0 => "بدون منتجات",
        1 => "منتج واحد",
        2 => "منتجان",
        _ => count + " منتجات"
    };

    private static string ComponentsText(int count) => count switch
    {
        0 => "بدون مكونات",
        1 => "مكون واحد",
        2 => "مكونان",
        _ => count + " مكونات"
    };

    private static string Join(string sep, params string?[] parts) =>
        string.Join(sep, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    // ----------------------------------------------------------------- images

    private static bool Img(StringBuilder b, string? url, IReadOnlyDictionary<int, byte[]>? productImages,
        Dictionary<int, string> images, string? caption, bool hero)
    {
        // صورة الكتالوج بمفتاحها الموجب، وصورة الجوب أوردر بمفتاح سالب
        // (-رقمها) حتى لا تختلط الصورتان في قاموس واحد.
        const string catalogMarker = "/api/product-image-by-id/";
        const string jobMarker = "/api/job-order-images/";
        if (string.IsNullOrWhiteSpace(url) || productImages == null) return false;
        var marker = url.Contains(jobMarker, StringComparison.OrdinalIgnoreCase)
            ? jobMarker : catalogMarker;
        var at = url.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        var tail = url[(at + marker.Length)..].Trim('/');
        var q = tail.IndexOf('?');
        if (q >= 0) tail = tail[..q];
        if (!int.TryParse(tail, out var parsedId)) return false;
        var id = marker == jobMarker ? -parsedId : parsedId;
        if (!productImages.TryGetValue(id, out var bytes) || bytes.Length == 0)
            return false;
        if (!images.TryGetValue(id, out var file))
        {
            file = "images/img-" + (id < 0 ? "job-" + (-id) : id.ToString()) + Ext(bytes);
            images[id] = file;
        }
        var cap = (caption ?? "").Trim();
        b.Append(hero ? "<figure class=\"figure hero-figure\">" : "<figure class=\"figure\">");
        b.Append("<img src=\"").Append(file).Append("\" alt=\"").Append(E(cap)).Append("\"/>");
        if (cap.Length > 0)
            b.Append("<figcaption>").Append(E(cap)).Append("</figcaption>");
        b.Append("</figure>");
        return true;
    }

    private static string Ext(byte[] bytes)
    {
        if (bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50) return ".png";
        if (bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8) return ".jpg";
        if (bytes.Length > 6 && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F') return ".gif";
        if (bytes.Length > 12 && bytes[0] == (byte)'R' && bytes[1] == (byte)'I'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
            return ".webp";
        return ".jpg";
    }

    private static string MediaType(string file) =>
        file.EndsWith(".png") ? "image/png" :
        file.EndsWith(".gif") ? "image/gif" :
        file.EndsWith(".webp") ? "image/webp" :
        file.EndsWith(".svg") ? "image/svg+xml" : "image/jpeg";

    // ---------------------------------------------------------------- package

    private static string E(string? text) => WebUtility.HtmlEncode(text ?? "");

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string Page(string title, string body, string bodyClass) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\" lang=\"ar\" xml:lang=\"ar\" dir=\"rtl\">" +
        "<head><title>" + E(title) + "</title>" +
        "<link rel=\"stylesheet\" type=\"text/css\" href=\"style.css\"/></head>" +
        "<body" + (bodyClass.Length > 0 ? " class=\"" + bodyClass + "\"" : "") + ">" + body + "</body></html>";

    private static string Nav(SheetModel model, string title, List<Chapter> chapters)
    {
        var b = new StringBuilder();
        Band(b, "أمر تشغيل" + InvoiceSuffix(model), "المحتويات", title, ClientLine(model));
        b.Append("<div class=\"content\">");
        b.Append("<nav epub:type=\"toc\"><ol class=\"toc\">");
        var n = 0;
        foreach (var ch in chapters)
        {
            n++;
            b.Append("<li><a class=\"toc-link\" href=\"").Append(ch.Id).Append(".xhtml\">");
            b.Append(Disc(n.ToString(), dark: ch.Id == "cover" || ch.Id == "approval"));
            b.Append("<span class=\"toc-title\">").Append(E(ch.Title)).Append("</span>");
            if (ch.KindLabel.Length > 0 && ch.KindLabel != ch.Title)
                b.Append("<span class=\"toc-kind\">").Append(E(ch.KindLabel)).Append("</span>");
            b.Append("</a></li>");
        }
        b.Append("</ol></nav>");
        Footer(b, model);
        b.Append("</div>");
        return Page("المحتويات", b.ToString(), "");
    }

    private static string Opf(SheetModel model, string title, string uid, List<Chapter> chapters,
        IEnumerable<string> imageFiles)
    {
        var b = new StringBuilder();
        b.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        b.Append("<package xmlns=\"http://www.idpf.org/2007/opf\" unique-identifier=\"bookid\" version=\"3.0\" xml:lang=\"ar\">");
        b.Append("<metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">");
        b.Append("<dc:identifier id=\"bookid\">").Append(E(uid)).Append("</dc:identifier>");
        b.Append("<dc:title>").Append(E(title)).Append("</dc:title>");
        b.Append("<dc:language>ar</dc:language>");
        b.Append("<dc:creator>COCOBOLO</dc:creator>");
        b.Append("<dc:publisher>COCOBOLO</dc:publisher>");
        if (!string.IsNullOrWhiteSpace(model.CustomerName))
            b.Append("<dc:description>").Append(E("أمر تشغيل · " + model.CustomerName.Trim())).Append("</dc:description>");
        b.Append("<meta property=\"dcterms:modified\">")
         .Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")).Append("</meta>");
        b.Append("<meta name=\"cover\" content=\"cover-img\"/>");
        b.Append("</metadata><manifest>");
        b.Append("<item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
        b.Append("<item id=\"css\" href=\"style.css\" media-type=\"text/css\"/>");
        b.Append("<item id=\"cover-img\" href=\"cover.svg\" media-type=\"image/svg+xml\" properties=\"cover-image\"/>");
        foreach (var ch in chapters)
            b.Append("<item id=\"").Append(ch.Id).Append("\" href=\"").Append(ch.Id)
             .Append(".xhtml\" media-type=\"application/xhtml+xml\"/>");
        var n = 0;
        foreach (var file in imageFiles)
            b.Append("<item id=\"img").Append(++n).Append("\" href=\"").Append(file)
             .Append("\" media-type=\"").Append(MediaType(file)).Append("\"/>");
        b.Append("</manifest>");
        // RTL book: pages turn right-to-left on the tablet.
        b.Append("<spine page-progression-direction=\"rtl\">");
        foreach (var ch in chapters)
        {
            b.Append("<itemref idref=\"").Append(ch.Id).Append("\"/>");
            if (ch.Id == "cover")
                b.Append("<itemref idref=\"nav\"/>");
        }
        b.Append("</spine></package>");
        return b.ToString();
    }

    // -------------------------------------------------------------------- css
    // Navy/gold/cream identity of the approved sheet. Tables and block boxes
    // only: no flex, grid or absolute positioning, so tablet readers that
    // implement a CSS subset still lay the book out as designed.

    private const string Css = """
        @page { margin: 4%; }
        html { direction: rtl; }
        body {
          font-family: Tajawal, "Segoe UI", Tahoma, Arial, sans-serif;
          direction: rtl; text-align: right;
          line-height: 1.7; color: #14243C; background: #FAF6ED;
          margin: 0; padding: 0; font-size: 1em;
        }
        .bidi { unicode-bidi: plaintext; }
        p { margin: 0.45em 0; overflow-wrap: break-word; }
        a { color: #9A7420; text-decoration: none; }
        table { border-collapse: collapse; }
        td, th { vertical-align: top; text-align: right; }

        /* ---- cover ---- */
        body.cover-page { background: #081426; color: #FFFFFF; }
        .cover { padding: 1.5em 1.1em 1.1em; }
        .cover-frame { border: 2px solid #C9A227; padding: 0.45em; }
        .cover-inner {
          border: 1px solid #C9A227; text-align: center;
          padding: 2.6em 1.5em 2.2em;
        }
        .brand {
          font-family: Georgia, "Times New Roman", serif;
          font-size: 1.9em; letter-spacing: 0.32em; color: #E3C878;
          text-align: center; margin: 0 0 0.4em;
        }
        .cover-rule { text-align: center; color: #C9A227; margin: 0.6em 0 1em; }
        .cover-rule .diamond { font-size: 0.8em; }
        h1.cover-title {
          font-size: 3.1em; line-height: 1.25; font-weight: 800;
          color: #FFFFFF; text-align: center; margin: 0.1em 0 0.15em;
        }
        .cover-sub { color: #E3C878; font-size: 1.12em; text-align: center; margin: 0 0 1.4em; }
        .cover-customer {
          font-size: 1.55em; font-weight: 800; line-height: 1.45;
          color: #FFFFFF; text-align: center; margin: 0 0 0.7em;
          overflow-wrap: break-word;
        }
        .cover-invoice { text-align: center; margin: 0 0 1.8em; }
        table.cover-meta { width: 100%; margin: 0 auto 1.6em; }
        table.cover-meta th, table.cover-meta td {
          border-bottom: 1px solid #2A3D5C; padding: 0.55em 0.7em;
        }
        table.cover-meta th { width: 38%; color: #E3C878; font-weight: 700; font-size: 0.95em; }
        table.cover-meta td { color: #FFFFFF; font-weight: 700; overflow-wrap: break-word; }
        .cover-parts { color: #D8E2F0; font-size: 0.95em; text-align: center; margin: 0; }

        /* ---- chapter band + footer ---- */
        .band {
          background: #081426; border-bottom: 3px solid #C9A227;
          padding: 1.35em 1.5em 1.15em;
        }
        .band-eyebrow { color: #E3C878; font-size: 0.88em; font-weight: 700; margin: 0 0 0.25em; }
        h1.band-title {
          color: #FFFFFF; font-size: 1.85em; line-height: 1.35; font-weight: 800;
          margin: 0; overflow-wrap: break-word;
        }
        .band-sub { color: #E3C878; font-size: 1em; margin: 0.3em 0 0; overflow-wrap: break-word; }
        .band-client { color: #D8E2F0; font-size: 0.9em; margin: 0.25em 0 0; overflow-wrap: break-word; }
        .content { padding: 1.15em 1.35em 1.5em; }
        .chapter-foot {
          border-top: 2px solid #C9A227; margin-top: 1.6em; padding-top: 0.6em;
          color: #6B7A90; font-size: 0.85em;
        }
        .foot-client { display: block; margin-top: 0.15em; overflow-wrap: break-word; }

        /* ---- headings, discs, pills ---- */
        table.headrow { width: 100%; margin: 0 0 0.55em; }
        table.headrow td { vertical-align: middle; padding: 0; }
        td.disc-cell { width: 2.7em; }
        td.pill-cell { width: 1%; white-space: nowrap; text-align: left; padding-right: 0.6em; }
        .disc {
          display: inline-block; width: 1.95em; height: 1.95em; line-height: 1.95em;
          border-radius: 50%; background: #C9A227; color: #081426;
          font-size: 0.95em; font-weight: 800; text-align: center;
        }
        .disc-dark { background: #081426; color: #E3C878; }
        .head-title { font-size: 1.22em; font-weight: 800; color: #14243C; overflow-wrap: break-word; }
        .pill {
          display: inline-block; background: #F3EDDD; border: 1px solid #E5D9BE;
          color: #6E5A1E; border-radius: 999px; padding: 0.12em 0.85em;
          font-size: 0.88em; font-weight: 700; white-space: nowrap;
        }
        .pill-gold { background: #C9A227; border-color: #C9A227; color: #081426; font-size: 1.05em; padding: 0.3em 1.3em; }
        table.section-head { margin: 1.15em 0 0.7em; border-bottom: 2px solid #E5D9BE; }
        table.section-head td { padding-bottom: 0.35em; }
        h2.section-title { font-size: 1.32em; font-weight: 800; color: #14243C; margin: 0; line-height: 1.4; }
        h3.sub-title { font-size: 1.05em; font-weight: 800; color: #9A7420; margin: 1em 0 0.4em; }
        .sheet-section { page-break-inside: auto; }
        .break-before { page-break-before: always; }

        /* ---- cards and tables ---- */
        .card {
          background: #FFFFFF; border: 1px solid #E5D9BE; border-radius: 12px;
          padding: 0.95em 1.05em; margin: 0 0 0.95em;
        }
        .cream-card { background: #FAF6ED; }
        .card-title { font-size: 1.15em; font-weight: 800; color: #14243C; margin: 0 0 0.5em; }
        .card-meta { color: #6B7A90; font-size: 0.92em; margin: 0.15em 0 0.5em; overflow-wrap: break-word; }
        .comp { border-right: 4px solid #C9A227; page-break-inside: avoid; }
        .piece { page-break-inside: auto; }
        .drawsec { page-break-inside: auto; }
        a.prod-link { color: #14243C; }
        table.rows { width: 100%; }
        table.rows td { border-top: 1px solid #F0E7D2; padding: 0.5em 0.2em; vertical-align: middle; }
        table.rows td.disc-cell { width: 2.5em; }
        table.rows td.disc-cell .disc { width: 1.6em; height: 1.6em; line-height: 1.6em; font-size: 0.85em; }
        td.row-name { font-weight: 700; color: #14243C; overflow-wrap: break-word; }
        .row-qty { color: #6B7A90; font-weight: 400; }
        td.row-size { color: #43536B; text-align: left; white-space: nowrap; padding-right: 0.7em; }

        table.cells { width: 100%; border-collapse: separate; border-spacing: 0.45em; margin: 0 -0.45em 0.6em; }
        td.cell {
          width: 50%; background: #FFFFFF; border: 1px solid #E5D9BE;
          border-top: 3px solid #C9A227; border-radius: 10px; padding: 0.6em 0.85em;
        }
        td.cell-empty { background: transparent; border: none; }
        .k { font-size: 0.85em; color: #8A7A52; }
        .v { font-size: 1.12em; font-weight: 800; color: #14243C; margin-top: 0.1em; overflow-wrap: break-word; }

        table.kv { width: 100%; margin: 0.5em 0 0.8em; background: #FFFFFF; border: 1px solid #E5D9BE; }
        table.kv th, table.kv td { border-bottom: 1px solid #EFE3C4; padding: 0.55em 0.8em; }
        table.kv th { width: 34%; background: #FAF6ED; color: #43536B; font-weight: 700; font-size: 0.95em; }
        table.kv td { font-weight: 700; color: #14243C; overflow-wrap: break-word; }

        .field-row { margin: 0.35em 0; color: #43536B; overflow-wrap: break-word; }
        .field-label { color: #8A7A52; font-weight: 700; }
        .field-size { font-size: 1.08em; font-weight: 800; color: #14243C; }
        .field-excl { color: #8A7A52; font-size: 0.94em; }
        .field-pending { color: #B42318; font-weight: 800; }
        .pending-alert { background: #FEF3F2; border: 1px solid #B42318; border-radius: 10px; color: #B42318; font-weight: 800; padding: 0.6em 0.9em; margin: 0.5em 0; }
        .lead { font-size: 1.05em; color: #14243C; margin: 0.6em 0; }
        .callout {
          background: #FAF6ED; border: 1px solid #E5D9BE; border-right: 4px solid #C9A227;
          border-radius: 10px; padding: 0.75em 1em; margin: 0.8em 0; color: #14243C;
          page-break-inside: avoid;
        }
        .alert {
          background: #FEF3F2; border: 1px solid #B42318; border-radius: 10px;
          color: #B42318; padding: 0.75em 1em; margin: 0 0 0.95em;
          page-break-inside: avoid;
        }
        .alert strong { display: block; font-size: 1.05em; margin-bottom: 0.15em; }
        ul.note-list { margin: 0.4em 0 0.9em; padding-right: 1.35em; }
        ul.note-list li { margin: 0.35em 0; overflow-wrap: break-word; }
        li.line-red { color: #B42318; font-weight: 700; }
        li.line-highlight { background: #FFF3B0; }
        .chips { margin: 0.5em 0 0.2em; }
        .chip {
          display: inline-block; background: #F3EDDD; border: 1px solid #E5D9BE;
          border-radius: 999px; padding: 0.12em 0.8em; margin: 0 0 0.4em 0.35em;
          font-size: 0.92em; font-weight: 700; color: #43536B;
        }
        .pages-list { margin: 0; }
        .page-chip {
          display: inline-block; background: #FFFFFF; border: 1px solid #E5D9BE;
          border-radius: 8px; padding: 0.18em 0.7em; margin: 0 0 0.45em 0.4em;
          font-size: 0.92em; color: #43536B;
        }

        /* ---- figures ---- */
        figure.figure {
          margin: 0.85em 0; text-align: center; page-break-inside: avoid;
          background: #FFFFFF; border: 1px solid #E5D9BE; border-radius: 12px;
          padding: 0.7em;
        }
        figure.figure img {
          display: block; margin: 0 auto; max-width: 100%;
          max-height: 30em; max-height: 62vh; width: auto; height: auto;
          border-radius: 8px;
        }
        figure.hero-figure img { max-height: 36em; max-height: 72vh; }
        figcaption {
          color: #6B7A90; font-size: 0.9em; font-weight: 700;
          margin-top: 0.55em; padding-top: 0.45em; border-top: 1px solid #F0E7D2;
          overflow-wrap: break-word;
        }
        .empty-frame {
          background: #F3EDDD; border: 1px dashed #C9A227; border-radius: 12px;
          color: #8A7A52; text-align: center; padding: 2.2em 1em; margin: 0.85em 0;
          font-weight: 700; page-break-inside: avoid;
        }

        /* ---- contents ---- */
        ol.toc { list-style: none; margin: 0.4em 0; padding: 0; }
        ol.toc li { margin: 0 0 0.55em; }
        a.toc-link {
          display: block; background: #FFFFFF; border: 1px solid #E5D9BE;
          border-right: 4px solid #C9A227; border-radius: 10px;
          padding: 0.7em 0.9em; color: #14243C;
        }
        a.toc-link .disc { margin-left: 0.65em; vertical-align: middle; }
        .toc-title { font-size: 1.12em; font-weight: 800; vertical-align: middle; overflow-wrap: break-word; }
        .toc-kind { display: block; color: #6B7A90; font-size: 0.88em; margin: 0.15em 2.9em 0 0; }

        /* ---- approval + signatures ---- */
        .client-box .client-name { font-size: 1.3em; font-weight: 800; color: #14243C; margin: 0; }
        .terms { border-top: 4px solid #C9A227; padding: 1.1em 1.2em; }
        .terms p { font-size: 1.18em; line-height: 1.95; color: #14243C; margin: 0 0 0.7em; }
        table.signs { width: 100%; border-collapse: separate; border-spacing: 0.45em; margin: 0 -0.45em; }
        td.sign-cell { vertical-align: top; }
        .sign-card {
          background: #FFFFFF; border: 1px solid #E5D9BE; border-radius: 10px;
          padding: 0.8em 0.95em; page-break-inside: avoid;
        }
        .sign-card .v { min-height: 1.5em; }
        .sign-line { border-bottom: 2px solid #C9A227; height: 2.1em; }
        .cap { font-size: 0.82em; color: #6B7A90; margin-top: 0.3em; }
        .approval-date { color: #43536B; font-size: 1.05em; margin-top: 1.1em; }
        """;
}
