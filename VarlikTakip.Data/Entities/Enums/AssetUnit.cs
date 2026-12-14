namespace VarlikTakip.Data.Entities.Enums;

/// <summary>
/// Varlığın miktarının tutulduğu birim. TL dışındaki birimler kurla TL'ye çevrilir.
/// </summary>
public enum AssetUnit
{
    Try = 0,

    Usd = 1,

    Eur = 2,

    Gbp = 3,

    GramGold = 10,

    QuarterGold = 11,

    HalfGold = 12,

    FullGold = 13,

    RepublicGold = 14,

    GramSilver = 20
}
