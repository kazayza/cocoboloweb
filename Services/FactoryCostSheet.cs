using COCOBOLOERPNEW.Models;

namespace COCOBOLOERPNEW.Services;

public sealed class FactoryCostLine
{
    public string Name { get; set; } = "";
    public string Statement { get; set; } = "";
    public string Notes { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal Quantity { get; set; }
}

public sealed class FactoryCostTierSheet
{
    public string Tier { get; set; } = "";
    public decimal Packaging { get; set; }
    public decimal InternalTransport { get; set; }
    public decimal Delivery { get; set; }
    public List<FactoryCostLine> Lines { get; set; } = new();
    public bool LoadedWithData { get; set; }
    public bool Touched { get; set; }

    public bool HasAmounts => Packaging != 0 || InternalTransport != 0 || Delivery != 0 || Lines.Any(x => x.Amount != 0);
}

public static class FactoryCostMath
{
    public const decimal IndirectRate = 0.15m;
    public const decimal ProfitRate = 0.05m;
    public const decimal DeviationRate = 0.02m;
    public const string CClass = "CClass";
    public const string Premium = "Premium";
    public const string Elite = "Elite";

    public static Dictionary<string, FactoryCostTierSheet> CreateEmpty() => new()
    {
        [CClass] = new FactoryCostTierSheet { Tier = CClass },
        [Premium] = new FactoryCostTierSheet { Tier = Premium },
        [Elite] = new FactoryCostTierSheet { Tier = Elite }
    };

    public static decimal Direct(FactoryCostTierSheet sheet)
        => Round(sheet.Lines.Sum(x => NonNegative(x.Amount)));

    public static decimal Base(FactoryCostTierSheet sheet)
        => Round(Direct(sheet) + NonNegative(sheet.Packaging) + NonNegative(sheet.InternalTransport));

    public static decimal Indirect(FactoryCostTierSheet sheet) => Round(Base(sheet) * IndirectRate);

    public static decimal Profit(FactoryCostTierSheet sheet) => Round((Base(sheet) + Indirect(sheet)) * ProfitRate);

    public static decimal Deviation(FactoryCostTierSheet sheet) => Round(Base(sheet) * DeviationRate);

    public static decimal Total(FactoryCostTierSheet sheet)
        => Round(Base(sheet) + Indirect(sheet) + Profit(sheet) + Deviation(sheet) + NonNegative(sheet.Delivery));

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal NonNegative(decimal value) => value < 0 ? 0 : value;
}

public static class FactoryCostSheetStore
{
    public const string PriceType = "CostSheet";
    public const string PartType = "CostPart";
    private const char Sep = '¦';

    public static Dictionary<string, FactoryCostTierSheet> Read(IEnumerable<PriceHistory> rows)
    {
        var sheets = FactoryCostMath.CreateEmpty();
        var list = rows.Where(x => x.PriceType == PriceType).ToList();
        if (list.Count == 0) return sheets;
        var batch = list.Max(x => x.OldPrice ?? 0);
        foreach (var row in list.Where(x => (x.OldPrice ?? 0) == batch))
        {
            if (!TryParse(row.ChangeReason, out var tier, out var kind, out var name, out var statement, out var notes, out var quantity))
                continue;
            if (!sheets.TryGetValue(tier, out var sheet)) continue;
            var amount = FactoryCostMath.NonNegative(row.NewPrice);
            if (kind == "pack") sheet.Packaging = amount;
            else if (kind == "internal") sheet.InternalTransport = amount;
            else if (kind == "deliver") sheet.Delivery = amount;
            else if (kind == "item")
            {
                sheet.Lines.Add(new FactoryCostLine
                {
                    Name = name,
                    Statement = statement,
                    Notes = notes,
                    Amount = amount,
                    Quantity = quantity
                });
            }
            sheet.LoadedWithData = true;
        }
        return sheets;
    }

