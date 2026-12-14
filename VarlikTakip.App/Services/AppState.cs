using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App.Services;

/// <summary>
/// Ekranlar arası ortak durum: alt çubuktaki mesaj ve "veri değişti" bildirimi.
/// </summary>
public sealed class AppState : ViewModelBase
{
    private string _status = "Hazır.";

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public event Func<Task>? DataChanged;

    /// <summary>
    /// Veri değiştiğinde tüm ekranların yenilenmesini ister.
    /// </summary>
    public async Task NotifyDataChangedAsync()
    {
        if (DataChanged is null)
            return;

        foreach (var handler in DataChanged.GetInvocationList().Cast<Func<Task>>())
            await handler();
    }
}
