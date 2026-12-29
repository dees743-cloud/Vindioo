using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Bewaart vastgezette zoekopdrachten en onthoudt welke zoekertjes
/// al eens getoond zijn, zodat nieuwe herkenbaar blijven.
///
/// Naast naam en zoekterm heeft elke zoekopdracht een blokje JSON met zijn
/// sites, filters en schema. Dat blokje is wat de planner uitvoert wanneer de
/// app op de achtergrond draait.
/// </summary>
public partial class HistoryStore
{
    private readonly string _connectionString;

    public HistoryStore()
    {
        Directory.CreateDirectory(AppPaths.Folder);
        _connectionString = $"Data Source={AppPaths.DatabaseFile}";

        bool nieuweKolom;
        try
        {
            nieuweKolom = Initialize();
        }
        catch (SqliteException ex) when (DatabaseBackup.IsDamage(ex))
        {
            // Beschadigd: vroeger startte Vindioo dan niet meer.
            Log.Write($"de databank is beschadigd - {ex.Message}");
            if (DatabaseBackup.Restore(AppPaths.DatabaseFile, AppPaths.BackupFolder, DateTime.Now) is not { } dag) throw;

            Log.Write($"de reservekopie van {dag} is teruggezet; het stukke bestand staat ernaast");
            Troubles.Set("databank", $"Je databank was beschadigd. De kopie van {dag} is teruggezet; wat er daarna bijkwam, is weg.");
            nieuweKolom = Initialize();
        }

        if (nieuweKolom) StartpuntBekeken();
    }

