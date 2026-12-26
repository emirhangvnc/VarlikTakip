using System.Windows;
using System.Windows.Media;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Satırlarda ortak kullanılan renk ve çubuk yardımcıları.
/// </summary>
public static class RowStyle
{
    /// <summary>
    /// Temadaki fırçayı adıyla bulur.
    /// </summary>
    public static Brush Brush(string key)
        => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;

    /// <summary>
    /// Varlık türünün rengi.
    /// </summary>
    public static Brush Kind(AssetKind kind) => Brush(kind switch
    {
        AssetKind.Cash => "KindCash",
        AssetKind.Bank => "KindBank",
        AssetKind.Investment => "KindInvestment",
        AssetKind.Gold => "KindGold",
        AssetKind.Currency => "KindCurrency",
        _ => "KindOther"
    });

    /// <summary>
    /// Artı yeşil, eksi kırmızı, sıfır gri.
    /// </summary>
    public static Brush Sign(decimal value)
        => Brush(value > 0 ? "StatGood" : value < 0 ? "StatBad" : "TextSecondary");

    /// <summary>
    /// 0-100 arası oranı dolu ve boş çubuk genişliğine böler.
    /// </summary>
    public static (GridLength Fill, GridLength Remainder) Bar(decimal percent)
    {
        var p = (double)Math.Clamp(percent, 0, 100);
        return (new GridLength(p, GridUnitType.Star), new GridLength(100 - p, GridUnitType.Star));
    }
}

/// <summary>
/// Ana ekrandaki tür dağılımı satırı.
/// </summary>
public sealed class KindRow
{
    /// <summary>
    /// Çubuktaki sabit sıra; yan yana gelen renkler renk körlüğünde de ayırt edilebilsin diye seçildi.
    /// </summary>
    public static readonly AssetKind[] Order =
        [AssetKind.Bank, AssetKind.Investment, AssetKind.Gold, AssetKind.Cash, AssetKind.Currency, AssetKind.Other];

    public KindRow(KindTotal total)
    {
        Name = DisplayNames.Kind(total.Kind);
        Kind = total.Kind;
        Value = total.ValueTry;
        ValueText = DisplayNames.Money(total.ValueTry);
        ShareText = "%" + total.Share.ToString("N1", DisplayNames.Culture);
        Brush = RowStyle.Kind(total.Kind);
    }

    public string Name { get; }

    public AssetKind Kind { get; }

    public decimal Value { get; }

    public string ValueText { get; }

    public string ShareText { get; }

    public Brush Brush { get; }
}

/// <summary>
/// Varlık listesindeki satır.
/// </summary>
public sealed class AssetRow
{
    public AssetRow(AssetSnapshot s, decimal netWorth = 0)
    {
        Asset = s.Asset;
        Quantity = s.Quantity;
        ValueTry = s.ValueTry;
        Rate = s.Rate;
        QuantityText = DisplayNames.Quantity(s.Quantity, s.Asset.Unit);
        HoldingText = s.Asset.Unit == AssetUnit.Try ? string.Empty
            : QuantityText + (s.RateMissing ? "  ·  kur yok" : "  ×  " + s.Rate.ToString("N2", DisplayNames.Culture));
        Share = netWorth > 0 ? s.ValueTry / netWorth * 100m : 0;
        ShareText = Share > 0 ? "%" + Share.ToString("N1", DisplayNames.Culture) : string.Empty;
        RateText = s.Asset.Unit == AssetUnit.Try ? "—" : s.RateMissing ? "kur yok" : DisplayNames.Money(s.Rate);
        ValueText = s.RateMissing && s.Asset.Unit != AssetUnit.Try ? "—" : DisplayNames.Money(s.ValueTry);
        TracksGain = s.TracksGain && s.CostTry > 0;
        CostTry = TracksGain ? s.CostTry : 0;
        CostText = TracksGain ? DisplayNames.Money(s.CostTry) : string.Empty;
        GainTry = TracksGain ? s.GainTry : 0;
        GainText = TracksGain ? DisplayNames.SignedMoney(s.GainTry) : string.Empty;
        GainPercentText = TracksGain ? DisplayNames.Percent(s.GainPercent) : string.Empty;
        GainBrush = RowStyle.Sign(GainTry);
        KindBrush = RowStyle.Kind(s.Asset.Kind);
    }

