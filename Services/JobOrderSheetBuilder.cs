using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Cocobolo.JobOrderSheet;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>What the screen asks for: a customer, the chosen products, and the invoice they came from (optional).</summary>
public sealed class JobOrderSheetRequest
{
    public int PartyId { get; init; }
    public int? InvoiceId { get; init; }
    public List<int> ProductIds { get; init; } = new();
}

/// <summary>
/// Builds the أمر تشغيل sheet model from data the app stores today.
/// Everything the print template shows comes from here; the template never reads the database.
/// </summary>
public static class JobOrderSheetBuilder
{
    // 780pt page - 126pt header - 34pt footer strip, with a little slack for font metrics.
    private const double DetailsPageHeightPt = 610;
    // continuation pages carry a 52pt compact header instead of the 113pt band
    private const double DetailsContinuationHeightPt = 670;
    private const double MaterialsFontPt = 15;
    private const double NoPhotoTableTopPt = 180;

    public static async Task<SheetModel> BuildAsync(db24804Context db, ISpecService specs, JobOrderSheetRequest request)
    {
        var model = new SheetModel();
        var ids = request.ProductIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return model;

        // ---- customer ----
        Party? party = null;
        if (request.PartyId > 0)
            party = await db.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.PartyId == request.PartyId);
        if (party != null)
        {
            model.CustomerName = party.PartyName ?? "";
            model.ReceiveAddress = Compose(party.City, party.Area) ?? party.Address ?? "";
            model.DeliveryAddress = string.IsNullOrWhiteSpace(party.Address)
                ? Compose(party.City, party.Area)
                : party.Address;
        }

