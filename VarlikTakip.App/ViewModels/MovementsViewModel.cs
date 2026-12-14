using System.Collections.ObjectModel;
using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Movements;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Hareketler sekmesi: filtreli liste, düzenleme ve silme.
/// </summary>
public sealed class MovementsViewModel : ViewModelBase
{
    private readonly IMovementService _movements;
    private readonly IPortfolioService _portfolio;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;

    private List<MovementRow> _all = new();
    private Option<DateOnly?>? _selectedMonth;
    private AssetOption? _selectedAsset = AssetOption.All;
    private Option<MovementType?>? _selectedType = Choices.MovementTypeFilter[0];
    private bool _initialized;
    private string _search = string.Empty;
    private MovementRow? _selected;
    private string _totalsText = string.Empty;
    private bool _loading;

    public MovementsViewModel(IMovementService movements, IPortfolioService portfolio, IDialogService dialogs, AppState state)
    {
        _movements = movements;
        _portfolio = portfolio;
        _dialogs = dialogs;
        _state = state;

        EditCommand = new AsyncRelayCommand(p => EditAsync(p as MovementRow ?? Selected), p => (p as MovementRow ?? Selected) is not null);
        DeleteCommand = new AsyncRelayCommand(p => DeleteAsync(p as MovementRow ?? Selected), p => (p as MovementRow ?? Selected) is not null);
        DuplicateCommand = new AsyncRelayCommand(p => DuplicateAsync(p as MovementRow ?? Selected), p => (p as MovementRow ?? Selected) is not null);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
    }

    public ObservableCollection<MovementRow> Rows { get; } = new();

    public ObservableCollection<Option<DateOnly?>> Months { get; } = new();

    public ObservableCollection<AssetOption> AssetFilter { get; } = new();

    public IReadOnlyList<Option<MovementType?>> TypeFilter => Choices.MovementTypeFilter;

    public ICommand EditCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand DuplicateCommand { get; }

    public ICommand ClearFiltersCommand { get; }

    public Option<DateOnly?>? SelectedMonth
    {
        get => _selectedMonth;
        set
        {
            if (SetProperty(ref _selectedMonth, value))
                ApplyFilter();
        }
    }

    public AssetOption? SelectedAsset
    {
        get => _selectedAsset;
        set
        {
            if (SetProperty(ref _selectedAsset, value))
                ApplyFilter();
        }
    }

    public Option<MovementType?>? SelectedType
    {
        get => _selectedType;
        set
        {
            if (SetProperty(ref _selectedType, value))
                ApplyFilter();
        }
    }

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
                ApplyFilter();
        }
    }

    public MovementRow? Selected { get => _selected; set => SetProperty(ref _selected, value); }

    public string TotalsText { get => _totalsText; private set => SetProperty(ref _totalsText, value); }

    /// <summary>
    /// Hareketleri ve filtre seçeneklerini yeniden yükler.
    /// </summary>
    public async Task RefreshAsync()
    {
        _loading = true;
        try
        {
            var ledger = await _portfolio.LoadLedgerAsync();
            var movements = await _movements.GetAllAsync();
            _all = movements.Select(m => new MovementRow(m, ledger)).ToList();

            var monthKey = SelectedMonth?.Value;
            Months.Clear();
            Months.Add(new Option<DateOnly?>(null, "Tüm zamanlar"));
            var thisMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
            var months = movements.Select(m => new DateOnly(m.Date.Year, m.Date.Month, 1)).Append(thisMonth).Distinct().OrderByDescending(d => d);
            foreach (var m in months)
                Months.Add(new Option<DateOnly?>(m, DisplayNames.Month(m.Year, m.Month)));

            var assetId = SelectedAsset?.Id;
            AssetFilter.Clear();
            AssetFilter.Add(AssetOption.All);
            foreach (var a in ledger.Assets.Values.OrderBy(a => a.IsArchived).ThenBy(a => a.Name))
                AssetFilter.Add(AssetOption.From(a));

            _selectedMonth = _initialized
                ? Months.FirstOrDefault(o => o.Value == monthKey) ?? Months[0]
                : Months.FirstOrDefault(o => o.Value == thisMonth);
            _initialized = true;
            _selectedAsset = AssetFilter.FirstOrDefault(o => o.Id == assetId) ?? AssetOption.All;
            OnPropertyChanged(nameof(SelectedMonth));
            OnPropertyChanged(nameof(SelectedAsset));
        }
        finally
        {
            _loading = false;
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_loading)
            return;

        IEnumerable<MovementRow> q = _all;

        if (SelectedMonth?.Value is DateOnly month)
        {
            var end = month.AddMonths(1);
            q = q.Where(r => r.Movement.Date >= month && r.Movement.Date < end);
        }

        if (SelectedAsset?.Id is int assetId)
            q = q.Where(r => r.Movement.SourceAssetId == assetId || r.Movement.TargetAssetId == assetId);

        if (SelectedType?.Value is MovementType type)
            q = q.Where(r => r.Movement.Type == type);

        if (!string.IsNullOrWhiteSpace(Search))
            q = q.Where(r => r.SearchText.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase));

        var list = q.ToList();
        DashboardViewModel.Replace(Rows, list);

        var income = list.Where(r => r.Movement.Type == MovementType.Income).Sum(r => r.ValueTry);
        var expense = list.Where(r => r.Movement.Type == MovementType.Expense).Sum(r => r.ValueTry) + list.Sum(r => r.FeeTry);
        TotalsText = $"{list.Count} hareket  ·  Gelir {DisplayNames.Money(income)}  ·  Gider {DisplayNames.Money(expense)}  ·  Fark {DisplayNames.SignedMoney(income - expense)}";
    }

    private void ClearFilters()
    {
        _loading = true;
        _selectedAsset = AssetOption.All;
        _selectedType = Choices.MovementTypeFilter[0];
        _search = string.Empty;
        _selectedMonth = Months.FirstOrDefault();
        _loading = false;
        RaiseAllChanged();
        ApplyFilter();
    }

    private async Task EditAsync(MovementRow? row)
    {
        if (row is null)
            return;

        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(row.Movement.Type, Existing: row.Movement)))
        {
            _state.Status = "Hareket güncellendi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    private async Task DuplicateAsync(MovementRow? row)
    {
        if (row is null)
            return;

        var copy = new Movement
        {
            Type = row.Movement.Type,
            Date = DateOnly.FromDateTime(DateTime.Today),
            SourceAssetId = row.Movement.SourceAssetId,
            TargetAssetId = row.Movement.TargetAssetId,
            Amount = row.Movement.Amount,
            TargetAmount = row.Movement.TargetAmount,
            CostTry = row.Movement.CostTry,
            Fee = row.Movement.Fee,
            CategoryId = row.Movement.CategoryId,
            TemplateId = row.Movement.TemplateId,
            Note = row.Movement.Note
        };

        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(copy.Type, Existing: copy)))
        {
            _state.Status = "Hareket kopyalanarak eklendi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    private async Task DeleteAsync(MovementRow? row)
    {
        if (row is null)
            return;

        var text = $"{row.DateText}  {row.TypeName}  {row.AssetText}  {row.AmountText}";
        if (!_dialogs.Confirm($"Bu hareket kalıcı olarak silinsin mi?\n\n{text}\n\nBu işlem geri alınamaz (günlük yedekler hariç).", "Hareketi sil"))
            return;

        await _movements.DeleteAsync(row.Movement.Id);
        _state.Status = "Hareket silindi.";
        await _state.NotifyDataChangedAsync();
    }
}
