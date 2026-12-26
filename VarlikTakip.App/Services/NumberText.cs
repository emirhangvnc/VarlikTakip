using System.Globalization;
using System.Text.RegularExpressions;

namespace VarlikTakip.App.Services;

/// <summary>
/// Kullanıcının yazdığı tutarı okur. "1.234,56", "1234,56", "1234.56" ve "1 234" biçimlerini kabul eder.
/// Sıfırla başlayan "0.125" binlik sayılmaz, 0,125 olarak okunur.
/// </summary>
public static partial class NumberText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [GeneratedRegex(@"^[1-9]\d{0,2}(\.\d{3})+$")]
    private static partial Regex DotThousands();

    [GeneratedRegex(@"^[1-9]\d{0,2}(,\d{3})+$")]
    private static partial Regex CommaThousands();

    /// <summary>
    /// Metni ondalık sayıya çevirir; boş ya da geçersizse false döner.
    /// </summary>
    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var s = text.Trim()
            .Replace("TL", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("₺", string.Empty)
            .Replace(" ", string.Empty)
            .Replace(" ", string.Empty);

        var negative = s.StartsWith('-') || s.StartsWith('−');
        s = s.TrimStart('-', '−', '+');

        var lastDot = s.LastIndexOf('.');
        var lastComma = s.LastIndexOf(',');

        if (lastDot >= 0 && lastComma >= 0)
        {
            s = lastComma > lastDot
                ? s.Replace(".", string.Empty).Replace(',', '.')
                : s.Replace(",", string.Empty);
        }
        else if (lastComma >= 0)
        {
            s = CommaThousands().IsMatch(s) && s.Count(c => c == ',') > 1
                ? s.Replace(",", string.Empty)
                : s.Replace(',', '.');
        }
        else if (lastDot >= 0 && DotThousands().IsMatch(s))
        {
            s = s.Replace(".", string.Empty);
        }

        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, Inv, out value))
            return false;

        if (negative)
            value = -value;
        return true;
    }

    /// <summary>
    /// Metni sayıya çevirir; boşsa null döner, geçersizse hata verir.
    /// </summary>
    public static decimal? ParseOptional(string? text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        if (TryParse(text, out var value))
            return value;
        throw new InvalidOperationException($"\"{field}\" alanındaki sayı okunamadı: {text}");
    }

    /// <summary>
    /// Sayıyı düzenleme kutusuna yazılacak biçimde (binlik ayırıcısız, virgüllü) verir.
    /// </summary>
    public static string ForInput(decimal? value, int maxDecimals = 4)
    {
        if (value is null)
            return string.Empty;

        var format = "0." + new string('#', maxDecimals);
        return Math.Round(value.Value, maxDecimals).ToString(format, CultureInfo.GetCultureInfo("tr-TR"));
    }
}
