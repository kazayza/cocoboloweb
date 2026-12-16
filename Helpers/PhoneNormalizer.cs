namespace COCOBOLOERPNEW.Helpers;

/// <summary>
/// Smart phone number normalizer لمصر (وغيرها).
/// يتعامل مع كل الأشكال الشائعة:
///   - 01001234567        → 201001234567 (مصري)
///   - 00201001234567     → 201001234567 (دولي بـ 00)
///   - +201001234567      → 201001234567 (دولي بـ +)
///   - 201001234567       → 201001234567 (دولي صحيح)
///   - 1001234567         → 201001234567 (مصري بدون 0)
///   - أرقام بمسافات/شرط  → بتتشال
/// </summary>
public static class PhoneNormalizer
{
    /// <summary>
    /// أكواد الدول الشائعة
    /// </summary>
    public static readonly Dictionary<string, CountryInfo> Countries = new()
    {
        ["EG"] = new("🇪🇬 مصر", "20", 10, new[] { "10", "11", "12", "15" }),
        ["SA"] = new("🇸🇦 السعودية", "966", 9, new[] { "5" }),
        ["AE"] = new("🇦🇪 الإمارات", "971", 9, new[] { "5" }),
        ["KW"] = new("🇰🇼 الكويت", "965", 8, new[] { "5", "6", "9" }),
        ["QA"] = new("🇶🇦 قطر", "974", 8, new[] { "3", "5", "6", "7" }),
        ["BH"] = new("🇧🇭 البحرين", "973", 8, new[] { "3", "6", "9" }),
        ["OM"] = new("🇴🇲 عمان", "968", 8, new[] { "7", "9" }),
        ["JO"] = new("🇯🇴 الأردن", "962", 9, new[] { "7" }),
        ["LB"] = new("🇱🇧 لبنان", "961", 7, new[] { "3", "7", "8" }),
        ["MA"] = new("🇲🇦 المغرب", "212", 9, new[] { "6", "7" }),
        ["DZ"] = new("🇩🇿 الجزائر", "213", 9, new[] { "5", "6", "7" }),
        ["TN"] = new("🇹🇳 تونس", "216", 8, new[] { "2", "4", "5", "9" })
    };

    public record CountryInfo(string DisplayName, string DialCode, int LocalLength, string[] MobilePrefixes);

