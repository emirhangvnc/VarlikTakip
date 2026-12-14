using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;

namespace VarlikTakip.Service.Templates;

/// <summary>
/// Tekrarlayan gider şablonlarını (abonelik, fatura, kira) yönetir.
/// </summary>
public interface ITemplateService
{
    /// <summary>
    /// Şablonları varlık ve kategorisiyle birlikte getirir.
    /// </summary>
    Task<List<RecurringTemplate>> GetAllAsync(bool onlyActive = false, CancellationToken ct = default);

    /// <summary>
    /// Şablonu ekler ya da günceller.
    /// </summary>
    Task SaveAsync(RecurringTemplate template, CancellationToken ct = default);

    /// <summary>
    /// Şablonu siler; bağlı hareketler şablonsuz kalır.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// <see cref="ITemplateService"/> uygulaması.
/// </summary>
public sealed class TemplateService : ITemplateService
{
    private readonly IDbContextFactory<VarlikDbContext> _factory;

    public TemplateService(IDbContextFactory<VarlikDbContext> factory) => _factory = factory;

    public async Task<List<RecurringTemplate>> GetAllAsync(bool onlyActive = false, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.RecurringTemplates.AsNoTracking()
            .Include(t => t.Asset)
            .Include(t => t.Category)
            .Where(t => !onlyActive || t.IsActive)
            .OrderBy(t => t.DayOfMonth).ThenBy(t => t.Name)
            .ToListAsync(ct);
    }

    public async Task SaveAsync(RecurringTemplate template, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(template.Name))
            throw new InvalidOperationException("Şablon adı boş olamaz.");
        if (template.Amount <= 0)
            throw new InvalidOperationException("Tutar sıfırdan büyük olmalı.");

        template.Name = template.Name.Trim();
        template.DayOfMonth = Math.Clamp(template.DayOfMonth, 1, 31);

        await using var db = await _factory.CreateDbContextAsync(ct);

        if (template.Id == 0)
        {
            db.RecurringTemplates.Add(new RecurringTemplate
            {
                Name = template.Name,
                Amount = template.Amount,
                DayOfMonth = template.DayOfMonth,
                AssetId = template.AssetId,
                CategoryId = template.CategoryId,
                IsActive = template.IsActive
            });
        }
        else
        {
            var existing = await db.RecurringTemplates.FirstAsync(t => t.Id == template.Id, ct);
            existing.Name = template.Name;
            existing.Amount = template.Amount;
            existing.DayOfMonth = template.DayOfMonth;
            existing.AssetId = template.AssetId;
            existing.CategoryId = template.CategoryId;
            existing.IsActive = template.IsActive;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var template = await db.RecurringTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (template is null)
            return;

        await db.Movements.Where(m => m.TemplateId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.TemplateId, (int?)null), ct);

        db.RecurringTemplates.Remove(template);
        await db.SaveChangesAsync(ct);
    }
}