    /// <summary>
    /// Maakt de tabellen aan als ze nog niet bestaan. Geeft true terug wanneer de kolom
    /// <c>lastViewed</c> er net bijkwam: dan moeten de bestaande zoekopdrachten nog een
    /// startpunt krijgen (zie <see cref="StartpuntBekeken"/>).
    /// </summary>
    private bool Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS searches (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                name      TEXT NOT NULL,
                query     TEXT NOT NULL,
                sites     TEXT NOT NULL DEFAULT '',
                minPrice  REAL,
                maxPrice  REAL,
                lastRun   TEXT,
                country   TEXT NOT NULL DEFAULT '',
                photosOnly INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS seen (
                searchId  INTEGER NOT NULL,
                key       TEXT NOT NULL,
                firstSeen TEXT NOT NULL,
                PRIMARY KEY (searchId, key)
            );

            CREATE TABLE IF NOT EXISTS outcome (
                searchId    INTEGER NOT NULL,
                position    INTEGER NOT NULL,
                source      TEXT NOT NULL,
                externalId  TEXT NOT NULL,
                title       TEXT NOT NULL,
                price       REAL,
                priceLabel  TEXT NOT NULL DEFAULT '',
                location    TEXT NOT NULL DEFAULT '',
                url         TEXT NOT NULL DEFAULT '',
                image       TEXT NOT NULL DEFAULT '',
                largeImage  TEXT NOT NULL DEFAULT '',
                isNew       INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (searchId, position)
            );

            CREATE TABLE IF NOT EXISTS favorites (
                key         TEXT PRIMARY KEY,
                source      TEXT NOT NULL,
                externalId  TEXT NOT NULL,
                title       TEXT NOT NULL,
                price       REAL,
                priceLabel  TEXT NOT NULL DEFAULT '',
                location    TEXT NOT NULL DEFAULT '',
                url         TEXT NOT NULL DEFAULT '',
                image       TEXT NOT NULL DEFAULT '',
                largeImage  TEXT NOT NULL DEFAULT '',
                addedAt     TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS recent (
                query TEXT PRIMARY KEY,
                ranAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS fieldchecks (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                site       TEXT NOT NULL COLLATE NOCASE,
                measuredAt TEXT NOT NULL,
                count      INTEGER NOT NULL,
                untitled   INTEGER NOT NULL,
                priced     INTEGER NOT NULL,
                withPhoto  INTEGER NOT NULL,
                withLink   INTEGER NOT NULL,
                suspect    TEXT NOT NULL DEFAULT '',
                warning    TEXT NOT NULL DEFAULT '',
                reported   INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS marketprices (
                product   TEXT PRIMARY KEY,
                checkedAt TEXT NOT NULL,
                prices    TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS bargains (
                key     TEXT PRIMARY KEY,
                note    TEXT NOT NULL,
                foundAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS seenprices (
                listing TEXT PRIMARY KEY,
                model   TEXT NOT NULL,
                words   TEXT NOT NULL,
                seller  TEXT NOT NULL,
                title   TEXT NOT NULL,
                price   REAL NOT NULL,
                seenAt  TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS seenprices_model ON seenprices (model);

            CREATE TABLE IF NOT EXISTS readpages (
                key     TEXT PRIMARY KEY,
                product TEXT NOT NULL
            );
            """;

        // Een oudere databank heeft nog een tabel "hidden": de zoekertjes die met het oogje
        // weggeklikt waren. Die mogelijkheid is er sinds september 2026 uit - je zoekt om te
        // zien, niet om te verbergen - en de tabel wordt niet meer gelezen. Ze blijft staan
        // in plaats van weggegooid te worden; dan gaat er niets verloren.

        command.ExecuteNonQuery();

        // Alles wat een zoekopdracht rijker maakt dan naam en prijs — de sites
        // met hun eigen filters, het schema, de verfijning — staat als JSON in
        // een enkele kolom. Per veld een kolom zou betekenen dat elke nieuwe
        // instelling opnieuw een migratie vraagt; zo blijft de tabel stabiel.
        AddColumn(connection, "searches", "config", "TEXT NOT NULL DEFAULT ''");
        AddColumn(connection, "searches", "newCount", "INTEGER NOT NULL DEFAULT 0");

        // Wanneer een bewaarde veiling sluit, en welke waarschuwing daarvoor al vertrok.
        //
        // Een favoriet bewaarde zijn einddatum tot 2 oktober 2026 niet: hij stond enkel in het
        // geheugen, dus na een herstart wist de app van geen enkele favoriet nog wanneer hij
        // afliep. Dat is net wat AuctionWatch nodig heeft, en een waarschuwing die een herstart
        // niet overleeft is geen waarschuwing.
        AddColumn(connection, "favorites", "endsAt", "TEXT");
        AddColumn(connection, "favorites", "alertedLead", "INTEGER");

        // Per favoriet in plaats van één keer voor alles, sinds 4 oktober 2026. Leeg betekent
        // "niets sturen", dus een bestaande favoriet begint vanzelf stil - en dat hoort, want
        // niemand heeft voor hém iets gekozen.
        AddColumn(connection, "favorites", "alertLeads", "TEXT NOT NULL DEFAULT ''");
        AddColumn(connection, "favorites", "alertChannels", "INTEGER NOT NULL DEFAULT 0");

        // De prijswacht, erbij op 4 oktober 2026. notifiedPrice is het ijkpunt waartegen
        // vergeleken wordt; priceCheckedAt houdt de rem op het aantal verzoeken.
        AddColumn(connection, "favorites", "alertPrice", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(connection, "favorites", "notifiedPrice", "REAL");
        AddColumn(connection, "favorites", "priceCheckedAt", "TEXT");

        // De laatst bekende prijs, los van de prijs bij het bewaren. Erbij op 7 oktober 2026:
        // de kaart toonde het bedrag van de dag dat je de favoriet bewaarde, en dat werd nooit
        // bijgewerkt - ook niet nadat de prijswacht je net een bericht had gestuurd.
        AddColumn(connection, "favorites", "currentPrice", "REAL");

        // Bij een jacht: via welk zoekwoord een zoekertje binnenkwam, en wanneer.
        AddColumn(connection, "outcome", "huntTerm", "TEXT NOT NULL DEFAULT ''");
        AddColumn(connection, "outcome", "huntAt", "TEXT");
        AddColumn(connection, "outcome", "shipping", "REAL");

        // De vergelijking met andere toestellen (PriceIndicator.CompareList). Bewaard en niet opnieuw
        // berekend: de verkoper en de veilingtijd staan niet in deze tabel, en zonder die twee zou
        // een bod na een herstart ineens als vraagprijs tellen.
        AddColumn(connection, "outcome", "compare", "TEXT NOT NULL DEFAULT ''");
        AddColumn(connection, "outcome", "bargain", "TEXT NOT NULL DEFAULT ''");

        MaakKoopjeslogboek(connection);

        // Wanneer je de zoekopdracht laatst opende; zie SavedSearch.LastViewed.
        return AddColumn(connection, "searches", "lastViewed", "TEXT");
    }

    /// <summary>
    /// Voegt een kolom toe wanneer die er nog niet staat. SQLite kent geen
    /// "ADD COLUMN IF NOT EXISTS", dus we kijken eerst in de tabelbeschrijving.
    /// Geeft true terug als de kolom er net bijkwam.
    /// </summary>
    private static bool AddColumn(SqliteConnection connection, string table, string column, string type)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = $name";
        check.Parameters.AddWithValue("$name", column);

        if (Convert.ToInt32(check.ExecuteScalar()) > 0) return false;

        using var add = connection.CreateCommand();
        add.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type}";
        add.ExecuteNonQuery();
        return true;
    }

    /// <summary>
    /// Eén keer, wanneer de kolom <c>lastViewed</c> er net bijkwam: geeft elke zoekopdracht die
    /// al gedraaid heeft een tijdstip "laatst bekeken" dat haar teller laat staan. Zonder
    /// startpunt zou alles wat ooit gezien werd als nieuw tellen: bij "Computer" 427
    /// zoekertjes in plaats van 64.
    ///
    /// Het startpunt komt uit de bewaarde resultaten van de laatste beurt: het laatste
    /// "eerst gezien" van wat toen al bekend was. Wat daarna opdook, is precies wat die
    /// beurt nieuw vond. Een zoekopdracht die nog nooit draaide, blijft leeg: voor haar is
    /// alles nieuw, zoals altijd bij de eerste beurt.
    /// </summary>
    private void StartpuntBekeken()
    {
        var zoekopdrachten = new List<(int Id, string? LastRun)>();

        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, lastRun FROM searches WHERE lastRun IS NOT NULL";
            using var reader = command.ExecuteReader();
            while (reader.Read()) zoekopdrachten.Add((reader.GetInt32(0), reader.GetString(1)));
        }

        foreach (var (id, lastRun) in zoekopdrachten)
        {
            var gezien = GetSeen(id);
            var resultaten = GetOutcome(id);

            DateTimeOffset? EerstGezien(Listing l) =>
                gezien.TryGetValue(l.Key, out var t) ? t : null;

            var gekend = resultaten.Where(l => !l.IsNew).Select(EerstGezien).Where(t => t is not null).ToList();
            var nieuw = resultaten.Where(l => l.IsNew).Select(EerstGezien).Where(t => t is not null).ToList();

            // Wat toen al bekend was, geldt als bekeken. Was alles nieuw (de eerste beurt),
            // dan net voor het eerste. Zonder bewaarde resultaten: het tijdstip van de beurt.
            var startpunt = gekend.Count > 0 ? gekend.Max()!.Value
                : nieuw.Count > 0 ? nieuw.Min()!.Value.AddTicks(-1)
                : LeesTijdstip(lastRun) ?? DateTimeOffset.Now;

            // De teller opnieuw tellen met dat startpunt, zodat ze klopt met wat de lijst toont.
            var nogNiet = resultaten.Count(l => EerstGezien(l) is not { } t || t > startpunt);

            using var connection = Open();
            using var update = connection.CreateCommand();
            update.CommandText = "UPDATE searches SET lastViewed = $viewed, newCount = $new WHERE id = $id";
            update.Parameters.AddWithValue("$viewed", startpunt.ToString("o"));
            update.Parameters.AddWithValue("$new", nogNiet);
            update.Parameters.AddWithValue("$id", id);
            update.ExecuteNonQuery();

            Log.Write($"zoekopdracht {id}: laatst bekeken op {startpunt:dd/MM HH:mm:ss} gezet, {nogNiet} nog niet bekeken");
        }
    }

    /// <summary>Een tijdstip zoals het in de databank staat ("o"-formaat, met de tijdzone erbij).</summary>
    private static DateTimeOffset? LeesTijdstip(string? tekst) =>
        DateTimeOffset.TryParse(tekst, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    // ---------- zoekopdrachten ----------

    public List<SavedSearch> GetAll()
    {
        var list = new List<SavedSearch>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, name, query, sites, minPrice, maxPrice, lastRun, config, newCount, lastViewed, " +
            "(SELECT COUNT(*) FROM outcome o JOIN bargains b ON b.key = o.source || ':' || o.externalId WHERE o.searchId = searches.id " +
            $"AND b.note NOT LIKE '{Listing.LotLabel}%') + " +
            "(SELECT COUNT(*) FROM outcome o WHERE o.searchId = searches.id AND o.bargain <> '' " +
            "AND NOT EXISTS (SELECT 1 FROM bargains b WHERE b.key = o.source || ':' || o.externalId)) " +
            "FROM searches ORDER BY name";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var search = new SavedSearch
            {
                Id = reader.GetInt32(0),

                // Kolom 1 is de oude naam. Die wordt niet meer gebruikt: de naam
                // is gewoon het zoekwoord met een hoofdletter.
                Query = reader.GetString(2),
                Sites = reader.GetString(3).Split('|', StringSplitOptions.RemoveEmptyEntries).ToList(),
                MinPrice = reader.IsDBNull(4) ? null : (decimal)reader.GetDouble(4),
                MaxPrice = reader.IsDBNull(5) ? null : (decimal)reader.GetDouble(5),
                LastRun = reader.IsDBNull(6) ? null : DateTime.Parse(reader.GetString(6)),
                NewCount = reader.GetInt32(8),
                BargainCount = reader.GetInt32(10),
                LastViewed = reader.IsDBNull(9) ? null : LeesTijdstip(reader.GetString(9))
            };

            ReadConfig(search, reader.GetString(7));

            // Zoekopdrachten van voor de instellingen per site: het lijstje
            // namen en de ene gedeelde prijs worden nu instellingen per site.
            search.MigrateLegacySites();

            list.Add(search);
        }

        return list;
    }

    /// <summary>
    /// De rijke instellingen staan als JSON in een enkele kolom. Gaat er iets mis
    /// met dat blokje, dan houden we de zoekopdracht met zijn standaardwaarden:
    /// een stukgelopen instelling mag de hele lijst niet meenemen.
    /// </summary>
    private static void ReadConfig(SavedSearch search, string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;

        try
        {
            var config = JsonSerializer.Deserialize<SearchConfig>(json);
            if (config is null) return;

            search.PhotosOnly = config.PhotosOnly;
            search.TitleOnly = config.TitleOnly;
            search.IsHunt = config.IsHunt;
            search.HuntKind = config.HuntKind;
            search.HuntTermsDone = config.HuntTermsDone ?? new();
            search.SiteSettings = config.SiteSettings;
            search.Schedule = config.Schedule;

            // Ontbreken bij zoekopdrachten van voor september 2026: dan gewoon leeg.
            search.LastErrors = config.LastErrors ?? new();
            search.FailureStreaks = config.FailureStreaks ?? new();
            search.LastCounts = config.LastCounts ?? new();
        }
        catch (Exception ex)
        {
            Log.Write($"zoekopdracht '{search.Name}': instellingen onleesbaar - {ex.Message}");
        }
    }

    private static string WriteConfig(SavedSearch search) => JsonSerializer.Serialize(new SearchConfig
    {
        PhotosOnly = search.PhotosOnly,
        TitleOnly = search.TitleOnly,
        IsHunt = search.IsHunt,
        HuntKind = search.HuntKind,
        HuntTermsDone = search.HuntTermsDone.Count > 0 ? search.HuntTermsDone : null,
        SiteSettings = search.SiteSettings,
        Schedule = search.Schedule,
        LastErrors = search.LastErrors,
        FailureStreaks = search.FailureStreaks,
        LastCounts = search.LastCounts
    });

    /// <summary>Vorm van het JSON-blokje in de kolom `config`.</summary>
    private sealed class SearchConfig
    {
        public bool PhotosOnly { get; set; }

        /// <summary>Enkel wat de zoekterm in zijn titel draagt; zie <see cref="SavedSearch.TitleOnly"/>.</summary>
        public bool TitleOnly { get; set; }

        /// <summary>Kiest Vindioo hier zelf de zoekwoorden? Zie <see cref="SavedSearch.IsHunt"/>.</summary>
        public bool IsHunt { get; set; }
        public HuntKind HuntKind { get; set; }
        public Dictionary<string, List<string>>? HuntTermsDone { get; set; }

        public List<SiteSetting> SiteSettings { get; set; } = new();
        public SearchSchedule Schedule { get; set; } = new();

        /// <summary>Wat er bij de laatste beurt misliep; zie <see cref="SavedSearch.LastErrors"/>.</summary>
        public Dictionary<string, string>? LastErrors { get; set; }

        /// <summary>Hoeveel beurten op rij elke site mislukte.</summary>
        public Dictionary<string, int>? FailureStreaks { get; set; }

        /// <summary>Hoeveel elke site vorige keer gaf; zie <see cref="SavedSearch.LastCounts"/>.</summary>
        public Dictionary<string, int>? LastCounts { get; set; }
    }

    /// <summary>
    /// Zet de sleutels van sites met een <see cref="SiteDefinition.IdPattern"/> om naar hun
    /// vaste id: "AlleVeilingen:https://.../kavel/123/...?fi=..." wordt "AlleVeilingen:123", in
    /// "al gezien", de favorieten en de bewaarde resultaten. Zonder dat telt elke kavel één
    /// keer opnieuw als nieuw zodra zo'n patroon erbij komt, met een melding over honderd
    /// zoekertjes die je al kende.
    ///
    /// Mag bij elke start draaien: een sleutel die al een id is, past niet meer op het patroon
    /// en blijft staan. Twee sleutels die hetzelfde id worden (de kavel van pagina 2 en die van
    /// pagina 3), worden er één. Geeft terug hoeveel rijen er veranderden.
    /// </summary>
    /// <summary>
    /// Hoe lang deze omzetting in totaal mag duren. Ze draait op de UI-draad bij élke start,
    /// dus hier hoort een harde bovengrens op te staan en niet alleen een limiet per match.
    ///
    /// Waarom per match niet volstaat: er wordt gematcht per RIJ in de databank. Met duizend
    /// rijen "al gezien" en een patroon dat telkens de limiet van 250 ms haalt, is dat vier
    /// minuten bevroren venster - en dat bij elke start opnieuw, tot je het sitebestand
    /// weghaalt. Met dit budget is het hoogstens twee seconden, één keer.
    /// </summary>
    private static readonly TimeSpan Omzetbudget = TimeSpan.FromSeconds(2);

    public int ApplyIdPatterns(IEnumerable<SiteDefinition> sites)
    {
        var totaal = 0;
        var klok = System.Diagnostics.Stopwatch.StartNew();

        foreach (var site in sites)
        {
            if (site.Engine != SiteEngine.Generic) continue;

            if (klok.Elapsed > Omzetbudget)
            {
                Log.Write($"sleutels omzetten duurde langer dan {Omzetbudget.TotalSeconds:0} s; " +
                          $"de rest is overgeslagen, te beginnen bij {site.Name}");
                break;
            }

            // Met een tijdslimiet, want dit patroon komt uit een sitebestand. Zie SitePattern.
            // Zonder patroon is de link zelf het id; ook die kan intussen korter geworden zijn (SchoonAdres).
            var zonder = string.IsNullOrWhiteSpace(site.IdPattern);
            var patroon = zonder ? null : Sources.SitePattern.Bouw(site.IdPattern, $"{site.Name} IdPattern");
            if (patroon is null && !zonder) continue;

            var voorvoegsel = site.Name + ":";

            string? NieuweSleutel(string sleutel)
            {
                if (!sleutel.StartsWith(voorvoegsel, StringComparison.Ordinal)) return null;
                var link = sleutel[voorvoegsel.Length..];
                var id = Sources.GenericSource.IdUitLink(patroon, link);
                return id == link ? null : voorvoegsel + id;
            }

            using var connection = Open();
            using var transaction = connection.BeginTransaction();

            List<(long RowId, string Waarde)> Lees(string sql)
            {
                var rijen = new List<(long, string)>();
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                command.Parameters.AddWithValue("$voor", voorvoegsel);
                command.Parameters.AddWithValue("$naam", site.Name);
                using var reader = command.ExecuteReader();
                while (reader.Read()) rijen.Add((reader.GetInt64(0), reader.GetString(1)));
                return rijen;
            }

            void Schrijf(string sql, long rowId, string sleutel, string id)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                command.Parameters.AddWithValue("$rij", rowId);
                command.Parameters.AddWithValue("$sleutel", sleutel);
                command.Parameters.AddWithValue("$id", id);
                totaal += command.ExecuteNonQuery();
            }

            const string metVoorvoegsel = "substr(key, 1, length($voor)) = $voor";

            foreach (var (rij, sleutel) in Lees($"SELECT rowid, key FROM seen WHERE {metVoorvoegsel}"))
                if (NieuweSleutel(sleutel) is { } nieuw)
                    Schrijf("UPDATE OR REPLACE seen SET key = $sleutel WHERE rowid = $rij", rij, nieuw, "");

            foreach (var (rij, sleutel) in Lees($"SELECT rowid, key FROM favorites WHERE {metVoorvoegsel}"))
                if (NieuweSleutel(sleutel) is { } nieuw)
                    Schrijf("UPDATE OR REPLACE favorites SET key = $sleutel, externalId = $id WHERE rowid = $rij",
                        rij, nieuw, nieuw[voorvoegsel.Length..]);

            foreach (var (rij, externId) in Lees("SELECT rowid, externalId FROM outcome WHERE source = $naam"))
                if (NieuweSleutel(voorvoegsel + externId) is { } nieuw)
                    Schrijf("UPDATE outcome SET externalId = $id WHERE rowid = $rij", rij, nieuw, nieuw[voorvoegsel.Length..]);

            // Twee bewaarde resultaten die hetzelfde zoekertje blijken: enkel het eerste blijft.
            Schrijf("DELETE FROM outcome WHERE source = $id AND rowid > $rij AND rowid NOT IN " +
                    "(SELECT MIN(rowid) FROM outcome GROUP BY searchId, source, externalId)", 0, "", site.Name);

            transaction.Commit();
        }

        if (totaal > 0) Log.Write($"IdPattern: {totaal} sleutel(s) omgezet naar het vaste id van hun zoekertje");
        return totaal;
    }

    /// <summary>
    /// Een site kreeg een andere naam. Alles wat aan die naam hing, gaat mee: de sites van
    /// elke bewaarde zoekopdracht, en de sleutels van "al gezien", de favorieten en de
    /// bewaarde resultaten.
    ///
    /// Waarom dit er is: een site hangt aan zijn weergavenaam, niet aan zijn Id. Een
    /// zoekertje heet "Facebook Marketplace:123", en een zoekopdracht onthoudt "Facebook
    /// Marketplace". Tot september 2026 viel een hernoemde site daardoor stil uit elke
    /// zoekopdracht en telde alles weer als nieuw.
    /// Overschakelen op het Id zou elke bestaande sleutel breken; de naam meenemen niet.
    /// </summary>
    public void RenameSource(string oud, string nieuw)
    {
        if (string.Equals(oud, nieuw, StringComparison.Ordinal)) return;

        using (var connection = Open())
        using (var transaction = connection.BeginTransaction())
        {
            void Voer(string sql)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                command.Parameters.AddWithValue("$oud", oud + ":");
                command.Parameters.AddWithValue("$nieuw", nieuw + ":");
                command.Parameters.AddWithValue("$oudNaam", oud);
                command.Parameters.AddWithValue("$nieuwNaam", nieuw);
                command.ExecuteNonQuery();
            }

            // Een sleutel is "Naam:extern-id". OR REPLACE: stond de nieuwe sleutel er al
            // (de site heette vroeger al eens zo), dan wint de hernoemde.
            const string nieuweSleutel = "$nieuw || substr(key, length($oud) + 1)";
            const string hoortErbij = "substr(key, 1, length($oud)) = $oud";

            Voer($"UPDATE OR REPLACE seen SET key = {nieuweSleutel} WHERE {hoortErbij}");
            Voer($"UPDATE OR REPLACE bargains SET key = {nieuweSleutel} WHERE {hoortErbij}");
            Voer($"UPDATE OR REPLACE bargainlog SET key = {nieuweSleutel}, source = $nieuwNaam WHERE {hoortErbij}");
            Voer("UPDATE lessons SET rule = json_set(rule, '$.Source', $nieuwNaam) WHERE json_extract(rule, '$.Source') = $oudNaam");
            Voer($"UPDATE OR REPLACE readpages SET key = {nieuweSleutel} WHERE {hoortErbij}");
            Voer($"UPDATE OR REPLACE favorites SET key = {nieuweSleutel}, source = $nieuwNaam WHERE {hoortErbij}");
            Voer("UPDATE outcome SET source = $nieuwNaam WHERE source = $oudNaam");

            transaction.Commit();
        }

        foreach (var search in GetAll())
        {
            var geraakt = false;

            foreach (var setting in search.SiteSettings)
            {
                if (!string.Equals(setting.Site, oud, StringComparison.OrdinalIgnoreCase)) continue;
                setting.Site = nieuw;
                geraakt = true;
            }

            foreach (var lijst in new System.Collections.IDictionary[] { search.LastErrors, search.FailureStreaks, search.LastCounts, search.HuntTermsDone })
            {
                if (!lijst.Contains(oud)) continue;
                lijst[nieuw] = lijst[oud];
                lijst.Remove(oud);
                geraakt = true;
            }

            if (geraakt) Update(search);
        }

        Log.Write($"site hernoemd: '{oud}' heet nu '{nieuw}'; zoekopdrachten en sleutels meegenomen");
    }

    /// <summary>Bewaart een nieuwe zoekopdracht en geeft het toegekende id terug.</summary>
    public int Add(SavedSearch search)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO searches (name, query, sites, minPrice, maxPrice, config, newCount)
            VALUES ($name, $query, '', NULL, NULL, $config, $new);
            SELECT last_insert_rowid();
            """;

        command.Parameters.AddWithValue("$name", search.Name);
        command.Parameters.AddWithValue("$query", search.Query);
        command.Parameters.AddWithValue("$config", WriteConfig(search));
        command.Parameters.AddWithValue("$new", search.NewCount);

        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>Schrijft een gewijzigde zoekopdracht terug.</summary>
    public void Update(SavedSearch search)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            UPDATE searches SET name = $name, query = $query, config = $config
            WHERE id = $id
            """;

        command.Parameters.AddWithValue("$name", search.Name);
        command.Parameters.AddWithValue("$query", search.Query);
        command.Parameters.AddWithValue("$config", WriteConfig(search));
        command.Parameters.AddWithValue("$id", search.Id);

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Noteert dat een zoekopdracht gedraaid heeft en hoeveel er nieuw was.
    /// Apart van <see cref="MarkSeen"/>, want die loopt tijdens het zoeken
    /// meermaals; het tijdstip moet pas op het einde vastliggen, anders schuift
    /// de planner zijn eigen volgende beurt telkens vooruit.
    /// </summary>
    public void SetLastRun(int searchId, DateTime when, int newCount)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE searches SET lastRun = $now, newCount = $new WHERE id = $id";
        command.Parameters.AddWithValue("$now", when.ToString("o"));
        command.Parameters.AddWithValue("$new", newCount);
        command.Parameters.AddWithValue("$id", searchId);

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Je opende de zoekopdracht: wat er nu in staat, is bekeken, en de teller gaat naar nul.
    /// Enkel deze twee kolommen - niet het JSON-blokje, dat een lopende beurt ook schrijft.
    /// </summary>
    public void SetViewed(int searchId, DateTimeOffset when)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE searches SET lastViewed = $viewed, newCount = 0 WHERE id = $id";
        command.Parameters.AddWithValue("$viewed", when.ToString("o"));
        command.Parameters.AddWithValue("$id", searchId);

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Wanneer de zoekopdracht laatst geopend werd, zoals het nu in de databank staat. Een
    /// beurt vraagt het op het einde opnieuw: wie opende terwijl ze liep, heeft de nieuwe van
    /// daarvoor al gezien.
    /// </summary>
    public DateTimeOffset? GetLastViewed(int searchId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT lastViewed FROM searches WHERE id = $id";
        command.Parameters.AddWithValue("$id", searchId);

        return LeesTijdstip(command.ExecuteScalar() as string);
    }

    public void Delete(int id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        // De bewaarde resultaten ook: die bleven vroeger achter, zonder zoekopdracht om ze te tonen.
        command.CommandText = "DELETE FROM searches WHERE id = $id; DELETE FROM seen WHERE searchId = $id; " +
                              "DELETE FROM outcome WHERE searchId = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    // ---------- al gezien ----------

    /// <summary>Geeft de sleutels terug van alles wat voor deze zoekopdracht al gezien is.</summary>
    public HashSet<string> GetSeenKeys(int searchId)
    {
        var keys = new HashSet<string>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key FROM seen WHERE searchId = $id";
        command.Parameters.AddWithValue("$id", searchId);

        using var reader = command.ExecuteReader();
        while (reader.Read()) keys.Add(reader.GetString(0));

        return keys;
    }

    /// <summary>
    /// Alles wat voor deze zoekopdracht al gezien is, met wanneer het voor het eerst opdook.
    /// Dat tijdstip, naast <see cref="SavedSearch.LastViewed"/>, zegt of je het al bekeken hebt.
    /// </summary>
    public Dictionary<string, DateTimeOffset> GetSeen(int searchId)
    {
        var gezien = new Dictionary<string, DateTimeOffset>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, firstSeen FROM seen WHERE searchId = $id";
        command.Parameters.AddWithValue("$id", searchId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            // Een onleesbaar tijdstip telt als "lang geleden": liever een nieuwe te weinig
            // dan een oude die telkens terugkomt.
            gezien[reader.GetString(0)] = LeesTijdstip(reader.GetString(1)) ?? DateTimeOffset.MinValue;
        }

        return gezien;
    }

    /// <summary>Markeert resultaten als gezien en zet de laatste zoekdatum.</summary>
    public void MarkSeen(int searchId, IEnumerable<string> keys)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT OR IGNORE INTO seen (searchId, key, firstSeen)
                VALUES ($id, $key, $now)
                """;

            var idParam = command.Parameters.Add("$id", SqliteType.Integer);
            var keyParam = command.Parameters.Add("$key", SqliteType.Text);
            var nowParam = command.Parameters.Add("$now", SqliteType.Text);

            idParam.Value = searchId;
            nowParam.Value = DateTime.Now.ToString("o");

            foreach (var key in keys)
            {
                keyParam.Value = key;
                command.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    // ---------- favorieten ----------

    /// <summary>
    /// De sleutels van alles wat als favoriet staat. Bij het tonen van
    /// zoekresultaten zetten we daarmee het sterretje goed, zonder per zoekertje
    /// de databank te moeten bevragen.
    /// </summary>
    public HashSet<string> GetFavoriteKeys()
    {
        var keys = new HashSet<string>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key FROM favorites";

        using var reader = command.ExecuteReader();
        while (reader.Read()) keys.Add(reader.GetString(0));

        return keys;
    }

    /// <summary>
    /// Bewaart wat een beurt opleverde, zodat je het later nog kan bekijken.
    ///
    /// Waarom dit op schijf moet: een geplande zoekopdracht draait zonder scherm en
    /// stuurt een melding met wat er nieuw is. Stonden die resultaten enkel in het
    /// geheugen, dan krijg je een mail over driehonderd zoekertjes die de app zelf
    /// niet meer kan tonen zodra ze herstart is. De melding en het scherm horen
    /// hetzelfde te weten.
    ///
    /// Het is bewust een kopie, net als bij de favorieten: de site kan een zoekertje
    /// intussen weggehaald hebben.
    ///
    /// Eén commando voor alle zoekertjes, met enkel nieuwe waarden per rij, zoals
    /// <see cref="MarkSeen"/>. Tot 22 september 2026 kreeg elk zoekertje een nieuw commando,
    /// dat SQLite telkens opnieuw moest ontleden: 4000 zoekertjes - "Cd speler" sinds de rem
    /// op 2000 per site - kostten 50 tot 79 ms, nu 28 tot 40 ms (gemeten op een kopie van de
    /// echte databank). Het scherm roept dit op een achtergronddraad aan (zie
    /// <c>MainWindow.BewaarUitkomstAsync</c>); dat kan, want elke aanroep opent zijn eigen
    /// verbinding.
    /// </summary>
    public void SaveOutcome(int searchId, IReadOnlyList<Listing> listings)
    {
        using var connection = Open();
        using var transactie = connection.BeginTransaction();

        using (var wissen = connection.CreateCommand())
        {
            wissen.CommandText = "DELETE FROM outcome WHERE searchId = $id";
            wissen.Parameters.AddWithValue("$id", searchId);
            wissen.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO outcome
                (searchId, position, source, externalId, title, price, priceLabel,
                 location, url, image, largeImage, isNew, huntTerm, huntAt, shipping,
                 compare, bargain)
            VALUES ($id, $pos, $source, $ext, $title, $price, $label,
                    $loc, $url, $img, $large, $new, $term, $at, $ship, $compare, $bargain)
            """;

        // Zonder vast type: dan bindt elke waarde zoals ze is, net als AddWithValue per rij
        // vroeger deed. Bij de prijs telt dat, want die is soms leeg.
        SqliteParameter Veld(string naam) => command.Parameters.AddWithValue(naam, DBNull.Value);

        Veld("$id").Value = searchId;
        var pos = Veld("$pos");
        var source = Veld("$source");
        var ext = Veld("$ext");
        var title = Veld("$title");
        var price = Veld("$price");
        var label = Veld("$label");
        var loc = Veld("$loc");
        var url = Veld("$url");
        var img = Veld("$img");
        var large = Veld("$large");
        var nieuw = Veld("$new");
        var woord = Veld("$term");
        var wanneer = Veld("$at");
        var verzending = Veld("$ship");
        var vergelijking = Veld("$compare");
        var koopje = Veld("$bargain");

        for (var i = 0; i < listings.Count; i++)
        {
            var l = listings[i];

            pos.Value = i;
            source.Value = l.Source;
            ext.Value = l.ExternalId;
            title.Value = l.Title;
            price.Value = (object?)l.Price ?? DBNull.Value;
            label.Value = l.PriceLabel;
            loc.Value = l.Location;
            url.Value = l.Url;
            img.Value = l.ImageUrls.Count > 0 ? l.ImageUrls[0] : "";
            large.Value = l.LargeImageUrl;
            nieuw.Value = l.IsNew ? 1 : 0;
            woord.Value = l.HuntTerm;
            wanneer.Value = (object?)l.HuntFoundAt?.ToString("o") ?? DBNull.Value;
            verzending.Value = (object?)l.ShippingCost ?? DBNull.Value;
            vergelijking.Value = l.CompareText;

            // Enkel het label van deze vergelijking. Dat van de jacht staat in "bargains", en mag
            // daar weer verdwijnen zonder dat het hier blijft hangen.
            koopje.Value = l.CompareText.Length > 0 ? l.BargainText : "";

            command.ExecuteNonQuery();
        }

        transactie.Commit();
    }

    /// <summary>Wat de laatste beurt van deze zoekopdracht opleverde.</summary>
    public List<Listing> GetOutcome(int searchId)
    {
        var uit = new List<Listing>();
        var koopjes = GetBargains();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT source, externalId, title, price, priceLabel, location, url,
                   image, largeImage, isNew, huntTerm, huntAt, shipping, compare, bargain
            FROM outcome WHERE searchId = $id ORDER BY position
            """;
        command.Parameters.AddWithValue("$id", searchId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var listing = new Listing
            {
                Source = reader.GetString(0),
                ExternalId = reader.GetString(1),
                Title = reader.GetString(2),
                Price = reader.IsDBNull(3) ? null : (decimal)reader.GetDouble(3),
                PriceLabel = reader.GetString(4),
                Location = reader.GetString(5),
                Url = reader.GetString(6),
                LargeImageUrl = reader.GetString(8),
                IsNew = reader.GetInt32(9) == 1,
                HuntTerm = reader.GetString(10),
                ShippingCost = reader.IsDBNull(12) ? null : (decimal)reader.GetDouble(12),
                HuntFoundAt = reader.IsDBNull(11) ? null
                    : DateTime.Parse(reader.GetString(11), null, System.Globalization.DateTimeStyles.RoundtripKind)
            };

            var foto = reader.GetString(7);
            if (foto.Length > 0) listing.ImageUrls.Add(foto);
            listing.BargainText = koopjes.GetValueOrDefault(listing.Key, reader.GetString(14));
            listing.CompareText = reader.GetString(13);

            uit.Add(listing);
        }

        return uit;
    }

    /// <summary>
    /// De favorieten zelf, nieuwste eerst. Een favoriet bewaart een kopie van het
    /// zoekertje: de site kan het intussen offline gehaald hebben, maar wat je
    /// bewaarde blijft dan toch zichtbaar.
    /// </summary>
    public List<Listing> GetFavorites()
    {
        var list = new List<Listing>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT source, externalId, title, price, priceLabel, location, url, image, largeImage,
                   endsAt, alertedLead, alertLeads, alertChannels,
                   alertPrice, notifiedPrice, priceCheckedAt, currentPrice
            FROM favorites ORDER BY addedAt DESC
            """;

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var listing = new Listing
            {
                Source = reader.GetString(0),
                ExternalId = reader.GetString(1),
                Title = reader.GetString(2),
                Price = reader.IsDBNull(3) ? null : (decimal)reader.GetDouble(3),
                PriceLabel = reader.GetString(4),
                Location = reader.GetString(5),
                Url = reader.GetString(6),
                LargeImageUrl = reader.GetString(8),
                EndsAt = reader.IsDBNull(9) ? null : DateTime.Parse(reader.GetString(9)),
                AlertedLead = reader.IsDBNull(10) ? null : reader.GetInt32(10),
                AlertLeads = AlertMoments.Lees(reader.IsDBNull(11) ? "" : reader.GetString(11)),
                AlertChannels = reader.IsDBNull(12) ? AlertChannels.Geen : (AlertChannels)reader.GetInt32(12),
                AlertPrice = !reader.IsDBNull(13) && reader.GetInt32(13) != 0,
                NotifiedPrice = reader.IsDBNull(14) ? null : (decimal)reader.GetDouble(14),
                PriceCheckedAt = reader.IsDBNull(15) ? null : DateTime.Parse(reader.GetString(15)),
                CurrentPrice = reader.IsDBNull(16) ? null : (decimal)reader.GetDouble(16),
                IsFavorite = true
            };

            var image = reader.GetString(7);
            if (image.Length > 0) listing.ImageUrls.Add(image);

            list.Add(listing);
        }

        return list;
    }

    public void AddFavorite(Listing listing)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        // De einddatum gaat meteen mee: bij een kavel staat die al in het zoekresultaat, en dan
        // weet AuctionWatch er al van zonder dat je ooit Nakijken aanklikte.
        command.CommandText = """
            INSERT OR REPLACE INTO favorites
                (key, source, externalId, title, price, priceLabel, location, url, image, largeImage,
                 addedAt, endsAt)
            VALUES ($key, $source, $id, $title, $price, $label, $location, $url, $image, $large,
                    $now, $einde)
            """;

        command.Parameters.AddWithValue("$key", listing.Key);
        command.Parameters.AddWithValue("$source", listing.Source);
        command.Parameters.AddWithValue("$id", listing.ExternalId);
        command.Parameters.AddWithValue("$title", listing.Title);
        command.Parameters.AddWithValue("$price", (object?)listing.Price ?? DBNull.Value);
        command.Parameters.AddWithValue("$label", listing.PriceLabel);
        command.Parameters.AddWithValue("$location", listing.Location);
        command.Parameters.AddWithValue("$url", listing.Url);
        command.Parameters.AddWithValue("$image", listing.Thumbnail);
        command.Parameters.AddWithValue("$large", listing.LargeImageUrl);
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString("o"));

        // EndsAtOrEstimate en niet EndsAt: bij een site die enkel "nog 2u 14m" schrijft is de
        // schatting het enige wat we hebben, en daar valt best mee te waarschuwen.
        command.Parameters.AddWithValue("$einde",
            (object?)listing.EndsAtOrEstimate?.ToString("o") ?? DBNull.Value);

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Werkt bij wanneer een bewaarde veiling sluit. Komt uit een ronde <i>Nakijken</i>: die leest
    /// de advertentiepagina toch al, en daar staat het einde zoals de site het vandaag zegt.
    ///
    /// Zet meteen <c>alertedLead</c> terug op leeg wanneer het einde opschuift. Veilingsites
    /// verlengen namelijk bij een bod vlak voor sluitingstijd, en zonder dit zou je voor de
    /// nieuwe sluitingstijd geen waarschuwing meer krijgen.
    /// </summary>
    public void SetFavoriteEnd(string key, DateTime? endsAt)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            UPDATE favorites
               SET alertedLead = CASE WHEN endsAt IS NOT $einde THEN NULL ELSE alertedLead END,
                   endsAt = $einde
             WHERE key = $key
            """;

        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$einde", (object?)endsAt?.ToString("o") ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Bewaart wat deze favoriet zelf wil: wanneer hij waarschuwt, en waarheen.
    ///
    /// <c>alertedLead</c> gaat mee leeg wanneer de momenten wijzigen. Zet je er een moment bij
    /// dat fijner is dan wat er al gemeld was, dan zou dat anders nooit meer afgaan - en dat is
    /// precies wat je net kwam instellen.
    /// </summary>
    public void SetFavoriteAlert(string key, IEnumerable<int> momenten, AlertChannels kanalen,
                                 bool prijs = false)
    {
        var tekst = AlertMoments.Schrijf(momenten);

        using var connection = Open();
        using var command = connection.CreateCommand();

        // notifiedPrice wordt geijkt op de prijs van vandaag zodra de prijswacht aangezet wordt
        // en er nog geen ijkpunt is. Zonder dat zou de eerste ronde meteen "de prijs is
        // veranderd" melden, terwijl er sinds jouw keuze niets gebeurd is.
        //
        // En priceCheckedAt gaat leeg wanneer je de prijswacht AANzet, zodat de eerste meting
        // niet zes uur op zich laat wachten.
        command.CommandText = """
            UPDATE favorites
               SET alertedLead   = CASE WHEN alertLeads IS NOT $leads THEN NULL ELSE alertedLead END,
                   alertLeads    = $leads,
                   alertChannels = $kanalen,
                   notifiedPrice = CASE WHEN $prijs = 1 AND notifiedPrice IS NULL
                                        THEN price ELSE notifiedPrice END,
                   priceCheckedAt = CASE WHEN $prijs = 1 AND alertPrice = 0
                                         THEN NULL ELSE priceCheckedAt END,
                   alertPrice    = $prijs
             WHERE key = $key
            """;

        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$leads", tekst);
        command.Parameters.AddWithValue("$kanalen", (int)kanalen);
        command.Parameters.AddWithValue("$prijs", prijs ? 1 : 0);
        command.ExecuteNonQuery();
    }

    /// <summary>Wanneer de prijswacht hier het laatst naar keek; zie <see cref="PriceAlert"/>.</summary>
    public void SetFavoriteChecked(string key, DateTime wanneer)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE favorites SET priceCheckedAt = $wanneer WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$wanneer", wanneer.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// De laatst bekende prijs van een favoriet. Geschreven door een ronde <i>Nakijken</i> en
    /// door de prijswacht, telkens wanneer er echt een bedrag gelezen is.
    ///
    /// Raakt <c>price</c> niet aan: dat blijft de prijs van bij het bewaren, en die is nodig om
    /// te kunnen zeggen waar het begon.
    /// </summary>
    public void SetFavoriteCurrentPrice(string key, decimal? prijs)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE favorites SET currentPrice = $prijs WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$prijs", (object?)prijs ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>De prijs waarover het laatst bericht is gestuurd - het ijkpunt voor de volgende ronde.</summary>
    public void SetFavoriteNotifiedPrice(string key, decimal? prijs)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE favorites SET notifiedPrice = $prijs WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$prijs", (object?)prijs ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Onthoudt welke waarschuwing er voor deze favoriet al vertrok; zie <see cref="AuctionWatch"/>.</summary>
    public void SetFavoriteAlerted(string key, int? lead)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = "UPDATE favorites SET alertedLead = $lead WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$lead", (object?)lead ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public void RemoveFavorite(string key)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM favorites WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.ExecuteNonQuery();
    }

    // ---------- veldcontrole ----------

    /// <summary>De bewaarde metingen van één site, de nieuwste eerst. Zie <see cref="FieldCheck"/>.</summary>
    public List<FieldMeasurement> GetFieldMeasurements(string site)
    {
        var list = new List<FieldMeasurement>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, site, measuredAt, count, untitled, priced, withPhoto, withLink, suspect, warning, reported
            FROM fieldchecks WHERE site = $site ORDER BY id DESC
            """;
        command.Parameters.AddWithValue("$site", site);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new FieldMeasurement
            {
                Id = reader.GetInt64(0),
                Site = reader.GetString(1),
                MeasuredAt = DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                Count = reader.GetInt32(3),
                Untitled = reader.GetInt32(4),
                Priced = reader.GetInt32(5),
                WithPhoto = reader.GetInt32(6),
                WithLink = reader.GetInt32(7),
                Suspect = reader.GetString(8)
                    .Split('|', StringSplitOptions.RemoveEmptyEntries)
                    .Select(naam => Enum.TryParse<ListingField>(naam, out var veld) ? veld : (ListingField?)null)
                    .OfType<ListingField>()
                    .ToList(),
                Warning = reader.GetString(9),
                Reported = reader.GetInt32(10) != 0
            });
        }

        return list;
    }

    /// <summary>
    /// Bewaart een meting en ruimt de oudste van die site op, zodat er hoogstens
    /// <paramref name="keep"/> overblijven. Blijft een site lang stuk, dan zouden de verdachte
    /// metingen de laatste goede verdringen, en daarmee het normaal. Daarom blijven ook de
    /// jongste <paramref name="keep"/> goede staan.
    /// </summary>
    public void AddFieldMeasurement(FieldMeasurement m, int keep)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO fieldchecks
                    (site, measuredAt, count, untitled, priced, withPhoto, withLink, suspect, warning, reported)
                VALUES ($site, $at, $count, $untitled, $priced, $photo, $link, $suspect, $warning, $reported);
                SELECT last_insert_rowid();
                """;
            insert.Parameters.AddWithValue("$site", m.Site);
            insert.Parameters.AddWithValue("$at", m.MeasuredAt.ToString("o"));
            insert.Parameters.AddWithValue("$count", m.Count);
            insert.Parameters.AddWithValue("$untitled", m.Untitled);
            insert.Parameters.AddWithValue("$priced", m.Priced);
            insert.Parameters.AddWithValue("$photo", m.WithPhoto);
            insert.Parameters.AddWithValue("$link", m.WithLink);
            insert.Parameters.AddWithValue("$suspect", string.Join("|", m.Suspect));
            insert.Parameters.AddWithValue("$warning", m.Warning);
            insert.Parameters.AddWithValue("$reported", m.Reported ? 1 : 0);
            m.Id = Convert.ToInt64(insert.ExecuteScalar());
        }

        using (var trim = connection.CreateCommand())
        {
            trim.Transaction = transaction;
            trim.CommandText = """
                DELETE FROM fieldchecks WHERE site = $site
                    AND id NOT IN (SELECT id FROM fieldchecks WHERE site = $site ORDER BY id DESC LIMIT $keep)
                    AND id NOT IN (SELECT id FROM fieldchecks WHERE site = $site AND suspect = ''
                                   ORDER BY id DESC LIMIT $keep)
                """;
            trim.Parameters.AddWithValue("$site", m.Site);
            trim.Parameters.AddWithValue("$keep", keep);
            trim.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>
    /// Per site de waarschuwing van haar laatste meting; een site die toen in orde was, zit er
    /// niet in. Zo weet het scherm ook na een herstart nog dat een site geen prijzen meer geeft.
    /// </summary>
    public Dictionary<string, string> GetFieldWarnings()
    {
        var warnings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT site, warning FROM fieldchecks
            WHERE id IN (SELECT MAX(id) FROM fieldchecks GROUP BY site) AND warning <> ''
            """;

        using var reader = command.ExecuteReader();
        while (reader.Read()) warnings[reader.GetString(0)] = reader.GetString(1);

        return warnings;
    }

    /// <summary>Onthoudt dat er over de lopende reeks van deze site een melding vertrokken is.</summary>
    public void MarkFieldsReported(string site)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE fieldchecks SET reported = 1 WHERE id = (SELECT MAX(id) FROM fieldchecks WHERE site = $site)";
        command.Parameters.AddWithValue("$site", site);
        command.ExecuteNonQuery();
    }

    // ---------- retro-koopjes, zie RetroWatch ----------

    /// <summary>De bewaarde vraagprijzen van een gewild stuk, en van wanneer ze zijn. Null: nog nooit opgezocht.</summary>
    public (DateTime CheckedAt, List<MarketPrice> Prices)? GetMarketPrices(string product)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT checkedAt, prices FROM marketprices WHERE product = $product";
        command.Parameters.AddWithValue("$product", product);

        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;

        return (DateTime.Parse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                JsonSerializer.Deserialize<List<MarketPrice>>(reader.GetString(1)) ?? new());
    }

    public void SaveMarketPrices(string product, IReadOnlyList<MarketPrice> prices)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO marketprices (product, checkedAt, prices) VALUES ($product, $at, $prices)";
        command.Parameters.AddWithValue("$product", product);
        command.Parameters.AddWithValue("$at", DateTime.Now.ToString("o"));
        command.Parameters.AddWithValue("$prices", JsonSerializer.Serialize(prices));
        command.ExecuteNonQuery();
    }

    // ---------- geziene prijzen, zie PriceIndicator.CompareList ----------

    /// <summary>Zo lang telt een prijs mee nadat het zoekertje voor het laatst voorbijkwam.</summary>
    private static readonly TimeSpan PrijzenOnthouden = TimeSpan.FromDays(90);

    /// <summary>De prijzen die eerder voorbijkwamen van deze toestellen.</summary>
    public List<SeenPrice> GetSeenPrices(IReadOnlyCollection<string> models)
    {
        var uit = new List<SeenPrice>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT listing, words, seller, title, price FROM seenprices WHERE model = $model AND seenAt >= $vanaf";
        var model = command.Parameters.AddWithValue("$model", "");
        command.Parameters.AddWithValue("$vanaf", (DateTime.UtcNow - PrijzenOnthouden).ToString("o"));

        foreach (var naam in models)
        {
            model.Value = naam;
            using var reader = command.ExecuteReader();
            while (reader.Read())
                uit.Add(new SeenPrice(reader.GetString(0), naam, reader.GetString(1), reader.GetString(2),
                                      reader.GetString(3), (decimal)reader.GetDouble(4)));
        }

        return uit;
    }

    /// <summary>Bewaart wat er nu gevraagd wordt, één prijs per zoekertje, en ruimt op wat te oud is.</summary>
    public void SaveSeenPrices(IReadOnlyList<SeenPrice> prices)
    {
        using var connection = Open();
        using var transactie = connection.BeginTransaction();

        using (var opruimen = connection.CreateCommand())
        {
            opruimen.CommandText = "DELETE FROM seenprices WHERE seenAt < $vanaf";
            opruimen.Parameters.AddWithValue("$vanaf", (DateTime.UtcNow - PrijzenOnthouden).ToString("o"));
            opruimen.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO seenprices (listing, model, words, seller, title, price, seenAt)
            VALUES ($listing, $model, $words, $seller, $title, $price, $at)
            """;

        SqliteParameter Veld(string naam) => command.Parameters.AddWithValue(naam, "");
        var (listing, model, words, seller, title, price) =
            (Veld("$listing"), Veld("$model"), Veld("$words"), Veld("$seller"), Veld("$title"), Veld("$price"));
        command.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));

        foreach (var p in prices)
        {
            (listing.Value, model.Value, words.Value, seller.Value, title.Value, price.Value) =
                (p.Listing, p.Model, p.Words, p.Seller, p.Title, p.Price);
            command.ExecuteNonQuery();
        }

        transactie.Commit();
    }

    /// <summary>De koopjes die al gemeld zijn: de sleutel van het zoekertje, en wat er op de kaart staat.</summary>
    public Dictionary<string, string> GetBargains()
    {
        var uit = new Dictionary<string, string>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, note FROM bargains";

        using var reader = command.ExecuteReader();
        while (reader.Read()) uit[reader.GetString(0)] = reader.GetString(1);

        return uit;
    }

    /// <summary>Toch geen koopje: het label verdwijnt van de kaart.</summary>
    public void RemoveBargain(string key)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM bargains WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        command.ExecuteNonQuery();
    }

    public void AddBargain(string key, string note)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO bargains (key, note, foundAt) VALUES ($key, $note, $at)";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$note", note);
        command.Parameters.AddWithValue("$at", DateTime.Now.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Van welke zoekertjes met een vage titel de pagina al gelezen is, en welk stuk daar volgens
    /// de beschrijving te koop staat (leeg als het er geen is). Zie <see cref="RetroWatch"/>.
    /// </summary>
    public Dictionary<string, string> GetReadPages()
    {
        var uit = new Dictionary<string, string>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, product FROM readpages";

        using var reader = command.ExecuteReader();
        while (reader.Read()) uit[reader.GetString(0)] = reader.GetString(1);

        return uit;
    }

    public void AddReadPage(string key, string product)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO readpages (key, product) VALUES ($key, $product)";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$product", product);
        command.ExecuteNonQuery();
    }

    // ---------- recente zoekopdrachten ----------

    /// <summary>
    /// Houdt bij wat er gezocht is. De zoekterm is de sleutel, dus twee keer
    /// hetzelfde zoeken geeft geen twee regels: de tijd wordt gewoon bijgewerkt.
    /// </summary>
    public void AddRecent(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;

        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO recent (query, ranAt) VALUES ($query, $now)
            ON CONFLICT(query) DO UPDATE SET ranAt = $now
            """;

        command.Parameters.AddWithValue("$query", query.Trim());
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString("o"));
        command.ExecuteNonQuery();
    }

    public List<RecentSearch> GetRecent(int limit = 50)
    {
        var list = new List<RecentSearch>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT query, ranAt FROM recent ORDER BY ranAt DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new RecentSearch
            {
                Query = reader.GetString(0),
                RanAt = DateTime.Parse(reader.GetString(1))
            });
        }

        return list;
    }

    public void ClearRecent()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM recent";
        command.ExecuteNonQuery();
    }
}