using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VarlikTakip.Service.Watch;

/// <summary>
/// Kamuyu Aydınlatma Platformu'ndan şirket listesini ve bildirim başlıklarını okur.
/// </summary>
public interface IKapClient
{
    /// <summary>
    /// Hisse kodu olan şirketleri getirir.
    /// </summary>
    Task<IReadOnlyList<StockInfo>> GetCompaniesAsync(CancellationToken ct = default);

    /// <summary>
    /// Verilen şirketleri ilgilendiren bildirimleri getirir; başkasının gönderip şirketi andığı bildirimler de gelir.
    /// </summary>
    Task<IReadOnlyList<FeedEntry>> GetDisclosuresAsync(IReadOnlyCollection<string> memberOids, DateOnly from, DateOnly to, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IKapClient"/> uygulaması. KAP'ın belgelenmiş açık bir arayüzü olmadığı için sitenin kendi kullandığı
/// adresleri okur; site değişirse burası uyarlanmalıdır.
/// </summary>
public sealed partial class KapClient : IKapClient
{
    private const string Host = "https://www.kap.org.tr";
    private const string CompaniesUrl = Host + "/tr/bist-sirketler";
    private const string DisclosuresUrl = Host + "/tr/api/disclosure/members/byCriteria";
    private const string DisclosurePage = Host + "/tr/Bildirim/";

    private readonly IHttpClientFactory _http;

    public KapClient(IHttpClientFactory http) => _http = http;

    public async Task<IReadOnlyList<StockInfo>> GetCompaniesAsync(CancellationToken ct = default)
    {
        using var client = _http.CreateClient(WatchService.HttpClientName);
        var html = await client.GetStringAsync(CompaniesUrl, ct);

        var data = new StringBuilder();
        foreach (Match chunk in PageChunk().Matches(html))
            data.Append(JsonSerializer.Deserialize<string>(chunk.Groups[1].ValueSpan));

        var result = new Dictionary<string, StockInfo>(StringComparer.Ordinal);
        foreach (Match company in Company().Matches(data.ToString()))
        {
            var oid = company.Groups["oid"].Value;
            var title = JsonSerializer.Deserialize<string>($"\"{company.Groups["title"].Value}\"")!.Trim();

            var codes = SplitCodes(company.Groups["codes"].Value);
            if (codes.Any(c => c.Length > 3))
                codes = codes.Where(c => c.Length > 3).ToList();

            foreach (var code in codes)
                result.TryAdd(code, new StockInfo(code, title, oid));
        }

        if (result.Count == 0)
            throw new InvalidDataException("KAP şirket listesi okunamadı.");

        return result.Values.OrderBy(s => s.Code, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<FeedEntry>> GetDisclosuresAsync(IReadOnlyCollection<string> memberOids, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var client = _http.CreateClient(WatchService.HttpClientName);
        var criteria = new
        {
            fromDate = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            toDate = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            memberType = "IGS",
            mkkMemberOidList = memberOids
        };

        using var response = await client.PostAsJsonAsync(DisclosuresUrl, criteria, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("KAP bildirimleri okunamadı.");

        var result = new List<FeedEntry>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("disclosureIndex", out var index) || index.ValueKind != JsonValueKind.Number || !index.TryGetInt64(out var number)
                || !DateTime.TryParseExact(Text(item, "publishDate"), "dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var published))
                continue;

            var subject = Text(item, "subject");
            var summary = Text(item, "summary");
            var title = summary.Length > 0 ? summary : subject;
            if (title.Length == 0)
                continue;

            var id = number.ToString(CultureInfo.InvariantCulture);
            result.Add(new FeedEntry(
                id,
                title,
                CompanyNames.Display(Text(item, "kapTitle")),
                subject.Length > 0 && subject != title ? subject : null,
                DisclosurePage + id,
                published,
                [.. SplitCodes(Text(item, "stockCodes")), .. SplitCodes(Text(item, "relatedStocks"))]));
        }

        return result;
    }

    private static string Text(JsonElement item, string name)
        => item.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? Spaces().Replace(p.GetString()!, " ").Trim()
            : string.Empty;

    private static List<string> SplitCodes(string codes)
        => codes.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    [GeneratedRegex("""self\.__next_f\.push\(\[1,("(?:[^"\\]|\\.)*")\]\)""", RegexOptions.Singleline)]
    private static partial Regex PageChunk();

    [GeneratedRegex("""\{"mkkMemberOid":"(?<oid>[^"]+)","kapMemberTitle":"(?<title>(?:[^"\\]|\\.)*)"[^{}]*?"stockCode":"(?<codes>[^"]+)""")]
    private static partial Regex Company();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
