using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Portfolio;

/// <summary>
/// Bir varlığın belirli andaki miktarı ve içine konan paranın TL maliyeti.
/// </summary>
public sealed class Position
{
    public decimal Quantity { get; set; }

    public decimal CostTry { get; set; }
}

/// <summary>
/// Hareketleri tarih sırasıyla oynatarak bakiye, maliyet, değer güncelleme farkı ve dönem akışlarını hesaplar.
/// Veritabanına dokunmaz; tüm hesaplar bellekte yapılır.
/// </summary>
public sealed class Ledger
{
    private readonly IReadOnlyDictionary<int, Asset> _assets;
    private readonly IReadOnlyList<Movement> _movements;
    private readonly Dictionary<int, decimal> _revaluationDeltas = new();

    public Ledger(IEnumerable<Asset> assets, IEnumerable<Movement> movements, RateTable rates)
    {
        _assets = assets.ToDictionary(a => a.Id);
        _movements = movements.OrderBy(m => m.Date).ThenBy(m => m.Id).ToList();
        Rates = rates;
        Replay(DateOnly.MaxValue, _revaluationDeltas);
    }

    public RateTable Rates { get; }

    public IReadOnlyDictionary<int, Asset> Assets => _assets;

    public IReadOnlyList<Movement> Movements => _movements;

    /// <summary>
    /// Değer güncelleme hareketlerinin önceki bakiyeye göre farkı (varlığın kendi biriminde).
    /// </summary>
    public IReadOnlyDictionary<int, decimal> RevaluationDeltas => _revaluationDeltas;

    /// <summary>
    /// Verilen günün sonundaki tüm varlık pozisyonları.
    /// </summary>
    public Dictionary<int, Position> PositionsAt(DateOnly date) => Replay(date, null);

    /// <summary>
    /// Pozisyonun verilen gündeki TL değeri.
    /// </summary>
    public decimal ValueTry(Asset asset, Position position, DateOnly date)
        => position.Quantity * Rates.Get(asset.Unit, date);

    /// <summary>
    /// Verilen günün sonundaki toplam varlık (TL).
    /// </summary>
    public decimal NetWorthAt(DateOnly date)
    {
        var positions = PositionsAt(date);
        return positions.Sum(p => ValueTry(_assets[p.Key], p.Value, date));
    }

    /// <summary>
    /// Hareketin TL karşılığı. Transferde TL tarafı varsa gerçekten ödenen/alınan TL esas alınır.
    /// </summary>
    public decimal MovementValueTry(Movement m)
    {
        var source = Asset(m.SourceAssetId);
        var target = Asset(m.TargetAssetId);

        switch (m.Type)
        {
            case MovementType.Transfer:
                if (source?.Unit == AssetUnit.Try)
                    return m.Amount;
                if (target?.Unit == AssetUnit.Try)
                    return m.TargetAmount ?? m.Amount;
                if (m.CostTry is > 0)
                    return m.CostTry.Value;
                return source is null ? 0 : m.Amount * Rates.Get(source.Unit, m.Date);

            case MovementType.Opening:
            case MovementType.Income:
                if (target is null)
                    return 0;
                if (target.Unit == AssetUnit.Try)
                    return m.Amount;
                var rate = Rates.Get(target.Unit, m.Date);
                return rate > 0 ? m.Amount * rate : m.CostTry ?? 0;

            case MovementType.Expense:
                if (source is null)
                    return 0;
                return m.Amount * Rates.Get(source.Unit, m.Date);

            case MovementType.Revaluation:
                if (target is null || !_revaluationDeltas.TryGetValue(m.Id, out var delta))
                    return 0;
                return delta * Rates.Get(target.Unit, m.Date);

            default:
                return 0;
        }
    }

    /// <summary>
    /// Transfer işlem ücretinin TL karşılığı; ücret yoksa 0.
    /// </summary>
    public decimal FeeValueTry(Movement m)
    {
        if (m.Type != MovementType.Transfer || m.Fee is not > 0)
            return 0;
        var source = Asset(m.SourceAssetId);
        return source is null ? 0 : m.Fee.Value * Rates.Get(source.Unit, m.Date);
    }

    /// <summary>
    /// [from, to] aralığında varlıklara giren (+) ve çıkan (−) paranın TL toplamı. Değer güncelleme akış sayılmaz.
    /// </summary>
    public Dictionary<int, decimal> FlowsBetween(DateOnly from, DateOnly to)
    {
        var flows = new Dictionary<int, decimal>();

        foreach (var m in _movements)
        {
            if (m.Date < from || m.Date > to || m.Type == MovementType.Revaluation)
                continue;

            var value = MovementValueTry(m);

            if (m.Type is MovementType.Opening or MovementType.Income or MovementType.Transfer && m.TargetAssetId is int t)
                flows[t] = flows.GetValueOrDefault(t) + value;

            if (m.Type is MovementType.Expense or MovementType.Transfer && m.SourceAssetId is int s)
                flows[s] = flows.GetValueOrDefault(s) - value - FeeValueTry(m);
        }

        return flows;
    }

    private Asset? Asset(int? id) => id is int i && _assets.TryGetValue(i, out var a) ? a : null;

    private Dictionary<int, Position> Replay(DateOnly until, Dictionary<int, decimal>? deltas)
    {
        var positions = _assets.Keys.ToDictionary(id => id, _ => new Position());

        foreach (var m in _movements)
        {
            if (m.Date > until)
                break;

            var source = m.SourceAssetId is int s ? positions.GetValueOrDefault(s) : null;
            var target = m.TargetAssetId is int t ? positions.GetValueOrDefault(t) : null;

            switch (m.Type)
            {
                case MovementType.Opening:
                case MovementType.Income:
                    if (target is not null)
                        AddIn(target, m.Amount, m.CostTry ?? MovementValueSafe(m));
                    break;

                case MovementType.Expense:
                    if (source is not null)
                        TakeOut(source, m.Amount);
                    break;

                case MovementType.Transfer:
                    if (source is not null)
                        TakeOut(source, m.Amount + (m.Fee ?? 0));
                    if (target is not null)
                        AddIn(target, m.TargetAmount ?? m.Amount, MovementValueSafe(m));
                    break;

                case MovementType.Revaluation:
                    if (target is not null)
                    {
                        if (deltas is not null)
                            deltas[m.Id] = m.Amount - target.Quantity;
                        target.Quantity = m.Amount;
                    }
                    break;
            }
        }

        return positions;
    }

    private decimal MovementValueSafe(Movement m)
        => m.Type == MovementType.Revaluation ? 0 : MovementValueTry(m);

    private static void AddIn(Position position, decimal quantity, decimal costTry)
    {
        position.Quantity += quantity;
        position.CostTry += costTry;
    }

    private static void TakeOut(Position position, decimal quantity)
    {
        var ratio = position.Quantity > 0 ? Math.Min(quantity / position.Quantity, 1m) : 1m;
        position.CostTry = Math.Round(position.CostTry - position.CostTry * ratio, 6);
        position.Quantity -= quantity;
    }
}
