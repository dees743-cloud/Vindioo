using System.Text.Json;
using Microsoft.Data.Sqlite;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Het logboek van gemelde koopjes, voor het tabblad Koopjes, en de regels die uit jouw redenen komen.
///
/// <para>Los van de tabel <c>bargains</c>. Die houdt bij welk label er nu op een kaart staat, en raakt dat kwijt zodra iets
/// geen koopje meer is. Wat je beoordeelde, moet blijven staan.</para>
/// </summary>
public partial class HistoryStore
{
    private static void MaakKoopjeslogboek(SqliteConnection connection)
    {
        using var kijk = connection.CreateCommand();
        kijk.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'bargainlog'";
        var bestond = Convert.ToInt32(kijk.ExecuteScalar()) > 0;

        using var maak = connection.CreateCommand();
        maak.CommandText = """
            CREATE TABLE IF NOT EXISTS bargainlog (
                key         TEXT PRIMARY KEY,
                kind        INTEGER NOT NULL,
                source      TEXT NOT NULL,
                externalId  TEXT NOT NULL,
                title       TEXT NOT NULL,
                price       REAL,
                priceLabel  TEXT NOT NULL DEFAULT '',
                location    TEXT NOT NULL DEFAULT '',
                url         TEXT NOT NULL DEFAULT '',
                image       TEXT NOT NULL DEFAULT '',
                largeImage  TEXT NOT NULL DEFAULT '',
                shipping    REAL,
                note        TEXT NOT NULL,
                description TEXT NOT NULL DEFAULT '',
                foundAt     TEXT NOT NULL,
                verdict     INTEGER NOT NULL DEFAULT 0,
                reason      TEXT NOT NULL DEFAULT '',
                reply       TEXT NOT NULL DEFAULT '',
                pending     INTEGER NOT NULL DEFAULT 0,
                withheldBy  INTEGER
            );

            CREATE INDEX IF NOT EXISTS bargainlog_found ON bargainlog (foundAt);

            CREATE TABLE IF NOT EXISTS lessons (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                rule      TEXT NOT NULL,
                text      TEXT NOT NULL,
                reason    TEXT NOT NULL,
                enabled   INTEGER NOT NULL,
                createdAt TEXT NOT NULL
            );
            """;
        maak.ExecuteNonQuery();
        AddColumn(connection, "lessons", "proposedFor", "TEXT NOT NULL DEFAULT ''");

        // Wat je er zelf voor betaalde en voor kreeg.
        AddColumn(connection, "bargainlog", "boughtPrice", "REAL");
        AddColumn(connection, "bargainlog", "soldPrice", "REAL");
        AddColumn(connection, "bargainlog", "soldAt", "TEXT");

        // Welk bericht in Telegram bij welk zoekertje hoort; zie TelegramVerdicts.
        using var berichten = connection.CreateCommand();
        berichten.CommandText = "CREATE TABLE IF NOT EXISTS telegrammessages (id INTEGER PRIMARY KEY, key TEXT NOT NULL, sentAt TEXT NOT NULL)";
        berichten.ExecuteNonQuery();
        if (bestond) return;

        // De eerste keer: wat vroeger gemeld is en nog in de bewaarde resultaten staat, komt er meteen in. Van de rest
        // is enkel het label bewaard en niet de titel, dus die valt niet meer te tonen.
        using var vul = connection.CreateCommand();
        vul.CommandText = """
            INSERT OR IGNORE INTO bargainlog
                (key, kind, source, externalId, title, price, priceLabel, location, url, image, largeImage, shipping, note, foundAt)
            SELECT b.key, CASE WHEN json_valid(s.config) THEN COALESCE(json_extract(s.config, '$.HuntKind'), 0) ELSE 0 END,
                   o.source, o.externalId, o.title, o.price, o.priceLabel, o.location, o.url, o.image, o.largeImage, o.shipping, b.note, b.foundAt
            FROM bargains b
            JOIN outcome o ON o.source || ':' || o.externalId = b.key
            JOIN searches s ON s.id = o.searchId
            WHERE json_valid(s.config) AND json_extract(s.config, '$.IsHunt') = 1
            """;
        var aantal = vul.ExecuteNonQuery();
        if (aantal > 0) Log.Write($"koopjes: {aantal} eerder gemelde koopjes in het nieuwe tabblad gezet");
    }

