using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Movements;

/// <summary>
/// Gelir, gider, transfer ve değer güncelleme hareketlerini yönetir.
/// </summary>
public interface IMovementService
{
    /// <summary>
    /// Tüm hareketleri ilişkileriyle birlikte, yeniden eskiye getirir.
    /// </summary>
    Task<List<Movement>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Hareketi doğrular, ekler ya da günceller.
    /// </summary>
    Task SaveAsync(Movement movement, CancellationToken ct = default);

    /// <summary>
    /// Aynı güne ait bir hareketi ya da onun parçalarını tek seferde kaydeder. Var olan hareket parçalanıyorsa
    /// ilk parça onun yerine geçer, diğerleri hemen arkasına eklenir.
    /// </summary>
    Task SaveAsync(IReadOnlyList<Movement> parts, RevaluationOrder order, CancellationToken ct = default);

    /// <summary>
    /// Hareketi kalıcı olarak siler.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IMovementService"/> uygulaması.
/// </summary>
public sealed class MovementService : IMovementService
{
    private readonly IDbContextFactory<VarlikDbContext> _factory;

    public MovementService(IDbContextFactory<VarlikDbContext> factory) => _factory = factory;

    public async Task<List<Movement>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Movements.AsNoTracking()
            .Include(m => m.SourceAsset)
            .Include(m => m.TargetAsset)
            .Include(m => m.Category)
            .Include(m => m.Template)
            .OrderByDescending(m => m.Date).ThenByDescending(m => m.Id)
            .ToListAsync(ct);
    }

    public Task SaveAsync(Movement movement, CancellationToken ct = default)
        => SaveAsync([movement], RevaluationOrder.Keep, ct);

