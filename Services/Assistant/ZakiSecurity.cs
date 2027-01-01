using System.Text.RegularExpressions;
using COCOBOLOERPNEW.Services;

namespace COCOBOLOERPNEW.Services.Assistant;

/// <summary>
/// حدود أمان زكي المشتركة: تنقية ما يُسجل من أسرار، وتمييز بنود الرواتب
/// حتى لا تصل مجمعة لمن لا صلاحية رواتب له عبر قائمة دخل أو تدفق نقدي.
/// </summary>
public static partial class ZakiSecurity
{
    [GeneratedRegex(@"(?i)\b(password|passwd|pwd|api[_-]?key|secret|token|bearer)\b\s*[:=]?\s*\S+")]
    private static partial Regex SecretAssignment();

    [GeneratedRegex(@"\b(?:\d[ -]?){13,19}\b")]
    private static partial Regex LongNumber();

    [GeneratedRegex(@"(?i)\bEG\d{2}(?:[ ]?\d{4}){5,7}\b")]
    private static partial Regex Iban();

    /// <summary>ينقّي نصًا قبل تسجيله: كلمات مرور/مفاتيح/أرقام طويلة/IBAN لا تُحفظ</summary>
    public static string RedactForLog(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var redacted = SecretAssignment().Replace(text, "$1=[محذوف]");
        redacted = Iban().Replace(redacted, "[محذوف]");
        redacted = LongNumber().Replace(redacted, "[محذوف]");
        return redacted.Length <= 2000 ? redacted : redacted[..2000];
    }

    /// <summary>هل اسم مجموعة/بند مصروف يخص الرواتب والأجور؟</summary>
    public static bool IsPayrollLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return false;
        var normalized = label.NormalizeArabic();
        return normalized.Contains("راتب") || normalized.Contains("رواتب")
               || normalized.Contains("اجور") || normalized.Contains("أجور")
               || normalized.Contains("مرتب") || normalized.Contains("payroll");
    }
}
