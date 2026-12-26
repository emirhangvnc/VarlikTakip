using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Watch;

/// <summary>
/// Takip edilen hisseleri ve onlarla ilgili KAP bildirimi / haber başlıklarını yönetir.
/// Dışarıya yalnızca hisse kodu ve adı gider; varlık ve bakiye bilgisi gönderilmez.
/// </summary>
public interface IWatchService
{
    /// <summary>
    /// Takip edilen hisseleri koda göre sıralı getirir.
    /// </summary>
    Task<List<WatchedStock>> GetStocksAsync(CancellationToken ct = default);

    /// <summary>
    /// Kod ya da şirket adına uyan şirketleri getirir; birebir kod en üstte olur.
    /// </summary>
    Task<IReadOnlyList<StockInfo>> SearchAsync(string text, int take, CancellationToken ct = default);

    /// <summary>
    /// Hisseyi takibe alır; zaten takipteyse hata verir.
    /// </summary>
    Task<WatchedStock> AddAsync(StockInfo stock, CancellationToken ct = default);

    /// <summary>
    /// Hisseyi ve biriken başlıklarını siler.
    /// </summary>
    Task RemoveAsync(int stockId, CancellationToken ct = default);

    /// <summary>
    /// Haber başlıklarında aranan adı değiştirir; eski ada göre toplanan haberler silinir.
    /// </summary>
    Task SetNewsNameAsync(int stockId, string newsName, CancellationToken ct = default);

    /// <summary>
    /// Kayıtlı başlıkları yeniden eskiye getirir; hisse verilmezse hepsini getirir.
    /// </summary>
    /// <param name="take">Her kaynaktan en çok kaç başlık.</param>
    Task<WatchFeed> GetFeedAsync(int? stockId, int take, CancellationToken ct = default);

    /// <summary>
    /// Henüz görülmemiş başlık sayısı; aynı bildirim iki hisseyi ilgilendiriyorsa bir sayılır.
    /// </summary>
    Task<int> CountNewAsync(CancellationToken ct = default);

    /// <summary>
    /// Verilen kayda kadar olan başlıkları görüldü sayar; o sırada eklenenler yeni kalır.
    /// </summary>
    Task MarkSeenAsync(int? stockId, int lastId, CancellationToken ct = default);

    /// <summary>
    /// Takip edilen hisseler için KAP'a ve haberlere bakar, yeni başlıkları kaydeder. Ulaşılamayan kaynak diğerini engellemez.
    /// </summary>
    Task<WatchRefreshResult> RefreshAsync(CancellationToken ct = default);
}

/// <summary>
/// <see cref="IWatchService"/> uygulaması.
/// </summary>
public sealed class WatchService : IWatchService
{
    public const string HttpClientName = "watch";

    private const int FirstDays = 30;
    private const int KeepDays = 90;

    private readonly IDbContextFactory<VarlikDbContext> _factory;
    private readonly IKapClient _kap;
    private readonly INewsClient _news;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly SemaphoreSlim _companyGate = new(1, 1);
    private IReadOnlyList<(StockInfo Stock, string Code, string Title)>? _companies;

    public WatchService(IDbContextFactory<VarlikDbContext> factory, IKapClient kap, INewsClient news)
    {
        _factory = factory;
        _kap = kap;
        _news = news;
    }

    public async Task<List<WatchedStock>> GetStocksAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.WatchedStocks.AsNoTracking().OrderBy(s => s.Code).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<StockInfo>> SearchAsync(string text, int take, CancellationToken ct = default)
    {
        var query = CompanyNames.Fold(text.Trim());
        if (query.Length == 0)
            return [];

        var companies = await LoadCompaniesAsync(ct);
        return companies
            .Select(c => (c.Stock, Rank: Rank(c.Code, c.Title, query)))
            .Where(c => c.Rank > 0)
            .OrderBy(c => c.Rank).ThenBy(c => c.Stock.Code, StringComparer.Ordinal)
            .Take(take)
            .Select(c => c.Stock)
            .ToList();
    }

