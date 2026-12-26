using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Schema;
using VarlikTakip.Service.Assets;
using VarlikTakip.Service.Backup;
using VarlikTakip.Service.Categories;
using VarlikTakip.Service.Configuration;
using VarlikTakip.Service.Movements;
using VarlikTakip.Service.Portfolio;
using VarlikTakip.Service.Rates;
using VarlikTakip.Service.Templates;
using VarlikTakip.Service.Watch;

namespace VarlikTakip.Service.DependencyInjection;

/// <summary>
/// Servis katmanının DI kayıtları.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Veri klasörünü hazırlar, şemayı günceller ve tüm servisleri kaydeder.
    /// </summary>
    public static IServiceCollection AddVarlikTakip(this IServiceCollection services, StorageOptions storage)
    {
        storage.Resolve();
        DatabaseInitializer.EnsureSchema(storage.ConnectionString);

        services.AddSingleton(storage);
        services.AddDbContextFactory<VarlikDbContext>(options => options.UseSqlite(storage.ConnectionString));

        services.AddHttpClient(RateService.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("VarlikTakip/1.0");
        });
        services.AddSingleton<IRateProvider, TruncgilRateProvider>();
        services.AddSingleton<IRateProvider, TcmbRateProvider>();

        services.AddHttpClient(WatchService.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
            client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; FeedReader/1.0)");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
        services.AddSingleton<IKapClient, KapClient>();
        services.AddSingleton<INewsClient, GoogleNewsClient>();

        services.AddSingleton<IAssetService, AssetService>();
        services.AddSingleton<ICategoryService, CategoryService>();
        services.AddSingleton<ITemplateService, TemplateService>();
        services.AddSingleton<IMovementService, MovementService>();
        services.AddSingleton<IRateService, RateService>();
        services.AddSingleton<IPortfolioService, PortfolioService>();
        services.AddSingleton<IBackupService, BackupService>();
        services.AddSingleton<IWatchService, WatchService>();

        return services;
    }
}
