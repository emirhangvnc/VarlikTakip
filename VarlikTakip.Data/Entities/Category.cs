using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Kullanıcının oluşturduğu gelir/gider kategorisi ve isteğe bağlı aylık bütçesi.
/// </summary>
[Table("Categories")]
public class Category : BaseEntity
{
    public string Name { get; set; } = null!;

    public CategoryType Type { get; set; }

    public decimal? MonthlyBudget { get; set; }

    public bool IsArchived { get; set; }
}