    public async Task<WatchedStock> AddAsync(StockInfo stock, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        if (await db.WatchedStocks.AnyAsync(s => s.Code == stock.Code, ct))
            throw new InvalidOperationException($"{stock.Code} zaten takipte.");

        var watched = new WatchedStock
        {
            Code = stock.Code,
            Title = stock.DisplayTitle,
            MemberOid = stock.MemberOid,
            NewsName = CompanyNames.NewsName(stock.Code, stock.Title)
        };
        db.WatchedStocks.Add(watched);
        await db.SaveChangesAsync(ct);
        return watched;
    }

    public async Task RemoveAsync(int stockId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.WatchItems.Where(i => i.StockId == stockId).ExecuteDeleteAsync(ct);
        await db.WatchedStocks.Where(s => s.Id == stockId).ExecuteDeleteAsync(ct);
    }

    public async Task SetNewsNameAsync(int stockId, string newsName, CancellationToken ct = default)
    {
        var names = NewsQuery.SplitNames(newsName);
        if (names.Count == 0 || names.Any(n => n.Length < 3))
            throw new InvalidOperationException("Aranacak ad en az üç harf olmalı.");
        newsName = string.Join(", ", names);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var stock = await db.WatchedStocks.FirstOrDefaultAsync(s => s.Id == stockId, ct);
        if (stock is null || stock.NewsName == newsName)
            return;

        stock.NewsName = newsName;
        stock.NewsCheckedAt = null;
        await db.SaveChangesAsync(ct);
        await db.WatchItems.Where(i => i.StockId == stockId && i.Source == WatchSource.News).ExecuteDeleteAsync(ct);
    }

    public async Task<WatchFeed> GetFeedAsync(int? stockId, int take, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var lastId = await db.WatchItems.MaxAsync(i => (int?)i.Id, ct) ?? 0;
        var items = db.WatchItems.AsNoTracking()
            .Include(i => i.Stock)
            .Where(i => i.Id <= lastId && (stockId == null || i.StockId == stockId))
            .OrderByDescending(i => i.PublishedAt).ThenByDescending(i => i.Id);

        return new WatchFeed(
            await items.Where(i => i.Source == WatchSource.Kap).Take(take).ToListAsync(ct),
            await items.Where(i => i.Source == WatchSource.News).Take(take).ToListAsync(ct),
            lastId);
    }

