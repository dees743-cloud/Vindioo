using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>
/// Het tabblad Koopjes: het logboek (<see cref="HistoryStore"/>), jouw oordeel en de regels die daaruit komen
/// (<see cref="BargainLessons"/>). Wat het echte model van een reden maakt, is apart gemeten: zie docs/koopjes.md.
/// </summary>
public static class KoopjesChecks
{
    private static readonly SiteDefinition Vinted = new() { Name = "KVinted", BaseUrl = "https://www.vinted.be", SearchLanguage = "nl,fr" };
    private static readonly SiteDefinition Subito = new() { Name = "KSubito", BaseUrl = "https://www.subito.it", SearchLanguage = "it" };
    private static readonly SiteDefinition[] Sites = { Vinted, Subito };

    private static int _nummer;
    private static Listing L(string titel, string bron = "KVinted", string label = "LOT, zelf bekijken") =>
        new() { Source = bron, ExternalId = "k" + ++_nummer, Title = titel, Price = 5, Url = "https://x/k" + _nummer, BargainText = label };

    private static BargainRecord Rij(HistoryStore h, Listing l) => h.GetBargainLog().Single(r => r.Listing.Key == l.Key);

    /// <summary>Wat het venster doet: aanduiden, de reden bewaren, en dan laten lezen.</summary>
    private static async Task<BargainRecord> KeurAfAsync(HistoryStore h, Listing l, string reden)
    {
        var r = Rij(h, l);
        BargainLessons.Judge(r, BargainVerdict.Bad, h);
        (r.Reason, r.SavedReason, r.IsPending) = (reden, reden, true);
        h.SaveVerdict(r);
        await BargainLessons.LearnAsync(r, h, Sites);
        return r;
    }

    private static string Antwoord(string probleem, string woord = "geen") =>
        new JsonObject { ["probleem"] = probleem, ["vertaling"] = "", ["woord"] = woord }.ToJsonString();

    public static async Task RunAsync()
    {
        using var ollama = new NepOllama();
        try
        {
            Overzetten();
            Taal();
            await LerenAsync(ollama);
            await JachtAsync();
        }
        finally
        {
            PhotoAnalyzer.UrlVoorControles = null;
            var h = new HistoryStore();
            foreach (var regel in h.GetLessons()) BargainLessons.Delete(regel.Id, h);
        }
    }

    private static void Voer(string sql)
    {
        using var c = new SqliteConnection($"Data Source={AppPaths.DatabaseFile}");
        c.Open();
        using var command = c.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void Overzetten()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Koopjes: wat vroeger gemeld is, staat meteen in het tabblad");

        var h = new HistoryStore();
        var z = new SavedSearch { Query = "Muziek", IsHunt = true, HuntKind = HuntKind.Media };
        z.Id = h.Add(z);
        var (bewaard, weg) = (L("Oude plaat"), L("Verdwenen plaat"));
        h.SaveOutcome(z.Id, new[] { bewaard });
        h.AddBargain(bewaard.Key, "lp: verkocht voor ± € 90");
        h.AddBargain(weg.Key, "lp: verkocht voor ± € 80");
        Voer("DROP TABLE bargainlog; DROP TABLE lessons;");

        h = new HistoryStore();
        Check.Dat(Rij(h, bewaard) is { Kind: HuntKind.Media, IsJudged: false, Listing: { Title: "Oude plaat", Price: 5, BargainText: "lp: verkocht voor ± € 90" } },
            "met titel, prijs, label en de juiste jacht");
        Check.Dat(h.GetBargainLog().All(r => r.Listing.Key != weg.Key), "zonder bewaarde titel valt er niets te tonen");
        BargainLessons.Judge(Rij(h, bewaard), BargainVerdict.Good, h);
        Check.Dat(Rij(new HistoryStore(), bewaard).IsGood, "een volgende start raakt je oordeel niet kwijt");

        Voer("DELETE FROM bargainlog");
        var (gisteren, vandaag) = (L("Van gisteren"), L("Van vandaag"));
        h.LogBargain(gisteren, HuntKind.Media, "x", "", foundAt: DateTime.Today.AddMinutes(-1));
        h.LogBargain(vandaag, HuntKind.Media, "x", "", foundAt: DateTime.Today);
        Check.Dat(h.GetBargainLog(DateTime.Today).Single().Listing.Key == vandaag.Key &&
                  h.GetBargainLog(DateTime.Today.AddDays(-1), DateTime.Today).Single().Listing.Key == gisteren.Key &&
                  h.GetBargainLog().Select(r => r.Listing.Key).SequenceEqual(new[] { vandaag.Key, gisteren.Key }), "per dag, op de minuut rond middernacht, nieuwste eerst");
        Voer("DELETE FROM bargainlog");
    }

