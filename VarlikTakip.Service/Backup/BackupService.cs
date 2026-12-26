using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using VarlikTakip.Data.Schema;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Configuration;
using VarlikTakip.Service.Movements;

namespace VarlikTakip.Service.Backup;

/// <summary>
/// Veri dosyasının yedeğini alır, yedekten geri yükler ve hareketleri Excel'in açabileceği CSV'ye aktarır.
/// </summary>
public interface IBackupService
{
    /// <summary>
    /// Veri dosyasının tutarlı bir kopyasını verilen yola yazar.
    /// </summary>
    Task CreateBackupAsync(string targetPath, CancellationToken ct = default);

    /// <summary>
    /// Bugün yedek alınmadıysa yedek klasörüne günlük yedek alır, eskileri temizler.
    /// </summary>
    Task<string?> CreateDailyBackupAsync(CancellationToken ct = default);

    /// <summary>
    /// Geri alınamaz bir işlemden önce yedek klasörüne zaman damgalı yedek alır; dosya yolunu döner.
    /// </summary>
    Task<string> CreateSafetyBackupAsync(string reason, CancellationToken ct = default);

    /// <summary>
    /// Seçilen yedeği geri yükler; mevcut veri önce yedek klasörüne kopyalanır.
    /// </summary>
    Task RestoreAsync(string sourcePath, CancellationToken ct = default);

    /// <summary>
    /// Tüm hareketleri noktalı virgülle ayrılmış CSV olarak yazar.
    /// </summary>
    Task ExportMovementsCsvAsync(string targetPath, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IBackupService"/> uygulaması.
/// </summary>
public sealed class BackupService : IBackupService
{
    private const string DailyPrefix = "gunluk-";

    private readonly StorageOptions _storage;
    private readonly IMovementService _movements;

    public BackupService(StorageOptions storage, IMovementService movements)
    {
        _storage = storage;
        _movements = movements;
    }

    public async Task CreateBackupAsync(string targetPath, CancellationToken ct = default)
    {
        var full = Path.GetFullPath(targetPath);
        if (string.Equals(full, Path.GetFullPath(_storage.DatabasePath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Yedek, çalışan veri dosyasının üzerine yazılamaz.");

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        if (File.Exists(full))
            File.Delete(full);

        await using var connection = new SqliteConnection(_storage.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $path;";
        command.Parameters.AddWithValue("$path", full);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<string?> CreateDailyBackupAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_storage.BackupDirectory);
        var path = Path.Combine(_storage.BackupDirectory, $"{DailyPrefix}{DateTime.Today:yyyy-MM-dd}.db");
        if (File.Exists(path))
            return null;

        await CreateBackupAsync(path, ct);

        var old = Directory.GetFiles(_storage.BackupDirectory, DailyPrefix + "*.db")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .Skip(Math.Max(1, _storage.KeepDailyBackups));
        foreach (var file in old)
            File.Delete(file);

        return path;
    }

    public async Task<string> CreateSafetyBackupAsync(string reason, CancellationToken ct = default)
    {
        var path = Path.Combine(_storage.BackupDirectory, $"{reason}-{DateTime.Now:yyyy-MM-dd-HHmmss}.db");
        await CreateBackupAsync(path, ct);
        return path;
    }

    public async Task RestoreAsync(string sourcePath, CancellationToken ct = default)
    {
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("Yedek dosyası bulunamadı.", sourcePath);

        Validate(sourcePath);

        await CreateSafetyBackupAsync("geri-yukleme-oncesi", ct);

        SqliteConnection.ClearAllPools();
        File.Copy(sourcePath, _storage.DatabasePath, overwrite: true);
        DatabaseInitializer.EnsureSchema(_storage.ConnectionString);
    }

    public async Task ExportMovementsCsvAsync(string targetPath, CancellationToken ct = default)
    {
        var movements = await _movements.GetAllAsync(ct);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        sb.AppendLine("Tarih;Tür;Kaynak;Hedef;Tutar;Hedef miktar;İşlem ücreti;Maliyet TL;Kategori;Şablon;Not");
        foreach (var m in movements.OrderBy(m => m.Date).ThenBy(m => m.Id))
        {
            sb.Append(m.Date.ToString("yyyy-MM-dd", inv)).Append(';')
              .Append(Csv(DisplayNames.MovementType(m.Type))).Append(';')
              .Append(Csv(m.SourceAsset?.Name)).Append(';')
              .Append(Csv(m.TargetAsset?.Name)).Append(';')
              .Append(m.Amount.ToString(DisplayNames.Culture)).Append(';')
              .Append(m.TargetAmount?.ToString(DisplayNames.Culture)).Append(';')
              .Append(m.Fee?.ToString(DisplayNames.Culture)).Append(';')
              .Append(m.CostTry?.ToString(DisplayNames.Culture)).Append(';')
              .Append(Csv(m.Category?.Name)).Append(';')
              .Append(Csv(m.Template?.Name)).Append(';')
              .Append(Csv(m.Note))
              .AppendLine();
        }

        await File.WriteAllTextAsync(targetPath, sb.ToString(), new UTF8Encoding(true), ct);
    }

    private static void Validate(string path)
    {
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            connection.Open();

            var version = DatabaseInitializer.GetVersion(connection);
            if (version > DatabaseInitializer.LatestVersion)
                throw new InvalidOperationException("Bu yedek programın daha yeni bir sürümüyle alınmış. Önce programı güncelleyin.");

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Assets', 'Movements');";
            if (Convert.ToInt32(command.ExecuteScalar()) != 2)
                throw new InvalidOperationException("Seçilen dosya bir VarlikTakip yedeği değil.");
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException("Seçilen dosya okunamadı: " + ex.Message, ex);
        }
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.IndexOfAny([';', '"', '\n', '\r']) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
