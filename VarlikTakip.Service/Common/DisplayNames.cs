using System.Globalization;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Common;

/// <summary>
/// Birim, tür ve hareket tiplerinin ekranda görünen Türkçe adları ve sayı biçimleri.
/// </summary>
public static class DisplayNames
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>
    /// Birimin uzun adı.
    /// </summary>
    public static string Unit(AssetUnit unit) => unit switch
    {
        AssetUnit.Try => "Türk Lirası",
        AssetUnit.Usd => "Dolar",
        AssetUnit.Eur => "Euro",
        AssetUnit.Gbp => "Sterlin",
        AssetUnit.GramGold => "Gram altın",
        AssetUnit.QuarterGold => "Çeyrek altın",
        AssetUnit.HalfGold => "Yarım altın",
        AssetUnit.FullGold => "Tam altın",
        AssetUnit.RepublicGold => "Cumhuriyet altını",
        AssetUnit.GramSilver => "Gram gümüş",
        _ => unit.ToString()
    };

    /// <summary>
    /// Miktarın yanına yazılan kısa birim.
    /// </summary>
    public static string Symbol(AssetUnit unit) => unit switch
    {
        AssetUnit.Try => "TL",
        AssetUnit.Usd => "USD",
        AssetUnit.Eur => "EUR",
        AssetUnit.Gbp => "GBP",
        AssetUnit.GramGold => "gr",
        AssetUnit.QuarterGold => "çeyrek",
        AssetUnit.HalfGold => "yarım",
        AssetUnit.FullGold => "tam",
        AssetUnit.RepublicGold => "adet",
        AssetUnit.GramSilver => "gr",
        _ => string.Empty
    };

    /// <summary>
    /// Varlık türünün adı.
    /// </summary>
    public static string Kind(AssetKind kind) => kind switch
    {
        AssetKind.Cash => "Nakit",
        AssetKind.Bank => "Banka",
        AssetKind.Investment => "Yatırım",
        AssetKind.Gold => "Altın",
        AssetKind.Currency => "Döviz",
        _ => "Diğer"
    };

    /// <summary>
    /// Hareket tipinin adı.
    /// </summary>
    public static string MovementType(MovementType type) => type switch
    {
        Data.Entities.Enums.MovementType.Opening => "Açılış",
        Data.Entities.Enums.MovementType.Income => "Gelir",
        Data.Entities.Enums.MovementType.Expense => "Gider",
        Data.Entities.Enums.MovementType.Transfer => "Transfer",
        Data.Entities.Enums.MovementType.Revaluation => "Değer güncelleme",
        _ => type.ToString()
    };

    /// <summary>
    /// Kategori tipinin adı.
    /// </summary>
    public static string CategoryType(CategoryType type)
        => type == Data.Entities.Enums.CategoryType.Income ? "Gelir" : "Gider";

    /// <summary>
    /// TL tutarı "1.234,56 TL" biçiminde yazar.
    /// </summary>
    public static string Money(decimal value) => value.ToString("N2", Culture) + " TL";

    /// <summary>
    /// TL tutarını önünde +/− işaretiyle yazar.
    /// </summary>
    public static string SignedMoney(decimal value)
        => (value > 0 ? "+" : value < 0 ? "−" : string.Empty) + Math.Abs(value).ToString("N2", Culture) + " TL";

    /// <summary>
    /// Birimli miktarı yazar; TL ise para biçimi kullanılır.
    /// </summary>
    public static string Quantity(decimal value, AssetUnit unit)
        => unit == AssetUnit.Try
            ? Money(value)
            : value.ToString("#,0.####", Culture) + " " + Symbol(unit);

    /// <summary>
    /// Yüzdeyi "%4,25" biçiminde işaretli yazar.
    /// </summary>
    public static string Percent(decimal? value)
        => value is null ? "—" : (value > 0 ? "+" : value < 0 ? "−" : string.Empty) + "%" + Math.Abs(value.Value).ToString("N2", Culture);

    /// <summary>
    /// Ay adını "Aralık 2026" biçiminde yazar.
    /// </summary>
    public static string Month(int year, int month)
        => Culture.DateTimeFormat.GetMonthName(month) + " " + year;
}