    /// <summary>
    /// ينظّف الرقم من أي رموز ويرجعه أرقام فقط.
    /// </summary>
    public static string CleanDigits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var c in raw)
        {
            // أرقام عربية مشرقية (٠-٩) وفارسية (۰-۹) → أرقام لاتينية
            if (c >= '٠' && c <= '٩') sb.Append((char)('0' + (c - '٠')));
            else if (c >= '۰' && c <= '۹') sb.Append((char)('0' + (c - '۰')));
            else if (c >= '0' && c <= '9') sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// الصيغة المحلية الموحّدة للتخزين والمقارنة (CRM): الرقم المصري بصيغة 01xxxxxxxxx.
    /// يقبل: +20 / 0020 / 20 / 0 / بدون صفر، بمسافات أو شرط أو أرقام عربية، وبادئة Meta ‏(p:)‎.
    /// رقم غير مصري أو غير مكتمل: يُرجع أرقامه فقط كما هي بعد التنظيف.
    /// مثال: ‏+20 100-123-4567 ← 01001234567.
    /// </summary>
    public static string NormalizeEgyptianLocal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var cleaned = raw.Trim();
        if (cleaned.StartsWith("p:", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned.Substring(2);

        var digits = CleanDigits(cleaned);
        if (digits.Length == 0) return "";

        // دولي بـ 00: 0020 + 1xxxxxxxxx (أو 0020 + 01xxxxxxxxx)
        if (digits.StartsWith("0020"))
        {
            var rest = digits.Substring(4);
            if (rest.StartsWith("0")) rest = rest.Substring(1);
            return "0" + rest;
        }
        // دولي بدون +: 20 + 1xxxxxxxxx (12 رقمًا) أو 20 + 01xxxxxxxxx (13 رقمًا)
        if (digits.StartsWith("20") && digits.Length == 12)
            return "0" + digits.Substring(2);
        if (digits.StartsWith("20") && digits.Length == 13 && digits[2] == '0')
            return digits.Substring(2);
        // محلي بدون صفر: 1xxxxxxxxx
        if (digits.Length == 10 && digits[0] == '1')
            return "0" + digits;
        return digits;
    }

    /// <summary>
    /// كل الصيغ التي قد يكون الرقم مخزّنًا بها تاريخيًا، لفحص التكرار ضد بيانات قديمة
    /// لم تُطبَّع بعد (الاستيراد القديم كان يخزّن +201xxxxxxxxx مثلًا).
    /// </summary>
    public static List<string> EgyptianVariants(string? raw)
    {
        var normalized = NormalizeEgyptianLocal(raw);
        var variants = new HashSet<string>();
        if (normalized.Length == 0) return variants.ToList();
        variants.Add(normalized);
        // موبايل مصري: 01 + 9 أرقام
        if (normalized.Length == 11 && normalized.StartsWith("01"))
        {
            var withoutZero = normalized.Substring(1); // 1xxxxxxxxx
            variants.Add(withoutZero);
            variants.Add("20" + withoutZero);
            variants.Add("+20" + withoutZero);
            variants.Add("0020" + withoutZero);
            variants.Add("+2" + normalized); // صيغة الاستيراد القديمة حرفيًا
        }
        return variants.ToList();
    }

    /// <summary>
    /// يحوّل الرقم لصيغة WhatsApp الدولية (بدون + أو 00).
    /// لو فشل، يرجع null.
    /// </summary>
    /// <param name="raw">الرقم الخام كما هو</param>
    /// <param name="defaultCountryCode">كود الدولة الافتراضي لو الرقم محلي (مثال: "20")</param>
    public static string? ToWhatsAppFormat(string? raw, string defaultCountryCode = "20")
    {
        var digits = CleanDigits(raw);
        if (digits.Length < 7) return null;

        // 00 prefix → نشيله (دولي)
        if (digits.StartsWith("00"))
            digits = digits.Substring(2);

        // ابحث إذا كان الرقم يبدأ بكود دولة معروف
        var country = Countries.Values.FirstOrDefault(c => digits.StartsWith(c.DialCode));
        if (country != null)
        {
            var afterCode = digits.Substring(country.DialCode.Length);
            // لو الباقي يبدأ بـ 0 → نشيله
            if (afterCode.StartsWith("0")) afterCode = afterCode.Substring(1);
            return country.DialCode + afterCode;
        }

        // مش يبدأ بكود دولة → نفترض إنه محلي
        // لو يبدأ بـ 0 → نشيله ونضيف الكود الافتراضي
        if (digits.StartsWith("0"))
            return defaultCountryCode + digits.Substring(1);

        // مفيش 0 → نضيف الكود الافتراضي مباشرة
        return defaultCountryCode + digits;
    }

    /// <summary>
    /// يتحقق إذا كان الرقم صالح لـ WhatsApp
    /// </summary>
    public static bool IsValidWhatsAppNumber(string? normalized)
    {
        if (string.IsNullOrWhiteSpace(normalized)) return false;
        if (!normalized.All(char.IsDigit)) return false;
        // الحد الأدنى عادة 10، الأقصى 15 (E.164 standard)
        return normalized.Length >= 10 && normalized.Length <= 15;
    }

    /// <summary>
    /// تنسيق للعرض (مثال: 201001234567 → +20 100 123 4567)
    /// </summary>
    public static string FormatForDisplay(string? normalized)
    {
        if (string.IsNullOrWhiteSpace(normalized)) return "";
        if (normalized.Length < 4) return normalized;

        var country = Countries.Values.FirstOrDefault(c => normalized.StartsWith(c.DialCode));
        if (country == null) return "+" + normalized;

        var code = country.DialCode;
        var rest = normalized.Substring(code.Length);

        // نقسم الباقي لمجموعات من 3-4
        var formatted = new System.Text.StringBuilder("+" + code);
        for (int i = 0; i < rest.Length; i += 3)
        {
            formatted.Append(' ');
            formatted.Append(rest.Substring(i, Math.Min(3, rest.Length - i)));
        }
        return formatted.ToString();
    }
}
