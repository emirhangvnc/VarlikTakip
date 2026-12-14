using System.Reflection;
using Microsoft.Data.Sqlite;

namespace VarlikTakip.Data.Schema;

/// <summary>
/// Gömülü SQL betiklerini sırayla çalıştırır. Uygulanan son betik numarası <c>PRAGMA user_version</c> içinde tutulur.
/// </summary>
public static class DatabaseInitializer
{
    private const string ScriptPrefix = "VarlikTakip.Data.Schema.Scripts.";

    /// <summary>
    /// Veritabanı dosyasını yoksa oluşturur ve eksik şema betiklerini uygular.
    /// </summary>
    public static void EnsureSchema(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var current = GetVersion(connection);

        foreach (var (version, sql) in LoadScripts().Where(s => s.Version > current))
        {
            using var transaction = connection.BeginTransaction();

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = $"PRAGMA user_version = {version};";
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
    }

    /// <summary>
    /// Veritabanında uygulanmış son şema numarasını okur.
    /// </summary>
    public static int GetVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>
    /// Uygulamanın bildiği en yüksek şema numarası.
    /// </summary>
    public static int LatestVersion => LoadScripts().Select(s => s.Version).DefaultIfEmpty(0).Max();

    private static IEnumerable<(int Version, string Sql)> LoadScripts()
    {
        var assembly = Assembly.GetExecutingAssembly();

        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ScriptPrefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .Select(n =>
            {
                var file = n[ScriptPrefix.Length..];
                var number = int.Parse(file[..file.IndexOf('_')]);
                using var stream = assembly.GetManifestResourceStream(n)!;
                using var reader = new StreamReader(stream);
                return (number, reader.ReadToEnd());
            })
            .OrderBy(s => s.number)
            .ToList();
    }
}
