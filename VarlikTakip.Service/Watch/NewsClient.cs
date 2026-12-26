using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using VarlikTakip.Data.Entities;
using VarlikTakip.Service.Common;

namespace VarlikTakip.Service.Watch;

/// <summary>
/// Bir hisse için yapılacak haber araması.
/// </summary>
/// <param name="Names">Başlıkta kodun yerine geçebilecek adlar.</param>
/// <param name="FinanceOnly">Yalnızca adı geçen başlıkta borsayla ilgili bir sözcük de aransın mı.</param>
public sealed record NewsQuery(string Code, IReadOnlyList<string> Names, bool FinanceOnly)
{
    /// <summary>
    /// Spor kulübü hisselerinde maç ve transfer haberleri elensin diye borsa sözcüğü şartı konur.
    /// </summary>
    public static NewsQuery For(WatchedStock stock)
        => new(stock.Code, SplitNames(stock.NewsName),
            stock.Title.Contains("Futbol", StringComparison.Ordinal) || stock.Title.Contains("Sportif", StringComparison.Ordinal));

    /// <summary>
    /// Virgülle ayrılmış adları böler.
    /// </summary>
    public static IReadOnlyList<string> SplitNames(string names)
        => names.Replace("\"", string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToList();
}

/// <summary>
/// Hisseyle ilgili haber başlıklarını arar.
/// </summary>
public interface INewsClient
{
    /// <summary>
    /// Başlığında hisse kodu ya da adı geçen son 30 günün haberlerini getirir.
    /// </summary>
    Task<IReadOnlyList<FeedEntry>> SearchAsync(NewsQuery query, CancellationToken ct = default);
}

/// <summary>
/// Google Haberler RSS akışı. Google bu akışa yalnızca kişisel, ticari olmayan kullanım için izin verir.
/// </summary>
public sealed partial class GoogleNewsClient : INewsClient
{
    private const int Days = 30;

    /// <summary>
    /// Bu kadar hisse kodu sayan başlık tek hisseyle ilgili değildir ("ASTOR KTLEV PGSUS TUPRS… analizi").
    /// </summary>
    private const int ListHeadlineCodes = 5;

    /// <summary>
    /// Haber değil, sitelerin sürekli açık duran hisse sayfaları.
    /// </summary>
    private static readonly string[] StaticPages =
    [
        "Şirket Profili", "Hisse Senedi Fiyatı", "Temettü Ödeme Tarihi", "Temettü Verimi ve Geçmişi", "Bilanço Tarihleri",
        "Hisse Yorumları", "canlı grafik", "Haberleri ve KAP", "KAP Haberleri -"
    ];

    private readonly IHttpClientFactory _http;

    public GoogleNewsClient(IHttpClientFactory http) => _http = http;

    public async Task<IReadOnlyList<FeedEntry>> SearchAsync(NewsQuery query, CancellationToken ct = default)
    {
        var terms = string.Join(" OR ", query.Names.Prepend(query.Code).Select(n => $"\"{n}\""));
        var url = "https://news.google.com/rss/search?q="
            + Uri.EscapeDataString($"({terms}) (hisse OR KAP OR borsa) when:{Days}d") + "&hl=tr&gl=TR&ceid=TR:tr";

        using var client = _http.CreateClient(WatchService.HttpClientName);
        await using var stream = await client.GetStreamAsync(url, ct);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { Async = true });
        var doc = await XDocument.LoadAsync(reader, LoadOptions.None, ct);

        var oldest = DateTime.Now.AddDays(-Days - 1);
        var result = new List<FeedEntry>();

        foreach (var item in doc.Descendants("item"))
        {
            var id = (string?)item.Element("guid");
            var link = (string?)item.Element("link");
            var publisher = ((string?)item.Element("source"))?.Trim() ?? string.Empty;
            var title = CleanTitle((string?)item.Element("title") ?? string.Empty, publisher);

            if (string.IsNullOrEmpty(id) || !IsWebLink(link) || title.Length == 0
                || !DateTimeOffset.TryParse((string?)item.Element("pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var published))
                continue;

            var local = published.LocalDateTime;
            if (local >= oldest && IsAbout(title, query))
                result.Add(new FeedEntry(id, title, publisher, null, link!, local, []));
        }

        return result;
    }

    /// <summary>
    /// Başlık gerçekten bu hisseden mi söz ediyor: kod birebir ya da adlardan biri sözcük başında geçmeli.
    /// </summary>
    public static bool IsAbout(string title, NewsQuery query)
    {
        var compare = DisplayNames.Culture.CompareInfo;
        if (StaticPages.Any(p => compare.IndexOf(title, p, CompareOptions.IgnoreCase) >= 0))
            return false;

        var codes = CodeLike().Matches(title).Select(m => m.Value).ToList();
        if (codes.Count >= ListHeadlineCodes)
            return false;

        if (codes.Contains(query.Code))
            return true;

        var lower = title.ToLower(DisplayNames.Culture);
        return query.Names.Any(n => Regex.IsMatch(lower, @"(?<![\p{L}\d])" + Regex.Escape(n.ToLower(DisplayNames.Culture))))
            && (!query.FinanceOnly || FinanceWord().IsMatch(lower));
    }

    private static bool IsWebLink(string? link)
        => Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static string CleanTitle(string title, string publisher)
    {
        title = title.Trim();
        var suffix = " - " + publisher;
        if (publisher.Length > 0 && title.EndsWith(suffix, StringComparison.Ordinal))
            title = title[..^suffix.Length];

        return Stars().Replace(title, string.Empty).Trim();
    }

    [GeneratedRegex(@"(?<![\p{L}\d])[A-ZİĞÜŞÖÇ][A-ZİĞÜŞÖÇ\d]{3,5}(?![\p{L}\d])")]
    private static partial Regex CodeLike();

    [GeneratedRegex(@"(?<!\p{L})(kap(?!\p{L})|hisse|borsa|bist|spk|sermaye|temettü|bilanço|bedelli|bedelsiz|halka arz|borç|kredi|zarar|net kâr|ihale)")]
    private static partial Regex FinanceWord();

    [GeneratedRegex(@"\*+")]
    private static partial Regex Stars();
}
