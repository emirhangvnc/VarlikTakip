namespace VarlikTakip.Service.Movements;

/// <summary>
/// Aynı gün değer güncellemesi de varsa hareketin ondan önce mi sonra mı sayılacağı.
/// </summary>
public enum RevaluationOrder
{
    /// <summary>
    /// Yeni hareket günün sonuna eklenir, var olan hareket yerinde kalır.
    /// </summary>
    Keep,

    /// <summary>
    /// Girilen değer bu hareketi zaten içeriyor; bakiye değişmez.
    /// </summary>
    Before,

    /// <summary>
    /// Hareket, değer girildikten sonra yapıldı; bakiyeye ayrıca işlenir.
    /// </summary>
    After
}