    public static List<PriceHistory> BuildRows(int productId, string user, int? customerId, IReadOnlyDictionary<string, FactoryCostTierSheet> sheets, decimal batch)
    {
        var now = DateTime.Now;
        var rows = new List<PriceHistory>();
        foreach (var sheet in sheets.Values)
        {
            Add(rows, productId, user, customerId, batch, now, sheet.Tier, "pack", 0, "", "", "", sheet.Packaging);
            Add(rows, productId, user, customerId, batch, now, sheet.Tier, "internal", 0, "", "", "", sheet.InternalTransport);
            Add(rows, productId, user, customerId, batch, now, sheet.Tier, "deliver", 0, "", "", "", sheet.Delivery);
            var sort = 1;
            foreach (var line in sheet.Lines)
            {
                if (string.IsNullOrWhiteSpace(line.Name) && string.IsNullOrWhiteSpace(line.Statement) && string.IsNullOrWhiteSpace(line.Notes) && line.Amount == 0 && line.Quantity == 0)
                    continue;
                Add(rows, productId, user, customerId, batch, now, sheet.Tier, "item", sort++, line.Name, line.Statement, line.Notes, line.Amount, line.Quantity);
            }
        }
        return rows;
    }

    private static void Add(List<PriceHistory> rows, int productId, string user, int? customerId, decimal batch, DateTime now, string tier, string kind, int sort, string name, string statement, string notes, decimal amount, decimal quantity = 0)
    {
        var qtyText = quantity <= 0 ? "" : quantity.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var reason = string.Join(Sep, tier, kind, sort.ToString(), Clip(name, 40), Clip(statement, 50), Clip(notes, 50), qtyText);
        if (reason.Length > 255) reason = reason[..255];
        rows.Add(new PriceHistory
        {
            ProductId = productId,
            PriceType = PriceType,
            OldPrice = batch,
            NewPrice = FactoryCostMath.Round(FactoryCostMath.NonNegative(amount)),
            ChangedBy = string.IsNullOrWhiteSpace(user) ? "System" : user,
            ChangedAt = now,
            ChangeReason = reason,
            CustomerId = customerId
        });
    }

    private static bool TryParse(string? reason, out string tier, out string kind, out string name, out string statement, out string notes, out decimal quantity)
    {
        tier = kind = name = statement = notes = "";
        quantity = 0;
        var parts = (reason ?? "").Split(Sep);
        if (parts.Length < 2) return false;
        tier = parts[0];
        kind = parts[1];
        if (parts.Length > 3) name = parts[3];
        if (parts.Length > 4) statement = parts[4];
        if (parts.Length > 5) notes = parts[5];
        if (parts.Length > 6)
            decimal.TryParse(parts[6], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out quantity);
        if (quantity < 0) quantity = 0;
        return tier is FactoryCostMath.CClass or FactoryCostMath.Premium or FactoryCostMath.Elite;
    }

    public static string? StatementError(IEnumerable<FactoryCostTierSheet> sheets)
    {
        foreach (var sheet in sheets)
            foreach (var line in sheet.Lines)
            {
                var filled = line.Amount != 0 || line.Quantity != 0 || !string.IsNullOrWhiteSpace(line.Notes);
                if (filled && string.IsNullOrWhiteSpace(line.Statement))
                {
                    var name = string.IsNullOrWhiteSpace(line.Name) ? "بند بلا اسم" : $"البند «{line.Name.Trim()}»";
                    return $"البيان إجباري: {name} له مبلغ أو كمية أو ملحوظة وبيان فارغ.";
                }
            }
        return null;
    }

    public static Dictionary<int, Dictionary<string, FactoryCostTierSheet>> ReadParts(IEnumerable<PriceHistory> rows)
    {
        var result = new Dictionary<int, Dictionary<string, FactoryCostTierSheet>>();
        var list = rows.Where(x => x.PriceType == PartType).ToList();
        if (list.Count == 0) return result;
        var batch = list.Max(x => x.OldPrice ?? 0);
        foreach (var row in list.Where(x => (x.OldPrice ?? 0) == batch))
        {
            if (!TryParsePart(row.ChangeReason, out var componentId, out var tier, out var kind, out var name, out var statement, out var notes, out var quantity))
                continue;
            if (!result.TryGetValue(componentId, out var sheets))
            {
                sheets = FactoryCostMath.CreateEmpty();
                result[componentId] = sheets;
            }
            if (!sheets.TryGetValue(tier, out var sheet)) continue;
            var amount = FactoryCostMath.NonNegative(row.NewPrice);
            if (kind == "pack") sheet.Packaging = amount;
            else if (kind == "internal") sheet.InternalTransport = amount;
            else if (kind == "deliver") sheet.Delivery = amount;
            else if (kind == "item")
                sheet.Lines.Add(new FactoryCostLine { Name = name, Statement = statement, Notes = notes, Amount = amount, Quantity = quantity });
            sheet.LoadedWithData = true;
        }
        return result;
    }

