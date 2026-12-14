namespace VarlikTakip.Data.Entities.Base;

/// <summary>
/// Kimlik alanı olan tüm tabloların ortak tabanı.
/// </summary>
/// <typeparam name="TKey">Birincil anahtar tipi.</typeparam>
public abstract class BaseEntity<TKey>
{
    public TKey Id { get; set; } = default!;
}

/// <summary>
/// Tamsayı anahtarlı tablo tabanı.
/// </summary>
public abstract class BaseEntity : BaseEntity<int>
{
}
