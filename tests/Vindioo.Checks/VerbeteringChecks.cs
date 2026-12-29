using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>
/// De tips van 29 december 2026: de reservekopie, het logboek, wat stil uitvalt, oordelen vanuit Telegram, gekocht en verkocht.
/// </summary>
public static class VerbeteringChecks
{
    private static int _nummer;
    private static Listing L(string titel, decimal? prijs = 20, string foto = "https://x/foto.jpg") =>
        new() { Source = "VSite", ExternalId = "v" + ++_nummer, Title = titel, Price = prijs, Url = "https://x/v" + _nummer, LargeImageUrl = foto, BargainText = "proef" };

    public static async Task RunAsync()
    {
        Reservekopie();
        Logboek();
        Hapering();
        Bedragen();
        Verkocht();
        Zoekvolgorde();
        await TelegramAsync();
    }

    private static void Voer(string bestand, string sql)
    {
        using var c = new SqliteConnection($"Data Source={bestand};Pooling=False");
        c.Open();
        using var command = c.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void Reservekopie()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("De reservekopie van de databank");

        var map = Path.Combine(AppPaths.Folder, "kopieproef");
        var (db, kopieen) = (Path.Combine(map, "vindioo.db"), Path.Combine(map, "kopie"));
        Directory.CreateDirectory(map);
        Voer(db, "CREATE TABLE t (x TEXT); INSERT INTO t VALUES ('goed');");

        var dag = new DateTime(2026, 12, 1, 9, 0, 0);
        Check.Dat(DatabaseBackup.MakeIfDue(db, kopieen, dag) && !DatabaseBackup.MakeIfDue(db, kopieen, dag.AddHours(5)), "één kopie per dag");
        for (var i = 1; i < 10; i++) DatabaseBackup.MakeIfDue(db, kopieen, dag.AddDays(i));
        var namen = Directory.GetFiles(kopieen).Select(Path.GetFileName).Order().ToList();
        Check.Dat(namen.Count == DatabaseBackup.Keep && namen[^1] == "vindioo-2026-12-10.db" && namen[0] == "vindioo-2026-12-04.db",
            $"en de laatste {DatabaseBackup.Keep} dagen blijven staan ({namen.Count})");

        File.WriteAllText(db, "dit is geen databank, en lang genoeg om niet leeg te zijn " + new string('x', 5000));
        var geweigerd = false;
        try { DatabaseBackup.MakeIfDue(db, kopieen, dag.AddDays(20)); } catch (Exception) { geweigerd = true; }
        Check.Dat(geweigerd && !File.Exists(Path.Combine(kopieen, "vindioo-2026-12-21.db")) && Directory.GetFiles(kopieen, "vindioo-????-??-??.db").Length == DatabaseBackup.Keep,
            "een stukke databank verdringt geen goede kopie");

        var schade = false;
        try { Voer(db, "SELECT * FROM t"); } catch (SqliteException ex) { schade = DatabaseBackup.IsDamage(ex); }
        File.WriteAllText(Path.Combine(kopieen, "vindioo-2026-12-10.db"), "ook stuk " + new string('x', 5000));
        Check.Dat(schade && DatabaseBackup.Restore(db, kopieen, dag) == "2026-12-09", "een beschadigde databank wordt herkend, en de jongste goede kopie teruggezet");

        using (var c = new SqliteConnection($"Data Source={db};Pooling=False"))
        {
            c.Open();
            using var command = c.CreateCommand();
            command.CommandText = "SELECT x FROM t";
            Check.Dat(command.ExecuteScalar() as string == "goed" && Directory.GetFiles(map, "vindioo.db.stuk-*").Length == 1, "met de gegevens erin, en het stukke bestand ernaast");
        }
        Check.Dat(!DatabaseBackup.IsDamage(new SqliteException("bezet", 5)), "een databank die enkel bezet is, wordt niet vervangen");
        Check.Dat(DatabaseBackup.Restore(db, Path.Combine(map, "leeg"), dag) is null && File.Exists(db), "zonder kopie blijft alles staan");
    }

