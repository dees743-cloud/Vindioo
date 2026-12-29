using System.IO;
using Microsoft.Data.Sqlite;

namespace Vindioo.Services;

/// <summary>
/// Elke dag een reservekopie van <c>vindioo.db</c>, en terugzetten als het origineel stuk is.
///
/// <para>In dat ene bestand zitten je oordelen, de geleerde regels, je favorieten en alle geleerde prijzen. Er was geen
/// kopie van, en raakte het beschadigd, dan startte Vindioo niet meer (nagekeken op 29 december 2026).</para>
/// </summary>
public static class DatabaseBackup
{
    /// <summary>Zoveel dagen blijven staan. Een kopie is zo groot als de databank zelf, eind 2026 zo'n 13 MB.</summary>
    public const int Keep = 7;

    private static readonly object Slot = new();

    private static string[] Copies(string folder) => Directory.Exists(folder)
        ? Directory.GetFiles(folder, "vindioo-????-??-??.db").OrderByDescending(f => f, StringComparer.Ordinal).ToArray()
        : Array.Empty<string>();

    /// <summary>
    /// Maakt de kopie van vandaag, als die er nog niet is. Met de reservekopie van SQLite zelf en niet met
    /// <c>File.Copy</c>: die zou een halve schrijfbeurt kunnen meenemen.
    /// </summary>
    /// <returns>Of er een kopie bijkwam.</returns>
    public static bool MakeIfDue(string database, string folder, DateTime now)
    {
        lock (Slot)
        {
            var doel = Path.Combine(folder, $"vindioo-{now:yyyy-MM-dd}.db");
            if (File.Exists(doel) || !File.Exists(database)) return false;

            Directory.CreateDirectory(folder);
            var bezig = doel + ".bezig";
            File.Delete(bezig);

            using (var van = Connect(database, SqliteOpenMode.ReadOnly))
            using (var naar = Connect(bezig, SqliteOpenMode.ReadWriteCreate))
                van.BackupDatabase(naar);

            // Een kopie van een stukke databank mag nooit een goede verdringen.
            if (!IsHealthy(bezig))
            {
                File.Delete(bezig);
                throw new InvalidDataException("de databank is beschadigd; de vorige kopieën blijven staan");
            }

            File.Move(bezig, doel);
            foreach (var oud in Copies(folder).Skip(Keep)) File.Delete(oud);
            return true;
        }
    }

    /// <summary>Is dit de fout van een beschadigd bestand? Een databank die enkel bezet is, hoort niet vervangen te worden.</summary>
    public static bool IsDamage(SqliteException fout) => fout.SqliteErrorCode is 11 or 26;

    /// <summary>
    /// Zet de jongste goede kopie terug. Het stukke bestand blijft ernaast staan, want misschien is er nog iets uit te halen.
    /// </summary>
    /// <returns>Van welke dag de kopie is, of null als er geen goede is.</returns>
    public static string? Restore(string database, string folder, DateTime now)
    {
        lock (Slot)
        {
            if (Copies(folder).FirstOrDefault(IsHealthy) is not { } kopie) return null;

            SqliteConnection.ClearAllPools();
            if (File.Exists(database)) File.Move(database, $"{database}.stuk-{now:yyyyMMdd-HHmmss}");

            // Een achtergebleven schrijflogboek hoort bij het stukke bestand, en zou de kopie meteen bederven.
            foreach (var staart in new[] { "-journal", "-wal", "-shm" }) File.Delete(database + staart);

            File.Copy(kopie, database);
            return Path.GetFileNameWithoutExtension(kopie)["vindioo-".Length..];
        }
    }

    private static bool IsHealthy(string file)
    {
        try
        {
            using var connection = Connect(file, SqliteOpenMode.ReadOnly);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            return command.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>Zonder pool, anders houdt SQLite het bestand vast en kan het niet hernoemd worden.</summary>
    private static SqliteConnection Connect(string file, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }
}