    public Asset Asset { get; }

    public string Name => Asset.Name + (Asset.IsArchived ? "  (arşiv)" : string.Empty);

    public string KindName => DisplayNames.Kind(Asset.Kind);

    public string? Note => Asset.Note;

    /// <summary>
    /// Adın yanındaki soluk açıklama: tür, miktar ve not.
    /// </summary>
    public string DetailText => string.Join("  ·  ", new[] { KindName, HoldingText, Note }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public decimal Quantity { get; }

    public decimal ValueTry { get; }

    public string QuantityText { get; }

    public string HoldingText { get; }

    public decimal Share { get; }

    public string ShareText { get; }

    public decimal Rate { get; }

    public decimal CostTry { get; }

    public string RevalueText => Asset.Kind is AssetKind.Cash or AssetKind.Bank ? "Bakiye eşitle" : "Değer güncelle";

    public string RateText { get; }

    public string ValueText { get; }

    public bool TracksGain { get; }

    public string CostText { get; }

    public decimal GainTry { get; }

    public string GainText { get; }

    public string GainPercentText { get; }

    public Brush GainBrush { get; }

    public Brush KindBrush { get; }
}

/// <summary>
/// Hareket listesindeki satır.
/// </summary>
public sealed class MovementRow
{
    public MovementRow(Movement m, Ledger ledger)
    {
        Movement = m;
        Date = m.Date.ToDateTime(TimeOnly.MinValue);
        DateText = m.Date.ToString("dd.MM.yyyy", DisplayNames.Culture);
        TypeName = DisplayNames.MovementType(m.Type);

        var source = m.SourceAssetId is int s ? ledger.Assets.GetValueOrDefault(s) : null;
        var target = m.TargetAssetId is int t ? ledger.Assets.GetValueOrDefault(t) : null;

        AssetText = m.Type switch
        {
            MovementType.Transfer => $"{source?.Name} → {target?.Name}",
            MovementType.Expense => source?.Name ?? string.Empty,
            _ => target?.Name ?? string.Empty
        };

        ValueTry = ledger.MovementValueTry(m);

        switch (m.Type)
        {
            case MovementType.Expense:
                AmountText = DisplayNames.Quantity(m.Amount, source?.Unit ?? AssetUnit.Try);
                SignedValue = -ValueTry;
                break;
            case MovementType.Transfer:
                AmountText = source is not null && target is not null && source.Unit != target.Unit
                    ? $"{DisplayNames.Quantity(m.Amount, source.Unit)} → {DisplayNames.Quantity(m.TargetAmount ?? m.Amount, target.Unit)}"
                    : DisplayNames.Quantity(m.Amount, source?.Unit ?? AssetUnit.Try);
                SignedValue = 0;
                FeeTry = ledger.FeeValueTry(m);
                if (m.Fee is > 0)
                    Detail = "Ücret: " + DisplayNames.Quantity(m.Fee.Value, source?.Unit ?? AssetUnit.Try) + " (gider)";
                break;
            case MovementType.Revaluation:
                var delta = ledger.RevaluationDeltas.GetValueOrDefault(m.Id);
                AmountText = "Yeni değer " + DisplayNames.Quantity(m.Amount, target?.Unit ?? AssetUnit.Try);
                SignedValue = ValueTry;
                if (target is not null && target.Unit != AssetUnit.Try)
                    Detail = "Fark " + (delta >= 0 ? "+" : "−") + DisplayNames.Quantity(Math.Abs(delta), target.Unit);
                break;
            default:
                AmountText = DisplayNames.Quantity(m.Amount, target?.Unit ?? AssetUnit.Try);
                SignedValue = ValueTry;
                break;
        }

        var units = new[] { source?.Unit, target?.Unit }.Where(x => x is not null).Distinct().ToList();
        var quantity = m.Type != MovementType.Revaluation && units is [AssetUnit.Try] ? null : AmountText;

        ValueText = m.Type == MovementType.Transfer ? DisplayNames.Money(ValueTry) : DisplayNames.SignedMoney(SignedValue);
        ValueBrush = m.Type is MovementType.Transfer or MovementType.Opening
            ? RowStyle.Brush("TextSecondary")
            : m.Type == MovementType.Expense ? RowStyle.Brush("TextPrimary") : RowStyle.Sign(SignedValue);

        CategoryName = m.Category?.Name ?? string.Empty;
        TemplateName = m.Template?.Name ?? string.Empty;
        Note = string.Join("  ·  ", new[] { quantity, Detail, m.Note }.Where(x => !string.IsNullOrEmpty(x)));
    }

