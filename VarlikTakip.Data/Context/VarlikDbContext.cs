using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Entities;

namespace VarlikTakip.Data.Context;

/// <summary>
/// Uygulamanın SQLite veritabanı bağlamı.
/// </summary>
public class VarlikDbContext : DbContext
{
    public VarlikDbContext(DbContextOptions<VarlikDbContext> options)
        : base(options)
    {
    }

    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Movement> Movements => Set<Movement>();

    public DbSet<Rate> Rates => Set<Rate>();

    public DbSet<RecurringTemplate> RecurringTemplates => Set<RecurringTemplate>();

    public DbSet<WatchedStock> WatchedStocks => Set<WatchedStock>();

    public DbSet<WatchItem> WatchItems => Set<WatchItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Category>(e =>
        {
            e.HasIndex(x => new { x.Type, x.Name }).IsUnique();
        });

        modelBuilder.Entity<Movement>(e =>
        {
            e.HasIndex(x => x.Date);

            e.HasOne(x => x.SourceAsset)
                .WithMany()
                .HasForeignKey(x => x.SourceAssetId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.TargetAsset)
                .WithMany()
                .HasForeignKey(x => x.TargetAssetId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Category)
                .WithMany()
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(x => x.Template)
                .WithMany()
                .HasForeignKey(x => x.TemplateId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RecurringTemplate>(e =>
        {
            e.HasOne(x => x.Asset)
                .WithMany()
                .HasForeignKey(x => x.AssetId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(x => x.Category)
                .WithMany()
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Rate>(e =>
        {
            e.HasIndex(x => new { x.Unit, x.Date }).IsUnique();
        });

        modelBuilder.Entity<WatchedStock>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<WatchItem>(e =>
        {
            e.HasIndex(x => new { x.StockId, x.Source, x.ExternalId }).IsUnique();

            e.HasOne(x => x.Stock)
                .WithMany()
                .HasForeignKey(x => x.StockId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
