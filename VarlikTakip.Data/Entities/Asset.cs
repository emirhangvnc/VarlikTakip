using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Paranın durduğu yer: nakit, banka hesabı, PPF, altın, döviz.
/// </summary>
[Table("Assets")]
public class Asset : BaseEntity
{
    public string Name { get; set; } = null!;

    public AssetKind Kind { get; set; }

    public AssetUnit Unit { get; set; }

    public string? Note { get; set; }

    public int SortOrder { get; set; }

    public bool IsArchived { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
