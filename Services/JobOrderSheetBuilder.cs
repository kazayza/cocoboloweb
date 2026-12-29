using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Cocobolo.JobOrderSheet;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>What the screen asks for: the chosen products, their customer when known, and the invoice they came from when there is one. Without an invoice only catalog products, or one customer's products plus catalog, build a sheet.</summary>
public sealed class JobOrderSheetRequest
{
    public int PartyId { get; init; }
    public int? InvoiceId { get; init; }
    public List<int> ProductIds { get; init; } = new();
}

/// <summary>
/// Builds the أمر تشغيل sheet model from data the app stores today.
/// Everything the print template shows comes from here; the template never reads the database.
///
/// Structure (owner-approved 2026-12-11): one index/cover page for the whole invoice, then per
/// product its own pages (product + components, piece details, رسم 2D, تصميم مصنع), then one
/// approval page for the whole invoice. No prices or costs anywhere on the sheet.
///
/// Speed: every query is a projection. The old builder loaded full Product and ProductImage rows,
/// which dragged the Pdffile and ImageProduct blobs out of the database on every print — that was
/// the 10-30 second wait. Spec answers/images load in parallel (each call owns its DbContext),
/// and the standard question set is cached briefly because reading it also seeds/checks lists.
/// </summary>
public static class JobOrderSheetBuilder
{
    // 780pt page - header - footer, with slack for font metrics.
    private const double DetailsPageHeightPt = 600;
    private const double DetailsContinuationHeightPt = 660;

    private static readonly SemaphoreSlim QuestionsLock = new(1, 1);
    private static List<SpecQuestionDto>? _questionsCache;
    private static DateTime _questionsCacheAt;

    private static async Task<List<SpecQuestionDto>> QuestionsAsync(ISpecService specs)
    {
        if (_questionsCache is { Count: > 0 } && DateTime.UtcNow - _questionsCacheAt < TimeSpan.FromMinutes(2))
            return _questionsCache;
        await QuestionsLock.WaitAsync();
        try
        {
            if (_questionsCache is { Count: > 0 } && DateTime.UtcNow - _questionsCacheAt < TimeSpan.FromMinutes(2))
                return _questionsCache;
            var fresh = await specs.GetStandardQuestionsAsync();
            if (fresh.Count > 0)
            {
                _questionsCache = fresh;
                _questionsCacheAt = DateTime.UtcNow;
            }
            return fresh;
        }
        finally { QuestionsLock.Release(); }
    }

    private sealed class ProductRow
    {
        public int ProductId; public string Name = ""; public string Description = "";
        public string Manufacturing = ""; public int? Qty; public int? Period; public DateTime? CreatedAt;
        public int? Customer;
    }

    private sealed class PieceRow2
    {
        public int ComponentId; public int ProductId; public string Name = "";
        public int Quantity; public int? LinkedProductId; public string SpecNote = "";
    }

    public static async Task<SheetModel> BuildAsync(db24804Context db, ISpecService specs, JobOrderSheetRequest request)
    {
        var model = new SheetModel();
        var ids = request.ProductIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return model;

        // ---- بوابة الانتماء (خادمية) ----
        // بفاتورة: الورقة من فاتورة بيع قائمة، عميلها هو عميل الورقة،
        // ومنتجاتها وحدها المسموحة، والبديل المعروض هو المختار في بند
        // الفاتورة فقط.
        // دون فاتورة (2026-12-26): منتجات كتالوج، أو منتجات عميل واحد
        // بعينه مع منتجات كتالوج. منتج عميل آخر، أو خلط عميلين، أو منتج
        // غير موجود يرفض الورقة كلها، فلا تظهر بيانات عميل على منتجات
        // عميل آخر مهما عُدّل الرابط. لا أسعار في أي وضع.
        var invoiceId = request.InvoiceId is int requestedInvoice && requestedInvoice > 0
            ? requestedInvoice : 0;
        var partyId = request.PartyId;
        var rows = new List<(int DetailId, int ProductId, decimal Quantity,
            DateTime? DeliveryDate, bool IsCustom, int? SelectedAlternativeId)>();
        var chosenAlternatives = new HashSet<(int ProductId, int AlternativeId)>();
        var invoiceRef = "بدون فاتورة";
        var invoiceDate = "";
        int? invoiceEmpId = null;
        var invoiceCreatedBy = "";
        DateTime? invoiceDue = null;
        if (invoiceId > 0)
        {
            var invoice = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == invoiceId)
                .Select(t => new
                {
                    t.PartyId, t.TransactionType, t.InvoiceStatus,
                    t.ReferenceNumber, t.TransactionDate, t.DueDate, t.EmpId, t.CreatedBy
                })
                .FirstOrDefaultAsync();
            if (invoice == null
                || invoice.TransactionType != TransactionTypes.Sale
                || invoice.InvoiceStatus == InvoiceStatuses.Cancelled
                || (request.PartyId > 0 && request.PartyId != invoice.PartyId))
                return model;
            partyId = invoice.PartyId;
            invoiceRef = invoice.ReferenceNumber ?? "";
            invoiceDate = invoice.TransactionDate.ToString("yyyy/MM/dd");
            invoiceEmpId = invoice.EmpId;
            invoiceCreatedBy = invoice.CreatedBy ?? "";
            invoiceDue = invoice.DueDate;
            var detailRows = await db.TransactionDetails.AsNoTracking()
                .Where(d => d.TransactionId == invoiceId)
                .Select(d => new { d.DetailId, d.ProductId, d.Quantity, d.DeliveryDate, d.DeliveryDateIsCustom, d.SelectedAlternativeId })
                .ToListAsync();
            rows = detailRows.Select(r => (r.DetailId, r.ProductId, r.Quantity,
                r.DeliveryDate, r.DeliveryDateIsCustom, r.SelectedAlternativeId)).ToList();
            var invoiceProductIds = rows.Select(r => r.ProductId).ToHashSet();
            if (ids.Any(id => !invoiceProductIds.Contains(id))) return model;
            // البدائل المختارة فعلًا في بنود المنتجات المطلوبة، مقترنة بمنتجها.
            chosenAlternatives = rows
                .Where(r => ids.Contains(r.ProductId) && r.SelectedAlternativeId is > 0)
                .Select(r => (r.ProductId, AlternativeId: r.SelectedAlternativeId!.Value))
                .ToHashSet();
        }

