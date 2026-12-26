using System.ComponentModel.DataAnnotations.Schema;
using VarlikTakip.Data.Entities.Base;

namespace VarlikTakip.Data.Entities;

/// <summary>
/// Haberleri ve KAP bildirimleri izlenen hisse. Varlıklarla ve hesaplamalarla ilgisi yoktur.
/// </summary>
[Table("WatchedStocks")]
public class WatchedStock : BaseEntity
{
    public string Code { get; set; } = null!;

    public string Title { get; set; } = null!;

    /// <summary>
    /// Şirketin KAP'taki kimliği; bildirimler bununla sorgulanır.
    /// </summary>
    public string MemberOid { get; set; } = null!;

    /// <summary>
    /// Haber başlıklarında kodun yanında aranan ad (örnek: Fenerbahçe).
    /// </summary>
    public string NewsName { get; set; } = null!;

    /// <summary>
    /// KAP'ın en son başarıyla sorgulandığı an; ilk sorguya kadar boştur.
    /// </summary>
    public DateTime? KapCheckedAt { get; set; }

    public DateTime? NewsCheckedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
