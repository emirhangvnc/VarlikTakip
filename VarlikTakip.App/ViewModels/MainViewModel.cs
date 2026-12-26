using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Configuration;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Ana pencere: üst bardaki hızlı ekleme düğmeleri, sekmeler ve ortak yenileme.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly IDialogService _dialogs;
    private readonly StorageOptions _storage;
    /// <summary>
    /// Takip sayfasının sekme sırası.
    /// </summary>
    private const int WatchTab = 4;

    private int _selectedTab;

    public MainViewModel(
        AppState state,
        IDialogService dialogs,
        StorageOptions storage,
        DashboardViewModel dashboard,
        MovementsViewModel movements,
        ReportViewModel report,
        AssetsViewModel assets,
        WatchViewModel watch,
        CategoriesViewModel categories,
        RatesViewModel rates,
        DataViewModel data)
    {
        State = state;
        _dialogs = dialogs;
        _storage = storage;
        Dashboard = dashboard;
        Movements = movements;
        Report = report;
        Assets = assets;
        Watch = watch;
        Categories = categories;
        Rates = rates;
        Data = data;

        State.DataChanged += RefreshAllAsync;

        AddExpenseCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Expense));
        AddIncomeCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Income));
        AddTransferCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Transfer));
        AddRevaluationCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Revaluation));
        RefreshCommand = new AsyncRelayCommand(async () =>
        {
            await RefreshAllAsync();
            if (SelectedTab == WatchTab && Watch.CheckCommand.CanExecute(null))
                Watch.CheckCommand.Execute(null);
        });
        AddAssetCommand = new AsyncRelayCommand(async () =>
        {
            if (await _dialogs.EditAssetAsync(null))
            {
                State.Status = "Varlık eklendi.";
                await RefreshAllAsync();
            }
        });
    }

    public AppState State { get; }

    public DashboardViewModel Dashboard { get; }

    public MovementsViewModel Movements { get; }

    public ReportViewModel Report { get; }

    public AssetsViewModel Assets { get; }

    public WatchViewModel Watch { get; }

    public CategoriesViewModel Categories { get; }

    public RatesViewModel Rates { get; }

    public DataViewModel Data { get; }

    public ICommand AddExpenseCommand { get; }

    public ICommand AddIncomeCommand { get; }

    public ICommand AddTransferCommand { get; }

    public ICommand AddRevaluationCommand { get; }

    public ICommand AddAssetCommand { get; }

    public ICommand RefreshCommand { get; }

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
                OnTabChanged();
        }
    }

    /// <summary>
    /// Pencere görünmeden önce: günlük yedek ve verileri yükleme.
    /// </summary>
    public async Task LoadAsync()
    {
        await Data.DailyBackupAsync();
        await RefreshAllAsync();

        if (Dashboard.IsEmpty)
        {
            State.Status = "Hoş geldin! Başlamak için \"İlk varlığı ekle\" ile nakit, banka, PPF, altın gibi varlıklarını ekle.";
            SelectedTab = 3;
        }
    }

    /// <summary>
    /// Pencere göründükten sonra: isteğe bağlı kur güncellemesi ve hisse takibi.
    /// </summary>
    public async Task StartAsync()
    {
        if (_storage.RefreshRatesOnStartup)
            await Rates.RefreshOnlineAsync();

        await Watch.StartAsync(_storage.WatchRefreshMinutes);
    }

    /// <summary>
    /// Tüm sekmeleri yeniden yükler.
    /// </summary>
    public async Task RefreshAllAsync()
    {
        await Dashboard.RefreshAsync();
        await Movements.RefreshAsync();
        await Report.RefreshAsync();
        await Assets.RefreshAsync();
        await Watch.RefreshAsync();
        await Categories.RefreshAsync();
        await Rates.RefreshAsync();
        await Data.RefreshAsync();
    }

    private async void OnTabChanged() => await Watch.SetActiveAsync(SelectedTab == WatchTab);

    private async Task AddAsync(MovementType type)
    {
        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(type)))
        {
            State.Status = "Kaydedildi.";
            await RefreshAllAsync();
        }
    }
}
