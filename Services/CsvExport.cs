using System.Globalization;
using System.Text;

namespace COCOBOLOERPNEW.Services;

/// <summary>كتابة CSV آمنة: كل حقل يُقتبس عند الحاجة، والأرقام بلا فواصل آلاف
/// حتى لا تنزاح الأعمدة في Excel عند وجود فاصلة داخل اسم أو رقم كبير.</summary>
public static class CsvExport
{
    public static StringBuilder AppendCsvLine(this StringBuilder sb, params object?[] fields)
    {
        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Escape(fields[i]));
        }
        sb.AppendLine();
        return sb;
    }

    private static string Escape(object? value)
    {
        var text = value switch
        {
            null => "",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0)
            return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
