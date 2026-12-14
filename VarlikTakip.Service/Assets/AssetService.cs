using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;

namespace VarlikTakip.Service.Assets;

/// <summary>
/// Varlık (hesap) kayıtlarını yönetir.
/// </summary>
public interface IAssetService
{
    /// <summary>
    /// Varlıkları sıralı getirir.
    /// </summary>
    Task<List<Asset>> GetAllAsync(bool includeArchived = false, CancellationToken ct = default);

    /// <summary>
    /// Yeni varlığı ekler ya da var olanı günceller.
    /// </summary>
    Task SaveAsync(Asset asset, CancellationToken ct = default);

    /// <summary>
    /// Hareketi olmayan varlığı siler; hareketi varsa arşivler. Silindiyse true döner.
    /// </summary>
    Task<bool> DeleteOrArchiveAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Varlığı arşive alır ya da arşivden çıkarır.
    /// </summary>
    Task SetArchivedAsync(int id, bool archived, CancellationToken ct = default);

    /// <summary>
    /// Varlığın hareket sayısını ve bunlardan kaçının başka bir varlıkla transfer olduğunu döner.
    /// </summary>
    Task<(int Movements, int Transfers)> CountUsageAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Varlığı ona dokunan tüm hareketlerle birlikte kalıcı olarak siler.
    /// </summary>
    Task DeletePermanentlyAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IAssetService"/> uygulaması.
/// </summary>
public sealed class AssetService : IAssetService
{
    private readonly IDbContextFactory<VarlikDbContext> _factory;

    public AssetService(IDbContextFactory<VarlikDbContext> factory) => _factory = factory;

    public async Task<List<Asset>> GetAllAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Assets.AsNoTracking()
            .Where(a => includeArchived || !a.IsArchived)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Kind).ThenBy(a => a.Name)
            .ToListAsync(ct);
    }

    public async Task SaveAsync(Asset asset, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(asset.Name))
            throw new InvalidOperationException("Varlık adı boş olamaz.");

        asset.Name = asset.Name.Trim();

        await using var db = await _factory.CreateDbContextAsync(ct);

        if (asset.Id == 0)
        {
            db.Assets.Add(asset);
        }
        else
        {
            var existing = await db.Assets.FirstAsync(a => a.Id == asset.Id, ct);
            var used = await db.Movements.AnyAsync(m => m.SourceAssetId == asset.Id || m.TargetAssetId == asset.Id, ct);
            if (used && existing.Unit != asset.Unit)
                throw new InvalidOperationException("Hareketi olan bir varlığın birimi değiştirilemez.");

            existing.Name = asset.Name;
            existing.Kind = asset.Kind;
            existing.Unit = asset.Unit;
            existing.Note = asset.Note;
            existing.SortOrder = asset.SortOrder;
            existing.IsArchived = asset.IsArchived;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> DeleteOrArchiveAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null)
            return true;

        var used = await db.Movements.AnyAsync(m => m.SourceAssetId == id || m.TargetAssetId == id, ct);
        if (used)
        {
            asset.IsArchived = true;
            await db.SaveChangesAsync(ct);
            return false;
        }

        db.Assets.Remove(asset);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task SetArchivedAsync(int id, bool archived, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var asset = await db.Assets.FirstAsync(a => a.Id == id, ct);
        asset.IsArchived = archived;
        await db.SaveChangesAsync(ct);
    }

    public async Task<(int Movements, int Transfers)> CountUsageAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var used = db.Movements.Where(m => m.SourceAssetId == id || m.TargetAssetId == id);
        var movements = await used.CountAsync(ct);
        var transfers = await used.CountAsync(m => m.SourceAssetId != null && m.TargetAssetId != null, ct);
        return (movements, transfers);
    }

    public async Task DeletePermanentlyAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await db.Movements.Where(m => m.SourceAssetId == id || m.TargetAssetId == id).ExecuteDeleteAsync(ct);
        await db.RecurringTemplates.Where(t => t.AssetId == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssetId, (int?)null), ct);
        await db.Assets.Where(a => a.Id == id).ExecuteDeleteAsync(ct);

        await tx.CommitAsync(ct);
    }
}
