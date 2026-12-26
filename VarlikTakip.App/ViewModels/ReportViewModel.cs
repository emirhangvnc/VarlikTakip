using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Rapor sekmesi: seçili ayın gelir, gider, getiri dökümü ve son 12 ayın eğilimi.
/// </summary>
public sealed class ReportViewModel : ViewModelBase
{
    private const int TrendMonths = 12;

    private readonly IPortfolioService _portfolio;

    private DateOnly _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private MonthlyReport? _report;
    private IReadOnlyList<TrendRow> _trend = [];
    private IReadOnlyList<TrendRow> _trendRows = [];
    private string _summarySentence = string.Empty;

    public ReportViewModel(IPortfolioService portfolio)
    {
        _portfolio = portfolio;
        PreviousCommand = new AsyncRelayCommand(() => MoveAsync(-1));
        NextCommand = new AsyncRelayCommand(() => MoveAsync(1));
        CurrentCommand = new AsyncRelayCommand(() =>
        {
            _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
            return RefreshAsync();
        });
    }

    public ICommand PreviousCommand { get; }

    public ICommand NextCommand { get; }

    public ICommand CurrentCommand { get; }

    public ObservableCollection<CategoryLineRow> ExpenseLines { get; } = new();

    public ObservableCollection<CategoryLineRow> IncomeLines { get; } = new();

    public ObservableCollection<ReturnRow> ReturnLines { get; } = new();

    public IReadOnlyList<TrendRow> Trend { get => _trend; private set => SetProperty(ref _trend, value); }

    public IReadOnlyList<TrendRow> TrendRows { get => _trendRows; private set => SetProperty(ref _trendRows, value); }

    public string Title => DisplayNames.Month(_month.Year, _month.Month);

    public string PeriodText => _report is null ? string.Empty
        : $"{_report.From:dd.MM.yyyy} – {_report.To:dd.MM.yyyy}";

    public string StartText => Money(r => r.StartNetWorth);

    public string EndText => Money(r => r.EndNetWorth);

    public string IncomeText => Money(r => r.Income);

    public string ExpenseText => Money(r => r.Expense);

    public string SavingsText => _report is null ? string.Empty : DisplayNames.SignedMoney(_report.NetSavings);

    public string ReturnsText => _report is null ? string.Empty : DisplayNames.SignedMoney(_report.Returns);

    public string ChangeText => _report is null ? string.Empty : DisplayNames.SignedMoney(_report.NetWorthChange);

    public string OpeningsText => _report is null ? string.Empty : DisplayNames.Money(_report.Openings);

    public bool HasOpenings => _report?.Openings > 0;

    public Brush SavingsBrush => RowStyle.Sign(_report?.NetSavings ?? 0);

    public Brush ReturnsBrush => RowStyle.Sign(Math.Round(_report?.Returns ?? 0, 2));

    public Brush ChangeBrush => RowStyle.Sign(Math.Round(_report?.NetWorthChange ?? 0, 2));

    public string SummarySentence { get => _summarySentence; private set => SetProperty(ref _summarySentence, value); }

    public bool HasExpenses => ExpenseLines.Count > 0;

    public bool HasIncomes => IncomeLines.Count > 0;

    public bool HasReturns => ReturnLines.Count > 0;

    /// <summary>
    /// Seçili ayın raporunu ve eğilimi yeniden hesaplar.
    /// </summary>
    public async Task RefreshAsync()
    {
        _report = await _portfolio.GetMonthlyReportAsync(_month.Year, _month.Month);
        var trend = await _portfolio.GetTrendAsync(TrendMonths);

        var maxExpense = _report.ExpenseLines.Select(l => l.AmountTry).DefaultIfEmpty(0).Max();
        var maxIncome = _report.IncomeLines.Select(l => l.AmountTry).DefaultIfEmpty(0).Max();
        DashboardViewModel.Replace(ExpenseLines, _report.ExpenseLines.Select(l => new CategoryLineRow(l, maxExpense)));
        DashboardViewModel.Replace(IncomeLines, _report.IncomeLines.Select(l => new CategoryLineRow(l, maxIncome)));
        DashboardViewModel.Replace(ReturnLines, _report.ReturnLines
            .Where(r => r.Asset.Kind is not (Data.Entities.Enums.AssetKind.Cash or Data.Entities.Enums.AssetKind.Bank) || Math.Round(r.Return, 2) != 0)
            .Select(r => new ReturnRow(r)));

        var empty = trend.TakeWhile(t => t.NetWorth == 0 && t.Income == 0 && t.Expense == 0 && t.Returns == 0).Count();
        var rows = trend.Select(t => new TrendRow(t)).ToList();
        TrendRows = rows.Skip(empty).ToList();
        Trend = rows.Skip(Math.Clamp(rows.Count - 6, 0, empty)).ToList();

        SummarySentence = BuildSentence(_report);
        RaiseAllChanged();
    }

    private async Task MoveAsync(int months)
    {
        _month = _month.AddMonths(months);
        await RefreshAsync();
    }

    private string Money(Func<MonthlyReport, decimal> pick)
        => _report is null ? string.Empty : DisplayNames.Money(pick(_report));

    private static string BuildSentence(MonthlyReport r)
    {
        if (r.StartNetWorth == 0 && r.EndNetWorth == 0 && r.Income == 0 && r.Expense == 0)
            return "Bu ay için kayıt yok.";

        var parts = new List<string>
        {
            $"gelir − gider farkı {DisplayNames.SignedMoney(r.NetSavings)}",
            $"yatırım/kur getirisi {DisplayNames.SignedMoney(Math.Round(r.Returns, 2))}"
        };
        if (r.Openings != 0)
            parts.Add($"ilk kez girilen (açılış) {DisplayNames.Money(r.Openings)}");

        var verb = r.NetWorthChange >= 0 ? "arttı" : "azaldı";
        return $"Toplam varlığın bu dönemde {DisplayNames.Money(Math.Abs(r.NetWorthChange))} {verb}: " + string.Join(", ", parts) + ".";
    }
}