        // ---- products, in the order the screen chose (no Pdffile blob) ----
        var loaded = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.ProductId))
            .Select(p => new ProductRow
            {
                ProductId = p.ProductId,
                Name = p.ProductName ?? "",
                Description = p.ProductDescription ?? "",
                Manufacturing = p.ManufacturingDescription ?? "",
                Qty = p.Qty,
                Period = p.Period,
                CreatedAt = p.CreatedAt,
                Customer = p.Customer
            })
            .ToListAsync();
        // دون فاتورة: منتج غير موجود يرفض الورقة. بفاتورة يبقى السلوك
        // القائم كما هو: ما وُجد من منتجات الفاتورة يُبنى.
        if (invoiceId == 0 && loaded.Count != ids.Count) return model;
        var products = ids.Select(id => loaded.FirstOrDefault(p => p.ProductId == id))
            .Where(p => p != null).Select(p => p!).ToList();
        if (products.Count == 0) return model;
        if (invoiceId == 0)
        {
            var owners = products.Where(p => p.Customer is > 0)
                .Select(p => p.Customer!.Value).Distinct().ToList();
            if (owners.Count > 1) return model;
            if (owners.Count == 1)
            {
                if (partyId > 0 && partyId != owners[0]) return model;
                partyId = owners[0];
            }
        }

        // ---- customer: عميل الفاتورة، أو عميل المنتجات دون فاتورة ----
        string city = "", area = "", address = "";
        if (partyId > 0)
        {
            var party = await db.Parties.AsNoTracking()
                .Where(p => p.PartyId == partyId)
                .Select(p => new { p.PartyName, p.Phone, p.City, p.Area, p.Address })
                .FirstOrDefaultAsync();
            if (party == null) return new SheetModel();
            model.CustomerName = party.PartyName ?? "";
            model.Phone = party.Phone ?? "";
            city = party.City ?? ""; area = party.Area ?? ""; address = party.Address ?? "";
        }
        else
        {
            model.CustomerName = "منتجات مختارة";
        }
        model.Address = ComposeAddress(address, area, city);
        model.ReceiveAddress = Compose(city, area) ?? address;
        model.DeliveryAddress = model.Address;

        // ---- invoice facts; دون فاتورة تبقى الكمية من المنتج نفسه ----
        var lines = new Dictionary<int, (decimal Quantity, DateTime? DeliveryDate, bool IsCustom)>();
        foreach (var row in rows)
            if (!lines.ContainsKey(row.ProductId))
                lines[row.ProductId] = (row.Quantity, row.DeliveryDate, row.IsCustom);
        var lineDate = rows.Where(r => r.DeliveryDate.HasValue)
            .OrderByDescending(r => r.IsCustom)
            .Select(r => r.DeliveryDate)
            .FirstOrDefault();
        var due = lineDate ?? invoiceDue;
        if (due.HasValue) model.DeliveryDate = due.Value.ToString("yyyy/MM/dd");
        model.InvoiceRef = invoiceRef;
        model.ApprovalDate = invoiceDate;

        // hero image ids only — never the ImageProduct blob
        var heroByProduct = (await db.ProductImages.AsNoTracking()
                .Where(i => ids.Contains(i.ProductId))
                .OrderByDescending(i => i.IsPrimary).ThenBy(i => i.ProductImagesId)
                .Select(i => new { i.ProductId, i.ProductImagesId })
                .ToListAsync())
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.First().ProductImagesId);

        var components = await db.ProductComponents.AsNoTracking()
            .Where(c => ids.Contains(c.ProductId))
            .OrderBy(c => c.ComponentId)
            .Select(c => new PieceRow2
            {
                ComponentId = c.ComponentId,
                ProductId = c.ProductId,
                Name = c.ComponentName ?? "",
                Quantity = c.Quantity,
                LinkedProductId = c.LinkedProductId,
                SpecNote = c.SpecNote ?? ""
            })
            .ToListAsync();
        var componentsByProduct = components.GroupBy(c => c.ProductId).ToDictionary(g => g.Key, g => g.ToList());

        var chosenAlternativeIds = chosenAlternatives.Select(c => c.AlternativeId).Distinct().ToList();
        var alternatives = (await db.ProductFactoryAlternatives.AsNoTracking()
            .Where(a => ids.Contains(a.ProductId) && chosenAlternativeIds.Contains(a.AlternativeId))
            .OrderByDescending(a => a.IsPrimary).ThenBy(a => a.AlternativeId)
            .Select(a => new AltRow
            {
                AlternativeId = a.AlternativeId, ProductId = a.ProductId, Name = a.AlternativeName ?? "",
                Summary = a.SpecificationSummary ?? "", Manufacturing = a.ManufacturingDescription ?? "",
                Period = a.Period, Status = a.Status ?? ""
            })
            .ToListAsync())
            .Where(a => chosenAlternatives.Contains((a.ProductId, a.AlternativeId)))
            .ToList();
        var alternativesByProduct = alternatives.GroupBy(a => a.ProductId).ToDictionary(g => g.Key, g => g.ToList());
        var alternativeIds = alternatives.Select(a => a.AlternativeId).ToList();
        var altImagesById = alternativeIds.Count == 0
            ? new Dictionary<int, List<(string Path, string Caption)>>()
            : (await db.ProductFactoryAlternativeImages.AsNoTracking()
                    .Where(i => alternativeIds.Contains(i.AlternativeId))
                    .OrderByDescending(i => i.IsPrimary).ThenBy(i => i.AlternativeImageId)
                    .Select(i => new { i.AlternativeId, i.ImagePath, i.Caption })
                    .ToListAsync())
                .GroupBy(i => i.AlternativeId)
                .ToDictionary(g => g.Key, g => g.Select(x => (x.ImagePath ?? "", x.Caption ?? "")).ToList());

        var componentIds = components.Where(c => c.ComponentId > 0).Select(c => c.ComponentId).Distinct().ToList();

        // spec data in parallel: each service call opens its own DbContext
        var productAnswersTask = specs.GetAnswersForOwnersAsync(SpecOwners.Product, ids);
        var componentAnswersTask = componentIds.Count == 0
            ? Task.FromResult(new Dictionary<int, List<SpecAnswerDto>>())
            : specs.GetAnswersForOwnersAsync(SpecOwners.Component, componentIds);
        var alternativeAnswersTask = alternativeIds.Count == 0
            ? Task.FromResult(new Dictionary<int, List<SpecAnswerDto>>())
            : specs.GetAnswersForOwnersAsync(SpecOwners.Alternative, alternativeIds);
        var componentVarImagesTask = componentIds.Count == 0
            ? Task.FromResult(new Dictionary<int, List<SpecVariableImageDto>>())
            : specs.GetVariableImagesForOwnersAsync(SpecOwners.Component, componentIds);
        var productVarImagesTask = specs.GetVariableImagesForOwnersAsync(SpecOwners.Product, ids);
        var questionsTask = QuestionsAsync(specs);
        await Task.WhenAll(productAnswersTask, componentAnswersTask, alternativeAnswersTask,
            componentVarImagesTask, productVarImagesTask, questionsTask);
        var productAnswers = productAnswersTask.Result;
        var componentAnswers = componentAnswersTask.Result;
        var alternativeAnswers = alternativeAnswersTask.Result;
        var componentVarImages = componentVarImagesTask.Result;
        var productVarImages = productVarImagesTask.Result;
        var questions = questionsTask.Result;

        var linkedIds = components.Where(c => c.LinkedProductId is int lid && lid > 0)
            .Select(c => c.LinkedProductId!.Value).Distinct().Where(id => !ids.Contains(id)).ToList();
        var linkedNames = linkedIds.Count == 0
            ? new Dictionary<int, string>()
            : (await db.Products.AsNoTracking().Where(p => linkedIds.Contains(p.ProductId))
                    .Select(p => new { p.ProductId, p.ProductName }).ToListAsync())
                .GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.First().ProductName ?? "");

        var inquiries = await db.PriceHistories.AsNoTracking()
            .Where(h => ids.Contains(h.ProductId) && h.PriceType == "FactoryInquiry")
            .OrderBy(h => h.ChangedAt)
            .Select(h => new { h.ProductId, h.ChangeReason, h.ChangedBy, h.ChangedAt })
            .ToListAsync();
        var inquiriesByProduct = inquiries.GroupBy(h => h.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(x => ((string?)x.ChangeReason, (string?)x.ChangedBy, x.ChangedAt)).ToList());
        var userNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inquiryUsers = inquiries.Select(h => h.ChangedBy).Where(u => !string.IsNullOrWhiteSpace(u))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (inquiryUsers.Count > 0)
        {
            var users = await db.Users.AsNoTracking()
                .Where(u => u.Username != null && inquiryUsers.Contains(u.Username))
                .Select(u => new { u.Username, u.FullName })
                .ToListAsync();
            foreach (var user in users.GroupBy(u => u.Username!, StringComparer.OrdinalIgnoreCase))
                userNames[user.Key] = string.IsNullOrWhiteSpace(user.First().FullName) ? user.Key : user.First().FullName!;
        }

        var partImages = await LoadComponentImagesAsync(db, components.Select(c => c.ComponentId).ToList());

        // صور الجوب أوردر لهذه الفاتورة: أحدث صورة جاهزة أو معتمدة لكل خانة
        // (بند الفاتورة + المكون + النوع) تتقدم على صورة الكتالوج، والكتالوج
        // يبقى البديل عند غيابها. بلا جدول صور بعد: لا شيء يتغير.
        var jobImages = invoiceId > 0
            ? await LoadJobOrderImagesAsync(db, invoiceId)
            : new Dictionary<(int DetailId, int ComponentId, string Kind), int>();
        var detailByProduct = new Dictionary<int, int>();
        foreach (var row in rows)
            if (ids.Contains(row.ProductId) && !detailByProduct.ContainsKey(row.ProductId))
                detailByProduct[row.ProductId] = row.DetailId;

        // ---- names: design/execution seats + the invoice's sales employee ----
        var names = await JobOrderSheetNameSource.ReadAsync(db, partyId);
        model.DesignName = names.Design;
        model.ExecutionName = names.Execution;
        model.SalesName = names.Sales;
        if (invoiceEmpId is int empId && empId > 0)
        {
            var salesName = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == empId).Select(e => e.FullName).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(salesName)) model.SalesName = salesName!.Trim();
        }
        if (string.IsNullOrWhiteSpace(model.SalesName) && !string.IsNullOrWhiteSpace(invoiceCreatedBy))
        {
            var creator = await db.Users.AsNoTracking()
                .Where(u => u.Username == invoiceCreatedBy)
                .Select(u => new { u.EmployeeId, u.FullName }).FirstOrDefaultAsync();
            if (creator?.EmployeeId is int creatorEmpId)
            {
                var creatorName = await db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == creatorEmpId).Select(e => e.FullName).FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(creatorName)) model.SalesName = creatorName!.Trim();
            }
            // Same rule the job-spec screen shows: the invoice creator's user full name.
            if (string.IsNullOrWhiteSpace(model.SalesName))
                model.SalesName = string.IsNullOrWhiteSpace(creator?.FullName)
                    ? invoiceCreatedBy.Trim() : creator!.FullName!.Trim();
        }

        // ---- per-product piece facts, computed once and shared by every page of the product ----
        var pieceFacts = new Dictionary<int, PieceFacts>();
        foreach (var piece in components)
        {
            var answers = componentAnswers.TryGetValue(piece.ComponentId, out var ca) ? ca : new List<SpecAnswerDto>();
            pieceFacts[piece.ComponentId] = Facts(questions, answers);
        }

        // ---- index page(s) first; page ranges are filled after assembly ----
        var indexPages = BuildIndexPages(model, products, componentsByProduct, pieceFacts, lines);
        model.Pages.AddRange(indexPages);
        var productSpans = new List<(int ProductId, int Start, int End)>();

        for (var productIndex = 0; productIndex < products.Count; productIndex++)
        {
            var product = products[productIndex];
            var startPage = model.Pages.Count;
            var quantity = lines.TryGetValue(product.ProductId, out var line) && line.Quantity > 0
                ? line.Quantity
                : product.Qty ?? 0;
            var ownAnswers = productAnswers.TryGetValue(product.ProductId, out var pa) ? pa : new List<SpecAnswerDto>();
            var pieces = componentsByProduct.TryGetValue(product.ProductId, out var cl) ? cl : new List<PieceRow2>();
            var alts = alternativesByProduct.TryGetValue(product.ProductId, out var al) ? al : new List<AltRow>();
            var ownFacts = Facts(questions, ownAnswers);

            var topLine = string.Join(" · ", new[] { "أمر تشغيل", model.CustomerName, model.Address }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            var subParts = new List<string>();
            if (product.Period is int periodDays && periodDays > 0) subParts.Add("مدة التصنيع " + periodDays + " يوم");
            if (product.CreatedAt is DateTime createdOn) subParts.Add("أُضيف " + createdOn.ToString("yyyy/MM/dd"));

            // ---- product page: photo large, components under it ----
            var page = new SheetPage
            {
                Kind = SheetPageKind.Spec,
                Section = "المنتج ومكوناته",
                ProductNo = productIndex + 1,
                TypeLabel = product.Name,
                QuantityText = FormatQty(quantity),
                TopLine = topLine,
                ProductTitle = product.Name,
                SubLine = string.Join(" · ", subParts),
                Description = IsNoneValue(product.Description) ? "" : product.Description.Trim(),
                ManufacturingNotes = IsNoneValue(product.Manufacturing) ? "" : product.Manufacturing.Trim(),
                MetaCells =
                {
                    new SheetMetaCell { Label = "الكود", Value = product.ProductId.ToString() },
                    new SheetMetaCell { Label = "الكمية", Value = FormatQty(quantity) },
                    new SheetMetaCell { Label = "الفاتورة", Value = invoiceRef },
                    new SheetMetaCell { Label = "تاريخ التسليم", Value = model.DeliveryDate ?? "" }
                }
            };
            // صورة 3D: صورة هذا البند الخاصة (Model3D، أو Main الوسيطة)
            // إن وُجدت جاهزة أو معتمدة، وإلا صورة المنتج الرئيسية من الكتالوج.
            if (detailByProduct.TryGetValue(product.ProductId, out var heroDetailId)
                && jobImages.TryGetValue((heroDetailId, 0, "Model3D"), out var heroJobImageId))
                page.HeroUrl = "/api/job-order-images/" + heroJobImageId;
            else if (heroByProduct.TryGetValue(product.ProductId, out var heroId))
                page.HeroUrl = SheetImages.ImageFor(SheetImageKind.Hero, heroId);

            if (pieces.Count == 0)
            {
                page.Components.Add(new SheetComponentRow
                {
                    No = 1,
                    Name = product.Name,
                    Qty = FormatQty(quantity) + " قطعة",
                    Size = ownFacts.Size,
                    Variables = ownFacts.Variables,
                    Exclusions = ownFacts.Exclusions,
                    PendingValues = ownFacts.PendingValues
                });
            }
            else
            {
                for (var i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    var facts = pieceFacts.TryGetValue(piece.ComponentId, out var f) ? f : new PieceFacts();
                    page.Components.Add(new SheetComponentRow
                    {
                        No = i + 1,
                        Name = PieceLabel(piece),
                        Qty = FormatQty(piece.Quantity) + " قطعة",
                        Size = facts.Size,
                        Variables = facts.Variables,
                        Exclusions = facts.Exclusions,
                        PendingValues = facts.PendingValues
                    });
                }
            }
            model.Pages.Add(page);

            // ---- details pages ----
            var detailBlocks = DetailBlocks(questions, product, quantity, ownAnswers, pieces, componentAnswers,
                pieceFacts, linkedNames, alts, alternativeAnswers, inquiriesByProduct, userNames,
                partImages, componentVarImages, productVarImages, altImagesById,
                jobImages, detailByProduct.GetValueOrDefault(product.ProductId));
            var tailStart = detailBlocks.FindIndex(b => b.IsSection && (b.Title == "بدائل المصنع" || b.Title == "الاستفسارات"));
            var bodyBlocks = tailStart < 0 ? detailBlocks : detailBlocks.Take(tailStart).ToList();
            var tailBlocks = tailStart < 0 ? new List<SheetDetailBlock>() : detailBlocks.Skip(tailStart).ToList();

            var detailSubParts = new List<string> { "الكمية: " + FormatQty(quantity) };
            if (!string.IsNullOrWhiteSpace(invoiceRef)) detailSubParts.Add(invoiceRef.Trim());
            if (!string.IsNullOrWhiteSpace(model.DeliveryDate)) detailSubParts.Add("تسليم " + model.DeliveryDate!.Trim());

            SheetPage DetailPage(List<SheetDetailBlock> blocks, bool continuation) => new()
            {
                Kind = SheetPageKind.Details,
                Section = "تفاصيل القطع والمتغيرات",
                ProductNo = productIndex + 1,
                TypeLabel = product.Name,
                QuantityText = FormatQty(quantity),
                TopLine = topLine,
                ProductTitle = product.Name,
                SubLine = string.Join(" · ", detailSubParts.Where(x => !string.IsNullOrWhiteSpace(x))),
                Continuation = continuation,
                Blocks = blocks
            };

            var detailPages = SplitBlocks(bodyBlocks, DetailsPageHeightPt, DetailsContinuationHeightPt);
            for (var i = 0; i < detailPages.Count; i++)
                model.Pages.Add(DetailPage(detailPages[i], i > 0));

            // ---- رسم 2D then تصميم مصنع: a section per piece, two pieces per page ----
            foreach (var kind in new[] { ("Drawing", "رسم 2D"), ("Manufacturing", "تصميم مصنع") })
            {
                var sections = new List<SheetDrawingSection>();
                var source = pieces.Count > 0 ? pieces : new List<PieceRow2>
                {
                    new() { ComponentId = 0, ProductId = product.ProductId, Name = product.Name, Quantity = (int)quantity }
                };
                var detailId = detailByProduct.TryGetValue(product.ProductId, out var did) ? did : 0;
                // صورة على مستوى المنتج نفسه (بلا مكون) تسبق صور المكونات.
                if (pieces.Count > 0 && detailId > 0
                    && jobImages.TryGetValue((detailId, 0, kind.Item1), out var productJobImageId))
                {
                    sections.Add(new SheetDrawingSection
                    {
                        No = 0, Name = product.Name,
                        Qty = FormatQty(quantity) + " قطعة",
                        Size = ownFacts.Size, Variables = ownFacts.Variables, PendingValues = ownFacts.PendingValues,
                        ImageUrl = "/api/job-order-images/" + productJobImageId
                    });
                }
                for (var i = 0; i < source.Count; i++)
                {
                    var piece = source[i];
                    var facts = piece.ComponentId > 0 && pieceFacts.TryGetValue(piece.ComponentId, out var f)
                        ? f : ownFacts;
                    var shots = piece.ComponentId > 0 && partImages.TryGetValue(piece.ComponentId, out var list)
                        ? list.Where(x => string.Equals(x.Kind, kind.Item1, StringComparison.OrdinalIgnoreCase)).ToList()
                        : new List<(string Url, string Kind)>();
                    // صورة الجوب أوردر لهذا المكون في هذا البند تحل محل صور
                    // الكتالوج لهذا النوع؛ وغيابها يبقي الكتالوج كما هو.
                    if (detailId > 0
                        && jobImages.TryGetValue((detailId, piece.ComponentId, kind.Item1), out var jobImageId))
                    {
                        sections.Add(new SheetDrawingSection
                        {
                            No = i + 1, Name = PieceLabel(piece),
                            Qty = FormatQty(piece.Quantity) + " قطعة",
                            Size = facts.Size, Variables = facts.Variables, PendingValues = facts.PendingValues,
                            ImageUrl = "/api/job-order-images/" + jobImageId
                        });
                    }
                    else if (shots.Count == 0)
                    {
                        sections.Add(new SheetDrawingSection
                        {
                            No = i + 1, Name = PieceLabel(piece),
                            Qty = FormatQty(piece.Quantity) + " قطعة",
                            Size = facts.Size, Variables = facts.Variables, PendingValues = facts.PendingValues, ImageUrl = null
                        });
                    }
                    else
                    {
                        foreach (var shot in shots)
                            sections.Add(new SheetDrawingSection
                            {
                                No = i + 1, Name = PieceLabel(piece),
                                Qty = FormatQty(piece.Quantity) + " قطعة",
                                Size = facts.Size, Variables = facts.Variables, PendingValues = facts.PendingValues, ImageUrl = shot.Url
                            });
                    }
                }
                for (var s = 0; s < sections.Count; s += 2)
                {
                    model.Pages.Add(new SheetPage
                    {
                        Kind = SheetPageKind.Drawing,
                        Section = kind.Item2,
                        ProductNo = productIndex + 1,
                        TypeLabel = product.Name,
                        TopLine = topLine,
                        ProductTitle = product.Name,
                        SubLine = string.Join(" · ", detailSubParts.Where(x => !string.IsNullOrWhiteSpace(x))),
                        DrawingKind = kind.Item2,
                        MetaCells = { new SheetMetaCell { Label = "الكود", Value = product.ProductId.ToString() } },
                        DrawingSections = sections.Skip(s).Take(2).ToList()
                    });
                }
            }

            // ---- alternatives / inquiries tail ----
            var tailPages = SplitBlocks(tailBlocks, DetailsContinuationHeightPt, DetailsContinuationHeightPt);
            foreach (var tail in tailPages)
                model.Pages.Add(DetailPage(tail, true));

            productSpans.Add((product.ProductId, startPage, model.Pages.Count - 1));
        }

        model.Pages.Add(new SheetPage { Kind = SheetPageKind.Approval, Section = "الاعتماد" });

        // ---- one numbering for the whole sheet, index page ranges, sheet page list ----
        var total = model.Pages.Count;
        for (var i = 0; i < total; i++)
        {
            model.Pages[i].Number = i + 1;
            model.Pages[i].Total = total;
            model.Pages[i].CompactMeta = string.Join(" · ", new[]
            {
                invoiceRef.Trim(), "صفحة " + (i + 1) + " / " + total
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }
        foreach (var indexPage in indexPages)
        {
            foreach (var row in indexPage.IndexProducts)
            {
                var span = productSpans.FirstOrDefault(s => s.ProductId == rowProductId(row, products));
                if (span.End >= span.Start && span.Start > 0)
                    row.PageRange = "الصفحات " + (span.Start + 1) + " - " + (span.End + 1);
            }
            indexPage.SheetPagesList = SheetPagesList(model, products.Count);
        }
        return model;
    }

    private static int rowProductId(SheetIndexProduct row, List<ProductRow> products)
        => row.No >= 1 && row.No <= products.Count ? products[row.No - 1].ProductId : 0;

    private static List<string> SheetPagesList(SheetModel model, int productCount)
    {
        var list = new List<string> { "1 · فهرس أمر التشغيل" };
        if (productCount == 1)
        {
            list.Add("2 · المنتج ومكوناته");
            list.Add("3 · تفاصيل القطع والمتغيرات");
            list.Add("4 · رسم 2D");
            list.Add("5 · تصميم مصنع");
        }
        else
        {
            list.Add("لكل منتج صفحاته: المنتج ومكوناته · تفاصيل القطع والمتغيرات · رسم 2D · تصميم مصنع");
        }
        list.Add(model.Pages.Count + " · الاعتماد");
        return list;
    }

    private sealed class AltRow
    {
        public int AlternativeId; public int ProductId; public string Name = "";
        public string Summary = ""; public string Manufacturing = ""; public int? Period; public string Status = "";
    }

    private sealed class PieceFacts
    {
        public string Size = "";
        public string Variables = "";
        public string Exclusions = "";
        public string PendingValues = "";
    }

    /// <summary>Full file size (all dimensions joined), variables as text, and the «بدون» exclusions.</summary>
    private static PieceFacts Facts(List<SpecQuestionDto> questions, List<SpecAnswerDto> answers)
    {
        var items = SpecItems(questions, answers);
        var sizeItems = items.Where(x => IsSizeLabel(x.Label) && !IsNoneValue(x.Value) && !IsPendingValue(x.Value)).ToList();
        var order = new[] { "الطول", "العرض", "الارتفاع", "العمق", "القطر" };
        var ordered = sizeItems
            .OrderBy(x =>
            {
                var at = Array.IndexOf(order, x.Label.Trim());
                return at < 0 ? 99 : at;
            })
            .Select(x => StripUnit(x.Value))
            .Where(x => x.Length > 0)
            .ToList();
        // «بانتظار تحديد القيمة» ليست قيمة: تخرج من المتغيرات
        // وتُجمع أسماؤها وحدها لتنبيه واضح على الورقة.
        var variables = items
            .Where(x => !IsSizeLabel(x.Label) && !IsNoneValue(x.Value) && !IsPendingValue(x.Value) && !IsExclusion(x.Value))
            .Select(x => x.Label + ": " + x.Value.Trim())
            .ToList();
        var pendingValues = items
            .Where(x => IsPendingValue(x.Value))
            .Select(x => x.Label.Trim())
            .Distinct()
            .ToList();
        var exclusions = items
            .Where(x => IsExclusion(x.Value))
            .Select(x => x.Value.Trim())
            .Distinct()
            .ToList();
        return new PieceFacts
        {
            Size = ordered.Count == 0 ? "" : string.Join(" × ", ordered) + " سم",
            Variables = string.Join(" · ", variables),
            Exclusions = string.Join(" · ", exclusions),
            PendingValues = string.Join("، ", pendingValues)
        };
    }

    private static string StripUnit(string value)
    {
        var text = (value ?? "").Trim();
        foreach (var unit in new[] { "سم", "cm", "CM" })
            if (text.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
                text = text[..^unit.Length].Trim();
        return text;
    }

    private static bool IsExclusion(string? value)
    {
        var text = (value ?? "").Trim();
        return text.StartsWith("بدون", StringComparison.Ordinal) && text.Length > 4;
    }

    /// <summary>
    /// أحدث صورة جوب أوردر جاهزة أو معتمدة لكل خانة في هذه الفاتورة، بمفتاح
    /// (بند الفاتورة، المكون أو صفر للمنتج نفسه، النوع). الجدول لا يقرأه نموذج
    /// EF، فيُكتشف اسمه وأعمدته من المخطط نفسه؛ وغيابه أو أي خطأ يعني بلا
    /// تجاوز، فتبقى صور الكتالوج وحدها كما كانت قبل هذه الميزة.
    /// </summary>
    private static async Task<Dictionary<(int DetailId, int ComponentId, string Kind), int>>
        LoadJobOrderImagesAsync(db24804Context db, int invoiceId)
    {
        var result = new Dictionary<(int, int, string), int>();
        try
        {
            var conn = db.Database.GetDbConnection();
            var opened = conn.State != System.Data.ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                string? table = null;
                await using (var find = conn.CreateCommand())
                {
                    find.CommandText = @"
SELECT TOP 1 TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME LIKE N'%JobOrder%Image%'
ORDER BY CASE WHEN TABLE_NAME = N'JobOrderImages' THEN 0 ELSE 1 END, TABLE_NAME";
                    table = await find.ExecuteScalarAsync() as string;
                }
                if (string.IsNullOrWhiteSpace(table)) return result;

                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using (var cols = conn.CreateCommand())
                {
                    cols.CommandText =
                        "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME = @table";
                    var param = cols.CreateParameter();
                    param.ParameterName = "@table";
                    param.Value = table;
                    cols.Parameters.Add(param);
                    await using var reader = await cols.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                        if (!reader.IsDBNull(0)) columns.Add(reader.GetString(0));
                }

                string? Pick(params string[] names) =>
                    names.FirstOrDefault(n => columns.Contains(n));
                string Q(string name) => "[" + name.Replace("]", "]]") + "]";

                var idCol = Pick("JobOrderImageId", "ImageId", "Id");
                var invoiceCol = Pick("TransactionId", "InvoiceId");
                var kindCol = Pick("ImageKind", "Kind");
                var statusCol = Pick("Status", "ImageStatus");
                if (idCol == null || invoiceCol == null || kindCol == null || statusCol == null)
                    return result;
                var detailCol = Pick("DetailId", "TransactionDetailId");
                var componentCol = Pick("ComponentId");
                var versionCol = Pick("VersionNo", "Version");

                await using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    $"SELECT {Q(idCol)}, " +
                    (detailCol == null ? "0" : Q(detailCol)) + ", " +
                    (componentCol == null ? "0" : Q(componentCol)) + ", " +
                    $"{Q(kindCol)} FROM [dbo].{Q(table)} " +
                    $"WHERE {Q(invoiceCol)} = @invoice AND {Q(statusCol)} IN (N'Ready', N'Approved') " +
                    "ORDER BY " + (versionCol == null ? "" : Q(versionCol) + " DESC, ") + Q(idCol) + " DESC";
                var invoiceParam = cmd.CreateParameter();
                invoiceParam.ParameterName = "@invoice";
                invoiceParam.Value = invoiceId;
                cmd.Parameters.Add(invoiceParam);

                await using var rowsReader = await cmd.ExecuteReaderAsync();
                while (await rowsReader.ReadAsync())
                {
                    if (rowsReader.IsDBNull(0) || rowsReader.IsDBNull(3)) continue;
                    var imageId = Convert.ToInt32(rowsReader.GetValue(0));
                    var detailId = rowsReader.IsDBNull(1) ? 0 : Convert.ToInt32(rowsReader.GetValue(1));
                    var componentId = rowsReader.IsDBNull(2) ? 0 : Convert.ToInt32(rowsReader.GetValue(2));
                    var kind = NormalizeJobImageKind(rowsReader.GetValue(3)?.ToString());
                    if (imageId <= 0 || kind.Length == 0) continue;
                    // الأحدث أولًا بترتيب الاستعلام، فأول صورة للخانة هي المعتمدة للعرض.
                    result.TryAdd((detailId, componentId, kind), imageId);
                }
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
        catch { }
        return result;
    }

    private static string NormalizeJobImageKind(string? kind)
    {
        var text = (kind ?? "").Trim();
        // Main الوسيطة تعني صورة 3D؛ المعرض الإضافي لا يُطبع في الورقة.
        if (text.Equals("Main", StringComparison.OrdinalIgnoreCase)) return "Model3D";
        if (text.Equals("Final", StringComparison.OrdinalIgnoreCase)) return "Final";
        if (text.Contains("3D", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Model", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Render", StringComparison.OrdinalIgnoreCase)) return "Model3D";
        if (text.Contains("Manufactur", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Factory", StringComparison.OrdinalIgnoreCase)) return "Manufacturing";
        if (text.Contains("Draw", StringComparison.OrdinalIgnoreCase)
            || text.Contains("2D", StringComparison.OrdinalIgnoreCase)) return "Drawing";
        return "";
    }

    /// <summary>Piece photos live in a legacy table the model does not map; read them when it exists.</summary>
    private static async Task<Dictionary<int, List<(string Url, string Kind)>>> LoadComponentImagesAsync(
        db24804Context db, List<int> componentIds)
    {
        var result = new Dictionary<int, List<(string Url, string Kind)>>();
        var ids = componentIds.Where(id => id > 0).Distinct().ToList();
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
                cmd.CommandText = "SELECT ComponentId, ImagePath, ImageKind FROM ComponentImages WHERE ComponentId IN ("
                    + string.Join(",", ids) + ") ORDER BY ComponentImageId";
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

    // ---- index page geometry, shared by screen and PDF ----
    private const double IndexTopPt = 330;
    private const double IndexBottomPt = 640;
    private const double IndexProductHeadPt = 30;
    private const double IndexRowPt = 21;
    private const double IndexGapPt = 14;

    private static List<SheetPage> BuildIndexPages(
        SheetModel model,
        List<ProductRow> products,
        Dictionary<int, List<PieceRow2>> componentsByProduct,
        Dictionary<int, PieceFacts> pieceFacts,
        Dictionary<int, (decimal Quantity, DateTime? DeliveryDate, bool IsCustom)> lines)
    {
        var rows = new List<SheetIndexProduct>();
        foreach (var product in products)
        {
            var pieces = componentsByProduct.TryGetValue(product.ProductId, out var list) ? list : new List<PieceRow2>();
            var quantity = lines.TryGetValue(product.ProductId, out var line) && line.Quantity > 0
                ? line.Quantity : product.Qty ?? 0;
            var row = new SheetIndexProduct
            {
                Name = product.Name,
                CountText = ComponentsText(pieces.Count),
                Code = product.ProductId.ToString(),
                Qty = FormatQty(quantity)
            };
            foreach (var piece in pieces)
            {
                var facts = pieceFacts.TryGetValue(piece.ComponentId, out var f) ? f : new PieceFacts();
                row.Components.Add(new SheetIndexComponent
                {
                    Name = PieceLabel(piece),
                    Qty = FormatQty(piece.Quantity) + " قطعة",
                    Size = facts.Size
                });
            }
            rows.Add(row);
        }
        var pages = new List<SheetPage>();
        if (rows.Count == 0) return pages;

        var period = products.Where(p => p.Period is > 0).Select(p => p.Period!.Value).DefaultIfEmpty(0).Max();
        var cells = new List<SheetMetaCell>
        {
            new() { Label = "رقم الفاتورة", Value = model.InvoiceRef },
            new() { Label = "تاريخ الاعتماد", Value = model.ApprovalDate },
            new() { Label = "تاريخ التسليم", Value = model.DeliveryDate ?? "" },
            new() { Label = "العنوان", Value = model.Address },
            new() { Label = "الهاتف", Value = model.Phone },
            new() { Label = "مدة التصنيع", Value = period > 0 ? period + " يوم" : "" }
        };
        var footer = new List<SheetIndexName>
        {
            new() { Label = "مهندس التصميم", Value = model.DesignName },
            new() { Label = "مهندس التنفيذ", Value = model.ExecutionName, HasSignature = false },
            new() { Label = "موظف المبيعات", Value = model.SalesName }
        };

        var available = IndexBottomPt - IndexTopPt;
        var index = 0;
        var number = 0;
        while (index < rows.Count)
        {
            var page = new SheetPage
            {
                Kind = SheetPageKind.Index,
                Section = "فهرس أمر التشغيل",
                IndexHeading = model.CustomerName,
                IndexMeta = "أمر تشغيل · فهرس المنتجات والمكونات",
                IndexAddress = model.Address,
                IndexCells = cells,
                IndexNames = footer
            };
            var used = 0.0;
            while (index < rows.Count)
            {
                var row = rows[index];
                var height = IndexProductHeadPt + Math.Max(1, row.Components.Count) * IndexRowPt
                    + (page.IndexProducts.Count > 0 ? IndexGapPt : 0);
                if (page.IndexProducts.Count > 0 && used + height > available) break;
                number++;
                page.IndexProducts.Add(new SheetIndexProduct
                {
                    No = number, Name = row.Name, CountText = row.CountText,
                    Code = row.Code, Qty = row.Qty, Components = row.Components
                });
                used += height;
                index++;
            }
            pages.Add(page);
        }
        return pages;
    }

    private static string ComponentsText(int count) => count switch
    {
        0 => "بدون مكونات",
        1 => "مكون واحد",
        2 => "مكونان",
        _ => count + " مكونات"
    };

    private static string PieceLabel(PieceRow2 piece)
        => string.IsNullOrWhiteSpace(piece.Name) ? "قطعة" : piece.Name.Trim();

    private static List<SheetDetailBlock> DetailBlocks(
        List<SpecQuestionDto> questions,
        ProductRow product,
        decimal quantity,
        List<SpecAnswerDto> productAnswers,
        List<PieceRow2> pieces,
        Dictionary<int, List<SpecAnswerDto>> componentAnswers,
        Dictionary<int, PieceFacts> pieceFacts,
        Dictionary<int, string> linkedNames,
        List<AltRow> alternatives,
        Dictionary<int, List<SpecAnswerDto>> alternativeAnswers,
        Dictionary<int, List<(string? Reason, string? By, DateTime At)>> inquiriesByProduct,
        Dictionary<string, string> userNames,
        Dictionary<int, List<(string Url, string Kind)>> partImages,
        Dictionary<int, List<SpecVariableImageDto>> componentVarImages,
        Dictionary<int, List<SpecVariableImageDto>> productVarImages,
        Dictionary<int, List<(string Path, string Caption)>> altImagesById,
        Dictionary<(int DetailId, int ComponentId, string Kind), int> jobImages,
        int detailId)
    {
        var blocks = new List<SheetDetailBlock>();
        void Section(string title) => blocks.Add(new SheetDetailBlock { IsSection = true, Title = title });
        string QuestionLabel(int questionId)
        {
            var q = questions.FirstOrDefault(x => x.QuestionId == questionId);
            if (q == null) return "متغير";
            return string.IsNullOrWhiteSpace(q.QuestionNameAr)
                ? (string.IsNullOrWhiteSpace(q.ListNameAr) ? "متغير" : q.ListNameAr!)
                : q.QuestionNameAr;
        }

        // ---- وصف المنتج / ملاحظات التصنيع ----
        var descLines = new List<SheetDetailLine>();
        if (!IsNoneValue(product.Description) && !string.IsNullOrWhiteSpace(product.Description))
            descLines.Add(new SheetDetailLine { Label = "وصف المنتج", Value = product.Description.Trim() });
        descLines.Add(new SheetDetailLine
        {
            Label = "ملاحظات التصنيع",
            Value = IsNoneValue(product.Manufacturing) || string.IsNullOrWhiteSpace(product.Manufacturing)
                ? "لا توجد ملاحظات تصنيع" : product.Manufacturing.Trim()
        });
        Section("بيانات المنتج");
        blocks[^1].Lines = descLines;

        // ---- product-level variables, each with its own photo beside its name and value ----
        var specLines = new List<SheetDetailLine>();
        productVarImages.TryGetValue(product.ProductId, out var productShots);
        foreach (var item in SpecItems(questions, productAnswers))
        {
            if (IsNoneValue(item.Value) || IsSizeLabel(item.Label)) continue;
            var line = PendingLine(item.Label, item.Value);
            var shot = productShots?.FirstOrDefault(x => x.QuestionId == item.QuestionId);
            if (shot != null) { line.ImageUrl = shot.Path; line.ImageCaption = item.Label + ": " + line.Value; }
            specLines.Add(line);
        }
        if (specLines.Count > 0)
        {
            Section("المواصفات والمتغيرات");
            blocks[^1].Lines = specLines;
        }

        // ---- القطع: a full card per piece ----
        if (pieces.Count > 0)
        {
            Section("القطع");
            blocks[^1].Note = pieces.Count == 2 ? "قطعتان" : pieces.Count + " قطع";
            for (var i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                var answers = componentAnswers.TryGetValue(piece.ComponentId, out var ca) ? ca : new List<SpecAnswerDto>();
                var items = SpecItems(questions, answers).Where(x => !IsNoneValue(x.Value)).ToList();
                var facts = pieceFacts.TryGetValue(piece.ComponentId, out var f) ? f : new PieceFacts();

                var card = new SheetDetailBlock
                {
                    IsSection = false,
                    No = i + 1,
                    Title = PieceLabel(piece),
                    Size = facts.Size,
                    Exclusions = facts.Exclusions,
                    PendingValues = facts.PendingValues,
                    Note = piece.Quantity > 0 ? FormatQty(piece.Quantity) + " قطعة" : null
                };

                componentVarImages.TryGetValue(piece.ComponentId, out var varShots);
                var lines = new List<SheetDetailLine>();
                if (piece.LinkedProductId is int linkedId && linkedNames.TryGetValue(linkedId, out var linkedName)
                    && !string.IsNullOrWhiteSpace(linkedName))
                    lines.Add(new SheetDetailLine { Label = "المنتج المرتبط", Value = linkedName.Trim() });

                foreach (var item in items.Where(x => !IsSizeLabel(x.Label) && !IsPendingValue(x.Value) && !IsExclusion(x.Value)))
                {
                    var line = new SheetDetailLine { Label = item.Label, Value = item.Value.Trim() };
                    var shot = varShots?.FirstOrDefault(x => x.QuestionId == item.QuestionId);
                    if (shot != null) { line.ImageUrl = shot.Path; line.ImageCaption = item.Label + ": " + item.Value.Trim(); }
                    lines.Add(line);
                }
                // a variant photo whose question printed nothing still prints with its question name
                if (varShots is { Count: > 0 })
                {
                    var printed = items.Select(x => x.QuestionId).ToHashSet();
                    foreach (var shot in varShots.Where(x => !printed.Contains(x.QuestionId)))
                    {
                        var label = QuestionLabel(shot.QuestionId);
                        lines.Add(new SheetDetailLine { Label = label, Value = "", ImageUrl = shot.Path, ImageCaption = label });
                    }
                }
                if (!string.IsNullOrWhiteSpace(piece.SpecNote) && !IsNoneValue(piece.SpecNote))
                    lines.Add(new SheetDetailLine { Label = "ملاحظة", Value = piece.SpecNote.Trim() });
                card.Lines = lines;

                // الصورة النهائية للقطعة: صورة هذا الأمر إن اعتُمدت أو رُفعت،
                // وإلا صورة الكتالوج النهائية كما كانت.
                if (detailId > 0 && jobImages.TryGetValue((detailId, piece.ComponentId, "Final"), out var finalJobImageId))
                    card.PiecePhotoUrl = "/api/job-order-images/" + finalJobImageId;
                else if (partImages.TryGetValue(piece.ComponentId, out var photoShots))
                    card.PiecePhotoUrl = photoShots
                        .Where(x => string.Equals(x.Kind, "Final", StringComparison.OrdinalIgnoreCase))
                        .Select(x => x.Url)
                        .FirstOrDefault();
                blocks.Add(card);
            }
        }

        // ---- بدائل المصنع ----
        if (alternatives.Count > 0)
        {
            Section("بدائل المصنع");
            var number = 0;
            foreach (var alternative in alternatives)
            {
                number++;
                var altName = string.IsNullOrWhiteSpace(alternative.Name) ? "بديل" : alternative.Name.Trim();
                var card = new SheetDetailBlock
                {
                    IsSection = false,
                    Title = "بديل " + number + " — " + altName,
                    Note = StatusText(alternative.Status)
                };
                var lines = new List<SheetDetailLine>();
                if (!string.IsNullOrWhiteSpace(alternative.Summary) && !IsNoneValue(alternative.Summary))
                    lines.Add(new SheetDetailLine { Label = "المواصفات", Value = alternative.Summary.Trim() });
                if (!string.IsNullOrWhiteSpace(alternative.Manufacturing) && !IsNoneValue(alternative.Manufacturing))
                    lines.Add(new SheetDetailLine { Label = "التصنيع", Value = alternative.Manufacturing.Trim() });
                if (alternative.Period is int altPeriod && altPeriod > 0)
                    lines.Add(new SheetDetailLine { Label = "المدة", Value = altPeriod + " يوم" });
                if (alternativeAnswers.TryGetValue(alternative.AlternativeId, out var altAnswers))
                    foreach (var item in SpecItems(questions, altAnswers).Where(x => !IsNoneValue(x.Value)))
                        lines.Add(PendingLine(item.Label, item.Value));
                card.Lines = lines;
                if (altImagesById.TryGetValue(alternative.AlternativeId, out var altShots) && altShots.Count > 0)
                {
                    card.ImageUrl = altShots[0].Path;
                    card.ImageCaption = string.IsNullOrWhiteSpace(altShots[0].Caption) ? "صورة البديل" : altShots[0].Caption.Trim();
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
                var parsed = ParseInquiry(inquiry.Reason);
                if (string.IsNullOrWhiteSpace(parsed.Text)) continue;
                var by = !string.IsNullOrWhiteSpace(inquiry.By)
                    ? (userNames.TryGetValue(inquiry.By!, out var full) ? full : inquiry.By!)
                    : "";
                var who = string.Join(" — ", new[] { by, inquiry.At.ToString("yyyy/MM/dd HH:mm") }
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
        if (block.IsSection) return 30 + block.Lines.Count * 30.0;
        var height = 58.0 + block.Lines.Count * 34.0;   // head + size line + variable rows with photos
        if (!string.IsNullOrWhiteSpace(block.PiecePhotoUrl)) height = Math.Max(height, 150);
        if (!string.IsNullOrWhiteSpace(block.Exclusions)) height += 20;
        if (!string.IsNullOrWhiteSpace(block.PendingValues)) height += 24;
        return height + 12;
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
                    used = 30;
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

    private static readonly string[] NoneValues = { "بدون", "لا يوجد", "لايوجد", "لاتوجد", "لا توجد", "-", "—" };

    private static bool IsNoneValue(string? value)
    {
        var compact = new string((value ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        return compact.Length == 0
            || NoneValues.Any(n => string.Equals(new string(n.Where(c => !char.IsWhiteSpace(c)).ToArray()), compact, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsPendingValue(string? value) => SpecVariableRules.IsPending(value);

    private static SheetDetailLine PendingLine(string label, string value)
    {
        var pending = IsPendingValue(value);
        return new SheetDetailLine
        {
            Label = label,
            Value = pending ? SpecVariableRules.PendingText + " — ليست قيمة نهائية" : value.Trim(),
            IsPending = pending
        };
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

    private static string ComposeAddress(string address, string area, string city)
    {
        var parts = new List<string>();
        foreach (var part in new[] { address, area, city })
        {
            var text = (part ?? "").Trim();
            if (text.Length == 0) continue;
            if (parts.Any(p => p.Contains(text, StringComparison.OrdinalIgnoreCase))) continue;
            parts.Add(text);
        }
        return string.Join(" - ", parts);
    }

    /// <summary>One row of the "المقاسات والخامات" table: a piece with its size and materials.</summary>
    public sealed record PieceRow(string Piece, string Size, string Materials);

    private static string WithPendingWarning(string materials, string pendingValues)
    {
        if (string.IsNullOrWhiteSpace(pendingValues)) return materials;
        var warning = "تنبيه: بانتظار تحديد قيمة: " + pendingValues + " — ليست قيمة نهائية";
        return string.IsNullOrWhiteSpace(materials) ? warning : materials + " · " + warning;
    }

    /// <summary>Piece-level rows for the read-only table on the order page. Same data the sheet prints, kept structured.</summary>
    public static async Task<List<PieceRow>> BuildPiecesAsync(db24804Context db, ISpecService specs, IReadOnlyList<int> productIds)
    {
        var rows = new List<PieceRow>();
        var ids = productIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return rows;

        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.ProductId))
            .Select(p => new { p.ProductId, p.ProductName })
            .ToListAsync();
        var components = await db.ProductComponents.AsNoTracking()
            .Where(c => ids.Contains(c.ProductId))
            .OrderBy(c => c.ComponentId)
            .Select(c => new { c.ComponentId, c.ProductId, c.ComponentName, c.SpecNote })
            .ToListAsync();

        var componentIds = components.Where(c => c.ComponentId > 0).Select(c => c.ComponentId).Distinct().ToList();
        var componentAnswersTask = componentIds.Count == 0
            ? Task.FromResult(new Dictionary<int, List<SpecAnswerDto>>())
            : specs.GetAnswersForOwnersAsync(SpecOwners.Component, componentIds);
        var productAnswersTask = specs.GetAnswersForOwnersAsync(SpecOwners.Product, ids);
        var questionsTask = QuestionsAsync(specs);
        await Task.WhenAll(componentAnswersTask, productAnswersTask, questionsTask);
        var componentAnswers = componentAnswersTask.Result;
        var productAnswers = productAnswersTask.Result;
        var questions = questionsTask.Result;

        foreach (var product in products)
        {
            var pieces = components.Where(c => c.ProductId == product.ProductId).ToList();
            if (pieces.Count == 0)
            {
                var own = Facts(questions, productAnswers.TryGetValue(product.ProductId, out var pa) ? pa : new List<SpecAnswerDto>());
                rows.Add(new PieceRow(product.ProductName ?? "المنتج", own.Size, WithPendingWarning(own.Variables, own.PendingValues)));
                continue;
            }
            foreach (var piece in pieces)
            {
                var facts = Facts(questions, componentAnswers.TryGetValue(piece.ComponentId, out var ca) ? ca : new List<SpecAnswerDto>());
                var materials = !string.IsNullOrWhiteSpace(facts.Variables)
                    ? facts.Variables
                    : (piece.SpecNote ?? "").Trim();
                rows.Add(new PieceRow(
                    string.IsNullOrWhiteSpace(piece.ComponentName) ? "قطعة" : piece.ComponentName,
                    facts.Size, WithPendingWarning(materials, facts.PendingValues)));
            }
        }
        return rows;
    }
}