    public async Task<int> CountNewAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.WatchItems.Where(i => i.IsNew).Select(i => new { i.Source, i.ExternalId }).Distinct().CountAsync(ct);
    }

    public async Task MarkSeenAsync(int? stockId, int lastId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.WatchItems.Where(i => i.IsNew && i.Id <= lastId && (stockId == null || i.StockId == stockId))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.IsNew, false), ct);
    }

    public async Task<WatchRefreshResult> RefreshAsync(CancellationToken ct = default)
    {
        await _refreshGate.WaitAsync(ct);
        try
        {
            var stocks = await GetStocksAsync(ct);
            if (stocks.Count == 0)
                return new WatchRefreshResult(0, [], []);

            var now = DateTime.Now;
            var found = new List<(string Code, WatchSource Source, IReadOnlyList<FeedEntry> Entries)>();
            var failed = new List<WatchSource>();

            try
            {
                var entries = await FetchKapAsync(stocks, now, ct);
                found.AddRange(stocks.Select(s =>
                    (s.Code, WatchSource.Kap, (IReadOnlyList<FeedEntry>)entries.Where(e => e.Codes.Contains(s.Code)).ToList())));
            }
            catch (Exception ex) when (!IsCancelled(ex, ct))
            {
                failed.Add(WatchSource.Kap);
            }

            foreach (var stock in stocks)
            {
                try
                {
                    found.Add((stock.Code, WatchSource.News, await _news.SearchAsync(NewsQuery.For(stock), ct)));
                }
                catch (Exception ex) when (!IsCancelled(ex, ct))
                {
                    failed.Add(WatchSource.News);
                    break;
                }
            }

            return await SaveAsync(found, failed, stocks, now, ct);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task<IReadOnlyList<FeedEntry>> FetchKapAsync(List<WatchedStock> stocks, DateTime now, CancellationToken ct)
    {
        var from = stocks.Min(s => s.KapCheckedAt?.AddDays(-1) ?? now.AddDays(-FirstDays));
        var earliest = now.AddDays(-KeepDays + 1);
        if (from < earliest)
            from = earliest;

        return await _kap.GetDisclosuresAsync(
            stocks.Select(s => s.MemberOid).Distinct().ToList(), DateOnly.FromDateTime(from), DateOnly.FromDateTime(now), ct);
    }

    private async Task<WatchRefreshResult> SaveAsync(
        List<(string Code, WatchSource Source, IReadOnlyList<FeedEntry> Entries)> found,
        List<WatchSource> failed, List<WatchedStock> asked, DateTime now, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var askedNames = asked.ToDictionary(s => s.Code, s => s.NewsName);
        var stocks = await db.WatchedStocks.ToDictionaryAsync(s => s.Code, ct);

        var known = (await db.WatchItems.Select(i => new { i.StockId, i.Source, i.ExternalId, i.Title }).ToListAsync(ct))
            .SelectMany(i => Keys(i.StockId, i.Source, i.ExternalId, i.Title))
            .ToHashSet();

        var added = 0;
        var fresh = new List<WatchNews>();

        foreach (var group in found.GroupBy(f => f.Code))
        {
            if (!stocks.TryGetValue(group.Key, out var stock))
                continue;

            int freshKap = 0, freshNews = 0;
            foreach (var (_, source, entries) in group)
            {
                if (source == WatchSource.News && stock.NewsName != askedNames[stock.Code])
                    continue;

                var last = source == WatchSource.Kap ? stock.KapCheckedAt : stock.NewsCheckedAt;
                foreach (var entry in entries)
                {
                    var keys = Keys(stock.Id, source, entry.ExternalId, entry.Title);
                    if (keys.Any(known.Contains))
                        continue;

                    known.UnionWith(keys);

                    var isNew = last is not null && (source == WatchSource.Kap || entry.PublishedAt >= last.Value.AddDays(-2));
                    db.WatchItems.Add(new WatchItem
                    {
                        StockId = stock.Id,
                        Source = source,
                        ExternalId = entry.ExternalId,
                        Title = entry.Title,
                        Publisher = entry.Publisher,
                        Detail = entry.Detail,
                        Url = entry.Url,
                        PublishedAt = entry.PublishedAt,
                        IsNew = isNew
                    });

                    added++;
                    if (isNew && source == WatchSource.Kap)
                        freshKap++;
                    else if (isNew)
                        freshNews++;
                }

                if (source == WatchSource.Kap)
                    stock.KapCheckedAt = now;
                else
                    stock.NewsCheckedAt = now;
            }

            if (freshKap + freshNews > 0)
                fresh.Add(new WatchNews(stock.Code, freshKap, freshNews));
        }

        await db.SaveChangesAsync(ct);

        var oldest = now.AddDays(-KeepDays);
        await db.WatchItems.Where(i => i.PublishedAt < oldest).ExecuteDeleteAsync(ct);

        return new WatchRefreshResult(added, fresh, failed);
    }

    /// <summary>
    /// Haberler başlığıyla da tanınır; aynı haber başka bir kimlikle yeniden gelebilir.
    /// </summary>
    private static string[] Keys(int stockId, WatchSource source, string externalId, string title)
        => source == WatchSource.News
            ? [$"{stockId}|{source}|{externalId}", $"{stockId}|başlık|{CompanyNames.Fold(title)}"]
            : [$"{stockId}|{source}|{externalId}"];

    private async Task<IReadOnlyList<(StockInfo Stock, string Code, string Title)>> LoadCompaniesAsync(CancellationToken ct)
    {
        await _companyGate.WaitAsync(ct);
        try
        {
            return _companies ??= (await _kap.GetCompaniesAsync(ct))
                .Select(s => (s, CompanyNames.Fold(s.Code), CompanyNames.Fold(s.Title)))
                .ToList();
        }
        finally
        {
            _companyGate.Release();
        }
    }

    private static int Rank(string code, string title, string query)
    {
        if (code == query)
            return 1;
        if (code.StartsWith(query, StringComparison.Ordinal))
            return 2;
        if (title.StartsWith(query, StringComparison.Ordinal))
            return 3;

        return query.Length > 1 && (title.Contains(" " + query, StringComparison.Ordinal) || title.Contains("-" + query, StringComparison.Ordinal)) ? 4 : 0;
    }

    private static bool IsCancelled(Exception ex, CancellationToken ct)
        => ex is OperationCanceledException && ct.IsCancellationRequested;
}
