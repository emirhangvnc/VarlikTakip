using System.Collections.ObjectModel;
using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Assets;
using VarlikTakip.Service.Backup;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Varlıklar sekmesi: varlık ekleme, düzenleme, arşivleme ve değer güncelleme.
/// </summary>
public sealed class AssetsViewModel : ViewModelBase
{
    private readonly IAssetService _assets;
    private readonly IPortfolioService _portfolio;
    private readonly IDialogService _dialogs;
    private readonly IBackupService _backup;
    private readonly AppState _state;

    private bool _showArchived;
    private AssetRow? _selected;

    public AssetsViewModel(IAssetService assets, IPortfolioService portfolio, IDialogService dialogs, IBackupService backup, AppState state)
    {
        _assets = assets;
        _portfolio = portfolio;
        _dialogs = dialogs;
        _backup = backup;
        _state = state;

        AddCommand = new AsyncRelayCommand(AddAsync);
        EditCommand = new AsyncRelayCommand(p => EditAsync(p as AssetRow ?? Selected), p => (p as AssetRow ?? Selected) is not null);
        RevalueCommand = new AsyncRelayCommand(p => RevalueAsync(p as AssetRow ?? Selected), p => (p as AssetRow ?? Selected) is not null);
        ArchiveCommand = new AsyncRelayCommand(p => ToggleArchiveAsync(p as AssetRow ?? Selected), p => (p as AssetRow ?? Selected) is not null);
        DeleteCommand = new AsyncRelayCommand(p => DeleteAsync(p as AssetRow ?? Selected), p => (p as AssetRow ?? Selected) is not null);
    }

    public ObservableCollection<AssetRow> Rows { get; } = new();

    public ICommand AddCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand RevalueCommand { get; }

    public ICommand ArchiveCommand { get; }

    public ICommand DeleteCommand { get; }

    public AssetRow? Selected { get => _selected; set => SetProperty(ref _selected, value); }

    public bool ShowArchived
    {
        get => _showArchived;
        set
        {
            if (SetProperty(ref _showArchived, value))
                _ = RefreshAsync();
        }
    }

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>
    /// Varlıkları güncel değerleriyle yeniden yükler.
    /// </summary>
    public async Task RefreshAsync()
    {
        var ledger = await _portfolio.LoadLedgerAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var positions = ledger.PositionsAt(today);

        var list = (await _assets.GetAllAsync(ShowArchived))
            .Select(a =>
            {
                var p = positions.GetValueOrDefault(a.Id) ?? new Position();
                var rate = ledger.Rates.Get(a.Unit, today);
                return new AssetRow(new AssetSnapshot(a, p.Quantity, rate, p.Quantity * rate, p.CostTry, rate == 0));
            });

        DashboardViewModel.Replace(Rows, list);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private async Task AddAsync()
    {
        if (await _dialogs.EditAssetAsync(null))
        {
            _state.Status = "Varlık eklendi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    private async Task EditAsync(AssetRow? row)
    {
        if (row is null)
            return;

        if (await _dialogs.EditAssetAsync(row.Asset))
        {
            _state.Status = $"{row.Asset.Name} güncellendi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    private async Task RevalueAsync(AssetRow? row)
    {
        if (row is null)
            return;

        if (await _dialogs.EditMovementAsync(new MovementEditorRequest(MovementType.Revaluation, AssetId: row.Asset.Id)))
        {
            _state.Status = $"{row.Asset.Name} değeri güncellendi.";
            await _state.NotifyDataChangedAsync();
        }
    }

    private async Task ToggleArchiveAsync(AssetRow? row)
    {
        if (row is null)
            return;

        var archive = !row.Asset.IsArchived;
        if (archive && row.Quantity != 0
            && !_dialogs.Confirm($"{row.Asset.Name} içinde hâlâ {row.QuantityText} görünüyor. Yine de arşive alınsın mı?\nArşivdeki varlıklar listelerde gizlenir ama raporlarda sayılmaya devam eder."))
            return;

        await _assets.SetArchivedAsync(row.Asset.Id, archive);
        _state.Status = archive ? $"{row.Asset.Name} arşive alındı." : $"{row.Asset.Name} arşivden çıkarıldı.";
        await _state.NotifyDataChangedAsync();
    }

    private async Task DeleteAsync(AssetRow? row)
    {
        if (row is null)
            return;

        var name = row.Asset.Name;
        var (movements, transfers) = await _assets.CountUsageAsync(row.Asset.Id);

        if (movements == 0)
        {
            if (!_dialogs.Confirm($"{name} silinsin mi?"))
                return;
            await _assets.DeleteOrArchiveAsync(row.Asset.Id);
            _state.Status = $"{name} silindi.";
            await _state.NotifyDataChangedAsync();
            return;
        }

        if (!row.Asset.IsArchived)
        {
            if (!_dialogs.Confirm($"{name} varlığının {movements} hareketi var. Geçmiş raporlar bozulmasın diye önce arşive alınacak.\n\nTamamen silmek istersen \"Arşivdekileri göster\" ile açıp tekrar Sil'e bas."))
                return;
            await _assets.SetArchivedAsync(row.Asset.Id, true);
            _state.Status = $"{name} arşive alındı.";
            await _state.NotifyDataChangedAsync();
            return;
        }

        var warning = $"{name} kalıcı olarak silinsin mi?\n\n{movements} hareketi de silinecek.";
        if (transfers > 0)
            warning += $" Bunların {transfers} tanesi başka bir varlıkla transfer; o varlıkların bakiyesi ve geçmiş raporlar da değişir.";
        warning += "\n\nBu işlem geri alınamaz. Silmeden önce otomatik yedek alınır (Veri & yedek sekmesinden geri yüklenebilir).";

        if (!_dialogs.Confirm(warning))
            return;

        try
        {
            await _backup.CreateSafetyBackupAsync("silme-oncesi");
            await _assets.DeletePermanentlyAsync(row.Asset.Id);
            _state.Status = $"{name} ve {movements} hareketi silindi. Önceki hâli yedeklendi.";
            await _state.NotifyDataChangedAsync();
        }
        catch (Exception ex)
        {
            _dialogs.Error(ex.Message);
        }
    }
}
