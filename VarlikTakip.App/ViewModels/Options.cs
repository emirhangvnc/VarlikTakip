using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Açılır listelerde kullanılan değer/etiket çifti.
/// </summary>
public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Açılır listedeki varlık seçeneği.
/// </summary>
public sealed record AssetOption(int? Id, string Name, AssetUnit Unit, AssetKind Kind)
{
    public string Label => Id is null ? Name : $"{Name}  ·  {DisplayNames.Symbol(Unit)}";

    public static AssetOption From(Asset a) => new(a.Id, a.Name, a.Unit, a.Kind);

    public static readonly AssetOption All = new(null, "Tüm varlıklar", AssetUnit.Try, AssetKind.Other);

    public static readonly AssetOption None = new(null, "— Seçilmedi —", AssetUnit.Try, AssetKind.Other);

    public override string ToString() => Label;
}

/// <summary>
/// Açılır listedeki kategori seçeneği.
/// </summary>
public sealed record CategoryOption(int? Id, string Name, CategoryType Type)
{
    public static readonly CategoryOption None = new(null, "— Kategorisiz —", CategoryType.Expense);

    public override string ToString() => Name;
}

/// <summary>
/// Sabit seçenek listeleri.
/// </summary>
public static class Choices
{
    public static IReadOnlyList<Option<AssetKind>> Kinds { get; } =
        Enum.GetValues<AssetKind>().Select(k => new Option<AssetKind>(k, DisplayNames.Kind(k))).ToList();

    public static IReadOnlyList<Option<AssetUnit>> Units { get; } =
        Enum.GetValues<AssetUnit>().Select(u => new Option<AssetUnit>(u, DisplayNames.Unit(u))).ToList();

    public static IReadOnlyList<Option<AssetUnit>> RateUnits { get; } =
        Units.Where(u => u.Value != AssetUnit.Try).ToList();

    public static IReadOnlyList<Option<CategoryType>> CategoryTypes { get; } =
    [
        new(CategoryType.Expense, "Gider"),
        new(CategoryType.Income, "Gelir")
    ];

    public static IReadOnlyList<Option<MovementType?>> MovementTypeFilter { get; } =
        new[] { new Option<MovementType?>(null, "Tüm türler") }
            .Concat(Enum.GetValues<MovementType>().Select(t => new Option<MovementType?>(t, DisplayNames.MovementType(t))))
            .ToList();
}
