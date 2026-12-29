using System.Globalization;

namespace Cocobolo.JobOrderSheet;

// ---------------------------------------------------------------------------
// Data the print template needs. The template reads ONLY this model.
// The parent page builds it (see INTEGRATION.md). Nothing here touches the DB.
// ---------------------------------------------------------------------------

public enum SheetPageKind { Spec, Images, Details, Drawing, Approval, Index }
public enum SheetColor { Normal, Red }
public enum SheetVAlign { Top, Middle }
public enum SheetImageKind { Photo, Hero, Drawing, Render, Plan }

/// <summary>Absolute box in points, measured from the page top-left (540 x 780 pt page).</summary>
public record SheetRect(double X, double Y, double W, double H)
{
    public string Style =>
        string.Create(CultureInfo.InvariantCulture, $"left:{X:0.##}pt;top:{Y:0.##}pt;width:{W:0.##}pt;height:{H:0.##}pt;");
}

/// <summary>One line in the sizes / materials / notes cell. Today built from free text; later from structured rows.</summary>
public class SheetLine
{
    public string Text { get; set; } = "";
    /// <summary>0 = "➢" bullet, 1 = "•" bullet, null = no bullet (notes are centred, no bullet).</summary>
    public int? BulletLevel { get; set; }
    public SheetColor Color { get; set; } = SheetColor.Normal;
    public bool Highlight { get; set; }            // yellow marker behind the text
    public double FontPt { get; set; } = 18;
    public double SpaceBeforePt { get; set; }      // blank space above the line (blank paragraphs in the PDF)
    public string? ImageUrl { get; set; }          // optional photo shown under the text
    public double ImageWidthPt { get; set; } = 108;
    public double? ImageHeightPt { get; set; }     // null = natural ratio; set = crop to fill (object-fit: cover)
    public double ImageSpaceBeforePt { get; set; } = 6;   // may be negative
    public double ImageShiftXPt { get; set; }      // from the cell centre, + = right
}

/// <summary>One row on a details page: either a section heading (Span) or a label/value pair.</summary>
public class SheetDetailLine
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public string? ImageUrl { get; set; }        // a variant photo that belongs to this very answer
    public string? ImageCaption { get; set; }
    public bool IsPending { get; set; }          // «بانتظار تحديد القيمة» — warning, not a real value
}

public class SheetKindGroup
{
    public string Label { get; set; } = "";
    public List<string> Images { get; set; } = new();
}

/// <summary>One block of the details page: a gold-ruled section title, or a card (a piece, an alternative).</summary>
public class SheetDetailBlock
{
    public string Title { get; set; } = "";
    public bool IsSection { get; set; } = true;
    public string? Note { get; set; }
    public List<SheetDetailLine> Lines { get; set; } = new();
    public List<SheetKindGroup> Groups { get; set; } = new();
    public string? ImageUrl { get; set; }
    public string? ImageCaption { get; set; }
    public string? PiecePhotoUrl { get; set; }        // the piece's own final photo, beside its text
    public int No { get; set; }                       // piece number inside its product
    public string Size { get; set; } = "";            // full file size printed under the piece name
    public string Exclusions { get; set; } = "";
    public string PendingValues { get; set; } = "";   // variable names awaiting a value
}

public class SheetDetailRow
{
    public string? Section { get; set; }
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public bool Span { get; set; }
    /// <summary>A row of images grouped by kind (رسم 2D / تصميم تصنيع / صورة نهائية) shown after the piece text.</summary>
    public string? KindLabel { get; set; }
    public List<string> KindImages { get; set; } = new();
    /// <summary>A single small image shown on the row itself, e.g. a variant's image on its answer line.</summary>
    public string? ImageUrl { get; set; }
    public string? ImageCaption { get; set; }
}

public class SheetImageSlot
{
    public string Url { get; set; } = "";
    /// <summary>When null the slot is laid out by SheetLayout.DefaultSlot(index).</summary>
    public SheetRect? Rect { get; set; }
}

/// <summary>One cell in the header meta strip: الكود / الكمية / الفاتورة / تاريخ التسليم.</summary>
public class SheetMetaCell
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>One card under المقاسات or الخامات: the piece name plus either a big value or material chips.</summary>
public class SheetPieceCard
{
    public string Name { get; set; } = "";
    public string Qty { get; set; } = "";
    public string Value { get; set; } = "";
    public List<string> Chips { get; set; } = new();
}