    public async Task SaveAsync(IReadOnlyList<Movement> parts, RevaluationOrder order, CancellationToken ct = default)
    {
        if (parts.Count == 0)
            return;
        if (parts.Any(p => p.Date != parts[0].Date))
            throw new InvalidOperationException("Parçaların tarihi aynı olmalı.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var assets = await db.Assets.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);
        var isNew = parts[0].Id == 0;
        var saved = new List<Movement>();

        foreach (var part in parts)
        {
            Normalize(part, assets);

            Movement entity;
            if (part.Id == 0)
            {
                entity = new Movement { CreatedAt = DateTime.Now };
                db.Movements.Add(entity);
            }
            else
            {
                entity = await db.Movements.FirstAsync(m => m.Id == part.Id, ct);
            }

            Copy(part, entity);
            await db.SaveChangesAsync(ct);
            saved.Add(entity);
        }

        await PlaceInDayAsync(db, saved, isNew, order, ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.Movements.Where(m => m.Id == id).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Aynı günün hareketleri numara sırasıyla işlenir. Kaydedilenleri gün içindeki doğru yere koyar;
    /// arkalarında kalması gereken hareketler aynı içerikle yeniden eklenerek yeni numara alır.
    /// </summary>
    private static async Task PlaceInDayAsync(VarlikDbContext db, List<Movement> saved, bool isNew, RevaluationOrder order, CancellationToken ct)
    {
        var date = saved[0].Date;
        var savedIds = saved.Select(m => m.Id).ToHashSet();
        var day = (await db.Movements.Where(m => m.Date == date).OrderBy(m => m.Id).ToListAsync(ct))
            .Where(m => !savedIds.Contains(m.Id))
            .ToList();

        var index = isNew ? day.Count : day.Count(m => m.Id < saved[0].Id);

        var touched = saved.SelectMany(m => new[] { m.SourceAssetId, m.TargetAssetId }).OfType<int>().ToHashSet();
        var revaluations = day
            .Select((m, i) => (Movement: m, Index: i))
            .Where(x => x.Movement.Type == MovementType.Revaluation && x.Movement.TargetAssetId is int id && touched.Contains(id))
            .GroupBy(x => x.Movement.TargetAssetId)
            .Select(g => g.Max(x => x.Index))
            .ToList();

        if (revaluations.Count > 0 && order == RevaluationOrder.Before)
            index = Math.Min(index, revaluations.Min());
        else if (revaluations.Count > 0 && order == RevaluationOrder.After)
            index = Math.Max(index, revaluations.Max() + 1);

        day.InsertRange(index, saved);

        var lastId = 0;
        foreach (var movement in day)
        {
            if (movement.Id > lastId)
            {
                lastId = movement.Id;
                continue;
            }

            var moved = new Movement { CreatedAt = movement.CreatedAt };
            Copy(movement, moved);
            db.Movements.Remove(movement);
            db.Movements.Add(moved);
            await db.SaveChangesAsync(ct);
            lastId = moved.Id;
        }
    }

    private static void Copy(Movement from, Movement to)
    {
        to.Date = from.Date;
        to.Type = from.Type;
        to.SourceAssetId = from.SourceAssetId;
        to.TargetAssetId = from.TargetAssetId;
        to.Amount = from.Amount;
        to.TargetAmount = from.TargetAmount;
        to.CostTry = from.CostTry;
        to.Fee = from.Fee;
        to.CategoryId = from.CategoryId;
        to.TemplateId = from.TemplateId;
        to.Note = from.Note;
    }

    /// <summary>
    /// Hareket tipine göre gereksiz alanları temizler ve zorunlu alanları denetler.
    /// </summary>
    public static void Normalize(Movement m, IReadOnlyDictionary<int, Asset> assets)
    {
        m.Note = string.IsNullOrWhiteSpace(m.Note) ? null : m.Note.Trim();

        switch (m.Type)
        {
            case MovementType.Opening:
            case MovementType.Income:
                m.Fee = null;
                m.SourceAssetId = null;
                m.TargetAmount = null;
                Require(m.TargetAssetId, assets, "Paranın gireceği varlığı seçin.");
                RequirePositive(m.Amount);
                m.TemplateId = null;
                if (m.Type == MovementType.Opening)
                    m.CategoryId = null;
                if (assets[m.TargetAssetId!.Value].Unit == AssetUnit.Try)
                    m.CostTry = null;
                break;

            case MovementType.Expense:
                m.Fee = null;
                m.TargetAssetId = null;
                m.TargetAmount = null;
                m.CostTry = null;
                Require(m.SourceAssetId, assets, "Paranın çıkacağı varlığı seçin.");
                RequirePositive(m.Amount);
                break;

            case MovementType.Transfer:
                m.TemplateId = null;
                if (m.Fee < 0)
                    throw new InvalidOperationException("İşlem ücreti negatif olamaz.");
                if (m.Fee is not > 0)
                {
                    m.Fee = null;
                    m.CategoryId = null;
                }
                Require(m.SourceAssetId, assets, "Paranın çıkacağı varlığı seçin.");
                Require(m.TargetAssetId, assets, "Paranın gireceği varlığı seçin.");
                if (m.SourceAssetId == m.TargetAssetId)
                    throw new InvalidOperationException("Kaynak ve hedef varlık aynı olamaz.");
                RequirePositive(m.Amount);
                if (assets[m.SourceAssetId!.Value].Unit == assets[m.TargetAssetId!.Value].Unit)
                {
                    m.TargetAmount = null;
                    m.CostTry = null;
                }
                else
                {
                    if (m.TargetAmount is not > 0)
                        throw new InvalidOperationException("Birimler farklı: hedefe giren miktarı da yazın.");
                    if (assets[m.SourceAssetId.Value].Unit == AssetUnit.Try || assets[m.TargetAssetId.Value].Unit == AssetUnit.Try)
                        m.CostTry = null;
                }
                break;

            case MovementType.Revaluation:
                m.Fee = null;
                m.SourceAssetId = null;
                m.TargetAmount = null;
                m.CostTry = null;
                m.CategoryId = null;
                m.TemplateId = null;
                Require(m.TargetAssetId, assets, "Değeri güncellenecek varlığı seçin.");
                if (m.Amount < 0)
                    throw new InvalidOperationException("Yeni bakiye negatif olamaz.");
                break;
        }
    }

    private static void Require(int? assetId, IReadOnlyDictionary<int, Asset> assets, string message)
    {
        if (assetId is not int id || !assets.ContainsKey(id))
            throw new InvalidOperationException(message);
    }

    private static void RequirePositive(decimal amount)
    {
        if (amount <= 0)
            throw new InvalidOperationException("Tutar sıfırdan büyük olmalı.");
    }
}
