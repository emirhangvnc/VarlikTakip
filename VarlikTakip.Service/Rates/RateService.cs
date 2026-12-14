using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Rates;

/// <summary>
/// İnternetten kur güncellemesinin sonucu.
/// </summary>
public sealed record RateRefreshResult(int Updated, int SkippedManual, IReadOnlyList<string> Sources, IReadOnlyList<string> Errors);

/// <summary>
/// Kur kayıtlarını yönetir ve internetten günceller.
/// </summary>
public interface IRateService
{
    /// <summary>
    /// Tüm kur kayıtlarını yeniden eskiye getirir.
    /// </summary>
    Task<List<Rate>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Birimin o günkü kurunu ekler ya da değiştirir.
    /// </summary>
    Task SetAsync(AssetUnit unit, DateOnly date, decimal tryValue, RateSource source, CancellationToken ct = default);

    /// <summary>
    /// Kur kaydını siler.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Bugünün kurlarını internetten çeker. Elle girilmiş bugünkü kurlara dokunmaz.
    /// </summary>
    Task<RateRefreshResult> RefreshOnlineAsync(CancellationToken ct = default);
}

/// <summary>
/// <see cref="IRateService"/> uygulaması.
/// </summary>
public sealed class RateService : IRateService
{
    public const string HttpClientName = "rates";

    private readonly IDbContextFactory<VarlikDbContext> _factory;
    private readonly IEnumerable<IRateProvider> _providers;

    public RateService(IDbContextFactory<VarlikDbContext> factory, IEnumerable<IRateProvider> providers)
    {
        _factory = factory;
        _providers = providers;
    }

    public async Task<List<Rate>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Rates.AsNoTracking()
            .OrderByDescending(r => r.Date).ThenBy(r => r.Unit)
            .ToListAsync(ct);
    }

    public async Task SetAsync(AssetUnit unit, DateOnly date, decimal tryValue, RateSource source, CancellationToken ct = default)
    {
        if (unit == AssetUnit.Try)
            throw new InvalidOperationException("TL için kur girilmez.");
        if (tryValue <= 0)
            throw new InvalidOperationException("Kur sıfırdan büyük olmalı.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var existing = await db.Rates.FirstOrDefaultAsync(r => r.Unit == unit && r.Date == date, ct);

        if (existing is null)
        {
            db.Rates.Add(new Rate { Unit = unit, Date = date, TryValue = tryValue, Source = source, UpdatedAt = DateTime.Now });
        }
        else
        {
            existing.TryValue = tryValue;
            existing.Source = source;
            existing.UpdatedAt = DateTime.Now;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.Rates.Where(r => r.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task<RateRefreshResult> RefreshOnlineAsync(CancellationToken ct = default)
    {
        var fetched = new Dictionary<AssetUnit, decimal>();
        var sources = new List<string>();
        var errors = new List<string>();

        foreach (var provider in _providers)
        {
            try
            {
                var values = await FetchWithRetryAsync(provider, ct);
                var added = 0;
                foreach (var (unit, value) in values)
                {
                    if (fetched.TryAdd(unit, value))
                        added++;
                }

                if (added > 0)
                    sources.Add(provider.Name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                errors.Add($"{provider.Name}: {ex.Message}");
            }
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        int updated = 0, skipped = 0;

        await using var db = await _factory.CreateDbContextAsync(ct);
        var existing = await db.Rates.Where(r => r.Date == today).ToDictionaryAsync(r => r.Unit, ct);

        foreach (var (unit, value) in fetched)
        {
            if (existing.TryGetValue(unit, out var rate))
            {
                if (rate.Source == RateSource.Manual)
                {
                    skipped++;
                    continue;
                }

                rate.TryValue = value;
                rate.UpdatedAt = DateTime.Now;
            }
            else
            {
                db.Rates.Add(new Rate { Unit = unit, Date = today, TryValue = value, Source = RateSource.Online, UpdatedAt = DateTime.Now });
            }

            updated++;
        }

        await db.SaveChangesAsync(ct);
        return new RateRefreshResult(updated, skipped, sources, errors);
    }

    private static async Task<IReadOnlyDictionary<AssetUnit, decimal>> FetchWithRetryAsync(IRateProvider provider, CancellationToken ct)
    {
        const int attempts = 3;
        for (var i = 1; ; i++)
        {
            try
            {
                return await provider.FetchAsync(ct);
            }
            catch (HttpRequestException) when (i < attempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(i), ct);
            }
        }
    }
}
