using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Service.Backup;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Configuration;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Yedek klasöründeki dosya.
/// </summary>
public sealed record BackupFileRow(string Path, string Name, string DateText, string SizeText, DateTime Date, long Size);

/// <summary>
/// Veri sekmesi: veri dosyasının yeri, yedek alma, geri yükleme ve CSV dışa aktarma.
/// </summary>
public sealed class DataViewModel : ViewModelBase
{
    private const string DbFilter = "VarlikTakip yedeği (*.db)|*.db|Tüm dosyalar (*.*)|*.*";

    private readonly StorageOptions _storage;
    private readonly IBackupService _backup;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;

    public DataViewModel(StorageOptions storage, IBackupService backup, IDialogService dialogs, AppState state)
    {
        _storage = storage;
        _backup = backup;
        _dialogs = dialogs;
        _state = state;

        OpenFolderCommand = new RelayCommand(() => Open(_storage.ResolvedDataDirectory));
        OpenBackupFolderCommand = new RelayCommand(() => Open(_storage.BackupDirectory));
        BackupCommand = new AsyncRelayCommand(BackupAsync);
        RestoreCommand = new AsyncRelayCommand(() => RestoreAsync(null));
        RestoreFileCommand = new AsyncRelayCommand(p => RestoreAsync((p as BackupFileRow)?.Path));
        ExportCommand = new AsyncRelayCommand(ExportAsync);
    }

    public string DataDirectory => _storage.ResolvedDataDirectory;

    public string DatabasePath => _storage.DatabasePath;

    public string BackupDirectory => _storage.BackupDirectory;

    public string BackupPolicyText => $"Program her gün ilk açılışta otomatik yedek alır; son {_storage.KeepDailyBackups} günlük yedek saklanır.";

    public ObservableCollection<BackupFileRow> Backups { get; } = new();

    public ICommand OpenFolderCommand { get; }

    public ICommand OpenBackupFolderCommand { get; }

    public ICommand BackupCommand { get; }

    public ICommand RestoreCommand { get; }

    public ICommand RestoreFileCommand { get; }

    public ICommand ExportCommand { get; }

    /// <summary>
    /// Yedek klasöründeki dosyaları listeler.
    /// </summary>
    public Task RefreshAsync()
    {
        var files = Directory.Exists(_storage.BackupDirectory)
            ? new DirectoryInfo(_storage.BackupDirectory).GetFiles("*.db").OrderByDescending(f => f.LastWriteTime).ToList()
            : [];

        DashboardViewModel.Replace(Backups, files.Select(f => new BackupFileRow(
            f.FullName,
            f.Name,
            f.LastWriteTime.ToString("dd.MM.yyyy HH:mm", DisplayNames.Culture),
            (f.Length / 1024.0).ToString("N0", DisplayNames.Culture) + " KB",
            f.LastWriteTime,
            f.Length)));

        return Task.CompletedTask;
    }

    /// <summary>
    /// Bugün henüz alınmadıysa günlük yedeği alır.
    /// </summary>
    public async Task DailyBackupAsync()
    {
        try
        {
            await _backup.CreateDailyBackupAsync();
        }
        catch (Exception ex)
        {
            _state.Status = "Günlük yedek alınamadı: " + ex.Message;
        }
    }

    private async Task BackupAsync()
    {
        var path = _dialogs.PickSaveFile(DbFilter, $"varliktakip-yedek-{DateTime.Now:yyyy-MM-dd-HHmm}.db");
        if (path is null)
            return;

        try
        {
            await _backup.CreateBackupAsync(path);
            _state.Status = "Yedek alındı: " + path;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _dialogs.Error("Yedek alınamadı: " + ex.Message);
        }
    }

    private async Task RestoreAsync(string? path)
    {
        path ??= _dialogs.PickOpenFile(DbFilter);
        if (path is null)
            return;

        if (!_dialogs.Confirm(
                $"Şu yedek geri yüklensin mi?\n\n{path}\n\nŞu anki tüm verilerin yerini bu yedek alır. "
                + "Güvenlik için şu anki veriler önce yedek klasörüne kopyalanır.", "Yedekten geri yükle"))
            return;

        try
        {
            await _backup.RestoreAsync(path);
            _state.Status = "Yedek geri yüklendi.";
            await _state.NotifyDataChangedAsync();
        }
        catch (Exception ex)
        {
            _dialogs.Error("Geri yükleme yapılamadı: " + ex.Message);
        }
    }

    private async Task ExportAsync()
    {
        var path = _dialogs.PickSaveFile("CSV (Excel) (*.csv)|*.csv", $"varliktakip-hareketler-{DateTime.Now:yyyy-MM-dd}.csv");
        if (path is null)
            return;

        try
        {
            await _backup.ExportMovementsCsvAsync(path);
            _state.Status = "Hareketler dışa aktarıldı: " + path;
        }
        catch (Exception ex)
        {
            _dialogs.Error("Dışa aktarılamadı: " + ex.Message);
        }
    }

    private static void Open(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }
}