    public Movement Movement { get; }

    public decimal FeeTry { get; }

    public DateTime Date { get; }

    public string DateText { get; }

    public string TypeName { get; }

    public string AssetText { get; }

    public string AmountText { get; }

    public decimal ValueTry { get; }

    public decimal SignedValue { get; }

    public string ValueText { get; }

    public Brush ValueBrush { get; }

    public string CategoryName { get; }

    public string TemplateName { get; }

    public string? Detail { get; }

    public string Note { get; }

    public string? NoteTip => Note.Length == 0 ? null : Note;

    public string SearchText => $"{AssetText} {CategoryName} {TemplateName} {Movement.Note} {TypeName}";
}

/// <summary>
/// Kategori toplamı ve bütçe çubuğu satırı.
/// </summary>
public sealed class CategoryLineRow
{
    public CategoryLineRow(CategoryLine line, decimal max)
    {
        Name = line.Name;
        AmountTry = line.AmountTry;
        AmountText = DisplayNames.Money(line.AmountTry);
        CountText = line.Count > 0 ? $"{line.Count} işlem" : "işlem yok";
        HasBudget = line.Budget is > 0;
        OverBudget = line.OverBudget;

        if (HasBudget)
        {
            BudgetText = $"Bütçe {DisplayNames.Money(line.Budget!.Value)}  ·  %{line.BudgetUsage!.Value.ToString("N0", DisplayNames.Culture)}";
            RemainingText = OverBudget
                ? DisplayNames.Money(line.AmountTry - line.Budget.Value) + " aşıldı"
                : DisplayNames.Money(line.Budget.Value - line.AmountTry) + " kaldı";
            (Fill, Rest) = RowStyle.Bar(line.BudgetUsage.Value);
            BarBrush = RowStyle.Brush(OverBudget ? "StatBad" : line.BudgetUsage >= 80 ? "StatWarn" : "BarFill");
            RemainingBrush = RowStyle.Brush(OverBudget ? "StatBad" : line.BudgetUsage >= 80 ? "StatWarn" : "TextSecondary");
        }
        else
        {
            BudgetText = string.Empty;
            RemainingText = string.Empty;
            (Fill, Rest) = RowStyle.Bar(max > 0 ? line.AmountTry / max * 100m : 0);
            BarBrush = RowStyle.Brush("BarFill");
            RemainingBrush = BarBrush;
        }
    }

    public string Name { get; }

    public decimal AmountTry { get; }

    public string AmountText { get; }

    public string CountText { get; }

    public bool HasBudget { get; }

    public bool OverBudget { get; }

    public string BudgetText { get; }

    public string RemainingText { get; }

    public GridLength Fill { get; }

    public GridLength Rest { get; }

    public Brush BarBrush { get; }