    private static void Taal()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Koopjes: in welke taal is een film");

        Check.Dat(ListingLanguage.Spoken("Lotto VHS Anime e Cartoni Animati", Vinted) == "it", "een Italiaanse titel (echt zoekertje van 28 december 2026)");
        Check.Dat(ListingLanguage.Spoken("Evil Dead VHS") is null && ListingLanguage.Spoken("Evil Dead VHS", Vinted) is null && ListingLanguage.Spoken("Evil Dead VHS", Subito) == "it",
            "zegt de titel niets, dan telt enkel een site met één taal");
        Check.Dat(ListingLanguage.Spoken("Evil Dead VHS english version", Subito) == "en" && ListingLanguage.Spoken("Evil Dead DVD italiano e inglese", Subito) is null,
            "wat er staat wint van de site, en twee talen is geen taal");
        Check.Dat(ListingLanguage.Stated("Evil Dead VHS sottotitoli in italiano") is null, "ondertitels zijn niet wat er gesproken wordt");
        Check.Dat(ListingLanguage.Spoken("Partij vhs banden te koop, goede staat") is null, "een Nederlandse verkoper heeft meestal Engelstalige banden");

        var h = new HistoryStore();
        Listing Film(string titel) => new() { Source = "KVinted", ExternalId = titel, Title = titel, Price = 5, HuntTerm = "horror vhs", Url = "https://x/" };
        Check.Dat(new MediaHunt(h).Appraise(Film("VHS Killer Klowns From Outer Space")) is not null &&
                  new MediaHunt(h).Appraise(Film("VHS Killer Klowns From Outer Space in italiano")) is null &&
                  new MediaHunt(h).Appraise(Film("VHS Killer Klowns From Outer Space"), Subito) is null &&
                  new MediaHunt(h).Appraise(Film("VHS Killer Klowns From Outer Space"), Vinted, "Film parlato in italiano.") is null,
            "een Italiaanse band krijgt de prijs van de Engelstalige niet, ook als enkel de site of de beschrijving het zegt");
        Check.Dat(MediaHunt.SameLanguage(null, "it") && MediaHunt.SameLanguage("en", null) && !MediaHunt.SameLanguage("en", "it") && !MediaHunt.SameLanguage("it", null) && MediaHunt.SameLanguage("it", "it"),
            "een film ligt enkel naast verkopen in zijn eigen taal");
    }

    private static async Task LerenAsync(NepOllama ollama)
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Koopjes: van een reden naar een regel");

        var h = new HistoryStore();
        var alle = Enumerable.Range(0, 40).Select(i => L($"Plaat nummer{i} lp")).ToList();
        var (vhs1, vhs2, engels, karaoke, karaoke2) = (L("Lotto VHS Anime e Cartoni Animati"), L("Lotto VHS film horror usato"), L("Lot vhs english horror"), L("Lot dvd horror en karaoke"), L("Karaoke dvd"));
        alle.AddRange(new[] { vhs1, vhs2, engels, karaoke, karaoke2 });
        BargainLessons.Remember(alle, HuntKind.Media, h);
        Check.Dat(h.GetBargainLog().Count == alle.Count && h.GetBargains().ContainsKey(vhs1.Key), "wat gemeld is, staat in het logboek en houdt zijn label");

        // De AI staat uit.
        PhotoAnalyzer.UrlVoorControles = "http://127.0.0.1:1";
        var r = await KeurAfAsync(h, vhs1, "is in het italiaans");
        Check.Dat(Rij(h, vhs1) is { IsPending: true, SavedReason: "is in het italiaans" } && r.Reply.Contains("staat uit") && h.GetLessons().Count == 0, "staat de AI uit, dan blijft je reden wachten");
        Check.Dat(h.GetRejectedBargains().Contains(vhs1.Key) && !h.GetBargains().ContainsKey(vhs1.Key), "het zoekertje zelf is dan al afgekeurd");

        PhotoAnalyzer.UrlVoorControles = $"http://127.0.0.1:{ollama.Poort}";
        ollama.Tekst = Antwoord("taal");
        Check.Dat(await BargainLessons.RetryPendingAsync(h, Sites) == 1 && !Rij(h, vhs1).IsPending, "zodra ze weer aanstaat, leest ze hem alsnog");
        Check.Dat(h.GetLessons().Single() is { Enabled: true, Text: "vhs in het Italiaans", Rule: { Sort: "vhs", Language: "it" } }, "'is in het italiaans' wordt 'vhs in het Italiaans'");
        Check.Dat(Rij(h, vhs2).WithheldBy == h.GetLessons().Single().Id && Rij(h, engels).WithheldBy is null && Rij(h, vhs1).WithheldBy is null, "die haalt de andere Italiaanse weg, en de Engelse niet");
        Check.Dat(ollama.Vragen.Count == 1 && ollama.Vragen[0].Prompt.Contains("is in het italiaans") && ollama.Vragen[0].Beeld == "", "één vraag, met je reden en zonder foto");

        // De planner had een kopie van voor je van mening veranderde.
        var oud = Rij(h, vhs1);
        BargainLessons.Judge(Rij(h, vhs1), BargainVerdict.None, h);
        await BargainLessons.LearnAsync(oud, h, Sites);
        Check.Dat(ollama.Vragen.Count == 1 && !Rij(h, vhs1).IsJudged, "een oude kopie zet je nieuwe oordeel niet terug");
        BargainLessons.Judge(Rij(h, vhs1), BargainVerdict.Bad, h);

        var nieuw = L("Lotto VHS cartoni animati Disney");
        var plaat = L("Disco italiano lp");
        var over = BargainLessons.Filter(new[] { nieuw, plaat }, HuntKind.Media, h, Sites);
        Check.Dat(over.Single() == plaat && nieuw.BargainText == "" && Rij(h, nieuw) is { WithheldBy: not null, Listing.BargainText: "LOT, zelf bekijken" },
            "een nieuwe Italiaanse vhs wordt niet gemeld en staat bij Tegengehouden; een plaat wel");
        Check.Dat(h.GetRejectedBargains().Contains(nieuw.Key), "en ze komt de volgende beurt niet terug");

        var terug = Rij(h, nieuw);
        BargainLessons.Judge(terug, BargainVerdict.Good, h);
        Check.Dat(!h.GetLessons().Single().Enabled && terug.Reply.Contains("staat nu uit") && Rij(h, nieuw) is { IsGood: true, WithheldBy: null } && Rij(h, vhs2).WithheldBy is null && h.GetBargains().ContainsKey(vhs2.Key),
            "'koopje' op iets tegengehouden zet de regel uit, en alles komt terug");

        ollama.Tekst = Antwoord("soort_niet_gewenst", "karaoke");
        r = await KeurAfAsync(h, karaoke, "karaoke wil ik niet");
        Check.Dat(h.GetLessons()[0] is { Enabled: false, Rule: { Sort: "dvd", Words: ["karaoke"] } } && r.Reply.StartsWith("Voorstel") && Rij(h, karaoke2).WithheldBy is null, "een regel op één woord is na één afkeuring nog een voorstel");
        r = await KeurAfAsync(h, karaoke, "karaoke wil ik echt niet");
        Check.Dat(!h.GetLessons()[0].Enabled, "hetzelfde zoekertje nog eens afkeuren telt niet als een tweede");
        var karaoke3 = L("Dvd karaoke jaren 80");
        BargainLessons.Remember(new[] { karaoke3 }, HuntKind.Media, h);
        r = await KeurAfAsync(h, karaoke3, "weer karaoke");
        Check.Dat(h.GetLessons().Count(x => x.Rule.Words.Contains("karaoke")) == 1 && h.GetLessons()[0].Enabled && r.Reply.StartsWith("Geleerd") && Rij(h, karaoke2).WithheldBy is not null,
            $"bij een tweede zoekertje gaat ze aan ('{r.Reply}')");
        BargainLessons.SetEnabled(h.GetLessons()[0].Id, false, h);
        var karaoke4 = L("Karaoke dvd box");
        BargainLessons.Remember(new[] { karaoke4 }, HuntKind.Media, h);
        r = await KeurAfAsync(h, karaoke4, "karaoke");
        Check.Dat(!h.GetLessons()[0].Enabled, "zette je ze zelf uit, dan blijft ze uit");

        ollama.Tekst = Antwoord("soort_niet_gewenst");
        r = await KeurAfAsync(h, engels, "vhs interesseert me niet");
        Check.Dat(h.GetLessons()[0] is { Enabled: false, Text: "vhs" } && r.Reply.StartsWith("Voorstel"), "een hele soort is een voorstel, en gaat niet vanzelf aan");

        var goed = L("Elvis kerstplaat lp");
        var slecht = L("Boney M kerstplaat lp");
        BargainLessons.Remember(new[] { goed, slecht }, HuntKind.Media, h);
        BargainLessons.Judge(Rij(h, goed), BargainVerdict.Good, h);
        ollama.Tekst = Antwoord("niets_waard", "kerstplaat");
        r = await KeurAfAsync(h, slecht, "kerstplaten zijn niets waard");
        Check.Dat(!h.GetLessons()[0].Enabled && r.Reply.Contains("Elvis kerstplaat") && Rij(h, goed) is { IsGood: true, WithheldBy: null }, "een regel die een koopje van jou zou weghalen, gaat niet aan");

        var aantal = h.GetLessons().Count;
        foreach (var (probleem, woord, reden) in new[] { ("te_duur", "geen", "te duur"), ("vertrouwen", "kerstplaat", "lijkt nep"), ("anders", "geen", "gewoon niet"), ("niets_waard", "de", "niets waard"),
                                                        ("niets_waard", "opblaasband", "staat er niet in"), ("verkeerd_voorwerp", "lp", "geen lp"), ("onzin", "geen", "?") })
        {
            ollama.Tekst = Antwoord(probleem, woord);
            r = await KeurAfAsync(h, slecht, reden);
            Check.Dat(h.GetLessons().Count == aantal && r.Reply.StartsWith("Onthouden") && !r.IsPending, $"geen regel uit {probleem} / {woord}");
        }

        var retro = L("Bestway bouee rose wave blaster", label: "Creative Wave Blaster: elders ± € 158");
        BargainLessons.Remember(new[] { retro }, HuntKind.Retro, h);
        Check.Dat(BargainLessons.Words(Rij(h, retro)) is var woorden && woorden.Contains("bouee") && !woorden.Contains("wave") && !woorden.Contains("blaster"), "op wat er net gezocht wordt, kan geen regel komen");

        var mainframe = L("grote partij vintage computer & mainframe onderdelen 60s/70s");
        BargainLessons.Remember(new[] { mainframe, L("Variadas. placas graficas agp varias marcas") }, HuntKind.Retro, h);
        Check.Dat(new[] { "grote", "Variadas", "diverse", "große", "pequeña" }.All(BargainLessons.IsTooGeneral) && !BargainLessons.Words(Rij(h, mainframe)).Contains("grote") &&
                  BargainLessons.Words(Rij(h, mainframe)).Contains("mainframe"), "'grote' en 'variadas' worden nooit een regel, 'mainframe' kan wel");

        ollama.Tekst = Antwoord("verzending");
        await KeurAfAsync(h, slecht, "verzendt niet");
        h.RenameSource("KVinted", "KNieuw");
        Check.Dat(h.GetLessons()[0].Rule.Source == "KNieuw" && h.GetBargainLog().All(x => x.Listing.Source == "KNieuw") && h.GetRejectedBargains().Any(k => k.StartsWith("KNieuw:")), "een site hernoemen neemt je oordelen en regels mee");

        foreach (var regel in h.GetLessons()) BargainLessons.Delete(regel.Id, h);
        Check.Dat(h.GetLessons().Count == 0 && h.GetBargainLog().All(x => x.WithheldBy is null), "een regel verwijderen geeft alles terug");
    }

    private static async Task JachtAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Koopjes: de jachten luisteren naar je oordeel");

        var h = new HistoryStore();
        foreach (var (kind, titel, check) in new (HuntKind, string, Func<SearchOutcome, Task>)[]
                 {
                     (HuntKind.Media, "Doos platen rock van zolder", o => MediaWatch.CheckAsync(o, h, Sites, false)),
                     (HuntKind.Retro, "Lot oude computer onderdelen van zolder", o => RetroWatch.CheckAsync(new SavedSearch { IsHunt = true }, o, h, Sites, false))
                 })
        {
            var lot = L(titel, label: "");
            SearchOutcome Beurt()
            {
                lot.BargainText = "";
                var o = new SearchOutcome();
                o.All.Add(lot);
                o.ToReport.Add(lot);
                return o;
            }

            await check(Beurt());
            Check.Dat(lot.IsLot && h.GetBargainLog().Any(r => r.Listing.Key == lot.Key && r.Kind == kind), $"{kind}: wat gemeld wordt, komt in het tabblad ('{lot.BargainText}')");
            if (h.GetBargainLog().FirstOrDefault(r => r.Listing.Key == lot.Key) is not { } rij) continue;

            BargainLessons.Judge(rij, BargainVerdict.Bad, h);
            await check(Beurt());
            Check.Dat(lot.BargainText == "" && !h.GetBargains().ContainsKey(lot.Key), $"{kind}: 'geen koopje' krijgt geen label en geen melding meer");
        }
    }
}
