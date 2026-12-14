using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Özet sekmesi: toplam varlık, dağılım, bu ayın gelir/gider/getirisi, bütçeler ve bekleyen ödemeler.
/// </summary>
public sealed class DashboardViewModel : ViewModelBase
{
    private readonly IPortfolioService _portfolio;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;

    private decimal _netWorth;
    private string _monthTitle = string.Empty;
    private string _incomeText = string.Empty;
    private string _expenseText = string.Empty;
    private string _returnsText = string.Empty;
    private string _savingsText = string.Empty;
    private Brush _returnsBrush = Brushes.Gray;
    private Brush _savingsBrush = Brushes.Gray;
    private string _missingRatesText = string.Empty;
    private string _upcomingSummary = string.Empty;
    private bool _isEmpty = true;

    public DashboardViewModel(IPortfolioService portfolio, IDialogService dialogs, AppState state)
    {
        _portfolio = portfolio;
        _dialogs = dialogs;
        _state = state;
        PayCommand = new AsyncRelayCommand(p => PayAsync(p as UpcomingRow), p => p is UpcomingRow { CanPay: true });
    }

    public ObservableCollection<KindRow> Kinds { get; } = new();

    public ObservableCollection<AssetRow> Assets { get; } = new();

    public ObservableCollection<CategoryLineRow> Budgets { get; } = new();

    public ObservableCollection<CategoryLineRow> TopExpenses { get; } = new();

    public ObservableCollection<UpcomingRow> Upcoming { get; } = new();

    public ICommand PayCommand { get; }

    public decimal NetWorth
    {
        get => _netWorth;
        private set
        {
            if (SetProperty(ref _netWorth, value))
                OnPropertyChanged(nameof(NetWorthText));
        }
    }

    public string NetWorthText => DisplayNames.Money(NetWorth);

    public string MonthTitle { get => _monthTitle; private set => SetProperty(ref _monthTitle, value); }

    public string IncomeText { get => _incomeText; private set => SetProperty(ref _incomeText, value); }

    public string ExpenseText { get => _expenseText; private set => SetProperty(ref _expenseText, value); }

    public string ReturnsText { get => _returnsText; private set => SetProperty(ref _returnsText, value); }

    public string SavingsText { get => _savingsText; private set => SetProperty(ref _savingsText, value); }

    public Brush ReturnsBrush { get => _returnsBrush; private set => SetProperty(ref _returnsBrush, value); }

    public Brush SavingsBrush { get => _savingsBrush; private set => SetProperty(ref _savingsBrush, value); }

    public string MissingRatesText
    {
        get => _missingRatesText;
        private set
        {
            if (SetProperty(ref _missingRatesText, value))
                OnPropertyChanged(nameof(HasMissingRates));
        }
    }

    public bool HasMissingRates => !string.IsNullOrEmpty(MissingRatesText);

    public string UpcomingSummary { get => _upcomingSummary; private set => SetProperty(ref _upcomingSummary, value); }

    public bool IsEmpty
    {
        get => _isEmpty;
        private set
        {
            if (SetProperty(ref _isEmpty, value))
                OnPropertyChanged(nameof(HasData));
        }
    }

    public bool HasData => !IsEmpty;

    public bool HasBudgets => Budgets.Count > 0;

    public bool HasUpcoming => Upcoming.Count > 0;

    public bool HasTopExpenses => TopExpenses.Count > 0;

    public MonthlyReport? CurrentMonth { get; private set; }

    /// <summary>
    /// Özet verisini yeniden hesaplar.
    /// </summary>
    public async Task RefreshAsync()
    {
        var summary = await _portfolio.GetDashboardAsync();
        var month = summary.CurrentMonth;
        CurrentMonth = month;

        NetWorth = summary.NetWorth;
        IsEmpty = summary.Assets.Count == 0;
        MonthTitle = DisplayNames.Month(month.Year, month.Month);
        IncomeText = DisplayNames.Money(month.Income);
        ExpenseText = DisplayNames.Money(month.Expense);
        ReturnsText = DisplayNames.SignedMoney(month.Returns);
        ReturnsBrush = RowStyle.Sign(Math.Round(month.Returns, 2));
        SavingsText = DisplayNames.SignedMoney(month.NetSavings);
        SavingsBrush = RowStyle.Sign(month.NetSavings);

        Replace(Kinds, summary.Kinds.Select(k => new KindRow(k)));
        Replace(Assets, summary.Assets.OrderByDescending(a => a.ValueTry).Select(a => new AssetRow(a)));

        Replace(Budgets, month.ExpenseLines.Where(l => l.Budget is > 0).Select(l => new CategoryLineRow(l, 0)));
        var maxExpense = month.ExpenseLines.Select(l => l.AmountTry).DefaultIfEmpty(0).Max();
        Replace(TopExpenses, month.ExpenseLines.Where(l => l.Budget is not > 0 && l.AmountTry > 0).Take(6)
            .Select(l => new CategoryLineRow(l, maxExpense)));

        Replace(Upcoming, month.Upcoming.Select(u => new UpcomingRow(u)));
        var waiting = month.Upcoming.Where(u => !u.IsPaid).ToList();
        UpcomingSummary = waiting.Count == 0
            ? (month.Upcoming.Count == 0 ? string.Empty : "Bu ayın tüm tekrarlayan ödemeleri girildi.")
            : $"{waiting.Count} ödeme bekliyor  ·  tahmini {DisplayNames.Money(waiting.Sum(u => u.Template.Amount))}";

        MissingRatesText = summary.MissingRates.Count == 0
            ? string.Empty
            : "Kuru bilinmeyen birimler: " + string.Join(", ", summary.MissingRates.Select(DisplayNames.Unit))
              + ". Kurlar sekmesinden kur girin ya da internetten güncelleyin; aksi hâlde bu varlıklar toplama 0 TL olarak katılır.";

        OnPropertyChanged(nameof(HasBudgets));
        OnPropertyChanged(nameof(HasUpcoming));
        OnPropertyChanged(nameof(HasTopExpenses));
    }

    private async Task PayAsync(UpcomingRow? row)
    {
        if (row is null)
            return;

        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(MovementType.Expense, Template: row.Payment.Template)))
        {
            _state.Status = $"{row.Name} ödemesi kaydedildi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    internal static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
            target.Add(item);
    }
}
