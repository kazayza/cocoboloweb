using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services
{
    public static class StringExtensions
    {
        public static string NormalizeArabic(this string input)
        {
            if (string.IsNullOrEmpty(input))
                return input ?? "";

            var normalized = new StringBuilder(input.Length);
            
            foreach (char c in input)
            {
                // التشكيل والتطويل لا يغيّران الاسم: «أحمــد» و«أَحْمَد» هما «احمد».
                if (c == '\u0640' || (c >= '\u064B' && c <= '\u065F') || c == '\u0670')
                    continue;

                switch (c)
                {
                    case 'أ': case 'إ': case 'آ':
                        normalized.Append('ا');
                        break;
                    case 'ة':
                        normalized.Append('ه');
                        break;
                    case 'ى':
                        normalized.Append('ي');
                        break;
                    case 'ئ': case 'ؤ':
                        normalized.Append('ء');
                        break;
                    default:
                        normalized.Append(c);
                        break;
                }
            }
            
            return normalized.ToString();
        }

        public static bool ContainsArabic(this string source, string searchTerm)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(searchTerm))
                return false;

            var normalizedSource = source.NormalizeForSearch();
            var normalizedSearch = searchTerm.NormalizeForSearch();

            if (normalizedSource.Contains(normalizedSearch, StringComparison.Ordinal))
                return true;

            // بحث برقم هاتف/رقم قومي بأي صيغة (+20، مسافات، شرطات،
            // أرقام عربية) يطابق الأرقام المخزنة كما هي.
            var digits = searchTerm.PhoneDigits();
            return digits.Length >= 3
                && !searchTerm.Any(char.IsLetter)
                && source.PhoneDigits().Contains(digits);
        }

        /// <summary>صيغة البحث الموحدة: توحيد عربي + حروف صغيرة.</summary>
        public static string NormalizeForSearch(this string? input)
        {
            var normalized = (input ?? "").NormalizeArabic().ToLowerInvariant();
            // الأرقام العربية (٠١٢) والإنجليزية (012) شيء واحد في البحث.
            var result = new StringBuilder(normalized.Length);
            foreach (char c in normalized)
            {
                if (c >= '\u0660' && c <= '\u0669') result.Append((char)('0' + (c - '\u0660')));
                else if (c >= '\u06F0' && c <= '\u06F9') result.Append((char)('0' + (c - '\u06F0')));
                else result.Append(c);
            }
            return result.ToString();
        }

        /// <summary>أرقام الهاتف فقط، مع تحويل الأرقام العربية إلى إنجليزية.</summary>
        public static string PhoneDigits(this string? input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var digits = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (c >= '0' && c <= '9') digits.Append(c);
                else if (c >= '\u0660' && c <= '\u0669') digits.Append((char)('0' + (c - '\u0660')));
                else if (c >= '\u06F0' && c <= '\u06F9') digits.Append((char)('0' + (c - '\u06F0')));
            }
            return digits.ToString();
        }

        /// <summary>
        /// نمط LIKE آمن من نص البحث: الرموز % و_ و[ و\ تُعامل حروفًا
        /// عادية لا رموز بحث، مع التوحيد العربي وحالة الحروف.
        /// </summary>
        public static string SearchLikePattern(string? term)
        {
            var normalized = term.NormalizeForSearch()
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_")
                .Replace("[", "\\[");
            return $"%{normalized}%";
        }

        /// <summary>
        /// نمط LIKE يطابق صور الحرف العربي الواحد (ا/أ/إ/آ، ة/ه، ي/ى)
        /// داخل قاعدة البيانات دون تطبيع العمود نفسه.
        /// </summary>
        public static string ArabicVariantLikePattern(string? term)
        {
            var result = new StringBuilder("%");
            foreach (char c in (term ?? "").Trim().ToLowerInvariant())
            {
                switch (c)
                {
                    case 'ا': case 'أ': case 'إ': case 'آ': result.Append("[اأإآ]"); break;
                    case 'ة': case 'ه': result.Append("[ةه]"); break;
                    case 'ي': case 'ى': result.Append("[يى]"); break;
                    case 'ؤ': case 'ئ': case 'ء': result.Append("[ؤئء]"); break;
                    case '%': case '_': case '[': case '\\': result.Append('\\').Append(c); break;
                    default: result.Append(c); break;
                }
            }
            return result.Append('%').ToString();
        }

        // نفس تحويلات NormalizeArabic لكن داخل قاعدة البيانات، حتى لا
        // يُستبعد الصف قبل وصوله للتحقق في الذاكرة. تُبنى كتعبير واحد
        // مشترك بدل تكرار سلسلة Replace في كل خدمة.
        private static readonly (string From, string To)[] DbReplacements =
        {
            ("أ", "ا"), ("إ", "ا"), ("آ", "ا"),
            ("ة", "ه"), ("ى", "ي"), ("ئ", "ء"), ("ؤ", "ء"),
            ("\u0640", ""),
            ("\u064B", ""), ("\u064C", ""), ("\u064D", ""), ("\u064E", ""),
            ("\u064F", ""), ("\u0650", ""), ("\u0651", ""), ("\u0652", ""),
            ("\u0653", ""), ("\u0654", ""), ("\u0655", ""), ("\u0656", ""),
            ("\u0657", ""), ("\u0658", ""), ("\u0659", ""), ("\u065A", ""),
            ("\u065B", ""), ("\u065C", ""), ("\u065D", ""), ("\u065E", ""),
            ("\u065F", ""), ("\u0670", ""),
        };

        private static Expression DbNormalized(Expression source)
        {
            Expression expr = Expression.Coalesce(source, Expression.Constant(""));
            var replace = typeof(string).GetMethod(
                nameof(string.Replace), new[] { typeof(string), typeof(string) })!;
            foreach (var (from, to) in DbReplacements)
                expr = Expression.Call(expr, replace,
                    Expression.Constant(from), Expression.Constant(to));
            var toLower = typeof(string).GetMethod(
                nameof(string.ToLower), Type.EmptyTypes)!;
            return Expression.Call(expr, toLower);
        }

        /// <summary>
        /// شرط بحث نصي داخل قاعدة البيانات بنفس توحيد NormalizeArabic:
        /// «احمد» يجد «أحمد»، و«فاطمه» يجد «فاطمة»، وahmed يجد AHMED.
        /// </summary>
        public static Expression<Func<T, bool>> NormalizedContains<T>(
            Expression<Func<T, string?>> selector, string likePattern)
        {
            var body = Expression.Call(
                typeof(DbFunctionsExtensions), nameof(DbFunctionsExtensions.Like), null,
                Expression.Property(null, typeof(EF), nameof(EF.Functions)),
                DbNormalized(selector.Body),
                Expression.Constant(likePattern),
                Expression.Constant("\\"));
            return Expression.Lambda<Func<T, bool>>(body, selector.Parameters);
        }

        /// <summary>شرط بحث برقم الهاتف: الأرقام فقط، بلا + أو مسافات أو شرطات.</summary>
        public static Expression<Func<T, bool>> PhoneContains<T>(
            Expression<Func<T, string?>> selector, string digits)
        {
            if (string.IsNullOrEmpty(digits))
                return _ => false;

            Expression expr = Expression.Coalesce(selector.Body, Expression.Constant(""));
            var replace = typeof(string).GetMethod(
                nameof(string.Replace), new[] { typeof(string), typeof(string) })!;
            foreach (var strip in new[] { "+", " ", "-", "(", ")" })
                expr = Expression.Call(expr, replace,
                    Expression.Constant(strip), Expression.Constant(""));
            for (int i = 0; i <= 9; i++)
            {
                expr = Expression.Call(expr, replace,
                    Expression.Constant(((char)('\u0660' + i)).ToString()),
                    Expression.Constant(i.ToString()));
                expr = Expression.Call(expr, replace,
                    Expression.Constant(((char)('\u06F0' + i)).ToString()),
                    Expression.Constant(i.ToString()));
            }
            var contains = typeof(string).GetMethod(
                nameof(string.Contains), new[] { typeof(string) })!;
            var body = Expression.Call(expr, contains, Expression.Constant(digits));
            return Expression.Lambda<Func<T, bool>>(body, selector.Parameters);
        }

        /// <summary>دمج شرطي بحث بـ«أو» على نفس الكيان.</summary>
        public static Expression<Func<T, bool>> Or<T>(
            this Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
        {
            var parameter = left.Parameters[0];
            var rightBody = new ParameterReplacer(right.Parameters[0], parameter)
                .Visit(right.Body);
            return Expression.Lambda<Func<T, bool>>(
                Expression.OrElse(left.Body, rightBody), parameter);
        }

        private sealed class ParameterReplacer : ExpressionVisitor
        {
            private readonly ParameterExpression _from;
            private readonly ParameterExpression _to;
            public ParameterReplacer(ParameterExpression from, ParameterExpression to)
            { _from = from; _to = to; }
            protected override Expression VisitParameter(ParameterExpression node)
                => node == _from ? _to : base.VisitParameter(node);
        }

        /// <summary>
        /// إصلاح عرض نص عربي تالف الترميز دون مساس بالبيانات. التلف
        /// المحتمل: بايتات UTF-8 قُرئت Windows-1256 (فتظهر ط/ظ ورموز
        /// مثل …‡§ رغم وجود حروف عربية) أو Windows-1252 أو Latin-1،
        /// وربما مزدوجًا. لا يُقبل إصلاح إلا إن فُكّ UTF-8 بصرامة،
        /// وكانت النتيجة عربية سليمة بلا رموز تلف، وأعادت إعادةُ
        /// التلف بها النصَّ الأصلي حرفيًا؛ غير ذلك يبقى النص كما هو
        /// (ومنها علامات الاستفهام الفاقدة للبايتات أصلًا).
        /// </summary>
        public static string RepairMojibake(this string? input)
        {
            if (string.IsNullOrEmpty(input)) return input ?? "";
            return TryRepairMojibake(input, depth: 0) ?? input;
        }

        // جداول البايتات 0x80..0xFF إلى يونيكود، حتى لا نعتمد على
        // مزوّد ترميزات غير مسجل في التطبيق.
        private static readonly int[] Cp1256HighBytes =
        {
            0x20AC, 0x067E, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021,
            0x02C6, 0x2030, 0x0679, 0x2039, 0x0152, 0x0686, 0x0698, 0x0688,
            0x06AF, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014,
            0x06A9, 0x2122, 0x0691, 0x203A, 0x0153, 0x200C, 0x200D, 0x06BA,
            0x00A0, 0x060C, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7,
            0x00A8, 0x00A9, 0x06BE, 0x00AB, 0x00AC, 0x00AD, 0x00AE, 0x00AF,
            0x00B0, 0x00B1, 0x00B2, 0x00B3, 0x00B4, 0x00B5, 0x00B6, 0x00B7,
            0x00B8, 0x00B9, 0x061B, 0x00BB, 0x00BC, 0x00BD, 0x00BE, 0x061F,
            0x06C1, 0x0621, 0x0622, 0x0623, 0x0624, 0x0625, 0x0626, 0x0627,
            0x0628, 0x0629, 0x062A, 0x062B, 0x062C, 0x062D, 0x062E, 0x062F,
            0x0630, 0x0631, 0x0632, 0x0633, 0x0634, 0x0635, 0x0636, 0x00D7,
            0x0637, 0x0638, 0x0639, 0x063A, 0x0640, 0x0641, 0x0642, 0x0643,
            0x00E0, 0x0644, 0x00E2, 0x0645, 0x0646, 0x0647, 0x0648, 0x00E7,
            0x00E8, 0x00E9, 0x00EA, 0x00EB, 0x0649, 0x064A, 0x00EE, 0x00EF,
            0x064B, 0x064C, 0x064D, 0x064E, 0x00F4, 0x064F, 0x0650, 0x00F7,
            0x0651, 0x00F9, 0x0652, 0x00FB, 0x00FC, 0x200E, 0x200F, 0x06D2,
        };

        private static readonly int[] Cp1252HighBytes =
        {
            0x20AC, 0x0000, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021,
            0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, 0x0000, 0x017D, 0x0000,
            0x0000, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014,
            0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, 0x0000, 0x017E, 0x0178,
            0x00A0, 0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7,
            0x00A8, 0x00A9, 0x00AA, 0x00AB, 0x00AC, 0x00AD, 0x00AE, 0x00AF,
            0x00B0, 0x00B1, 0x00B2, 0x00B3, 0x00B4, 0x00B5, 0x00B6, 0x00B7,
            0x00B8, 0x00B9, 0x00BA, 0x00BB, 0x00BC, 0x00BD, 0x00BE, 0x00BF,
            0x00C0, 0x00C1, 0x00C2, 0x00C3, 0x00C4, 0x00C5, 0x00C6, 0x00C7,
            0x00C8, 0x00C9, 0x00CA, 0x00CB, 0x00CC, 0x00CD, 0x00CE, 0x00CF,
            0x00D0, 0x00D1, 0x00D2, 0x00D3, 0x00D4, 0x00D5, 0x00D6, 0x00D7,
            0x00D8, 0x00D9, 0x00DA, 0x00DB, 0x00DC, 0x00DD, 0x00DE, 0x00DF,
            0x00E0, 0x00E1, 0x00E2, 0x00E3, 0x00E4, 0x00E5, 0x00E6, 0x00E7,
            0x00E8, 0x00E9, 0x00EA, 0x00EB, 0x00EC, 0x00ED, 0x00EE, 0x00EF,
            0x00F0, 0x00F1, 0x00F2, 0x00F3, 0x00F4, 0x00F5, 0x00F6, 0x00F7,
            0x00F8, 0x00F9, 0x00FA, 0x00FB, 0x00FC, 0x00FD, 0x00FE, 0x00FF,
        };

        private static string? TryRepairMojibake(string input, int depth)
        {
            // علامتا تلف على الأقل، فالنص العربي السليم لا يُلمس.
            if (depth > 2 || input.Count(IsMojibakeMarker) < 2) return null;
            foreach (var table in new int[]?[] { Cp1256HighBytes, Cp1252HighBytes, null })
            {
                var bytes = EncodeMojibakeBytes(input, table);
                if (bytes == null) continue;
                string repaired;
                try { repaired = new UTF8Encoding(false, true).GetString(bytes); }
                catch { continue; }
                if (repaired.Length >= input.Length
                    || Recorrupt(repaired, table) != input)
                    continue;
                if (IsCleanArabic(repaired)) return repaired;
                // تلف مزدوج: الوسيط ما زال مشوهًا، ولا يُقبل إلا إن
                // أوصل إصلاحه بدوره إلى عربية سليمة.
                var deeper = TryRepairMojibake(repaired, depth + 1);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private static bool IsMojibakeMarker(char c)
            => (c >= '\u0080' && c <= '\u009F')
               || "ÃÂØÙÐÑâ€¦‡†§¨©«¬®¯°±²³´µ¶·¸¹º»¼½¾¿".Contains(c);

        private static bool IsCleanArabic(string text)
        {
            var arabicLetters = 0;
            foreach (var c in text)
            {
                if (c >= '\u0600' && c <= '\u06FF')
                {
                    if (char.IsLetter(c)) arabicLetters++;
                    continue;
                }
                if (c < 128 && (char.IsLetterOrDigit(c) || " .,:;!?()/-_'\"«»%+&".Contains(c)))
                    continue;
                return false;
            }
            return arabicLetters >= 3;
        }

        // إعادة النص إلى بايتات الترميز الخاطئ المفترض؛ حرف لا يقابله
        // بايت يبطل المحاولة كلها بدل استبداله بعلامة استفهام.
        private static byte[]? EncodeMojibakeBytes(string input, int[]? table)
        {
            var bytes = new byte[input.Length];
            for (var i = 0; i < input.Length; i++)
            {
                var c = input[i];
                if (c < 128) { bytes[i] = (byte)c; continue; }
                if (table == null)
                {
                    if (c > 255) return null;
                    bytes[i] = (byte)c;
                    continue;
                }
                var index = Array.IndexOf(table, (int)c);
                if (index < 0)
                {
                    // بايتات Windows-1252 غير المعرفة قد تبقى حروف تحكم.
                    if (table == Cp1252HighBytes && c >= '\u0080' && c <= '\u009F')
                    { bytes[i] = (byte)c; continue; }
                    return null;
                }
                bytes[i] = (byte)(0x80 + index);
            }
            return bytes;
        }

        private static string? Recorrupt(string repaired, int[]? table)
        {
            var bytes = Encoding.UTF8.GetBytes(repaired);
            var chars = new char[bytes.Length];
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                if (b < 128) { chars[i] = (char)b; continue; }
                if (table == null) { chars[i] = (char)b; continue; }
                var code = table[b - 0x80];
                chars[i] = code == 0 ? (char)b : (char)code;
            }
            return new string(chars);
        }

        public static string Truncate(this string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= maxLength ? value : value.Substring(0, maxLength) + "...";
        }
    }
}