using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using VarlikTakip.App.ViewModels;
using VarlikTakip.App.Views;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.App.Services;

/// <summary>
/// Hareket düzenleyiciyi hangi durumla açacağımızı anlatır.
/// </summary>
public sealed record MovementEditorRequest(
    MovementType Type,
    Movement? Existing = null,
    RecurringTemplate? Template = null,
    int? AssetId = null);

/// <summary>
/// ViewModel'lerin pencere açmasını ve kullanıcıya soru sormasını sağlar.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Hareket ekleme/düzenleme penceresini açar; kaydedildiyse true döner.
    /// </summary>
    Task<bool> EditMovementAsync(MovementEditorRequest request);

    /// <summary>
    /// Varlık ekleme/düzenleme penceresini açar; kaydedildiyse true döner.
    /// </summary>
    Task<bool> EditAssetAsync(Asset? asset);

    /// <summary>
    /// Evet/Hayır sorusu sorar.
    /// </summary>
    bool Confirm(string message, string title = "Onay");

    /// <summary>
    /// Bilgi mesajı gösterir.
    /// </summary>
    void Info(string message, string title = "Bilgi");

    /// <summary>
    /// Hata mesajı gösterir.
    /// </summary>
    void Error(string message, string title = "Hata");

    /// <summary>
    /// Tek satırlık metin ister; iptalde null döner.
    /// </summary>
    string? Prompt(string title, string label, string initial = "");

    /// <summary>
    /// Kaydedilecek dosya yolunu sorar.
    /// </summary>
    string? PickSaveFile(string filter, string fileName);

    /// <summary>
    /// Açılacak dosya yolunu sorar.
    /// </summary>
    string? PickOpenFile(string filter);

    /// <summary>
    /// Bağlantıyı kullanıcının tarayıcısında açar; https dışındaki adresleri açmaz.
    /// </summary>
    void OpenLink(string url);
}

/// <summary>
/// <see cref="IDialogService"/> WPF uygulaması.
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly IServiceProvider _services;

    public DialogService(IServiceProvider services) => _services = services;

    private static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                                    ?? Application.Current?.MainWindow;

    public async Task<bool> EditMovementAsync(MovementEditorRequest request)
    {
        var vm = _services.GetRequiredService<MovementEditorViewModel>();
        await vm.InitializeAsync(request);
        var window = new MovementEditorWindow(vm) { Owner = Owner };
        window.ShowDialog();
        return vm.SavedCount > 0;
    }

    public async Task<bool> EditAssetAsync(Asset? asset)
    {
        var vm = _services.GetRequiredService<AssetEditorViewModel>();
        await vm.InitializeAsync(asset);
        var window = new AssetEditorWindow(vm) { Owner = Owner };
        return window.ShowDialog() == true;
    }

    public bool Confirm(string message, string title = "Onay")
        => new MessageWindow(title, message, "Evet", "Hayır") { Owner = Owner }.ShowDialog() == true;

    public void Info(string message, string title = "Bilgi")
        => new MessageWindow(title, message, "Tamam") { Owner = Owner }.ShowDialog();

    public void Error(string message, string title = "Hata")
        => new MessageWindow(title, message, "Tamam") { Owner = Owner }.ShowDialog();

    public string? Prompt(string title, string label, string initial = "")
    {
        var window = new PromptWindow(title, label, initial) { Owner = Owner };
        return window.ShowDialog() == true ? window.Value : null;
    }

    public string? PickSaveFile(string filter, string fileName)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = fileName, AddExtension = true };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? PickOpenFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;

        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Error("Bağlantı açılamadı: " + ex.Message);
        }
    }
}