    /// <summary>
    /// Zet een koopje in het logboek. Wordt hetzelfde zoekertje later opnieuw gemeld, dan staat het weer bovenaan, met de
    /// prijs van nu; je oordeel blijft.
    /// </summary>
    /// <param name="withheldBy">De regel die het tegenhield, of null als het gemeld is.</param>
    public void LogBargain(Listing listing, HuntKind kind, string note, string description, int? withheldBy = null, DateTime? foundAt = null)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO bargainlog
                (key, kind, source, externalId, title, price, priceLabel, location, url, image, largeImage, shipping, note, description, foundAt, withheldBy)
            VALUES ($key, $kind, $source, $id, $title, $price, $label, $location, $url, $image, $large, $shipping, $note, $description, $at, $by)
            ON CONFLICT(key) DO UPDATE SET title = $title, price = $price, priceLabel = $label, shipping = $shipping, note = $note,
                description = CASE WHEN $description = '' THEN description ELSE $description END, foundAt = $at, withheldBy = $by
            """;
        command.Parameters.AddWithValue("$key", listing.Key);
        command.Parameters.AddWithValue("$kind", (int)kind);
        command.Parameters.AddWithValue("$source", listing.Source);
        command.Parameters.AddWithValue("$id", listing.ExternalId);
        command.Parameters.AddWithValue("$title", listing.Title);
        command.Parameters.AddWithValue("$price", (object?)listing.Price ?? DBNull.Value);
        command.Parameters.AddWithValue("$label", listing.PriceLabel);
        command.Parameters.AddWithValue("$location", listing.Location);
        command.Parameters.AddWithValue("$url", listing.Url);
        command.Parameters.AddWithValue("$image", listing.Thumbnail);
        command.Parameters.AddWithValue("$large", listing.LargeImageUrl);
        command.Parameters.AddWithValue("$shipping", (object?)listing.ShippingCost ?? DBNull.Value);
        command.Parameters.AddWithValue("$note", note);
        command.Parameters.AddWithValue("$description", description.Length > 2000 ? description[..2000] : description);
        command.Parameters.AddWithValue("$at", (foundAt ?? DateTime.Now).ToString("o"));
        command.Parameters.AddWithValue("$by", (object?)withheldBy ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>De koopjes van een periode, nieuwste eerst. Zonder grenzen: allemaal.</summary>
    /// <param name="to">Tot, en zonder dat tijdstip zelf.</param>
    public List<BargainRecord> GetBargainLog(DateTime? from = null, DateTime? to = null)
    {
        var uit = new List<BargainRecord>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        // Het "o"-formaat sorteert als tekst op tijd, zolang er enkel op het deel zonder tijdzone vergeleken wordt.
        command.CommandText = """
            SELECT kind, source, externalId, title, price, priceLabel, location, url, image, largeImage, shipping,
                   note, description, foundAt, verdict, reason, reply, pending, withheldBy, boughtPrice, soldPrice
            FROM bargainlog
            WHERE ($from = '' OR substr(foundAt, 1, 19) >= $from) AND ($to = '' OR substr(foundAt, 1, 19) < $to)
            ORDER BY substr(foundAt, 1, 27) DESC, rowid
            """;
        command.Parameters.AddWithValue("$from", from?.ToString("s") ?? "");
        command.Parameters.AddWithValue("$to", to?.ToString("s") ?? "");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var listing = new Listing
            {
                Source = reader.GetString(1),
                ExternalId = reader.GetString(2),
                Title = reader.GetString(3),
                Price = reader.IsDBNull(4) ? null : (decimal)reader.GetDouble(4),
                PriceLabel = reader.GetString(5),
                Location = reader.GetString(6),
                Url = reader.GetString(7),
                LargeImageUrl = reader.GetString(9),
                ShippingCost = reader.IsDBNull(10) ? null : (decimal)reader.GetDouble(10),
                BargainText = reader.GetString(11)
            };
            if (reader.GetString(8) is { Length: > 0 } foto) listing.ImageUrls.Add(foto);

            uit.Add(new BargainRecord
            {
                Listing = listing,
                Kind = (HuntKind)reader.GetInt32(0),
                Description = reader.GetString(12),
                FoundAt = DateTime.Parse(reader.GetString(13), null, System.Globalization.DateTimeStyles.RoundtripKind),
                Verdict = (BargainVerdict)reader.GetInt32(14),
                Reason = reader.GetString(15),
                SavedReason = reader.GetString(15),
                Reply = reader.GetString(16),
                IsPending = reader.GetInt32(17) != 0,
                WithheldBy = reader.IsDBNull(18) ? null : reader.GetInt32(18),
                BoughtPrice = reader.IsDBNull(19) ? null : (decimal)reader.GetDouble(19),
                SoldPrice = reader.IsDBNull(20) ? null : (decimal)reader.GetDouble(20)
            });
        }

        return uit;
    }

    /// <summary>Bewaart je oordeel, je reden en wat Vindioo ermee deed.</summary>
    public void SaveVerdict(BargainRecord record)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE bargainlog SET verdict = $verdict, reason = $reason, reply = $reply, pending = $pending, withheldBy = $by WHERE key = $key
            """;
        command.Parameters.AddWithValue("$verdict", (int)record.Verdict);
        command.Parameters.AddWithValue("$reason", record.SavedReason);
        command.Parameters.AddWithValue("$reply", record.Reply);
        command.Parameters.AddWithValue("$pending", record.IsPending ? 1 : 0);
        command.Parameters.AddWithValue("$by", (object?)record.WithheldBy ?? DBNull.Value);
        command.Parameters.AddWithValue("$key", record.Listing.Key);
        command.ExecuteNonQuery();
    }

    /// <summary>Bewaart wat je betaalde en waarvoor je het verkocht. Het tijdstip van de verkoop is dat van de eerste keer.</summary>
    public void SaveTrade(BargainRecord record)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE bargainlog SET boughtPrice = $bought, soldPrice = $sold,
                soldAt = CASE WHEN $sold IS NULL THEN NULL ELSE COALESCE(soldAt, $at) END WHERE key = $key
            """;
        command.Parameters.AddWithValue("$bought", (object?)record.BoughtPrice ?? DBNull.Value);
        command.Parameters.AddWithValue("$sold", (object?)record.SoldPrice ?? DBNull.Value);
        command.Parameters.AddWithValue("$at", DateTime.Now.ToString("o"));
        command.Parameters.AddWithValue("$key", record.Listing.Key);
        command.ExecuteNonQuery();
    }

    /// <summary>Je eigen verkopen van een jacht: de beste prijsbron die er is, want dit kreeg je er echt voor.</summary>
    public List<MarketPrice> GetOwnSales(HuntKind kind)
    {
        var uit = new List<MarketPrice>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, soldPrice, soldAt, title FROM bargainlog WHERE soldPrice IS NOT NULL AND soldAt IS NOT NULL AND kind = $kind";
        command.Parameters.AddWithValue("$kind", (int)kind);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            uit.Add(new("eigen:" + reader.GetString(0), (decimal)reader.GetDouble(1),
                        DateTime.Parse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind), reader.GetString(3)));
        return uit;
    }

    /// <summary>Hoeveel er gemeld is sinds een tijdstip, en nog geen oordeel kreeg.</summary>
    public int CountBargainsSince(DateTime since)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM bargainlog WHERE withheldBy IS NULL AND verdict = 0 AND substr(foundAt, 1, 19) >= $since";
        command.Parameters.AddWithValue("$since", since.ToString("s"));
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>De zoekwoorden die ooit een koopje opleverden dat jij niet afkeurde. Loten niet: die geeft elk breed woord.</summary>
    public HashSet<string> GetProductiveTerms()
    {
        var uit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT DISTINCT o.huntTerm FROM outcome o JOIN bargainlog b ON b.key = o.source || ':' || o.externalId
            WHERE o.huntTerm <> '' AND b.verdict <> 2 AND b.withheldBy IS NULL AND b.note NOT LIKE '{Listing.LotLabel}%'
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read()) uit.Add(reader.GetString(0));
        return uit;
    }

    // ---------- berichten in Telegram ----------

    /// <summary>Zo lang werken de knoppen onder een bericht.</summary>
    private static readonly TimeSpan KnoppenGeldig = TimeSpan.FromDays(30);

    public void AddTelegramMessage(long id, string key)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM telegrammessages WHERE sentAt < $oud; INSERT OR REPLACE INTO telegrammessages (id, key, sentAt) VALUES ($id, $key, $at)";
        command.Parameters.AddWithValue("$oud", (DateTime.UtcNow - KnoppenGeldig).ToString("o"));
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    public bool HasTelegramMessages()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM telegrammessages WHERE sentAt >= $vanaf)";
        command.Parameters.AddWithValue("$vanaf", (DateTime.UtcNow - KnoppenGeldig).ToString("o"));
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    public string? GetTelegramKey(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key FROM telegrammessages WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() as string;
    }

    /// <summary>Wat niet opnieuw gemeld mag worden: door jou afgekeurd, of door een regel tegengehouden.</summary>
    public HashSet<string> GetRejectedBargains()
    {
        var uit = new HashSet<string>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key FROM bargainlog WHERE verdict = 2 OR (withheldBy IS NOT NULL AND verdict <> 1)";
        using var reader = command.ExecuteReader();
        while (reader.Read()) uit.Add(reader.GetString(0));
        return uit;
    }

    // ---------- de geleerde regels ----------

    public List<BargainLesson> GetLessons()
    {
        var uit = new List<BargainLesson>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, rule, text, reason, enabled, (SELECT COUNT(*) FROM bargainlog WHERE withheldBy = lessons.id), proposedFor
            FROM lessons ORDER BY id DESC
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (JsonSerializer.Deserialize<LessonRule>(reader.GetString(1)) is not { } regel) continue;
            uit.Add(new BargainLesson
            {
                Id = reader.GetInt32(0), Rule = regel, Text = BargainLessons.Describe(regel), Reason = reader.GetString(3),
                Enabled = reader.GetInt32(4) != 0, Withheld = reader.GetInt32(5), ProposedFor = reader.GetString(6)
            });
        }
        return uit;
    }

    public int AddLesson(LessonRule rule, string text, string reason, bool enabled, string proposedFor = "")
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO lessons (rule, text, reason, enabled, createdAt, proposedFor) VALUES ($rule, $text, $reason, $enabled, $at, $for); SELECT last_insert_rowid();";
        command.Parameters.AddWithValue("$rule", JsonSerializer.Serialize(rule));
        command.Parameters.AddWithValue("$text", text);
        command.Parameters.AddWithValue("$reason", reason);
        command.Parameters.AddWithValue("$for", proposedFor);
        command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$at", DateTime.Now.ToString("o"));
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public void SetLessonEnabled(int id, bool enabled)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE lessons SET enabled = $enabled, proposedFor = '' WHERE id = $id";
        command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void DeleteLesson(int id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM lessons WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }
}
