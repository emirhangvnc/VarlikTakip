using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;

namespace VarlikTakip.Service.Categories;

/// <summary>
/// Kullanıcının tanımladığı gelir/gider kategorilerini yönetir.
/// </summary>
public interface ICategoryService
{
    /// <summary>
    /// Kategorileri tipe ve ada göre sıralı getirir.
    /// </summary>
    Task<List<Category>> GetAllAsync(bool includeArchived = false, CancellationToken ct = default);

    /// <summary>
    /// Kategoriyi ekler ya da günceller; aynı tipte aynı ad varsa hata verir.
    /// </summary>
    Task SaveAsync(Category category, CancellationToken ct = default);

    /// <summary>
    /// Kullanılmayan kategoriyi siler; kullanılıyorsa arşivler. Silindiyse true döner.
    /// </summary>
    Task<bool> DeleteOrArchiveAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Kategoriyi kalıcı siler; hareketleri ve şablonları kategorisiz kalır. Etkilenen hareket sayısını döner.
    /// </summary>
    Task<int> DeletePermanentlyAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// <see cref="ICategoryService"/> uygulaması.
/// </summary>
public sealed class CategoryService : ICategoryService
{
    private readonly IDbContextFactory<VarlikDbContext> _factory;

    public CategoryService(IDbContextFactory<VarlikDbContext> factory) => _factory = factory;

    public async Task<List<Category>> GetAllAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Categories.AsNoTracking()
            .Where(c => includeArchived || !c.IsArchived)
            .OrderBy(c => c.Type).ThenBy(c => c.Name)
            .ToListAsync(ct);
    }

    public async Task SaveAsync(Category category, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(category.Name))
            throw new InvalidOperationException("Kategori adı boş olamaz.");

        category.Name = category.Name.Trim();
        if (category.MonthlyBudget is <= 0)
            category.MonthlyBudget = null;

        await using var db = await _factory.CreateDbContextAsync(ct);

        var duplicate = await db.Categories.AsNoTracking().FirstOrDefaultAsync(
            c => c.Id != category.Id && c.Type == category.Type && c.Name == category.Name, ct);
        if (duplicate is not null)
            throw new InvalidOperationException(duplicate.IsArchived
                ? $"\"{category.Name}\" adında arşivde bir kategori var. \"Arşivdekileri göster\" ile açıp arşivden çıkarabilirsin."
                : $"\"{category.Name}\" adında bir kategori zaten var.");

        if (category.Id == 0)
        {
            db.Categories.Add(category);
        }
        else
        {
            var existing = await db.Categories.FirstAsync(c => c.Id == category.Id, ct);
            existing.Name = category.Name;
            existing.Type = category.Type;
            existing.MonthlyBudget = category.MonthlyBudget;
            existing.IsArchived = category.IsArchived;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> DeleteOrArchiveAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
            return true;

        if (await db.Movements.AnyAsync(m => m.CategoryId == id, ct))
        {
            category.IsArchived = true;
            await db.SaveChangesAsync(ct);
            return false;
        }

        db.Categories.Remove(category);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> DeletePermanentlyAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var affected = await db.Movements.Where(m => m.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.CategoryId, (int?)null), ct);
        await db.RecurringTemplates.Where(t => t.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CategoryId, (int?)null), ct);
        await db.Categories.Where(c => c.Id == id).ExecuteDeleteAsync(ct);

        await tx.CommitAsync(ct);
        return affected;
    }
}