        // ---- invoice: reference, delivery date and per-line quantity ----
        var lines = new Dictionary<int, TransactionDetail>();
        var invoiceRef = "";
        var invoiceDate = "";
        if (request.InvoiceId is int invoiceId && invoiceId > 0)
        {
            var rows = await db.TransactionDetails.AsNoTracking()
                .Where(d => d.TransactionId == invoiceId)
                .ToListAsync();
            foreach (var row in rows)
                if (!lines.ContainsKey(row.ProductId)) lines[row.ProductId] = row;

            var invoice = await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.TransactionId == invoiceId);
            invoiceRef = invoice?.ReferenceNumber ?? "";
            invoiceDate = invoice == null ? "" : invoice.TransactionDate.ToString("yyyy/MM/dd");
            var lineDate = rows.Where(r => r.DeliveryDate.HasValue)
                .OrderByDescending(r => r.DeliveryDateIsCustom)
                .Select(r => r.DeliveryDate)
                .FirstOrDefault();
            var due = lineDate ?? invoice?.DueDate;
            if (due.HasValue) model.DeliveryDate = due.Value.ToString("yyyy/MM/dd");
        }

        // ---- products, in the order the screen chose ----
        var loaded = await db.Products.AsNoTracking().Where(p => ids.Contains(p.ProductId)).ToListAsync();
        var products = ids.Select(id => loaded.FirstOrDefault(p => p.ProductId == id)).Where(p => p != null).Select(p => p!).ToList();
        if (products.Count == 0) return model;

        var images = await db.ProductImages.AsNoTracking()
            .Where(i => ids.Contains(i.ProductId))
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.ProductImagesId)
            .ToListAsync();
        var imagesByProduct = images.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.ToList());

        var components = await db.ProductComponents.AsNoTracking()
            .Where(c => ids.Contains(c.ProductId))
            .OrderBy(c => c.ComponentId)
            .ToListAsync();
        var componentsByProduct = components.GroupBy(c => c.ProductId).ToDictionary(g => g.Key, g => g.ToList());

        var alternatives = await db.ProductFactoryAlternatives.AsNoTracking()
            .Where(a => ids.Contains(a.ProductId) && a.Status != ProductFactoryAlternativeStatuses.Rejected)
            .OrderByDescending(a => a.IsPrimary)
            .ThenBy(a => a.AlternativeId)
            .ToListAsync();
        var alternativesByProduct = alternatives.GroupBy(a => a.ProductId).ToDictionary(g => g.Key, g => g.ToList());
        var alternativeIds = alternatives.Select(a => a.AlternativeId).ToList();
        var alternativeImages = alternativeIds.Count == 0
            ? new List<ProductFactoryAlternativeImage>()
            : await db.ProductFactoryAlternativeImages.AsNoTracking()
                .Where(i => alternativeIds.Contains(i.AlternativeId))
                .OrderByDescending(i => i.IsPrimary)
                .ThenBy(i => i.AlternativeImageId)
                .ToListAsync();
        var altImagesById = alternativeImages.GroupBy(i => i.AlternativeId).ToDictionary(g => g.Key, g => g.ToList());

        // ---- spec answers: product, component, alternative ----
        var componentIds = components.Where(c => c.ComponentId > 0).Select(c => c.ComponentId).Distinct().ToList();
        var productAnswers = await specs.GetAnswersForOwnersAsync(SpecOwners.Product, ids);
        var componentAnswers = componentIds.Count == 0
            ? new Dictionary<int, List<SpecAnswerDto>>()
            : await specs.GetAnswersForOwnersAsync(SpecOwners.Component, componentIds);
        var alternativeAnswers = alternativeIds.Count == 0
            ? new Dictionary<int, List<SpecAnswerDto>>()
            : await specs.GetAnswersForOwnersAsync(SpecOwners.Alternative, alternativeIds);

        // linked products carry their own spec answers too
        var linkedIds = components.Where(c => c.LinkedProductId is int lid && lid > 0)
            .Select(c => c.LinkedProductId!.Value).Distinct().Where(id => !ids.Contains(id)).ToList();
        var linkedProducts = linkedIds.Count == 0
            ? new Dictionary<int, Product>()
            : (await db.Products.AsNoTracking().Where(p => linkedIds.Contains(p.ProductId)).ToListAsync())
                .GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.First());

        // ---- inquiries (factory notes) ----
        var inquiries = await db.PriceHistories.AsNoTracking()
            .Where(h => ids.Contains(h.ProductId) && h.PriceType == "FactoryInquiry")
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();
        var inquiriesByProduct = inquiries.GroupBy(h => h.ProductId).ToDictionary(g => g.Key, g => g.ToList());
        var userNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (inquiries.Count > 0)
        {
            var users = await db.Users.AsNoTracking()
                .Where(u => u.Username != null)
                .Select(u => new { u.Username, u.FullName })
                .ToListAsync();
            foreach (var user in users.GroupBy(u => u.Username!, StringComparer.OrdinalIgnoreCase))
                userNames[user.Key] = string.IsNullOrWhiteSpace(user.First().FullName) ? user.Key : user.First().FullName!;
        }

        var partImages = await LoadComponentImagesAsync(db, components);
        var componentVarImages = componentIds.Count == 0
            ? new Dictionary<int, List<SpecVariableImageDto>>()
            : await specs.GetVariableImagesForOwnersAsync(SpecOwners.Component, componentIds);

        var productVarImages = await specs.GetVariableImagesForOwnersAsync(SpecOwners.Product, ids);

        // The screen builds its cards against the standard question set, so the sheet reads the same set.
        var questions = await specs.GetStandardQuestionsAsync();

        // ---- the index page, the first sheet: the customer, the address, every product with its own
        //      components, and the three names. Built before the per-product pages because it comes first.
        var indexNames = await JobOrderSheetNameSource.ReadAsync(db, request.PartyId);
        model.Pages.AddRange(BuildIndexPages(model, products, componentsByProduct, componentAnswers, questions,
            invoiceRef, invoiceDate, indexNames));

        foreach (var product in products)
        {
            var quantity = lines.TryGetValue(product.ProductId, out var line) && line.Quantity > 0
                ? line.Quantity
                : product.Qty ?? 0;
            var ownAnswers = productAnswers.TryGetValue(product.ProductId, out var pa) ? pa : new List<SpecAnswerDto>();
            var pieces = componentsByProduct.TryGetValue(product.ProductId, out var cl) ? cl : new List<ProductComponent>();
            var alts = alternativesByProduct.TryGetValue(product.ProductId, out var al) ? al : new List<ProductFactoryAlternative>();

            var topLine = string.Join(" · ", new[] { "أمر تشغيل", model.CustomerName, party?.City ?? "" }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            var subParts = new List<string>();
            if (product.Period is int periodDays && periodDays > 0) subParts.Add("مدة التصنيع " + periodDays + " يوم");
            if (product.CreatedAt is DateTime createdOn) subParts.Add("أُضيف " + createdOn.ToString("yyyy/MM/dd"));

            var page = new SheetPage
            {
                Kind = SheetPageKind.Spec,
                TypeLabel = product.ProductName ?? "",
                QuantityText = FormatQty(quantity),
                TopLine = topLine,
                ProductTitle = product.ProductName ?? "",
                SubLine = string.Join(" · ", subParts),
                MetaCells =
                {
                    new SheetMetaCell { Label = "الكود", Value = product.ProductId.ToString() },
                    new SheetMetaCell { Label = "الكمية", Value = FormatQty(quantity) },
                    new SheetMetaCell { Label = "الفاتورة", Value = invoiceRef },
                    new SheetMetaCell { Label = "تاريخ التسليم", Value = model.DeliveryDate ?? "" }
                }
            };

            // the main product photo only: full width under the band, and nothing at all when there is no photo
            var pics = imagesByProduct.TryGetValue(product.ProductId, out var pl) ? pl : new List<ProductImage>();
            if (pics.Count > 0)
                page.HeroUrl = SheetImages.ImageFor(SheetImageKind.Hero, pics[0].ProductImagesId);

            // المقاسات: the size answers of the product and of every piece, one card per owner
            var owners = new List<(string? Name, string Qty, List<SpecAnswerDto> Answers)>();
            if (ownAnswers.Count > 0) owners.Add((null, FormatQty(quantity), ownAnswers));
            foreach (var component in pieces)
            {
                if (component.ComponentId <= 0) continue;
                if (componentAnswers.TryGetValue(component.ComponentId, out var ca) && ca.Count > 0)
                    owners.Add((ComponentLabel(component), FormatQty(component.Quantity), ca));
            }

            foreach (var owner in owners)
            {
                var sizes = SpecLines(questions, owner.Answers).Where(x => IsSizeLabel(x.Label)).ToList();
                if (sizes.Count == 0) continue;
                page.SizeCards.Add(new SheetPieceCard
                {
                    Name = string.IsNullOrWhiteSpace(owner.Name) ? (product.ProductName ?? "") : owner.Name!,
                    Qty = owner.Qty,
                    Value = string.Join(" × ", sizes.Select(x => x.Value))
                });
            }

            // الخامات: every other answer, one card per owner, "بدون" values dropped entirely
            foreach (var owner in owners)
            {
                var chips = SpecLines(questions, owner.Answers)
                    .Where(x => !IsSizeLabel(x.Label) && !IsNoneValue(x.Value))
                    .Select(x => x.Label + ": " + x.Value)
                    .ToList();
                if (chips.Count == 0) continue;
                page.MaterialCards.Add(new SheetPieceCard
                {
                    Name = string.IsNullOrWhiteSpace(owner.Name) ? (product.ProductName ?? "") : owner.Name!,
                    Chips = chips
                });
            }

            // ملاحظات: piece notes and the factory inquiries; a note that says nothing prints nothing
            var notes = pieces
                .Where(c => !string.IsNullOrWhiteSpace(c.SpecNote) && !IsNoneValue(c.SpecNote))
                .Select(c => string.IsNullOrWhiteSpace(c.ComponentName) ? c.SpecNote! : $"{c.ComponentName}: {c.SpecNote}")
                .ToList();
            if (inquiriesByProduct.TryGetValue(product.ProductId, out var productInquiries))
            {
                foreach (var inquiry in productInquiries)
                {
                    var parsed = ParseInquiry(inquiry.ChangeReason);
                    if (!string.IsNullOrWhiteSpace(parsed.Text))
                        notes.Add($"{parsed.Target} ({parsed.Side}): {parsed.Text}");
                }
            }
            if (!string.IsNullOrWhiteSpace(product.ManufacturingDescription) && !IsNoneValue(product.ManufacturingDescription))
                notes.Add("ملاحظات التصنيع: " + product.ManufacturingDescription!.Trim());
            page.NoteLines.AddRange(notes);

            model.Pages.Add(page);

            // ---- the details page: same header as page 1, gold section titles, cards for pieces and alternatives ----
            var detailBlocks = DetailBlocks(questions, product, quantity, invoiceRef, model.DeliveryDate, ownAnswers,
                pieces, componentAnswers, linkedProducts, alts, alternativeAnswers, inquiriesByProduct, userNames,
                partImages, componentVarImages, productVarImages, altImagesById);

            var detailSubParts = new List<string> { "الكمية: " + FormatQty(quantity) };
            if (!string.IsNullOrWhiteSpace(invoiceRef)) detailSubParts.Add(invoiceRef.Trim());
            if (!string.IsNullOrWhiteSpace(model.DeliveryDate)) detailSubParts.Add("تسليم " + model.DeliveryDate!.Trim());

            // one page per رسم 2D and one per تصميم مصنع, in the order the pieces appear
            var drawingPages = new List<SheetPage>();
            foreach (var kind in new[] { ("Drawing", "رسم 2D"), ("Manufacturing", "تصميم مصنع") })
            {
                foreach (var component in pieces)
                {
                    if (!partImages.TryGetValue(component.ComponentId, out var shots)) continue;
                    foreach (var shot in shots.Where(x => string.Equals(x.Kind, kind.Item1, StringComparison.OrdinalIgnoreCase)))
                    {
                        drawingPages.Add(new SheetPage
                        {
                            Kind = SheetPageKind.Drawing,
                            DrawingUrl = shot.Url,
                            DrawingTitle = ComponentLabel(component),
                            DrawingKind = kind.Item2
                        });
                    }
                }
            }

            var tailStart = detailBlocks.FindIndex(b => b.IsSection && (b.Title == "بدائل المصنع" || b.Title == "الاستفسارات"));
            var bodyBlocks = tailStart < 0 ? detailBlocks : detailBlocks.Take(tailStart).ToList();
            var tailBlocks = tailStart < 0 ? new List<SheetDetailBlock>() : detailBlocks.Skip(tailStart).ToList();

            var detailPages = SplitBlocks(bodyBlocks, DetailsPageHeightPt, DetailsContinuationHeightPt);
            var tailPages = SplitBlocks(tailBlocks, DetailsContinuationHeightPt, DetailsContinuationHeightPt);
            var totalPages = detailPages.Count + drawingPages.Count + tailPages.Count;
            for (var pageIndex = 0; pageIndex < detailPages.Count; pageIndex++)
            {
                var meta = new List<string>();
                if (!string.IsNullOrWhiteSpace(invoiceRef)) meta.Add(invoiceRef.Trim());
                meta.Add("صفحة " + (pageIndex + 1) + " / " + totalPages);
                model.Pages.Add(new SheetPage
                {
                    Kind = SheetPageKind.Details,
                    TypeLabel = product.ProductName ?? "",
                    QuantityText = FormatQty(quantity),
                    TopLine = "أمر تشغيل — التفاصيل · " + model.CustomerName,
                    ProductTitle = product.ProductName ?? "",
                    SubLine = string.Join(" · ", detailSubParts.Where(x => !string.IsNullOrWhiteSpace(x))),
                    Continuation = pageIndex > 0,
                    CompactMeta = string.Join(" · ", meta),
                    Blocks = detailPages[pageIndex]
                });
            }

            for (var d = 0; d < drawingPages.Count; d++)
            {
                var dpg = drawingPages[d];
                dpg.TypeLabel = product.ProductName ?? "";
                dpg.TopLine = "أمر تشغيل — التفاصيل · " + model.CustomerName;
                dpg.ProductTitle = product.ProductName ?? "";
                dpg.SubLine = string.Join(" · ", detailSubParts.Where(x => !string.IsNullOrWhiteSpace(x)));
                dpg.CompactMeta = string.Join(" · ", new[]
                {
                    invoiceRef.Trim(),
                    "صفحة " + (detailPages.Count + d + 1) + " / " + totalPages
                }.Where(x => !string.IsNullOrWhiteSpace(x)));
                model.Pages.Add(dpg);
            }

            for (var t = 0; t < tailPages.Count; t++)
            {
                var tailMeta = new List<string>();
                if (!string.IsNullOrWhiteSpace(invoiceRef)) tailMeta.Add(invoiceRef.Trim());
                tailMeta.Add("صفحة " + (detailPages.Count + drawingPages.Count + t + 1) + " / " + totalPages);
                model.Pages.Add(new SheetPage
                {
                    Kind = SheetPageKind.Details,
                    TypeLabel = product.ProductName ?? "",
                    QuantityText = FormatQty(quantity),
                    TopLine = "أمر تشغيل — التفاصيل · " + model.CustomerName,
                    ProductTitle = product.ProductName ?? "",
                    SubLine = string.Join(" · ", detailSubParts.Where(x => !string.IsNullOrWhiteSpace(x))),
                    Continuation = true,
                    CompactMeta = string.Join(" · ", tailMeta),
                    Blocks = tailPages[t]
                });
            }
        }

        // ---- the running header: the address and the delivery date ----
        // The spec band and the first details band already print both of them (the address in the top
        // line, the delivery date in the meta strip or the sub line), so the note is set only where a
        // page would otherwise carry neither: the continuation strips and the drawing pages.
        var headerNote = string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(model.ReceiveAddress) ? "" : "العنوان: " + model.ReceiveAddress.Trim(),
            string.IsNullOrWhiteSpace(model.DeliveryDate) ? "" : "تاريخ التسليم: " + model.DeliveryDate!.Trim()
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
        foreach (var sheetPage in model.Pages)
        {
            var needsNote = sheetPage.Kind is SheetPageKind.Drawing
                || (sheetPage.Kind is SheetPageKind.Details && sheetPage.Continuation);
            if (needsNote) sheetPage.HeaderNote = headerNote;
        }

        model.Pages.Add(new SheetPage { Kind = SheetPageKind.Approval });
        // ---- one numbering for the whole sheet: the spec page is page 1 and stays unnumbered,
        //      every page after it reads "صفحة k / N" where N is the sheet's real page count ----
        var sheetTotalPages = model.Pages.Count;
        for (var pageNo = 1; pageNo < model.Pages.Count; pageNo++)
        {
            var numbered = model.Pages[pageNo];
            if (string.IsNullOrWhiteSpace(numbered.CompactMeta)) continue;
            numbered.CompactMeta = System.Text.RegularExpressions.Regex.Replace(
                numbered.CompactMeta, @"صفحة\s*\d+\s*/\s*\d+", "صفحة " + (pageNo + 1) + " / " + sheetTotalPages);
        }
        return model;
    }

    /// <summary>Piece photos live in a legacy table the model does not map; read them when it exists.</summary>
    private static async Task<Dictionary<int, List<(string Url, string Kind)>>> LoadComponentImagesAsync(db24804Context db, List<ProductComponent> components)
    {
        var result = new Dictionary<int, List<(string Url, string Kind)>>();
        var ids = components.Where(c => c.ComponentId > 0).Select(c => c.ComponentId).Distinct().ToList();
        if (ids.Count == 0) return result;
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != System.Data.ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var check = conn.CreateCommand();
                check.CommandText = "SELECT OBJECT_ID(N'dbo.ComponentImages', N'U')";
                if (await check.ExecuteScalarAsync() is null or DBNull) return result;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT ComponentId, ImagePath, ImageKind FROM ComponentImages WHERE ComponentId IN (" + string.Join(",", ids) + ") ORDER BY ComponentImageId";
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var id = reader.GetInt32(0);
                    if (!result.TryGetValue(id, out var list)) result[id] = list = new List<(string Url, string Kind)>();
                    if (reader.IsDBNull(1)) continue;
                    var kind = reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetString(2) : "Final";
                    list.Add((reader.GetString(1), kind));
                }
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { }
        return result;
    }

    // ---- the index page: geometry shared with the screen so both print the same page ----
    private const double IndexTopPt = 184;        // the first product header, under the address rule
    private const double IndexBottomPt = 676;     // the last component row ends above this
    private const double IndexProductHeadPt = 26; // product line plus its gold rule
    private const double IndexRowPt = 23;         // one component row
    private const double IndexGapPt = 16;         // air between two products

    /// <summary>
    /// Splits the products into index pages. A page holds as many products as fit; the rest continue
    /// on another sheet with the same heading, and the products keep counting across the sheets
    /// (the components restart at 1 under each product).
    /// </summary>
    private static List<SheetPage> BuildIndexPages(
        SheetModel model,
        List<Product> products,
        Dictionary<int, List<ProductComponent>> componentsByProduct,
        Dictionary<int, List<SpecAnswerDto>> componentAnswers,
        List<SpecQuestionDto> questions,
        string invoiceRef,
        string invoiceDate,
        JobOrderSheetNames names)
    {
        var pages = new List<SheetPage>();
        var rows = new List<SheetIndexProduct>();
        foreach (var product in products)
        {
            var pieces = componentsByProduct.TryGetValue(product.ProductId, out var list) ? list : new List<ProductComponent>();
            var row = new SheetIndexProduct
            {
                Name = product.ProductName ?? "",
                CountText = ComponentsText(pieces.Count)
            };
            foreach (var piece in pieces)
            {
                var size = "";
                if (piece.ComponentId > 0 && componentAnswers.TryGetValue(piece.ComponentId, out var answers) && answers.Count > 0)
                    size = SpecLines(questions, answers).Where(x => IsSizeLabel(x.Label)).Select(x => x.Value).FirstOrDefault() ?? "";
                row.Components.Add(new SheetIndexComponent
                {
                    Name = ComponentLabel(piece),
                    Qty = FormatQty(piece.Quantity) + " قطعة",
                    Size = ShortSize(size)
                });
            }
            rows.Add(row);
        }
        if (rows.Count == 0) return pages;

        var meta = string.Join(" · ", new[] { "أمر تشغيل", invoiceRef, invoiceDate }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var footer = new List<SheetIndexName>
        {
            new SheetIndexName { Label = "مهندس التصميم", Value = names.Design.Trim() },
            new SheetIndexName { Label = "مهندس التنفيذ", Value = names.Execution.Trim() },
            new SheetIndexName { Label = "موظف المبيعات", Value = names.Sales.Trim() }
        };

        var available = IndexBottomPt - IndexTopPt;
        var index = 0;
        var number = 0;
        while (index < rows.Count)
        {
            var page = new SheetPage
            {
                Kind = SheetPageKind.Index,
                IndexHeading = model.CustomerName,
                IndexMeta = meta,
                IndexAddress = model.ReceiveAddress,
                IndexNames = footer
            };
            var used = 0.0;
            while (index < rows.Count)
            {
                var row = rows[index];
                var height = IndexProductHeadPt + row.Components.Count * IndexRowPt + (page.IndexProducts.Count > 0 ? IndexGapPt : 0);
                if (page.IndexProducts.Count > 0 && used + height > available) break;
                number++;
                page.IndexProducts.Add(new SheetIndexProduct
                {
                    No = number,
                    Name = row.Name,
                    CountText = row.CountText,
                    Components = row.Components
                });
                used += height;
                index++;
            }
            pages.Add(page);
        }
        return pages;
    }

    /// <summary>How many components a product carries, in words.</summary>
    private static string ComponentsText(int count) => count switch
    {
        0 => "بدون مكونات",
        1 => "مكون واحد",
        2 => "مكونان",
        _ => count + " مكونات"
    };

    /// <summary>The main size only: the first dimension of the answer with its unit, e.g. "200 سم".</summary>
    private static string ShortSize(string size)
    {
        if (string.IsNullOrWhiteSpace(size)) return "بدون مقاس";
        var first = size.Split('×')[0].Trim();
        return string.IsNullOrWhiteSpace(first) ? "بدون مقاس" : first;
    }

    private static string ComponentLabel(ProductComponent component)
        => string.IsNullOrWhiteSpace(component.ComponentName) ? "قطعة" : component.ComponentName;

    private static List<SheetDetailBlock> DetailBlocks(
        List<SpecQuestionDto> questions,
        Product product,
        decimal quantity,
        string invoiceRef,
        string deliveryDate,
        List<SpecAnswerDto> productAnswers,
        List<ProductComponent> pieces,
        Dictionary<int, List<SpecAnswerDto>> componentAnswers,
        Dictionary<int, Product> linkedProducts,
        List<ProductFactoryAlternative> alternatives,
        Dictionary<int, List<SpecAnswerDto>> alternativeAnswers,
        Dictionary<int, List<PriceHistory>> inquiriesByProduct,
        Dictionary<string, string> userNames,
        Dictionary<int, List<(string Url, string Kind)>> partImages,
        Dictionary<int, List<SpecVariableImageDto>> componentVarImages,
        Dictionary<int, List<SpecVariableImageDto>> productVarImages,
        Dictionary<int, List<ProductFactoryAlternativeImage>> altImagesById)
    {
        var blocks = new List<SheetDetailBlock>();
        void Section(string title) => blocks.Add(new SheetDetailBlock { IsSection = true, Title = title });

        // ---- بيانات المنتج: the approved two rows, nothing else ----
        Section("بيانات المنتج");
        var dataLines = new List<SheetDetailLine>();
        if (!string.IsNullOrWhiteSpace(product.ProductName))
            dataLines.Add(new SheetDetailLine
            {
                Label = "المنتج",
                Value = product.ProductName!.Trim() + (product.ProductId > 0 ? " (كود " + product.ProductId + ")" : "")
            });
        var mfg = new List<string>();
        if (product.Period is int periodDays && periodDays > 0) mfg.Add(periodDays + " يوم");
        if (product.CreatedAt is DateTime createdOn) mfg.Add("أُضيف " + createdOn.ToString("yyyy/MM/dd"));
        if (!string.IsNullOrWhiteSpace(deliveryDate)) mfg.Add("تسليم " + deliveryDate.Trim());
        if (mfg.Count > 0) dataLines.Add(new SheetDetailLine { Label = "مدة التصنيع", Value = string.Join(" · ", mfg) });
        if (!string.IsNullOrWhiteSpace(product.ProductDescription) && !IsNoneValue(product.ProductDescription))
            dataLines.Add(new SheetDetailLine { Label = "الوصف", Value = product.ProductDescription!.Trim() });
        if (dataLines.Count > 0) blocks[^1].Lines = dataLines; else blocks.RemoveAt(blocks.Count - 1);

        // ---- المواصفات والمتغيرات: every product answer, its own variant photo on its own line ----
        var specLines = new List<SheetDetailLine>();
        productVarImages.TryGetValue(product.ProductId, out var productShots);
        foreach (var item in SpecItems(questions, productAnswers))
        {
            if (IsNoneValue(item.Value)) continue;
            var line = new SheetDetailLine { Label = item.Label, Value = item.Value.Trim() };
            var shot = productShots?.FirstOrDefault(x => x.QuestionId == item.QuestionId);
            if (shot != null) { line.ImageUrl = shot.Path; line.ImageCaption = "صورة المتغير"; }
            specLines.Add(line);
        }
        if (specLines.Count > 0)
        {
            Section("المواصفات والمتغيرات");
            blocks[^1].Lines = specLines;
        }

        // ---- القطع: a card per piece, all of its text first, its photos last ----
        if (pieces.Count > 0)
        {
            Section("القطع");
            foreach (var component in pieces)
            {
                var name = ComponentLabel(component);
                var answers = componentAnswers.TryGetValue(component.ComponentId, out var ca) ? ca : new List<SpecAnswerDto>();
                var items = SpecItems(questions, answers).Where(x => !IsNoneValue(x.Value)).ToList();

                var card = new SheetDetailBlock { IsSection = false, Title = name };
                var noteParts = new List<string>();
                if (component.Quantity > 0) noteParts.Add(FormatQty(component.Quantity) + " قطعة");
                var size = items.FirstOrDefault(x => IsSizeLabel(x.Label));
                if (!string.IsNullOrWhiteSpace(size.Value)) noteParts.Add(size.Value.Trim());
                card.Note = noteParts.Count == 0 ? null : string.Join(" · ", noteParts);

                componentVarImages.TryGetValue(component.ComponentId, out var varShots);
                var lines = new List<SheetDetailLine>();
                if (component.LinkedProductId is int linkedId && linkedProducts.TryGetValue(linkedId, out var linked)
                    && !string.IsNullOrWhiteSpace(linked.ProductName))
                    lines.Add(new SheetDetailLine { Label = "المنتج المرتبط", Value = linked.ProductName!.Trim() });

                foreach (var item in items.Where(x => !IsSizeLabel(x.Label)))
                {
                    var line = new SheetDetailLine { Label = item.Label, Value = item.Value.Trim() };
                    var shot = varShots?.FirstOrDefault(x => x.QuestionId == item.QuestionId);
                    if (shot != null) { line.ImageUrl = shot.Path; line.ImageCaption = "صورة المتغير"; }
                    lines.Add(line);
                }
                // a variant photo whose question printed nothing still belongs to the piece
                if (varShots is { Count: > 0 })
                {
                    var printed = items.Select(x => x.QuestionId).ToHashSet();
                    foreach (var shot in varShots.Where(x => !printed.Contains(x.QuestionId)))
                        lines.Add(new SheetDetailLine { Label = "صورة المتغير", Value = "", ImageUrl = shot.Path, ImageCaption = "صورة المتغير" });
                }
                if (!string.IsNullOrWhiteSpace(component.SpecNote) && !IsNoneValue(component.SpecNote))
                    lines.Add(new SheetDetailLine { Label = "ملاحظة", Value = component.SpecNote!.Trim() });
                card.Lines = lines;

                if (partImages.TryGetValue(component.ComponentId, out var pieceShots) && pieceShots.Count > 0)
                {
                    foreach (var group in new[] { ("Drawing", "رسم 2D"), ("Manufacturing", "تصميم مصنع"), ("Final", "صورة نهائية") })
                    {
                        var urls = pieceShots
                            .Where(x => string.Equals(x.Kind, group.Item1, StringComparison.OrdinalIgnoreCase))
                            .Select(x => x.Url).ToList();
                        if (urls.Count == 0) continue;
                        card.Groups.Add(new SheetKindGroup { Label = group.Item2, Images = urls });
                    }
                }

                if (partImages.TryGetValue(component.ComponentId, out var photoShots))
                {
                    // the piece's own final photo sits beside its text
                    card.PiecePhotoUrl = photoShots
                        .Where(x => string.Equals(x.Kind, "Final", StringComparison.OrdinalIgnoreCase))
                        .Select(x => x.Url)
                        .FirstOrDefault();
                }
                blocks.Add(card);
            }
        }

        // ---- بدائل المصنع: name, caption and photo together in one card ----
        if (alternatives.Count > 0)
        {
            Section("بدائل المصنع");
            var number = 0;
            foreach (var alternative in alternatives)
            {
                number++;
                var altName = string.IsNullOrWhiteSpace(alternative.AlternativeName) ? "بديل" : alternative.AlternativeName!.Trim();
                var card = new SheetDetailBlock
                {
                    IsSection = false,
                    Title = "بديل " + number + " — " + altName,
                    Note = StatusText(alternative.Status)
                };
                var lines = new List<SheetDetailLine>();
                if (!string.IsNullOrWhiteSpace(alternative.SpecificationSummary) && !IsNoneValue(alternative.SpecificationSummary))
                    lines.Add(new SheetDetailLine { Label = "المواصفات", Value = alternative.SpecificationSummary!.Trim() });
                if (!string.IsNullOrWhiteSpace(alternative.ManufacturingDescription) && !IsNoneValue(alternative.ManufacturingDescription))
                    lines.Add(new SheetDetailLine { Label = "التصنيع", Value = alternative.ManufacturingDescription!.Trim() });
                if (alternative.Period is int altPeriod && altPeriod > 0)
                    lines.Add(new SheetDetailLine { Label = "المدة", Value = altPeriod + " يوم" });
                if (alternativeAnswers.TryGetValue(alternative.AlternativeId, out var altAnswers))
                    foreach (var item in SpecItems(questions, altAnswers).Where(x => !IsNoneValue(x.Value)))
                        lines.Add(new SheetDetailLine { Label = item.Label, Value = item.Value.Trim() });
                card.Lines = lines;

                if (altImagesById.TryGetValue(alternative.AlternativeId, out var altShots) && altShots.Count > 0)
                {
                    card.ImageUrl = altShots[0].ImagePath;
                    card.ImageCaption = string.IsNullOrWhiteSpace(altShots[0].Caption) ? "صورة البديل" : altShots[0].Caption!.Trim();
                }
                blocks.Add(card);
            }
        }

        // ---- الاستفسارات ----
        if (inquiriesByProduct.TryGetValue(product.ProductId, out var inquiries) && inquiries.Count > 0)
        {
            var lines = new List<SheetDetailLine>();
            foreach (var inquiry in inquiries)
            {
                var parsed = ParseInquiry(inquiry.ChangeReason);
                if (string.IsNullOrWhiteSpace(parsed.Text)) continue;
                var by = inquiry.ChangedBy is string user && !string.IsNullOrWhiteSpace(user)
                    ? (userNames.TryGetValue(user, out var full) ? full : user)
                    : "";
                var who = string.Join(" — ", new[] { by, inquiry.ChangedAt.ToString("yyyy/MM/dd HH:mm") }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));
                lines.Add(new SheetDetailLine
                {
                    Label = parsed.Target + " (" + parsed.Side + ")",
                    Value = string.IsNullOrWhiteSpace(who) ? parsed.Text : parsed.Text + "  [" + who + "]"
                });
            }
            if (lines.Count > 0)
            {
                Section("الاستفسارات");
                blocks[^1].Lines = lines;
            }
        }

        return blocks;
    }

    /// <summary>Estimated printed height of one detail block, in points, from the CSS box sizes.</summary>
    private static double DetailBlockHeight(SheetDetailBlock block)
    {
        if (block.IsSection) return 26 + block.Lines.Count * 25.0;   // gold title rule + its plain lines

        var head = 30.0;                                              // card padding + title row
        if (!string.IsNullOrWhiteSpace(block.ImageUrl)) head = Math.Max(head, 66);   // photo + caption
        var height = head + block.Lines.Count * 23.0;

        if (block.Groups.Count > 0)
        {
            const double rowWidth = 486;                              // usable card width in points
            var rows = 1;
            var used = 0.0;
            foreach (var group in block.Groups)
            {
                var width = 60 + group.Images.Count * 49;
                if (used > 0 && used + width > rowWidth) { rows++; used = width; }
                else used += width + 10;
            }
            height += 8 + rows * 51.0;
        }
        return height + 14;                                           // card margins
    }

    /// <summary>Splits detail blocks into pages by estimated height, repeating the section title on a continuation page.</summary>
    private static List<List<SheetDetailBlock>> SplitBlocks(List<SheetDetailBlock> blocks, double firstPageHeight, double continuationHeight)
    {
        var pages = new List<List<SheetDetailBlock>>();
        var current = new List<SheetDetailBlock>();
        var used = 0.0;
        string? section = null;

        foreach (var block in blocks)
        {
            if (block.IsSection) section = block.Title;
            var height = DetailBlockHeight(block);
            var pageHeight = pages.Count == 0 ? firstPageHeight : continuationHeight;
            if (current.Count > 0 && used + height > pageHeight)
            {
                pages.Add(current);
                current = new List<SheetDetailBlock>();
                used = 0;
                if (!block.IsSection && !string.IsNullOrWhiteSpace(section))
                {
                    current.Add(new SheetDetailBlock { IsSection = true, Title = section + " (تابع)" });
                    used = 26;
                }
            }
            current.Add(block);
            used += height;
        }
        if (current.Count > 0) pages.Add(current);
        return pages;
    }

    private static string StatusText(string? status) => status switch
    {
        ProductFactoryAlternativeStatuses.Approved => "معتمد",
        ProductFactoryAlternativeStatuses.Rejected => "مرفوض",
        _ => "مقترح"
    };

    private static (string Target, string Side, string Text) ParseInquiry(string? raw)
    {
        const string targetPrefix = "[على: ";
        const string sidePrefix = "[جهة: ";
        var text = (raw ?? "").Trim();
        var target = "المنتج كله";
        var side = "المصنع";
        if (text.StartsWith(targetPrefix, StringComparison.Ordinal))
        {
            var end = text.IndexOf(']');
            if (end > targetPrefix.Length)
            {
                var parsedTarget = text[targetPrefix.Length..end].Trim();
                if (!string.IsNullOrWhiteSpace(parsedTarget)) target = parsedTarget;
                text = text[(end + 1)..].Trim();
            }
        }
        if (text.StartsWith(sidePrefix, StringComparison.Ordinal))
        {
            var end = text.IndexOf(']');
            if (end > sidePrefix.Length)
            {
                var parsedSide = text[sidePrefix.Length..end].Trim();
                if (!string.IsNullOrWhiteSpace(parsedSide)) side = parsedSide;
                text = text[(end + 1)..].Trim();
            }
        }
        return (target, side, text);
    }

    private static List<(int QuestionId, string Label, string Value)> SpecItems(List<SpecQuestionDto> questions, List<SpecAnswerDto> answers)
    {
        var rows = new List<(int, string, string)>();
        if (answers.Count == 0 || questions.Count == 0) return rows;
        foreach (var question in questions)
        {
            var answer = answers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
            var value = AnswerText(question, answer);
            if (string.IsNullOrWhiteSpace(value)) continue;
            var label = string.IsNullOrWhiteSpace(question.QuestionNameAr)
                ? (string.IsNullOrWhiteSpace(question.ListNameAr) ? "متغير" : question.ListNameAr!)
                : question.QuestionNameAr;
            rows.Add((question.QuestionId, label, value!));
        }
        return rows;
    }

    private static List<(string Label, string Value)> SpecLines(List<SpecQuestionDto> questions, List<SpecAnswerDto> answers)
        => SpecItems(questions, answers).Select(x => (x.Label, x.Value)).ToList();

    private static readonly string[] NoneValues = { "بدون", "لا يوجد", "لايوجد", "لاتوجد", "لا توجد", "-", "—" };

    private static bool IsNoneValue(string? value)
    {
        var compact = new string((value ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        return NoneValues.Any(n => string.Equals(new string(n.Where(c => !char.IsWhiteSpace(c)).ToArray()), compact, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] SizeLabels = { "الطول", "العرض", "الارتفاع", "العمق", "القطر", "طول", "عرض", "ارتفاع", "عمق", "قطر" };

    /// <summary>A size answer is recognised by its label, not by the question's data type.</summary>
    private static bool IsSizeLabel(string label)
    {
        var compact = new string((label ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (compact.Length == 0) return false;
        return SizeLabels.Any(name => compact == name) || compact.Contains("مقاس") || compact.Contains("القياس");
    }

    private static string? AnswerText(SpecQuestionDto question, SpecAnswerDto? answer)
    {
        if (answer == null) return null;
        if (question.DataType == SpecDataTypes.Number)
            return answer.NumberValue.HasValue ? $"{answer.NumberValue:0.##} {question.UnitName}".Trim() : null;
        if (!string.IsNullOrWhiteSpace(answer.TextValue)) return answer.TextValue!.Trim();
        return question.Options?.FirstOrDefault(o => o.OptionId == answer.OptionId)?.OptionNameAr;
    }

    private static string FormatQty(decimal qty)
    {
        if (qty <= 0) return "";
        return qty == decimal.Truncate(qty) ? decimal.Truncate(qty).ToString("0") : qty.ToString("0.##");
    }

    private static string? Compose(string? city, string? area)
    {
        var parts = new[] { city, area }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).ToList();
        return parts.Count == 0 ? null : string.Join(" - ", parts);
    }

    /// <summary>One row of the "المقاسات والخامات" table: a piece with its size and materials.</summary>
    public sealed record PieceRow(string Piece, string Size, string Materials);

    /// <summary>Piece-level rows for the read-only table on the order page. Same data the sheet prints, kept structured.</summary>
    public static async Task<List<PieceRow>> BuildPiecesAsync(db24804Context db, ISpecService specs, IReadOnlyList<int> productIds)
    {
        var rows = new List<PieceRow>();
        var ids = productIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return rows;

        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.ProductId)).ToListAsync();
        var components = await db.ProductComponents.AsNoTracking()
            .Where(c => ids.Contains(c.ProductId))
            .OrderBy(c => c.ComponentId)
            .ToListAsync();

        var componentIds = components.Where(c => c.ComponentId > 0).Select(c => c.ComponentId).Distinct().ToList();
        var componentAnswers = componentIds.Count == 0
            ? new Dictionary<int, List<SpecAnswerDto>>()
            : await specs.GetAnswersForOwnersAsync(SpecOwners.Component, componentIds);
        var productAnswers = await specs.GetAnswersForOwnersAsync(SpecOwners.Product, ids);

        var questions = await specs.GetStandardQuestionsAsync();
        foreach (var product in products)
        {
            var pieces = components.Where(c => c.ProductId == product.ProductId).ToList();
            if (pieces.Count == 0)
            {
                var own = SizeText(questions, productAnswers.TryGetValue(product.ProductId, out var pa) ? pa : new List<SpecAnswerDto>());
                rows.Add(new PieceRow(product.ProductName ?? "المنتج", own, ""));
                continue;
            }

            foreach (var piece in pieces)
            {
                var size = SizeText(questions, componentAnswers.TryGetValue(piece.ComponentId, out var ca) ? ca : new List<SpecAnswerDto>());
                var materials = string.IsNullOrWhiteSpace(piece.SpecNote) ? "" : piece.SpecNote.Trim();
                rows.Add(new PieceRow(string.IsNullOrWhiteSpace(piece.ComponentName) ? "قطعة" : piece.ComponentName, size, materials));
            }
        }
        return rows;
    }

    private static string SizeText(List<SpecQuestionDto> questions, List<SpecAnswerDto> answers)
    {
        if (answers.Count == 0) return "";
        var values = new List<string>();
        foreach (var question in questions)
        {
            if (!SpecVariableRules.IsBasicDimension(question)) continue;
            var answer = answers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
            if (answer?.NumberValue is decimal number) values.Add(number.ToString("0.##"));
        }
        return string.Join(" × ", values);
    }
}
