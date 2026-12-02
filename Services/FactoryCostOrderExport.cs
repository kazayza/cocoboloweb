using ClosedXML.Excel;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class FactoryCostOrderExport
{
    private readonly IDbContextFactory<db24804Context> _db;
    private readonly IWebHostEnvironment _env;

    public FactoryCostOrderExport(IDbContextFactory<db24804Context> db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    public async Task<byte[]> BuildAsync(int partyId, string customerName, string? phone, IReadOnlyCollection<int> productIds)
    {
        await using var db = await _db.CreateDbContextAsync();
        var ids = productIds.Where(id => id > 0).Distinct().ToList();
        var products = ids.Count == 0
            ? new List<Product>()
            : await db.Products.AsNoTracking().Where(p => ids.Contains(p.ProductId)).OrderBy(p => p.ProductName).ToListAsync();
        var histories = ids.Count == 0
            ? new List<PriceHistory>()
            : await db.PriceHistories.AsNoTracking()
                .Where(x => ids.Contains(x.ProductId) && x.PriceType == FactoryCostSheetStore.PriceType)
                .ToListAsync();
        var sheets = histories.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => FactoryCostSheetStore.Read(g));
        var partRows = ids.Count == 0
            ? new List<PriceHistory>()
            : await db.PriceHistories.AsNoTracking()
                .Where(x => ids.Contains(x.ProductId) && x.PriceType == FactoryCostSheetStore.PartType)
                .ToListAsync();
        var parts = partRows.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => FactoryCostSheetStore.ReadParts(g));
        var components = ids.Count == 0
            ? new List<ProductComponent>()
            : await db.ProductComponents.AsNoTracking().Where(c => ids.Contains(c.ProductId)).ToListAsync();
        var quantities = await QuantitiesAsync(db, partyId, ids);

        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("تكاليف الأوردر");
        sheet.RightToLeft = true;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 11;
        sheet.Column(1).Width = 16;
        sheet.Column(2).Width = 34;
        sheet.Column(3).Width = 28;
        sheet.Column(4).Width = 24;
        sheet.Column(5).Width = 16;

        var row = 1;
        sheet.Cell(row, 1).Value = "تكاليف أوردر العميل";
        var title = sheet.Range(row, 1, row, 5).Merge();
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 16;
        title.Style.Font.FontColor = XLColor.FromHtml("#0A1628");
        row++;
        sheet.Cell(row, 1).Value = "العميل";
        sheet.Cell(row, 2).Value = string.IsNullOrWhiteSpace(customerName) ? "بدون عميل" : customerName;
        sheet.Cell(row, 4).Value = "التاريخ";
        sheet.Cell(row, 5).Value = DateTime.Now.ToString("yyyy-MM-dd");
        row++;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            sheet.Cell(row, 1).Value = "الهاتف";
            sheet.Cell(row, 2).Value = phone;
            row++;
        }
        sheet.Cell(row, 1).Value = "الملف تكلفة فقط. صورة واحدة لكل منتج. من غير سعر البيع.";
        var note = sheet.Range(row, 1, row, 5).Merge();
        note.Style.Font.FontColor = XLColor.FromHtml("#64748B");
        row += 2;

        decimal orderTotal = 0;
        foreach (var product in products)
        {
            quantities.TryGetValue(product.ProductId, out var orderLine);
            var tier = TierOf(product, orderLine.Tier);
            var detail = sheets.TryGetValue(product.ProductId, out var all) && all.TryGetValue(tier, out var found)
                ? found
                : new FactoryCostTierSheet { Tier = tier };
            var hasSheet = detail.LoadedWithData || detail.HasAmounts;
            var componentLines = ComponentLines(product.ProductId, tier, components, parts);
            var hasParts = componentLines.Count > 0;
            var unit = hasParts
                ? FactoryCostMath.Round(componentLines.Sum(x => x.Line))
                : hasSheet ? FactoryCostMath.Total(detail) : SavedCost(product, tier);
            var qty = orderLine.Quantity > 0 ? orderLine.Quantity : 1;
            var lineTotal = FactoryCostMath.Round(unit * qty);
            orderTotal += lineTotal;

            var productTitle = sheet.Range(row, 1, row, 5).Merge();
            sheet.Cell(row, 1).Value = product.ProductName;
            productTitle.Style.Font.Bold = true;
            productTitle.Style.Font.FontColor = XLColor.White;
            productTitle.Style.Fill.BackgroundColor = XLColor.FromHtml("#0A1628");
            row++;

            var imageRow = row;
            sheet.Row(imageRow).Height = 58;
            var image = await LoadImageAsync(db, product.ProductId);
            if (image != null)
            {
                try
                {
                    using var stream = new MemoryStream(image);
                    sheet.AddPicture(stream).MoveTo(sheet.Cell(imageRow, 1)).WithSize(68, 68);
                }
                catch
                {
                    sheet.Cell(imageRow, 1).Value = "بدون صورة";
                }
            }
            else
            {
                sheet.Cell(imageRow, 1).Value = "بدون صورة";
            }
            sheet.Cell(imageRow, 2).Value = "الباقة";
            sheet.Cell(imageRow, 3).Value = TierLabel(tier);
            sheet.Cell(imageRow, 4).Value = "كمية الأوردر";
            sheet.Cell(imageRow, 5).Value = qty;
            sheet.Cell(imageRow, 5).Style.NumberFormat.Format = "#,##0.##";
            row++;
            if (hasParts)
            {
                Header(sheet, row, "المكون", "الكمية", "تكلفة الوحدة", "إجمالي المكون");
                row++;
                foreach (var line in componentLines)
                {
                    sheet.Cell(row, 2).Value = line.Name;
                    sheet.Cell(row, 3).Value = line.Quantity;
                    Money(sheet.Cell(row, 4), line.Unit);
                    Money(sheet.Cell(row, 5), line.Line);
                    row++;
                }
            }
            else if (!hasSheet)
            {
                sheet.Cell(row, 2).Value = "لا يوجد تفصيل محفوظ. الرقم من خانة التكلفة.";
                var missing = sheet.Range(row, 2, row, 5).Merge();
                missing.Style.Font.FontColor = XLColor.FromHtml("#9A3412");
                row++;
            }

            if (!hasParts)
            {
                Header(sheet, row, "اسم البند", "بيان", "ملاحظات", "المبلغ");
                row++;
                var lines = detail.Lines.Where(x => !string.IsNullOrWhiteSpace(x.Name) || !string.IsNullOrWhiteSpace(x.Statement) || !string.IsNullOrWhiteSpace(x.Notes) || x.Amount != 0).ToList();
                if (lines.Count == 0)
                {
                    sheet.Cell(row, 2).Value = "لا توجد بنود مباشرة";
                    row++;
                }
                foreach (var line in lines)
                {
                    sheet.Cell(row, 2).Value = line.Name;
                    sheet.Cell(row, 3).Value = line.Statement;
                    sheet.Cell(row, 4).Value = line.Notes;
                    Money(sheet.Cell(row, 5), line.Amount);
                    row++;
                }
                MoneyRow(sheet, row++, "1. تكاليف مباشرة", FactoryCostMath.Direct(detail));
                MoneyRow(sheet, row++, "2. تغليف", detail.Packaging);
                MoneyRow(sheet, row++, "3. نقل داخلي", detail.InternalTransport);
                MoneyRow(sheet, row++, "4. تكاليف صناعية غير مباشرة 15%", FactoryCostMath.Indirect(detail));
                MoneyRow(sheet, row++, "5. أرباح المصنع 5%", FactoryCostMath.Profit(detail));
                MoneyRow(sheet, row++, "6. انحراف معياري 2%", FactoryCostMath.Deviation(detail));
                MoneyRow(sheet, row++, "7. نقل وتسليم", detail.Delivery);
            }
            MoneyRow(sheet, row++, "تكلفة الوحدة", unit);
            MoneyRow(sheet, row++, "إجمالي المنتج", lineTotal);
            var productTotal = sheet.Range(row - 1, 2, row - 1, 5);
            productTotal.Style.Font.Bold = true;
            productTotal.Style.Fill.BackgroundColor = XLColor.FromHtml("#FBF6E8");
            row += 2;
        }

        sheet.Cell(row, 2).Value = "إجمالي تكلفة الأوردر";
        Money(sheet.Cell(row, 5), orderTotal);
        var order = sheet.Range(row, 2, row, 5);
        order.Style.Font.Bold = true;
        order.Style.Font.FontSize = 13;
        order.Style.Font.FontColor = XLColor.White;
        order.Style.Fill.BackgroundColor = XLColor.FromHtml("#0A1628");
        sheet.Cell(row, 5).Style.Font.FontColor = XLColor.FromHtml("#F6E7B4");

        using var output = new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    private static void Header(IXLWorksheet sheet, int row, string name, string statement, string notes, string amount)
    {
        sheet.Cell(row, 2).Value = name;
        sheet.Cell(row, 3).Value = statement;
        sheet.Cell(row, 4).Value = notes;
        sheet.Cell(row, 5).Value = amount;
        var head = sheet.Range(row, 2, row, 5);
        head.Style.Font.Bold = true;
        head.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
    }

    private static void MoneyRow(IXLWorksheet sheet, int row, string label, decimal amount)
    {
        sheet.Cell(row, 2).Value = label;
        sheet.Range(row, 2, row, 4).Merge();
        Money(sheet.Cell(row, 5), amount);
    }

    private static void Money(IXLCell cell, decimal amount)
    {
        cell.Value = amount;
        cell.Style.NumberFormat.Format = "#,##0.00";
    }

    private static List<(string Name, int Quantity, decimal Unit, decimal Line)> ComponentLines(
        int productId, string tier, List<ProductComponent> components, Dictionary<int, Dictionary<int, Dictionary<string, FactoryCostTierSheet>>> parts)
    {
        var lines = new List<(string Name, int Quantity, decimal Unit, decimal Line)>();
        if (!parts.TryGetValue(productId, out var map)) return lines;
        foreach (var component in components.Where(c => c.ProductId == productId))
        {
            if (!map.TryGetValue(component.ComponentId, out var tiers) || !tiers.TryGetValue(tier, out var sheet)) continue;
            if (!sheet.HasAmounts && !sheet.LoadedWithData) continue;
            var quantity = component.Quantity > 0 ? component.Quantity : 1;
            var unit = FactoryCostMath.Total(sheet);
            lines.Add((string.IsNullOrWhiteSpace(component.ComponentName) ? "مكون" : component.ComponentName, quantity, unit, FactoryCostMath.Round(unit * quantity)));
        }
        return lines;
    }

    private static string TierOf(Product product, string? orderTier)
    {
        var tier = string.IsNullOrWhiteSpace(orderTier) ? product.PricingType : orderTier;
        return tier is FactoryCostMath.Premium or FactoryCostMath.Elite or FactoryCostMath.CClass
            ? tier
            : FactoryCostMath.CClass;
    }

    private static string TierLabel(string tier) => tier switch
    {
        FactoryCostMath.Premium => "بريميوم",
        FactoryCostMath.Elite => "إيليت",
        _ => "ستاندرد"
    };

    private static decimal SavedCost(Product product, string tier) => tier switch
    {
        FactoryCostMath.Premium => product.PurchasePrice ?? 0,
        FactoryCostMath.Elite => product.PurchasePriceElite ?? 0,
        _ => product.PurchasePriceCClass ?? 0
    };

    private static async Task<Dictionary<int, (decimal Quantity, string? Tier)>> QuantitiesAsync(db24804Context db, int partyId, List<int> ids)
    {
        var map = ids.ToDictionary(id => id, _ => (Quantity: 1m, Tier: (string?)null));
        if (partyId <= 0 || ids.Count == 0)
            return map;
        var quotes = await (
            from detail in db.QuotationDetails.AsNoTracking()
            join quote in db.Quotations.AsNoTracking() on detail.QuotationId equals quote.QuotationId
            where ids.Contains(detail.ProductId) && quote.PartyId == partyId
            orderby detail.QuotationDetailId descending
            select new { detail.ProductId, detail.Quantity, detail.PricingTier }
        ).ToListAsync();
        foreach (var row in quotes)
        {
            if (map.TryGetValue(row.ProductId, out var current) && current.Tier == null)
                map[row.ProductId] = (row.Quantity > 0 ? row.Quantity : 1, row.PricingTier);
        }
        var missing = map.Where(x => x.Value.Tier == null).Select(x => x.Key).ToList();
        if (missing.Count == 0)
            return map;
        var invoices = await (
            from detail in db.TransactionDetails.AsNoTracking()
            join invoice in db.Transactions.AsNoTracking() on detail.TransactionId equals invoice.TransactionId
            where missing.Contains(detail.ProductId) && invoice.PartyId == partyId && invoice.TransactionType == TransactionTypes.Sale
            orderby detail.DetailId descending
            select new { detail.ProductId, detail.Quantity, detail.PricingTier }
        ).ToListAsync();
        foreach (var row in invoices)
        {
            if (map.TryGetValue(row.ProductId, out var current) && current.Tier == null)
                map[row.ProductId] = (row.Quantity > 0 ? row.Quantity : 1, row.PricingTier);
        }
        return map;
    }

    private async Task<byte[]?> LoadImageAsync(db24804Context db, int productId)
    {
        var image = await db.ProductImages.AsNoTracking()
            .Where(i => i.ProductId == productId)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.ProductImagesId)
            .FirstOrDefaultAsync();
        if (image == null)
            return null;
        var fromFile = TryRead(image.ImagePath);
        var bytes = fromFile ?? (image.ImageProduct is { Length: > 0 } ? image.ImageProduct : null);
        return bytes != null && IsSupported(bytes) && bytes.Length <= 4_000_000 ? bytes : null;
    }

    private byte[]? TryRead(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains("://", StringComparison.Ordinal))
            return null;
        var full = Path.Combine(_env.WebRootPath ?? "", path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    private static bool IsSupported(byte[] bytes)
    {
        if (bytes.Length < 4) return false;
        if (bytes[0] == 0xFF && bytes[1] == 0xD8) return true;
        if (bytes[0] == 0x89 && bytes[1] == 0x50) return true;
        if (bytes[0] == 0x47 && bytes[1] == 0x49) return true;
        if (bytes[0] == 0x42 && bytes[1] == 0x4D) return true;
        return false;
    }
}
