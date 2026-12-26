using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Watch;

/// <summary>
/// KAP'taki bir şirket ve borsa kodu.
/// </summary>
public sealed record StockInfo(string Code, string Title, string MemberOid)
{
    public string DisplayTitle { get; } = CompanyNames.Display(Title);
}

/// <summary>
/// Kaynaktan gelen tek bir bildirim ya da haber.
/// </summary>
/// <param name="Codes">KAP bildiriminde adı geçen hisse kodları; haberde boştur.</param>
public sealed record FeedEntry(
    string ExternalId,
    string Title,
    string Publisher,
    string? Detail,
    string Url,
    DateTime PublishedAt,
    IReadOnlyList<string> Codes);

/// <summary>
/// Yenileme sonunda bir hisse için eklenen yeni kayıtlar.
/// </summary>
public sealed record WatchNews(string Code, int Kap, int News);

/// <summary>
/// Takip yenilemesinin sonucu.
/// </summary>
/// <param name="Added">Eklenen toplam kayıt; ilk alınan geçmiş de sayılır.</param>
/// <param name="Fresh">Yalnızca "yeni" sayılanlar, hisse hisse.</param>
/// <param name="Failed">Ulaşılamayan kaynaklar.</param>
public sealed record WatchRefreshResult(int Added, IReadOnlyList<WatchNews> Fresh, IReadOnlyList<WatchSource> Failed);

/// <summary>
/// Ekranda gösterilecek başlıklar.
/// </summary>
/// <param name="LastId">Okunduğu andaki son kayıt; görüldü işareti buraya kadar konur.</param>
public sealed record WatchFeed(IReadOnlyList<WatchItem> Kap, IReadOnlyList<WatchItem> News, int LastId);
