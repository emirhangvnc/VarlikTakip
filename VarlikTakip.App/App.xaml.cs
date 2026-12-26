using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using VarlikTakip.App.Services;
using VarlikTakip.App.ViewModels;
using VarlikTakip.App.Views;
using VarlikTakip.Service.Configuration;
using VarlikTakip.Service.DependencyInjection;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App;

/// <summary>
/// Uygulama girişi: ayarları okur, servisleri kurar ve ana pencereyi açar.
/// </summary>
public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var culture = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Beklenmeyen hata", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            _host = BuildHost();
            await _host.StartAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Program başlatılamadı:\n\n" + ex.Message, "VarlikTakip", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var portfolio = _host.Services.GetRequiredService<IPortfolioService>();
        var warmUp = Task.Run(() => portfolio.LoadLedgerAsync());

        var main = _host.Services.GetRequiredService<MainViewModel>();
        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;

        try
        {
            await warmUp;
            await main.LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Veriler okunamadı:\n\n" + ex.Message, "VarlikTakip", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        window.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        var storage = new StorageOptions();
        builder.Configuration.GetSection("Storage").Bind(storage);

        builder.Services.AddVarlikTakip(storage);

        builder.Services.AddSingleton<AppState>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        builder.Services.AddSingleton<DashboardViewModel>();
        builder.Services.AddSingleton<MovementsViewModel>();
        builder.Services.AddSingleton<ReportViewModel>();
        builder.Services.AddSingleton<AssetsViewModel>();
        builder.Services.AddSingleton<WatchViewModel>();
        builder.Services.AddSingleton<CategoriesViewModel>();
        builder.Services.AddSingleton<RatesViewModel>();
        builder.Services.AddSingleton<DataViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        builder.Services.AddTransient<MovementEditorViewModel>();
        builder.Services.AddTransient<AssetEditorViewModel>();

        return builder.Build();
    }
}