/// <summary>One component row on the index page: the piece, its count, and its main size when the sheet knows one.</summary>
public class SheetIndexComponent
{
    public string Name { get; set; } = "";
    public string Qty { get; set; } = "";
    public string Size { get; set; } = "";
}

/// <summary>One product on the index page: its number on the sheet, its name, and its components in order.</summary>
public class SheetIndexProduct
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string CountText { get; set; } = "";
    public string Code { get; set; } = "";
    public string Qty { get; set; } = "";
    public string PageRange { get; set; } = "";   // الصفحات 2 - 5
    public List<SheetIndexComponent> Components { get; set; } = new();
}

/// <summary>One component row under the product photo: name, count, full file size, variables as text.</summary>
public class SheetComponentRow
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string Qty { get; set; } = "";
    public string Size { get; set; } = "";        // full size from the client file, e.g. 200 × 160 × 100 × 45 سم
    public string Variables { get; set; } = "";   // لون الخشب: بني غامق · القماش: كتان
    public string Exclusions { get; set; } = "";  // بدون رخام · بدون زجاج
    public string PendingValues { get; set; } = ""; // variable names awaiting a value
}

/// <summary>One piece section on a رسم 2D / تصميم مصنع page, with its title block.</summary>
public class SheetDrawingSection
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string Qty { get; set; } = "";
    public string Size { get; set; } = "";        // file size; empty = no size on the client file
    public string Variables { get; set; } = "";
    public string PendingValues { get; set; } = ""; // variable names awaiting a value
    public string? ImageUrl { get; set; }         // null = no drawing attached for this piece
}

/// <summary>One of the three names printed at the foot of the index page.</summary>
public class SheetIndexName
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    /// <summary>False = name is listed only, with no signature line (execution engineer, owner 2026-12-11).</summary>
    public bool HasSignature { get; set; } = true;
}

public class SheetPage
{
    public SheetPageKind Kind { get; set; }
    public int Number { get; set; }        // 1-based page number inside the whole sheet
    public int Total { get; set; }
    public string Section { get; set; } = "";   // فهرس أمر التشغيل / المنتج ومكوناته / تفاصيل القطع والمتغيرات / رسم 2D / تصميم مصنع / الاعتماد
    public int ProductNo { get; set; }
    public List<SheetComponentRow> Components { get; set; } = new();      // spec page, under the photo
    public List<SheetDrawingSection> DrawingSections { get; set; } = new();
    public List<SheetMetaCell> IndexCells { get; set; } = new();          // index page data boxes
    public List<string> SheetPagesList { get; set; } = new();             // صفحات الورقة, on the index
    public string Description { get; set; } = "";
    public string ManufacturingNotes { get; set; } = "";

    // Spec page
    public string TypeLabel { get; set; } = "";            // value after "النوع:"
    public string QuantityText { get; set; } = "";         // value after "الكمية:"
    public string? HeroUrl { get; set; }
    public SheetRect? HeroRect { get; set; }                // null = contained in the default photo box
    public double TableTopPt { get; set; } = 368.9;
    public double HeaderHeightPt { get; set; } = 46.7;
    public SheetVAlign SizesAlign { get; set; } = SheetVAlign.Middle;
    public SheetVAlign MaterialsAlign { get; set; } = SheetVAlign.Top;
    public SheetVAlign NotesAlign { get; set; } = SheetVAlign.Top;
    public List<SheetLine> Sizes { get; set; } = new();
    public List<SheetLine> Materials { get; set; } = new();
    public List<SheetLine> Notes { get; set; } = new();

    // Approved header band and two-column body (spec page)
    public string TopLine { get; set; } = "";          // أمر تشغيل · customer · city
    public string ProductTitle { get; set; } = "";
    public string SubLine { get; set; } = "";
    public List<SheetMetaCell> MetaCells { get; set; } = new();
    public List<SheetPieceCard> SizeCards { get; set; } = new();
    public List<SheetPieceCard> MaterialCards { get; set; } = new();
    public List<string> NoteLines { get; set; } = new();

