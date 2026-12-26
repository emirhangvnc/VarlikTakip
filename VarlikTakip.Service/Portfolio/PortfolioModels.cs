using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Portfolio;

/// <summary>
/// Bir varlığın güncel miktarı, değeri ve içine konan paraya göre kazancı.
/// </summary>
public sealed record AssetSnapshot(
    Asset Asset,
    decimal Quantity,
    decimal Rate,
    decimal ValueTry,
    decimal CostTry,
    bool RateMissing)
{
    public decimal GainTry => ValueTry - CostTry;

    public decimal? GainPercent => CostTry > 0 ? Math.Round(GainTry / CostTry * 100m, 2) : null;

    public bool TracksGain => Asset.Kind is AssetKind.Investment or AssetKind.Gold or AssetKind.Currency or AssetKind.Other;
}

/// <summary>
/// Ana ekrandaki tür toplamı (Nakit, Banka, Yatırım…).
/// </summary>
public sealed record KindTotal(AssetKind Kind, decimal ValueTry, decimal Share);

/// <summary>
/// Raporda bir kategorinin toplamı ve varsa bütçesi.
/// </summary>
public sealed record CategoryLine(int? CategoryId, string Name, decimal AmountTry, int Count, decimal? Budget)
{
    public decimal? BudgetUsage => Budget is > 0 ? Math.Round(AmountTry / Budget.Value * 100m, 1) : null;

    public bool OverBudget => Budget is > 0 && AmountTry > Budget.Value;
}

/// <summary>
/// Bir varlığın dönem içindeki değer değişiminin para girişinden arındırılmış hâli.
/// </summary>
public sealed record AssetReturnLine(Asset Asset, decimal StartValue, decimal NetFlow, decimal EndValue)
{
    public decimal Return => EndValue - StartValue - NetFlow;

    public decimal? ReturnPercent
    {
        get
        {
            var basis = StartValue + Math.Max(NetFlow, 0);
            return basis > 0 ? Math.Round(Return / basis * 100m, 2) : null;
        }
    }
}

/// <summary>
/// Ay içinde beklenen tekrarlayan ödeme ve ödenip ödenmediği.
/// </summary>
public sealed record UpcomingPayment(RecurringTemplate Template, DateOnly DueDate, bool IsPaid, decimal? PaidAmount);

/// <summary>
/// Bir ayın gelir, gider, getiri ve varlık değişimi özeti.
/// </summary>
public sealed class MonthlyReport
{
    public int Year { get; init; }

    public int Month { get; init; }

    public DateOnly From { get; init; }

    public DateOnly To { get; init; }

    public decimal StartNetWorth { get; init; }

    public decimal EndNetWorth { get; init; }

    public decimal Income { get; init; }

    public decimal Expense { get; init; }

    public decimal Openings { get; init; }

    public decimal Returns { get; init; }

    public decimal NetSavings => Income - Expense;

    public decimal NetWorthChange => EndNetWorth - StartNetWorth;

    public IReadOnlyList<CategoryLine> IncomeLines { get; init; } = [];

    public IReadOnlyList<CategoryLine> ExpenseLines { get; init; } = [];

    public IReadOnlyList<AssetReturnLine> ReturnLines { get; init; } = [];

    public IReadOnlyList<UpcomingPayment> Upcoming { get; init; } = [];
}

/// <summary>
/// Aylık eğilim grafiği için tek nokta.
/// </summary>
public sealed record TrendPoint(int Year, int Month, decimal NetWorth, decimal Income, decimal Expense, decimal Returns);

/// <summary>
/// Bir günün sonundaki toplam varlık.
/// </summary>
public sealed record NetWorthPoint(DateOnly Date, decimal Value);

/// <summary>
/// Ana ekranın ihtiyaç duyduğu tüm özet.
/// </summary>
public sealed class DashboardSummary
{
    public decimal NetWorth { get; init; }

    public IReadOnlyList<KindTotal> Kinds { get; init; } = [];

    public IReadOnlyList<AssetSnapshot> Assets { get; init; } = [];

    public MonthlyReport CurrentMonth { get; init; } = new();

    public IReadOnlyList<AssetUnit> MissingRates { get; init; } = [];

    public IReadOnlyList<NetWorthPoint> History { get; init; } = [];
}
