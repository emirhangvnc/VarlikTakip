using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Takip edilen hisseye ait tek bir KAP bildirimi ya da haber başlığı. İçerik saklanmaz, yalnızca bağlantısı tutulur.
/// </summary>
[Table("WatchItems")]
public class WatchItem : BaseEntity
{
    public int StockId { get; set; }

    public WatchedStock Stock { get; set; } = null!;

    public WatchSource Source { get; set; }

    /// <summary>
    /// Kaynağın verdiği kimlik: KAP bildirim numarası ya da haber kimliği.
    /// </summary>
    public string ExternalId { get; set; } = null!;

    public string Title { get; set; } = null!;

    /// <summary>
    /// Bildirimi gönderen şirket ya da haberi yayınlayan site.
    /// </summary>
    public string Publisher { get; set; } = null!;

    public string? Detail { get; set; }

    public string Url { get; set; } = null!;

    public DateTime PublishedAt { get; set; }

    /// <summary>
    /// Takip sayfası açılana kadar "yeni" sayılır.
    /// </summary>
    public bool IsNew { get; set; }
}