    private static void Logboek()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Het logboek schuift door in plaats van gewist te worden");

        var map = Path.Combine(AppPaths.Folder, "logproef");
        Directory.CreateDirectory(map);
        var log = Path.Combine(map, "log.txt");
        string Lees(string naam) => File.Exists(Path.Combine(map, naam)) ? File.ReadAllText(Path.Combine(map, naam)) : "";

        foreach (var inhoud in new[] { "eerste", "tweede", "derde!" })
        {
            File.WriteAllText(log, inhoud);
            Log.Rotate(log, 5);
        }
        Check.Dat(!File.Exists(log) && Lees("log.1.txt") == "derde!" && Lees("log.2.txt") == "tweede" && Directory.GetFiles(map).Length == Log.OldFiles,
            "de jongste twee blijven staan, het oudste gaat weg");
        File.WriteAllText(log, "kort");
        Check.Dat(!Log.Rotate(log, 5) && Lees("log.txt") == "kort", "een klein logboek blijft gewoon staan");
        Log.Write("verbeteringen: proef");
        Check.Dat(File.ReadAllText(AppPaths.LogFile).Contains($"========== {DateTime.Now:yyyy-MM-dd}"), "en de dag staat erin");
    }

    private static void Hapering()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Wat stil uitvalt, komt op het scherm");

        var keren = 0;
        void Tel() => keren++;
        Troubles.Changed += Tel;
        Troubles.Set("proef", "stuk");
        Troubles.Set("proef", "stuk");
        var stond = Troubles.Current.Contains("stuk");
        Troubles.Set("proef", null);
        Troubles.Changed -= Tel;
        Check.Dat(stond && !Troubles.Current.Contains("stuk") && keren == 2, "één keer gemeld, en weg zodra het weer lukt");
    }

    private static void Bedragen()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Gekocht en verkocht: het bedrag dat je typt");

        var goed = new (string Tekst, decimal? Bedrag)[]
        {
            ("12,50", 12.5m), ("12.50", 12.5m), ("€ 1.250", 1250), ("1.250,75", 1250.75m), ("40", 40), ("", null), ("  ", null)
        };
        var fout = goed.Where(g => !BargainRecord.TryAmount(g.Tekst, out var b) || b != g.Bedrag).Select(g => g.Tekst).ToList();
        Check.Dat(fout.Count == 0, $"gewone schrijfwijzen worden gelezen ({string.Join(" / ", fout)})");
        Check.Dat(new[] { "tien", "-5", "12,505", "1,2,3", "12 of 13" }.All(t => !BargainRecord.TryAmount(t, out _)), "en iets anders wordt geweigerd");
    }

    private static void Verkocht()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Gekocht en verkocht: bewaren, en meetellen als prijs");

        var h = new HistoryStore();
        var kaart = L("Sound Blaster AWE64 Gold CT4390");
        BargainLessons.Remember(new[] { kaart }, HuntKind.Retro, h);
        BargainRecord Rij() => h.GetBargainLog().Single(r => r.Listing.Key == kaart.Key);

        var rij = Rij();
        Check.Dat(!rij.ShowsTrade && rij.Profit is null, "de velden staan er niet bij zolang je niets oordeelde");
        (rij.BoughtPrice, rij.SoldPrice) = (40, 185.5m);
        h.SaveTrade(rij);
        rij = Rij();
        Check.Dat(rij is { BoughtPrice: 40, SoldPrice: 185.5m, Profit: 145.5m, ShowsTrade: true } && rij.TradeText.StartsWith("Winst"), "allebei bewaard, met de winst");

        h.LogBargain(kaart, HuntKind.Retro, "opnieuw gemeld", "");
        Check.Dat(Rij().SoldPrice == 185.5m, "en ze blijven staan als het zoekertje opnieuw gemeld wordt");

        var gold = RetroValue.Products.Single(p => p.Name == "Sound Blaster AWE64 Gold");
        var ultrasound = RetroValue.Products.Single(p => p.Name == "Gravis Ultrasound");
        Check.Dat(RetroWatch.Proceeds(gold, h) == RetroValue.StartValue(gold) && RetroWatch.Proceeds(ultrasound, h) == 426,
            "met te weinig verkopen geldt de startprijs, gemeten op eBay");
        foreach (var prijs in new[] { 180m, 190m })
        {
            var nog = L("Creative Sound Blaster AWE64 Gold", 30);
            BargainLessons.Remember(new[] { nog }, HuntKind.Retro, h);
            var r = h.GetBargainLog().Single(x => x.Listing.Key == nog.Key);
            r.SoldPrice = prijs;
            h.SaveTrade(r);
        }
        Check.Dat(h.GetOwnSales(HuntKind.Retro).Count == 3 && h.GetOwnSales(HuntKind.Media).Count == 0 && RetroWatch.Proceeds(gold, h) is >= 180 and <= 190,
            $"je eigen verkopen tellen mee, en enkel bij hun eigen jacht ({RetroWatch.Proceeds(gold, h)})");
        Check.Dat(RetroWatch.Proceeds(ultrasound, h) == 426, "en niet bij een ander stuk");

        rij.SoldPrice = null;
        h.SaveTrade(rij);
        Check.Dat(Rij().SoldPrice is null && h.GetOwnSales(HuntKind.Retro).Count == 2, "een leeg veld haalt de verkoop weer weg");
        Voer(AppPaths.DatabaseFile, "UPDATE bargainlog SET soldPrice = NULL, boughtPrice = NULL");

        var toen = DateTime.Now.AddMinutes(-5);
        Check.Dat(h.CountBargainsSince(toen) >= 3 && h.CountBargainsSince(DateTime.Now.AddMinutes(1)) == 0, "het getal op het tabblad telt wat er sinds je bezoek bijkwam");
    }

    private static void Zoekvolgorde()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Zoekwoorden die iets opleverden, en rust tussen twee jachten");

        var site = new SiteDefinition { Name = "Traag", BaseUrl = "https://www.traag.be", SearchUrlTemplate = "https://www.traag.be/?q={query}", UseBridge = true };
        var alle = RetroPc.Terms(site).Except(RetroPc.EveryTurn).ToList();
        var goed = new HashSet<string> { alle[^1] };
        var gewoon = RetroPc.TermsForTurn(site, alle);
        // Het goede woord is het allerlaatst gedaan: dan heeft het rust.
        Check.Dat(RetroPc.TermsForTurn(site, alle, goed).SequenceEqual(gewoon), "een woord dat net aan de beurt was, komt niet meteen terug");

        var midden = new HashSet<string> { alle[alle.Count / 2] };
        var beurt = RetroPc.TermsForTurn(site, alle, midden);
        Check.Dat(beurt.Count == gewoon.Count && beurt.Contains(midden.Single()) && beurt.Contains(alle[0]),
            "een woord dat al iets opleverde, schuift naar voren zonder dat er een verzoek bijkomt");

        // Alles moet nog altijd aan bod komen.
        var gedaan = new List<string>();
        for (var i = 0; i < 100; i++)
        {
            var nu = RetroPc.TermsForTurn(site, gedaan, midden);
            gedaan = gedaan.Except(nu).Concat(nu).ToList();
        }
        Check.Dat(RetroPc.Terms(site).All(gedaan.Contains), "en de andere woorden komen nog altijd aan bod");

        var nuTijd = new DateTime(2026, 12, 29, 12, 0, 0);
        var retro = new SavedSearch { Id = 1, IsHunt = true };
        var media = new SavedSearch { Id = 2, IsHunt = true, LastRun = nuTijd.AddMinutes(-5) };
        var zoek = new SavedSearch { Id = 3, LastRun = nuTijd.AddMinutes(-1) };
        Check.Dat(SearchScheduler.TeKortNaAndereJacht(retro, new[] { retro, media, zoek }, nuTijd) &&
                  !SearchScheduler.TeKortNaAndereJacht(retro, new[] { retro, zoek }, nuTijd) &&
                  !SearchScheduler.TeKortNaAndereJacht(retro, new[] { retro, media }, nuTijd.AddMinutes(11)) &&
                  !SearchScheduler.TeKortNaAndereJacht(media, new[] { media, zoek }, nuTijd), "een kwartier rust na een andere jacht, en niet na een gewone zoekopdracht");
    }

    private static async Task TelegramAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Oordelen vanuit Telegram, tegen een nagebootste Telegram");

        using var nep = new NepTelegram();
        using var ollama = new NepOllama { Tekst = new JsonObject { ["probleem"] = "anders", ["vertaling"] = "", ["woord"] = "geen" }.ToJsonString() };
        var bewaard = AppSettings.Current.Notify;
        var oudAdres = Notifier.TelegramAdres;
        var sites = new[] { new SiteDefinition { Name = "VSite", BaseUrl = "https://x" } };
        try
        {
            Notifier.TelegramAdres = nep.Adres;
            PhotoAnalyzer.UrlVoorControles = $"http://127.0.0.1:{ollama.Poort}";
            AppSettings.Current.Notify = new NotifySettings { Tray = false, Telegram = true, Email = false, TelegramToken = "PROEF", TelegramChatId = "77" };
            var h = new HistoryStore();

            await TelegramVerdicts.TickAsync(h, sites);
            Check.Dat(nep.Vragen.Count == 0, "zonder verstuurde koopjes wordt er niets gevraagd");

            // Acht koopjes: zes met foto en knoppen, de rest in één lijst. De derde foto wordt geweigerd.
            var koopjes = Enumerable.Range(1, 8).Select(i => L("koopje <" + i + ">", foto: i == 3 ? "https://x/weiger.jpg" : "https://x/foto.jpg")).ToList();
            BargainLessons.Remember(koopjes, HuntKind.Retro, h);
            var gelukt = await Notifier.NotifyBargainsAsync(koopjes, history: h);
            var fotos = nep.Vragen.Where(v => v.Methode == "sendPhoto").ToList();
            var teksten = nep.Vragen.Where(v => v.Methode == "sendMessage").ToList();
            Check.Dat(gelukt && fotos.Count == 6 && teksten.Count == 3, $"zes met een foto, de titel, en de rest in een lijst ({fotos.Count} en {teksten.Count})");
            Check.Dat(teksten[1].Body["reply_markup"] is not null && teksten[1].Body["text"]!.ToString().Contains("&lt;3&gt;") &&
                      teksten[2].Body["text"]!.ToString().Contains("&lt;7&gt;") && teksten[2].Body["text"]!.ToString().Contains("&lt;8&gt;"),
                "wordt een foto geweigerd, dan gaat hetzelfde bericht als tekst met knoppen");
            Check.Dat(h.GetTelegramKey(nep.EersteFotoId) == koopjes[0].Key && h.HasTelegramMessages(), "welk bericht bij welk zoekertje hoort, is bewaard");

            BargainRecord Rij(int i) => h.GetBargainLog().Single(r => r.Listing.Key == koopjes[i].Key);

            // Een ander die de bot vindt, mag niets.
            nep.Druk(nep.EersteFotoId, "slecht", chat: 999);
            await TelegramVerdicts.TickAsync(h, sites);
            Check.Dat(!Rij(0).IsJudged, "een druk op de knop uit een vreemde chat telt niet");

            nep.Druk(nep.EersteFotoId, "slecht");
            await TelegramVerdicts.TickAsync(h, sites);
            Check.Dat(Rij(0).IsBad && !h.GetBargains().ContainsKey(koopjes[0].Key), "'Geen koopje' komt binnen als jouw oordeel");
            Check.Dat(nep.Vragen.Any(v => v.Methode == "answerCallbackQuery") &&
                      nep.Vragen.Last(v => v.Methode == "editMessageReplyMarkup").Body.ToJsonString().Contains("Geen koopje"), "en Telegram toont dat het gelukt is");

            nep.Antwoord(nep.EersteFotoId, "te duur");
            await TelegramVerdicts.TickAsync(h, sites);
            Check.Dat(Rij(0).SavedReason == "te duur" && !Rij(0).IsPending && ollama.Vragen.Count > 0, "een antwoord op het bericht is je reden, en de AI leest ze");

            var voor = nep.Vragen.Count;
            await TelegramVerdicts.TickAsync(h, sites);
            Check.Dat(nep.Vragen.Count == voor + 1, "wat verwerkt is, komt niet terug");

            nep.Stuk = true;
            await TelegramVerdicts.TickAsync(h, sites);
            var mislukt = !await Notifier.NotifyBargainsAsync(koopjes, history: h);
            var gemeld = Troubles.Current.Any(t => t.Contains("Telegram"));
            nep.Stuk = false;
            await Notifier.NotifyBargainsAsync(koopjes, history: h);
            Check.Dat(mislukt && gemeld && !Troubles.Current.Any(t => t.Contains("Telegram")), "ligt Telegram eruit, dan staat dat op het scherm tot het weer lukt");
        }
        finally
        {
            Notifier.TelegramAdres = oudAdres;
            PhotoAnalyzer.UrlVoorControles = null;
            AppSettings.Current.Notify = bewaard;
        }
    }

    /// <summary>Een Telegram op deze pc: geeft elk bericht een nummer, en houdt bij wat er gevraagd werd.</summary>
    private sealed class NepTelegram : IDisposable
    {
        public sealed record Vraag(string Methode, JsonObject Body);

        private readonly HttpListener _listener = new();
        private readonly List<JsonObject> _updates = new();
        private long _bericht = 100, _update = 500;

        public string Adres { get; }
        public List<Vraag> Vragen { get; } = new();
        public long EersteFotoId { get; private set; }
        public bool Stuk { get; set; }

        public NepTelegram()
        {
            var vrij = new TcpListener(IPAddress.Loopback, 0);
            vrij.Start();
            var poort = ((IPEndPoint)vrij.LocalEndpoint).Port;
            vrij.Stop();
            Adres = $"http://127.0.0.1:{poort}";
            _listener.Prefixes.Add(Adres + "/");
            _listener.Start();
            _ = Task.Run(LusAsync);
        }

        private static JsonObject Bericht(long id, long chat) => new() { ["message_id"] = id, ["chat"] = new JsonObject { ["id"] = chat } };

        public void Druk(long bericht, string data, long chat = 77) => _updates.Add(new()
        {
            ["update_id"] = ++_update,
            ["callback_query"] = new JsonObject { ["id"] = "q" + _update, ["data"] = data, ["message"] = Bericht(bericht, chat) }
        });

        public void Antwoord(long bericht, string tekst)
        {
            var m = Bericht(++_bericht, 77);
            m["text"] = tekst;
            m["reply_to_message"] = Bericht(bericht, 77);
            _updates.Add(new() { ["update_id"] = ++_update, ["message"] = m });
        }

        private async Task LusAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext c;
                try { c = await _listener.GetContextAsync(); } catch (Exception) { return; }

                using var lezer = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                var body = JsonNode.Parse(await lezer.ReadToEndAsync()) as JsonObject ?? new();
                var methode = c.Request.Url!.Segments[^1];
                Vragen.Add(new(methode, body));

                var weiger = Stuk || body["photo"]?.ToString().Contains("weiger") == true;
                JsonNode result = true;
                if (methode is "sendPhoto" or "sendMessage")
                {
                    result = Bericht(++_bericht, 77);
                    if (methode == "sendPhoto" && EersteFotoId == 0) EersteFotoId = _bericht;
                }
                else if (methode == "getUpdates")
                    result = new JsonArray(_updates.Where(u => (long)u["update_id"]! >= (long)body["offset"]!).Select(u => u.DeepClone()).ToArray());

                var uit = Encoding.UTF8.GetBytes(weiger ? """{"ok":false,"description":"geweigerd"}""" : new JsonObject { ["ok"] = true, ["result"] = result }.ToJsonString());
                c.Response.StatusCode = weiger ? 400 : 200;
                await c.Response.OutputStream.WriteAsync(uit);
                c.Response.Close();
            }
        }

        public void Dispose() => _listener.Close();
    }
}
