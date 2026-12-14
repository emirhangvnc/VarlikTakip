using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Abonelik/fatura gibi her ay tekrar eden gider şablonu. Otomatik düşmez; beklenen ödeme olarak listelenir
/// ve gider girerken hazır şablon olarak seçilebilir.
/// </summary>
[Table("RecurringTemplates")]
public class RecurringTemplate : BaseEntity
{
    public string Name { get; set; } = null!;

    public decimal Amount { get; set; }

    public int DayOfMonth { get; set; } = 1;

    public int? AssetId { get; set; }

    public Asset? Asset { get; set; }

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public bool IsActive { get; set; } = true;
}
