using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Tek bir para hareketi. Kaynak varlıktan <see cref="Amount"/> çıkar, hedef varlığa giriş yapılır.
/// Değer güncellemesinde <see cref="Amount"/> hedef varlığın yeni toplam bakiyesidir.
/// </summary>
[Table("Movements")]
public class Movement : BaseEntity
{
    public DateOnly Date { get; set; }

    public MovementType Type { get; set; }

    public int? SourceAssetId { get; set; }

    public Asset? SourceAsset { get; set; }

    public int? TargetAssetId { get; set; }

    public Asset? TargetAsset { get; set; }

    public decimal Amount { get; set; }

    public decimal? TargetAmount { get; set; }

    public decimal? CostTry { get; set; }

    /// <summary>
    /// Transferde kaynaktan ayrıca kesilen işlem ücreti (kaynak biriminde). Gider sayılır.
    /// </summary>
    public decimal? Fee { get; set; }

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public int? TemplateId { get; set; }

    public RecurringTemplate? Template { get; set; }

    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
