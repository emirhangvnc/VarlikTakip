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
    private int _selectedTab;

    public MainViewModel(
        AppState state,
        IDialogService dialogs,
        StorageOptions storage,
        DashboardViewModel dashboard,
        MovementsViewModel movements,
        ReportViewModel report,
        AssetsViewModel assets,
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
        Categories = categories;
        Rates = rates;
        Data = data;

        State.DataChanged += RefreshAllAsync;

        AddExpenseCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Expense));
        AddIncomeCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Income));
        AddTransferCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Transfer));
        AddRevaluationCommand = new AsyncRelayCommand(() => AddAsync(MovementType.Revaluation));
        RefreshRatesCommand = new AsyncRelayCommand(Rates.RefreshOnlineAsync);
        RefreshCommand = new AsyncRelayCommand(RefreshAllAsync);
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

    public CategoriesViewModel Categories { get; }

    public RatesViewModel Rates { get; }

    public DataViewModel Data { get; }

    public ICommand AddExpenseCommand { get; }

    public ICommand AddIncomeCommand { get; }

    public ICommand AddTransferCommand { get; }

    public ICommand AddRevaluationCommand { get; }

    public ICommand AddAssetCommand { get; }

    public ICommand RefreshRatesCommand { get; }

    public ICommand RefreshCommand { get; }

    public int SelectedTab { get => _selectedTab; set => SetProperty(ref _selectedTab, value); }

    /// <summary>
    /// İlk açılış: günlük yedek, verileri yükleme ve isteğe bağlı kur güncellemesi.
    /// </summary>
    public async Task StartAsync()
    {
        await Data.DailyBackupAsync();
        await RefreshAllAsync();

        if (Dashboard.IsEmpty)
        {
            State.Status = "Hoş geldin! Başlamak için \"+ Varlık\" ile nakit, banka, PPF, altın gibi varlıklarını ekle.";
            SelectedTab = 3;
        }

        if (_storage.RefreshRatesOnStartup)
            await Rates.RefreshOnlineAsync();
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
        await Categories.RefreshAsync();
        await Rates.RefreshAsync();
        await Data.RefreshAsync();
    }

    private async Task AddAsync(MovementType type)
    {
        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(type)))
        {
            State.Status = "Kaydedildi.";
            await RefreshAllAsync();
        }
    }
}
