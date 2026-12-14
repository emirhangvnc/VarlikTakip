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

    public async Task SaveAsync(Movement movement, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var assets = await db.Assets.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);
        Normalize(movement, assets);

        if (movement.Id == 0)
        {
            db.Movements.Add(new Movement
            {
                Date = movement.Date,
                Type = movement.Type,
                SourceAssetId = movement.SourceAssetId,
                TargetAssetId = movement.TargetAssetId,
                Amount = movement.Amount,
                TargetAmount = movement.TargetAmount,
                CostTry = movement.CostTry,
                Fee = movement.Fee,
                CategoryId = movement.CategoryId,
                TemplateId = movement.TemplateId,
                Note = movement.Note,
                CreatedAt = DateTime.Now
            });
        }
        else
        {
            var existing = await db.Movements.FirstAsync(m => m.Id == movement.Id, ct);
            existing.Date = movement.Date;
            existing.Type = movement.Type;
            existing.SourceAssetId = movement.SourceAssetId;
            existing.TargetAssetId = movement.TargetAssetId;
            existing.Amount = movement.Amount;
            existing.TargetAmount = movement.TargetAmount;
            existing.CostTry = movement.CostTry;
            existing.Fee = movement.Fee;
            existing.CategoryId = movement.CategoryId;
            existing.TemplateId = movement.TemplateId;
            existing.Note = movement.Note;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.Movements.Where(m => m.Id == id).ExecuteDeleteAsync(ct);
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
