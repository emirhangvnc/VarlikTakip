using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Rates;

/// <summary>
/// İnternetten güncel TL kurlarını çeken kaynak.
/// </summary>
public interface IRateProvider
{
    string Name { get; }

    /// <summary>
    /// Desteklediği birimlerin güncel TL alış kurlarını getirir.
    /// </summary>
    Task<IReadOnlyDictionary<AssetUnit, decimal>> FetchAsync(CancellationToken ct = default);
}

/// <summary>
/// finans.truncgil.com: döviz, gram/çeyrek/yarım/tam/cumhuriyet altın ve gümüş.
/// </summary>
public sealed class TruncgilRateProvider : IRateProvider
{
    private const string Url = "https://finans.truncgil.com/v4/today.json";

    private static readonly Dictionary<AssetUnit, string> Codes = new()
    {
        [AssetUnit.Usd] = "USD",
        [AssetUnit.Eur] = "EUR",
        [AssetUnit.Gbp] = "GBP",
        [AssetUnit.GramGold] = "GRA",
        [AssetUnit.QuarterGold] = "CEYREKALTIN",
        [AssetUnit.HalfGold] = "YARIMALTIN",
        [AssetUnit.FullGold] = "TAMALTIN",
        [AssetUnit.RepublicGold] = "CUMHURIYETALTINI",
        [AssetUnit.GramSilver] = "GUMUS"
    };

    private readonly IHttpClientFactory _http;

    public TruncgilRateProvider(IHttpClientFactory http) => _http = http;

    public string Name => "Truncgil Finans";

    public async Task<IReadOnlyDictionary<AssetUnit, decimal>> FetchAsync(CancellationToken ct = default)
    {
        using var client = _http.CreateClient(RateService.HttpClientName);
        await using var stream = await client.GetStreamAsync(Url, ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        var result = new Dictionary<AssetUnit, decimal>();
        foreach (var (unit, code) in Codes)
        {
            if (!doc.RootElement.TryGetProperty(code, out var item))
                continue;

            var value = Read(item, "Buying");
            if (value <= 0)
                value = Read(item, "Selling");
            if (value > 0)
                result[unit] = value;
        }

        return result;
    }

    private static decimal Read(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var p))
            return 0;

        return p.ValueKind switch
        {
            JsonValueKind.Number => p.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
            _ => 0
        };
    }
}

/// <summary>
/// TCMB günlük kur bülteni: yalnızca dolar, euro ve sterlin (döviz alış).
/// </summary>
public sealed class TcmbRateProvider : IRateProvider
{
    private const string Url = "https://www.tcmb.gov.tr/kurlar/today.xml";

    private static readonly Dictionary<string, AssetUnit> Codes = new()
    {
        ["USD"] = AssetUnit.Usd,
        ["EUR"] = AssetUnit.Eur,
        ["GBP"] = AssetUnit.Gbp
    };

    private readonly IHttpClientFactory _http;

    public TcmbRateProvider(IHttpClientFactory http) => _http = http;

    public string Name => "TCMB";

    public async Task<IReadOnlyDictionary<AssetUnit, decimal>> FetchAsync(CancellationToken ct = default)
    {
        using var client = _http.CreateClient(RateService.HttpClientName);
        await using var stream = await client.GetStreamAsync(Url, ct);
        var doc = await XDocument.LoadAsync(stream, LoadOptions.None, ct);

        var result = new Dictionary<AssetUnit, decimal>();
        foreach (var currency in doc.Descendants("Currency"))
        {
            var code = (string?)currency.Attribute("CurrencyCode");
            if (code is null || !Codes.TryGetValue(code, out var unit))
                continue;

            var text = (string?)currency.Element("ForexBuying");
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value > 0)
                result[unit] = value;
        }

        return result;
    }
}
