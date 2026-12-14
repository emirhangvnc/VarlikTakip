using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Portfolio;

/// <summary>
/// Birimlerin tarihe göre TL kurlarını bellekte tutar. Kur kaydı olmayan birimler için
/// alım/satım hareketlerindeki fiyat kullanılır.
/// </summary>
public sealed class RateTable
{
    private readonly Dictionary<AssetUnit, List<(DateOnly Date, decimal Value)>> _series = new();
    private readonly HashSet<AssetUnit> _implied = new();

    private RateTable()
    {
    }

    /// <summary>
    /// Kur kayıtlarından ve hareketlerden tabloyu kurar.
    /// </summary>
    public static RateTable Build(IEnumerable<Rate> rates, IEnumerable<Movement> movements, IReadOnlyDictionary<int, Asset> assets)
    {
        var table = new RateTable();

        foreach (var group in rates.Where(r => r.TryValue > 0).GroupBy(r => r.Unit))
            table._series[group.Key] = group.OrderBy(r => r.Date).Select(r => (r.Date, r.TryValue)).ToList();

        var implied = new Dictionary<AssetUnit, List<(DateOnly, decimal)>>();
        foreach (var m in movements)
        {
            if (TryImplied(m, assets, out var unit, out var price) && !table._series.ContainsKey(unit))
            {
                if (!implied.TryGetValue(unit, out var list))
                    implied[unit] = list = new List<(DateOnly, decimal)>();
                list.Add((m.Date, price));
            }
        }

        foreach (var (unit, list) in implied)
        {
            table._series[unit] = list.OrderBy(p => p.Item1).ToList();
            table._implied.Add(unit);
        }

        return table;
    }

    /// <summary>
    /// Birimin verilen gündeki TL kuru; o günden önce kayıt yoksa ilk kayıt, hiç yoksa 0 döner.
    /// </summary>
    public decimal Get(AssetUnit unit, DateOnly date)
    {
        if (unit == AssetUnit.Try)
            return 1m;

        if (!_series.TryGetValue(unit, out var list) || list.Count == 0)
            return 0m;

        int lo = 0, hi = list.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (list[mid].Date <= date)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return found >= 0 ? list[found].Value : list[0].Value;
    }

    /// <summary>
    /// Birim için herhangi bir kur bilgisi var mı.
    /// </summary>
    public bool Has(AssetUnit unit) => unit == AssetUnit.Try || _series.ContainsKey(unit);

    /// <summary>
    /// Kurun kayıt yerine hareket fiyatlarından türetilip türetilmediği.
    /// </summary>
    public bool IsImplied(AssetUnit unit) => _implied.Contains(unit);

    private static bool TryImplied(Movement m, IReadOnlyDictionary<int, Asset> assets, out AssetUnit unit, out decimal price)
    {
        unit = AssetUnit.Try;
        price = 0;

        var source = m.SourceAssetId is int s && assets.TryGetValue(s, out var sa) ? sa : null;
        var target = m.TargetAssetId is int t && assets.TryGetValue(t, out var ta) ? ta : null;

        if (m.Type == MovementType.Transfer && source is not null && target is not null)
        {
            var received = m.TargetAmount ?? m.Amount;
            if (source.Unit == AssetUnit.Try && target.Unit != AssetUnit.Try && received > 0)
            {
                unit = target.Unit;
                price = m.Amount / received;
                return true;
            }

            if (source.Unit != AssetUnit.Try && target.Unit == AssetUnit.Try && m.Amount > 0)
            {
                unit = source.Unit;
                price = received / m.Amount;
                return true;
            }
        }

        if (m.Type is MovementType.Opening or MovementType.Income && target is not null
            && target.Unit != AssetUnit.Try && m.CostTry is > 0 && m.Amount > 0)
        {
            unit = target.Unit;
            price = m.CostTry.Value / m.Amount;
            return true;
        }

        return false;
    }
}