    // Details page (full spec table, per product)
    public string DetailsTitle { get; set; } = "";
    public string DetailsSubtitle { get; set; } = "";
    public List<SheetDetailRow> Rows { get; set; } = new();
    public List<SheetDetailBlock> Blocks { get; set; } = new();
    public string? DrawingUrl { get; set; }             // one drawing or factory design, full page
    public string DrawingTitle { get; set; } = "";      // the piece it belongs to
    public string DrawingKind { get; set; } = "";       // رسم 2D / تصميم مصنع
    public bool Continuation { get; set; }              // details page 2+: compact header instead of the band
    public string CompactMeta { get; set; } = "";       // invoice and page number for that compact header

    // Drawing / render / plan page
    public List<SheetImageSlot> Slots { get; set; } = new();
    public bool Framed { get; set; } = true;
    public double LogoTopPt { get; set; } = 11;

    // Index page (the first sheet): the customer as the heading, the job-order line, the address,
    // every product with its own components, and the three names at the foot.
    public string IndexHeading { get; set; } = "";
    public string IndexMeta { get; set; } = "";
    public string IndexAddress { get; set; } = "";

    /// <summary>The running header on every page after the index: the address and the delivery date.</summary>
    public string HeaderNote { get; set; } = "";
    public List<SheetIndexProduct> IndexProducts { get; set; } = new();
    public List<SheetIndexName> IndexNames { get; set; } = new();
}

public class SheetAssets
{
    public string LogoUrl { get; set; } = "/img/sheet/logo.png";             // transparent gold logo
    public string ApprovalBackgroundUrl { get; set; } = "/img/sheet/approval-bg.png"; // corner bars + footer (contact details)
}

public class SheetModel
{
    public string CustomerName { get; set; } = "";
    public string? DeliveryAddress { get; set; }   // null/empty -> dotted blank, as in the PDF
    public string? DeliveryDate { get; set; }      // null/empty -> dotted blank
    public string ReceiveAddress { get; set; } = "";   // approval page
    public string InvoiceRef { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";          // full client address, header/footer of every page
    public string ApprovalDate { get; set; } = "";
    public string DesignName { get; set; } = "";
    public string ExecutionName { get; set; } = "";
    public string SalesName { get; set; } = "";
    public string ClientNameLatin { get; set; } = "";  // printed under "Client Name"
    public string? EngineerName { get; set; }          // printed under "Eng. Name"; blank when null
    public SheetAssets Assets { get; set; } = new();
    public List<SheetPage> Pages { get; set; } = new();
}

public static class SheetLayout
{
    public static readonly SheetRect DefaultHeroBox = new(14.4, 182, 511.2, 300);

    /// <summary>Default boxes for images pages: [0] drawing / plan, [1] render below it.</summary>
    public static SheetRect DefaultSlot(int index, int count) => count <= 1
        ? new SheetRect(20, 150, 500, 530)
        : index == 0 ? new SheetRect(18, 102, 504, 372) : new SheetRect(50, 486, 440, 270);
}

/// <summary>THE one place that decides where an image comes from. Add Drawing / Render / Plan here later.</summary>
public static class SheetImages
{
    /// <param name="ownerId">ProductImagesId for Photo/Hero today. For Drawing/Render/Plan later: product / component / invoice id.</param>
    public static string? ImageFor(SheetImageKind kind, int ownerId) => kind switch
    {
        SheetImageKind.Photo or SheetImageKind.Hero => $"/api/product-image-by-id/{ownerId}",
        _ => null   // not stored yet: Drawing, Render, Plan
    };
}

public static class SheetLines
{
    /// <summary>Turns a free text field (one line per row) into line objects.</summary>
    public static List<SheetLine> FromFreeText(string? text, SheetColor color = SheetColor.Normal, int? bullet = null, double fontPt = 18) =>
        (text ?? "").Replace("\r", "").Split('\n')
            .Select(t => t.Trim()).Where(t => t.Length > 0)
            .Select(t => new SheetLine { Text = t, Color = color, BulletLevel = bullet, FontPt = fontPt })
            .ToList();

    /// <summary>"➢ name" followed by "• label : value" rows, e.g. كنبة كبيرة / عرض : 220.</summary>
    public static List<SheetLine> Dimensions(string? title, params (string Label, string Value)[] rows)
    {
        var list = new List<SheetLine>();
        if (!string.IsNullOrWhiteSpace(title)) list.Add(new SheetLine { Text = title!, BulletLevel = 0 });
        foreach (var (l, v) in rows)
            list.Add(new SheetLine { Text = $"{l} : {v}", BulletLevel = string.IsNullOrWhiteSpace(title) ? 0 : 1 });
        return list;
    }
}
