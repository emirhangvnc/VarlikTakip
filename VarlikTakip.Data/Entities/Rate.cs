using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Bir birimin belirli bir gündeki TL karşılığı. Her birim için günde tek kayıt tutulur.
/// </summary>
[Table("Rates")]
public class Rate : BaseEntity
{
    public AssetUnit Unit { get; set; }

    public DateOnly Date { get; set; }

    public decimal TryValue { get; set; }

    public RateSource Source { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
