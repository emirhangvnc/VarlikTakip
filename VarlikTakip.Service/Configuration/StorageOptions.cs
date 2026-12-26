namespace VarlikTakip.Service.Configuration;

/// <summary>
/// Veri dosyasının ve yedeklerin yeri. Boş bırakılırsa programın yanındaki <c>Data</c> klasörü kullanılır;
/// oraya yazılamıyorsa <c>%LocalAppData%\VarlikTakip</c> seçilir.
/// </summary>
public sealed class StorageOptions
{
    public const string DatabaseFileName = "varliktakip.db";

    public string? DataDirectory { get; set; }

    public int KeepDailyBackups { get; set; } = 14;

    public bool RefreshRatesOnStartup { get; set; } = true;

    /// <summary>
    /// Program açıkken takip edilen hisselere kaç dakikada bir bakılacağı; 0 kendiliğinden bakmayı kapatır.
    /// </summary>
    public int WatchRefreshMinutes { get; set; } = 15;

    public string ResolvedDataDirectory { get; private set; } = string.Empty;

    public string DatabasePath => Path.Combine(ResolvedDataDirectory, DatabaseFileName);

    public string BackupDirectory => Path.Combine(ResolvedDataDirectory, "Yedekler");

    public string ConnectionString => $"Data Source={DatabasePath};Foreign Keys=True";

    /// <summary>
    /// Kullanılacak veri klasörünü belirler ve oluşturur.
    /// </summary>
    public void Resolve()
    {
        var candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(DataDirectory))
            candidates.Add(Environment.ExpandEnvironmentVariables(DataDirectory));

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "Data"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VarlikTakip"));

        foreach (var dir in candidates)
        {
            if (CanWrite(dir))
            {
                ResolvedDataDirectory = Path.GetFullPath(dir);
                Directory.CreateDirectory(BackupDirectory);
                return;
            }
        }

        throw new IOException("Veri klasörüne yazılamıyor: " + string.Join(", ", candidates));
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".yazma-testi");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
