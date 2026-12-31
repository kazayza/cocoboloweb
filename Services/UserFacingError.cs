namespace COCOBOLOERPNEW;

/// <summary>
/// يحوّل رسالة الاستثناء إلى نص آمن للعرض: رسائل التحقق العربية المقصودة
/// تبقى كما هي، وأي رسالة تقنية (قاعدة بيانات/شبكة/JS) تُستبدل برسالة
/// عربية عامة حتى لا تظهر أسماء جداول أو أعمدة أو تفاصيل داخلية.
/// </summary>
public static class UserFacingError
{
    private static readonly string[] TechnicalMarkers =
    {
        "sql", "exception", "dbo.", "column", "table", "constraint",
        "foreign key", "primary key", "stack", "http", "javascript",
        "jsinterop", "signalr", "timeout", "connection", "server",
        "database", "invalid object", "cannot insert", "cannot update",
        "cannot delete", "conversion failed", "string or binary",
        "second operation", "object reference", "nullreference",
        "argument", "index was out", "sequence contains", "an error occurred",
        "failed to", "unable to", "not supported", "access denied"
    };

    public static string Message(Exception? ex)
    {
        var message = ex?.GetBaseException().Message?.Trim();
        if (string.IsNullOrWhiteSpace(message))
            return "حدث خطأ غير متوقع. حاول مرة أخرى.";

        var hasArabic = message.Any(c => c >= '\u0600' && c <= '\u06FF');
        var lower = message.ToLowerInvariant();
        var technical = TechnicalMarkers.Any(m => lower.Contains(m));

        return hasArabic && !technical
            ? message
            : "حدث خطأ غير متوقع. حاول مرة أخرى.";
    }
}