    public static List<PriceHistory> BuildPartRows(int productId, string user, int? customerId, IReadOnlyDictionary<int, Dictionary<string, FactoryCostTierSheet>> parts, decimal batch)
    {
        var now = DateTime.Now;
        var rows = new List<PriceHistory>();
        foreach (var part in parts)
        {
            foreach (var sheet in part.Value.Values)
            {
                AddPart(rows, productId, user, customerId, batch, now, part.Key, sheet.Tier, "pack", 0, "", "", "", sheet.Packaging);
                AddPart(rows, productId, user, customerId, batch, now, part.Key, sheet.Tier, "internal", 0, "", "", "", sheet.InternalTransport);
                AddPart(rows, productId, user, customerId, batch, now, part.Key, sheet.Tier, "deliver", 0, "", "", "", sheet.Delivery);
                var sort = 1;
                foreach (var line in sheet.Lines)
                {
                    if (string.IsNullOrWhiteSpace(line.Name) && string.IsNullOrWhiteSpace(line.Statement) && string.IsNullOrWhiteSpace(line.Notes) && line.Amount == 0 && line.Quantity == 0)
                        continue;
                    AddPart(rows, productId, user, customerId, batch, now, part.Key, sheet.Tier, "item", sort++, line.Name, line.Statement, line.Notes, line.Amount, line.Quantity);
                }
            }
        }
        return rows;
    }

    private static void AddPart(List<PriceHistory> rows, int productId, string user, int? customerId, decimal batch, DateTime now, int componentId, string tier, string kind, int sort, string name, string statement, string notes, decimal amount, decimal quantity = 0)
    {
        var qtyText = quantity <= 0 ? "" : quantity.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var reason = string.Join(Sep, componentId.ToString(), tier, kind, sort.ToString(), Clip(name, 40), Clip(statement, 40), Clip(notes, 40), qtyText);
        if (reason.Length > 255) reason = reason[..255];
        rows.Add(new PriceHistory
        {
            ProductId = productId,
            PriceType = PartType,
            OldPrice = batch,
            NewPrice = FactoryCostMath.Round(FactoryCostMath.NonNegative(amount)),
            ChangedBy = string.IsNullOrWhiteSpace(user) ? "System" : user,
            ChangedAt = now,
            ChangeReason = reason,
            CustomerId = customerId
        });
    }

    private static bool TryParsePart(string? reason, out int componentId, out string tier, out string kind, out string name, out string statement, out string notes, out decimal quantity)
    {
        componentId = 0;
        tier = kind = name = statement = notes = "";
        quantity = 0;
        var parts = (reason ?? "").Split(Sep);
        if (parts.Length < 3 || !int.TryParse(parts[0], out componentId) || componentId <= 0) return false;
        tier = parts[1];
        kind = parts[2];
        if (parts.Length > 4) name = parts[4];
        if (parts.Length > 5) statement = parts[5];
        if (parts.Length > 6) notes = parts[6];
        if (parts.Length > 7)
            decimal.TryParse(parts[7], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out quantity);
        if (quantity < 0) quantity = 0;
        return tier is FactoryCostMath.CClass or FactoryCostMath.Premium or FactoryCostMath.Elite;
    }

    private static string Clip(string? value, int max)
    {
        var text = (value ?? "").Replace(Sep, ' ').Trim();
        return text.Length <= max ? text : text[..max];
    }
}
