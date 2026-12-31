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
        /// إصلاح عرض نص عربي تالف الترميز (UTF-8 قُرئ Latin-1) دون مساس
        /// بالبيانات: لا يعمل إلا على نص بلا حروف عربية يحمل علامات التلف،
        /// ولا يقبل النتيجة إلا إن ظهرت عربية سليمة بلا حرف استبدال.
        /// </summary>
        public static string RepairMojibake(this string? input)
        {
            if (string.IsNullOrEmpty(input)) return input ?? "";
            if (input.Any(c => c >= '\u0600' && c <= '\u06FF')) return input;
            if (!input.Any(c => c == 'Ã' || c == 'Ø' || c == 'Ù' || c == 'Ð' || c == 'Ñ')) return input;
            try
            {
                var bytes = Encoding.Latin1.GetBytes(input);
                var repaired = new UTF8Encoding(false, true).GetString(bytes);
                return repaired.Any(c => c >= '\u0600' && c <= '\u06FF') && !repaired.Contains('\uFFFD')
                    ? repaired : input;
            }
            catch { return input; }
        }

        public static string Truncate(this string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= maxLength ? value : value.Substring(0, maxLength) + "...";
        }
    }
}