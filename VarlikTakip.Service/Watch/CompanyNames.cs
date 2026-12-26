using VarlikTakip.Service.Common;

namespace VarlikTakip.Service.Watch;

/// <summary>
/// KAP'ın büyük harfli şirket unvanlarını okunur hale getirir ve arama için sadeleştirir.
/// </summary>
public static class CompanyNames
{
    private static readonly HashSet<string> Initialisms = new(StringComparer.Ordinal) { "BBVA", "QNB", "HSBC", "ING", "TAV", "MLP", "BIST", "BISTECH" };

    private static readonly HashSet<string> LeadingGenerics = new(StringComparer.Ordinal) { "TÜRK", "TÜRKİYE", "T.", "T.C." };

    /// <summary>
    /// Haberlerde unvanından farklı bir adla geçen büyük hisseler.
    /// </summary>
    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.Ordinal)
    {
        ["GARAN"] = "Garanti BBVA, Garanti Bankası",
        ["SISE"] = "Şişecam",
        ["THYAO"] = "Türk Hava Yolları, THY"
    };

    /// <summary>
    /// "FENERBAHÇE FUTBOL A.Ş." → "Fenerbahçe Futbol A.Ş."
    /// </summary>
    public static string Display(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w =>
            Initialisms.Contains(w) ? w
            : w is "VE" or "İLE" ? w.ToLower(DisplayNames.Culture)
            : DisplayNames.Culture.TextInfo.ToTitleCase(w.ToLower(DisplayNames.Culture)));

        return string.Join(' ', words);
    }

    /// <summary>
    /// Haber başlıklarında aranacak kısa ad: unvanın ilk ayırt edici sözcüğü, çok kısaysa ilk ikisi.
    /// </summary>
    public static string NewsName(string code, string title)
    {
        if (KnownNames.TryGetValue(code, out var known))
            return known;

        var words = title.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
            .SkipWhile(LeadingGenerics.Contains)
            .ToList();

        if (words.Count == 0)
            return Display(title);

        var takeTwo = words[0].Length < 5 && words.Count > 1 && words[1] is not "VE" && !words[1].Contains('.');
        return Display(takeTwo ? words[0] + " " + words[1] : words[0]);
    }

    /// <summary>
    /// Türkçe harf ve büyük/küçük farkını kaldırır: "sise", "ŞİŞE" ve "Şişe" aynı olur.
    /// </summary>
    public static string Fold(string text)
        => string.Create(text.Length, text, (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = source[i] switch
                {
                    'ı' or 'i' or 'İ' or 'I' or 'î' or 'Î' => 'I',
                    'ş' or 'Ş' => 'S',
                    'ğ' or 'Ğ' => 'G',
                    'ü' or 'Ü' or 'û' or 'Û' => 'U',
                    'ö' or 'Ö' => 'O',
                    'ç' or 'Ç' => 'C',
                    'â' or 'Â' => 'A',
                    var c => char.ToUpperInvariant(c)
                };
            }
        });
}
