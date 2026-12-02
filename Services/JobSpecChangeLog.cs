using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public static class JobSpecChangeLog
{
    public const string PieceType = "JSPiece";
    public const string StructType = "JSStruct";
    public const string NoPriceType = "JSNoPrice";
    private const char Sep = '¦';

    public static bool TouchesCost(SpecQuestionDto question)
        => SpecVariableRules.IsBasicDimension(question) || SpecVariableRules.IsCatalogVariable(question);

    public static bool Same(SpecAnswerDto? oldAnswer, SpecAnswerDto? next)
    {
        int? oldOption = oldAnswer?.OptionId;
        decimal? oldNumber = oldAnswer?.NumberValue;
        var oldText = Clean(oldAnswer?.TextValue);
        int? nextOption = next?.OptionId;
        decimal? nextNumber = next?.NumberValue;
        var nextText = Clean(next?.TextValue);
        return oldOption == nextOption && oldNumber == nextNumber && string.Equals(oldText, nextText, StringComparison.Ordinal);
    }

    public static string DisplayValue(SpecAnswerDto? answer)
    {
        var text = Clean(answer?.TextValue);
        if (!string.IsNullOrWhiteSpace(text)) return text;
        if (answer?.NumberValue is decimal number) return number.ToString("0.##");
        return "فاضي";
    }

    public static string PieceReason(int componentId, string name, string oldValue, string newValue, bool touchesCost)
    {
        var text = string.Join(Sep, componentId.ToString(), Clip(name, 40), Clip(oldValue, 40), Clip(newValue, 40), touchesCost ? "1" : "0");
        return text.Length <= 255 ? text : text[..255];
    }

    public static string StructReason(string kind, string detail, bool touchesCost)
    {
        var text = string.Join(Sep, Clip(kind, 12), Clip(detail, 180), touchesCost ? "1" : "0");
        return text.Length <= 255 ? text : text[..255];
    }

    public static bool TryParsePiece(string? reason, out int componentId, out string name, out string oldValue, out string newValue, out bool touchesCost)
    {
        componentId = 0;
        name = "";
        oldValue = "";
        newValue = "";
        touchesCost = false;
        var parts = Split(reason);
        if (parts.Length < 5 || !int.TryParse(parts[0], out componentId) || componentId <= 0) return false;
        name = parts[1];
        oldValue = parts[2];
        newValue = parts[3];
        touchesCost = parts[4] == "1";
        return !string.IsNullOrWhiteSpace(name);
    }

    public static bool TryParseStruct(string? reason, out string text, out bool touchesCost)
    {
        text = "";
        touchesCost = false;
        var parts = Split(reason);
        if (parts.Length < 3 || string.IsNullOrWhiteSpace(parts[1])) return false;
        touchesCost = parts[2] == "1";
        text = parts[0] switch
        {
            "add" => $"أُضيفت قطعة: {parts[1]}",
            "remove" => $"حُذفت قطعة: {parts[1]}",
            "qty" => $"كمية {parts[1]}",
            "name" => $"اسم قطعة: {parts[1]}",
            "link" => $"ربط قطعة: {parts[1]}",
            _ => parts[1]
        };
        return true;
    }

    public static string PieceText(string name, string oldValue, string newValue)
        => $"{name}: {oldValue} ← {newValue}";

    public static string Clip(string? value, int max)
    {
        var text = Clean(value) ?? "";
        if (text.Length <= max) return text;
        return text[..max];
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Replace(Sep, ' ').Trim();
    }

    private static string[] Split(string? reason)
        => string.IsNullOrWhiteSpace(reason) ? Array.Empty<string>() : reason.Split(Sep);
}