    public Brush RemainingBrush { get; }
}

/// <summary>
/// Rapordaki varlık getirisi satırı.
/// </summary>
public sealed class ReturnRow
{
    public ReturnRow(AssetReturnLine line)
    {
        Name = line.Asset.Name;
        KindBrush = RowStyle.Kind(line.Asset.Kind);
        StartValue = line.StartValue;
        NetFlow = line.NetFlow;
        EndValue = line.EndValue;
        StartText = DisplayNames.Money(line.StartValue);
        FlowText = DisplayNames.SignedMoney(line.NetFlow);
        EndText = DisplayNames.Money(line.EndValue);
        Return = line.Return;
        ReturnText = DisplayNames.SignedMoney(line.Return);
        PercentText = DisplayNames.Percent(line.ReturnPercent);
        ReturnBrush = RowStyle.Sign(Math.Round(line.Return, 2));
    }

    public string Name { get; }

    public Brush KindBrush { get; }

    public decimal StartValue { get; }

    public decimal NetFlow { get; }

    public decimal EndValue { get; }

    public string StartText { get; }

    public string FlowText { get; }

    public string EndText { get; }

    public decimal Return { get; }

    public string ReturnText { get; }

    public string PercentText { get; }

    public Brush ReturnBrush { get; }
}

/// <summary>
/// Bu ay beklenen tekrarlayan ödeme satırı.
/// </summary>
public sealed class UpcomingRow
{
    public UpcomingRow(UpcomingPayment p)
    {
        Payment = p;
        Name = p.Template.Name;
        DueText = p.DueDate.ToString("dd MMMM", DisplayNames.Culture);
        AmountText = DisplayNames.Money(p.Template.Amount);
        AssetName = p.Template.Asset?.Name ?? "varlık seçilmedi";
        IsPaid = p.IsPaid;
        StatusText = p.IsPaid
            ? "Ödendi" + (p.PaidAmount is decimal paid ? $" ({DisplayNames.Money(paid)})" : string.Empty)
            : p.DueDate < DateOnly.FromDateTime(DateTime.Today) ? "Gecikti" : "Bekliyor";
        StatusBrush = RowStyle.Brush(p.IsPaid ? "StatGood" : StatusText == "Gecikti" ? "StatBad" : "StatWarn");
    }

    public UpcomingPayment Payment { get; }

    public string Name { get; }

    public string DueText { get; }

    public string AmountText { get; }

    public string AssetName { get; }

    public bool IsPaid { get; }

    public bool CanPay => !IsPaid;

    public string StatusText { get; }

    public Brush StatusBrush { get; }
}

/// <summary>
/// Aylık eğilim çubuğu.
/// </summary>
public sealed class TrendRow
{
    public TrendRow(TrendPoint p)
    {
        Income = p.Income;
        Expense = p.Expense;
        Label = DisplayNames.Culture.DateTimeFormat.GetAbbreviatedMonthName(p.Month) + " " + (p.Year % 100).ToString("00");
        NetWorthText = DisplayNames.Money(p.NetWorth);
        IncomeText = DisplayNames.Money(p.Income);
        ExpenseText = DisplayNames.Money(p.Expense);
        ReturnsText = DisplayNames.SignedMoney(p.Returns);
        SavingsText = DisplayNames.SignedMoney(p.Income - p.Expense);
        SavingsBrush = RowStyle.Sign(p.Income - p.Expense);
        ReturnsBrush = RowStyle.Sign(Math.Round(p.Returns, 2));
        Tooltip = $"{Label}\nToplam varlık: {NetWorthText}\nGelir: {IncomeText}\nGider: {ExpenseText}\nGetiri: {ReturnsText}";
    }

    public string Label { get; }

    public string NetWorthText { get; }

    public decimal Income { get; }

    public decimal Expense { get; }

    public string IncomeText { get; }

    public string ExpenseText { get; }

    public string ReturnsText { get; }

    public string SavingsText { get; }

    public Brush SavingsBrush { get; }

    public Brush ReturnsBrush { get; }

    public string Tooltip { get; }
}
