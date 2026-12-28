using System.Text.RegularExpressions;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>
/// De jacht "Muziek en film" (<see cref="MediaHunt"/>). De titels van Black Sabbath kwamen op 28 december 2026
/// echt van eBay (verkocht) en van je sites.
/// </summary>
public static class MediaJachtChecks
{
    private static readonly MediaName Sabbath = MediaHunt.Names.Single(n => n.Term == "black sabbath lp");

    private static Listing L(string titel, decimal? prijs, string url = "https://x/", string term = "black sabbath lp") =>
        new() { Source = "MediaSite", ExternalId = titel + prijs, Title = titel, Price = prijs, Url = url, HuntTerm = term };

    public static async Task RunAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Muziek en film: wat is het waard, uit wat er verkocht is");

        var history = new HistoryStore();
        void Verkocht(MediaName naam, params (string Titel, decimal Prijs)[] lijst) => history.SaveMarketPrices(naam.SoldKey,
            lijst.Select((v, i) => new MarketPrice("v" + i, v.Prijs, DateTime.Now, v.Titel)).ToList());

        Check.Dat(MediaHunt.Names.Select(n => n.Term).Distinct().Count() == MediaHunt.Names.Count, $"elke naam staat er één keer in ({MediaHunt.Names.Count})");
        Check.Dat(new MediaHunt(history).Learned == 0 && new MediaHunt(history).Appraise(L("Black Sabbath - Mob Rules LP", 5)) is null,
            "zonder bekende verkopen heeft niets een waarde");

        Verkocht(Sabbath,
            ("Black Sabbath Mob Rules LP Vertigo 1981 EX", 80), ("BLACK SABBATH - MOB RULES - LP", 90), ("Black Sabbath. Mob Rules 12\" Vinyl LP", 100),
            ("Black Sabbath – Mob Rules, OBI, RJ-7672, Japan, LP", 400), ("Black Sabbath Mob Rules LP sealed", 500),
            ("Black Sabbath Mob Rules 180g reissue LP", 20), ("Black Sabbath Mob Rules remastered LP", 22), ("Black Sabbath Mob Rules repress LP", 24),
            ("HEAVEN & HELL THE DEVIL YOU KNOW DOUBLE VINYL BLACK SABBATH DIO", 118), ("HEAVEN & HELL NEON NIGHTS LIVE WACKEN DOUBLE VINYL BLACK SABBATH DIO", 95),
            ("BREAKING OUT OF HEAVEN & HELL VINYL BLACK SABBATH DIO", 116),
            ("Heavy Rock/Metal 14x LP Vinyl Record Job Lot Black Sabbath", 300), ("Black Sabbath Mob Rules poster", 300));
        var jacht = new MediaHunt(history);

        var gewoon = jacht.Appraise(L("LP Black Sabbath - Mob Rules", 20));
        Check.Dat(gewoon is { Sales: 6, Sure: true }, $"zes verkopen van hetzelfde album, zonder de Japanse, de nieuwe en de poster ({gewoon?.Sales})");
        Check.Dat(jacht.Appraise(L("Black Sabbath Mob Rules LP 180g reissue", 5)) is { Sales: 3, Value: < 25 }, "een heruitgave telt enkel tegen andere heruitgaven");
        Check.Dat(jacht.Appraise(L("Black Sabbath Mob Rules LP nieuw", 20)) is null, "nieuw niet tegen tweedehands");
        Check.Dat(jacht.Appraise(L("lp black sabbath - Heaven and Hell", 20)) is null, "Heaven and Hell is niet 'The Devil You Know' van de band met die naam");
        Check.Dat(new[] { "Black Sabbath LP", "Black Sabbath live LP", "Black Sabbath LP Vertigo 1975", "Black Sabbath Mob Rules cd", "Black Sabbath Mob Rules cd single",
                          "Tribute to Black Sabbath Mob Rules LP", "Black Sabbath Mob Rules LP met krassen", "Black Sabbath Mob Rules poster lp", "Dio Mob Rules LP" }
                      .All(t => jacht.Appraise(L(t, 5)) is null), "geen albumtitel, een andere drager, een hulde of een kras: geen waarde");
        Check.Dat(jacht.Appraise(L("Vinyl Black Sabbath Mob Rules", 20)) is { Sure: false }, "enkel 'vinyl' kan ook een singletje zijn");

        var horror = MediaHunt.Names.Single(n => n.Term == "horror vhs");
        Verkocht(horror, ("The Evil Dead VHS horror", 90), ("Evil Dead VHS 1982", 95), ("EVIL DEAD vhs", 100));
        jacht = new MediaHunt(history);
        Check.Dat(jacht.Appraise(L("Evil Dead VHS", 10, term: "horror vhs")) is not null && jacht.Appraise(L("Evil Dead VHS", 10)) is null,
            "bij 'horror vhs' hoeft het woord horror niet in de titel te staan");

        Check.Dat(MediaWatch.IsBargain(20, 80) && !MediaWatch.IsBargain(50, 80) && !MediaWatch.IsBargain(10, 35), "een koopje: hoogstens de helft, en minstens € 30 ertussen");

        // ---------------------------------------------------------------------------
        Check.Groep("Muziek en film: een lot waar iets tussen kan zitten");

        var wel = new[] { "Partij lp's rock en metal", "Doos platen van zolder", "Schallplatten Sammlung Konvolut Rock Soul Jazz Prog", "Lot 40 vhs horror", "Lote vinilos techno", "Lot vinyles succession" };
        var niet = new[] { "Lot klassieke platen", "Doos platen", "Lot 5 lp's rock", "Vinyl Konvolut Rock ab 3€", "Verzameling kinder vhs", "Lege hoezen lot lp rock",
                           "Climax Blues Band - A Lot Of Bottle CD", "Gezocht: verzameling lp's rock", "Ik koop graag jouw metal/(hard)rock CD/LP verzameling.",
                           "Kaufe Schallplatten Vinyl LP 12” CD 7” Singels Sammlung Rock Pop", "Black Sabbath Mob Rules LP" };
        Check.Dat(wel.All(t => MediaHunt.IsVagueLot(t)), $"een zolder of een gewild genre wel ({string.Join(" / ", wel.Where(t => !MediaHunt.IsVagueLot(t)))})");
        Check.Dat(!niet.Any(t => MediaHunt.IsVagueLot(t)), $"klassiek, een handvol, per stuk of gezocht niet ({string.Join(" / ", niet.Where(t => MediaHunt.IsVagueLot(t)))})");
        Check.Dat(MediaHunt.IsVagueLot("Doos platen van zolder te koop") && MediaHunt.IsVagueLot("Verkaufe Schallplatten Sammlung Rock"), "wie verkoopt, blijft staan");
        var site = new SiteDefinition { Name = "MediaSite" };
        Check.Dat(jacht.IsWorthwhile(L("Partij lp's rock en metal", 75), site) && jacht.IsWorthwhile(L("Partij lp's rock en metal", null), site) &&
                  !jacht.IsWorthwhile(L("Partij lp's rock en metal", 76), site), "een lot boven € 75 komt niet in de lijst, een zonder prijs wel");

        // De beschrijving wordt niet bewaard: een volgende beurt kent enkel nog de titel.
        var zolder = L("Verzameling van ong. 70 LP's", 40, term: "verzameling lp");
        zolder.Description = "Gevonden op zolder.";
        var nieuwInLijst = jacht.IsWorthwhile(zolder, site);
        (zolder.Description, zolder.HuntFoundAt) = ("", DateTime.Now);
        Check.Dat(nieuwInLijst && jacht.Stays(zolder, new SiteDefinition { Name = "MediaSite", BaseUrl = "https://x.be" }, Array.Empty<string>()) && !jacht.IsWorthwhile(zolder, site),
            "een lot dat dankzij zijn beschrijving in de lijst kwam, blijft de volgende beurt staan");

        Titels();
        await BeurtAsync();
    }

    /// <summary>De titels uit de lijsten. De verkopen hieronder stonden op 28 december 2026 zo op eBay.</summary>
    private static void Titels()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Muziek en film: titels uit de lijsten met waardevolle stukken");

        var history = new HistoryStore();
        var winkel = new SiteDefinition { Name = "MediaSite" };
        MediaTitle T(string woorden) => MediaTitles.All.Single(t => t.Words == woorden);
        MediaHunt.Appraisal? W(string titel, decimal prijs = 20, string beschrijving = "")
        {
            var l = L(titel, prijs);
            l.Description = beschrijving;
            return new MediaHunt(history).Appraise(l);
        }
        bool Komt(string titel, decimal prijs) => new MediaHunt(history).IsWorthwhile(L(titel, prijs), winkel);

        Check.Dat(MediaTitles.All.All(t => t.Recognise != "" && t.Source != "" && t.Sold >= 60) &&
                  MediaHunt.ToLearn.Select(n => n.Term).Distinct().Count() == MediaHunt.Names.Count + MediaTitles.All.Count,
            $"elke titel zegt waaraan je hem herkent en waar hij vandaan komt ({MediaTitles.All.Count})");
        Check.Dat(MediaTitles.All.All(t => new MediaHunt(history).Terms(winkel).Contains(t.SearchTerm)), "een titel wordt gezocht zonder op eBay te wachten");

        Check.Dat(W("George Michael Older Vinyl LP 1996 1st Press") is { Sure: true, Value: 415, Sales: 0, Known: not null }, "zonder eigen verkopen telt wat er in de tabel staat");
        Check.Dat(new[] { "George Michael – Older Remastered 2LP 12\" Transparent Green Vinyl", "George Michael - Older 2 LP, White, 2022", "George Michael Older cd", "George Michael Older LP nieuw",
                          "Radiohead OK Computer OKNOTOK 1997 2017 3LP Vinyl", "Radiohead – OK Computer XL Recordings 12\" LP Vinyl 1997", "George Michael Older LP met krassen" }
                      .All(t => W(t)?.Known is null), "een heruitgave, een andere drager, nieuw of versleten niet");
        Check.Dat(W("George Michael Older LP", 20, "Heruitgave uit 2022.")?.Known is null, "ook niet als pas de beschrijving het zegt");

        Check.Dat(W("Jamiroquai – Emergency On Planet Earth | 2LP", 49, "Originalpressung von 1993 (Sony Soho Square, 474069 1), kein Reissue.") is { Sure: true, Known: not null },
            "'kein Reissue' is geen heruitgave (echt zoekertje van 28 december 2026)");
        Check.Dat(Komt("George Michael Older LP", 15) && !Komt("George Michael Older LP", 45) && Komt("George Michael Older LP 1996", 45),
            "zegt niemand welke persing het is, dan enkel tot € 15");
        Check.Dat(T("radiohead ok computer") is var ok && ok.IsProven("NODATA 02") && ok.IsProven("eerste persing") && !ok.IsProven("LP 1997") && ok.HasClue("LP 1997") && !ok.HasClue("LP 1997 reissue"),
            "enkel het jaar is een aanwijzing en geen bewijs");

        Check.Dat(W("Neon Genesis Evangelion Platinum Complete Collection DVD") is not null && W("Neon Genesis Evangelion Platinum 03 DVD")?.Known is null &&
                  W("Chronological Donald Vol 4 DVD") is not null && W("Chronological Donald Vol 1 DVD")?.Known is null,
            "een box mag 'collection' heten, een los deel van weinig waarde niet");
        Check.Dat(W("Killer Klowns From Outer Space VHS Media Home Ent. 1988") is { Sure: true } && W("VHS Killer Klowns (Klowns Asesinos)") is { Sure: false } && W("Funko Pop! VHS Covers Killer Klowns from Outer Space Rudy #15")?.Known is null, "de Engelstalige band wel, de Spaanse is niet zeker, het poppetje niet");
        Check.Dat(new[] { "Daft Punk - Homework (ACHTUNG! NUR LP 2 (Seite 3+4) !)", "Riproduzione copertina disco Oasis Definitely Maybe LP", "Guru Guru - UFO (Vinyl LP, Ohr/ ZYX)", "My Bloody Valentine before loveless 2lp" }
                      .All(t => W(t)?.Known is null) && PriceIndicator.CarrierOf(L("NIRVANA CD 14 titres avec livret Unplugged in New York", 5, "https://x/cd/disco-pop/nirvana"), "NIRVANA CD 14 titres avec livret Unplugged in New York") is null,
            "een halve plaat, een nagemaakte hoes, een ander album of een cd in de rubriek 'disco' niet");

        var older = T("george michael older");
        history.SaveMarketPrices(older.Name.SoldKey, new (string Titel, decimal Prijs)[]
        {
            ("George Michael Older Vinyl Original 1996 1st Press LP Europe", 467), ("George Michael Older LP V2802 first pressing", 417), ("George Michael Older LP 1st press UK", 447),
            ("George Michael Older vinyl double album near mint LP", 33), ("George Michael Older 1996 LP", 30)
        }.Select((v, i) => new MarketPrice("o" + i, v.Prijs, DateTime.Now, v.Titel)).ToList());
        Check.Dat(W("George Michael Older LP 1996") is { Sales: 3, Value: > 400 }, "geleerd wordt enkel uit verkopen van bewezen eerste persingen");
    }

    private static async Task BeurtAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Muziek en film: een hele beurt, van verkoopprijs tot melding");

        using var site = new Proefsite();
        var verkochtGevraagd = new List<string>();
        var gezocht = new List<string>();
        var weiger = false;
        var beschrijving = "Mooie plaat.";
        var aanbod = new List<(string Titel, int Prijs)> { ("Pink Floyd Animals LP", 20), ("Pink Floyd Animals LP oude persing", 90), ("Pink Floyd LP", 5) };
        var loten = new List<string>();
        site.Antwoord = adres =>
        {
            var vulling = "<footer>" + new string('x', 70_000) + "</footer></body></html>";
            if (adres.Contains("/m/")) return $"<html><body><div class='uitleg'>{beschrijving}</div>{vulling}";

            var woord = Regex.Match(adres, @"q=([^&]*)").Groups[1].Value.Replace('+', ' ');
            string Kaart(string titel, int prijs) => $"<div class='item'><a class='t' href='/m/{Math.Abs(titel.GetHashCode())}'>{titel}</a><span class='p'>€ {prijs}</span></div>";

            if (adres.Contains("verkocht=1"))
            {
                lock (verkochtGevraagd) verkochtGevraagd.Add(woord);
                return "<html><body>" + (weiger ? "" : string.Concat(new[] { 90, 95, 100, 105 }.Select(p => Kaart($"Pink Floyd Animals {1970 + p} LP", p)))) + vulling;
            }

            lock (gezocht) gezocht.Add(woord);
            return "<html><body>" + (woord == "pink floyd lp" ? string.Concat(aanbod.Select(a => Kaart(a.Titel, a.Prijs)))
                                   : woord == "doos platen" ? string.Concat(loten.Select(t => Kaart(t, 40))) : "") + vulling;
        };

        var winkel = site.Site("MediaSite");
        winkel.DetailDescriptionSelector = ".uitleg";
        var ebay = site.Site("VerkochtSite");
        ebay.SoldSearchUrlTemplate = ebay.SearchUrlTemplate + "&verkocht=1";
        var sites = new[] { winkel, ebay };

        var z = MediaHunt.CreateSearch(sites);
        Check.Dat(z is { IsHunt: true, HuntKind: HuntKind.Media } && z.For("MediaSite")!.Enabled && !z.For("VerkochtSite")!.Enabled,
            "op de site met de verkopen wordt niet gezocht, die dient voor de prijzen");
        Check.Dat(RetroPc.CreateSearch(sites).HuntKind == HuntKind.Retro && System.Text.Json.JsonSerializer.Deserialize<SavedSearch>("{\"IsHunt\":true}")!.HuntKind == HuntKind.Retro,
            "een jacht van vroeger blijft de retro-jacht");

        // Een schone lei: van geen enkele naam is er iets bekend, behalve van Black Sabbath en horror hierboven.
        var history = new HistoryStore();
        var store = new SiteStore();
        store.Load();
        foreach (var def in sites) store.Add(def);
        z.Id = history.Add(z);
        Check.Dat(history.GetAll().Single(s => s.Id == z.Id).HuntKind == HuntKind.Media, "welke jacht het is, overleeft een herstart");

        weiger = true;
        var reden = await MediaWatch.LearnAsync(history, sites);
        Check.Dat(reden.Contains("gaf geen verkoopprijzen") && verkochtGevraagd.Count == 1, $"geeft de site niets, dan zegt Vindioo dat ({reden})");
        weiger = false;
        verkochtGevraagd.Clear();
        while (!verkochtGevraagd.Contains("pink floyd lp") && verkochtGevraagd.Count < MediaHunt.ToLearn.Count) await MediaWatch.LearnAsync(history, sites);
        Check.Dat(verkochtGevraagd.Distinct().Count() == verkochtGevraagd.Count, $"elke beurt één andere naam; wat mislukte komt later opnieuw ({verkochtGevraagd.Count})");

        var runner = new SearchRunner(store, history);
        SearchOutcome beurt;
        var rondes = 0;
        do { beurt = await runner.RunAsync(z); history.SaveOutcome(z.Id, beurt.All); }
        while (!gezocht.Contains("pink floyd lp") && ++rondes < 12);
        Check.Dat(!gezocht.Contains("fela kuti lp") || verkochtGevraagd.Contains("fela kuti lp"), "een naam zonder verkoopprijs wordt niet gezocht");
        Check.Dat(beurt.All.Select(l => l.Title).SequenceEqual(new[] { "Pink Floyd Animals LP" }), $"enkel wat onder zijn verkoopprijs zit, komt in de lijst ({string.Join(" / ", beurt.All.Select(l => l.Title))})");

        var instellingen = AppSettings.Current.Notify;
        var (tray, telegram, email) = (instellingen.Tray, instellingen.Telegram, instellingen.Email);
        (instellingen.Tray, instellingen.Telegram, instellingen.Email) = (true, false, false);
        var berichten = new List<string>();
        try
        {
            Notifier.ShowTrayBalloon = null;
            Check.Dat(!await MediaWatch.CheckAsync(beurt, history, sites, true), "een melding die niet vertrok, komt opnieuw");
            beurt.All[0].BargainText = "";

            Notifier.ShowTrayBalloon = (titel, tekst) => berichten.Add(titel + "\n" + tekst);
            await MediaWatch.CheckAsync(beurt, history, sites, true);
            var label = beurt.All[0].BargainText;
            Check.Dat(beurt.All[0].IsBargain && label.Contains("verkocht voor ± €") && label.Contains("winst vóór verzending tot €"), $"het label zegt wat het opbrengt ('{label}')");
            Check.Dat(berichten.Count == 1 && berichten[0].Contains("koopje bij muziek en film"), "met één melding");
            await MediaWatch.CheckAsync(beurt, history, sites, true);
            Check.Dat(berichten.Count == 1 && beurt.All[0].BargainText == label, "daarna geen tweede, wel nog het label");
        }
        finally
        {
            Notifier.ShowTrayBalloon = null;
            (instellingen.Tray, instellingen.Telegram, instellingen.Email) = (tray, telegram, email);
        }

        // Wat pas de beschrijving zegt.
        beschrijving = "Er staat een kras op kant B.";
        var kras = L("Pink Floyd Animals LP gebruikt", 15, winkel.BaseUrl + "/m/77", "pink floyd lp");
        var uitkomst = new SearchOutcome();
        uitkomst.All.Add(kras);
        await MediaWatch.CheckAsync(uitkomst, history, sites, false);
        Check.Dat(kras.BargainText == "", "een kras in de beschrijving: geen koopje");

        beschrijving = "Op vinyl.";
        var vinyl = L("Pink Floyd Animals vinyl", 15, winkel.BaseUrl + "/m/78", "pink floyd lp");
        uitkomst.All.Add(vinyl);
        await MediaWatch.CheckAsync(uitkomst, history, sites, false);
        Check.Dat(vinyl.BargainText == "", "zegt niemand of het een elpee is, dan ook niet");

        // Loten: enkel wat er net bijkwam, en hoogstens twee.
        beschrijving = "Alles samen weg.";
        var lot = new SearchOutcome();
        for (var i = 0; i < 4; i++) lot.All.Add(L($"Doos platen rock van zolder {i + 20}", 40, winkel.BaseUrl + "/m/9" + i, "doos platen"));
        lot.ToReport.AddRange(lot.All.Skip(1));
        await MediaWatch.CheckAsync(lot, history, sites, false);
        Check.Dat(!lot.All[0].IsLot && lot.All.Count(l => l.IsLot) == MediaWatch.LotsPerTurn && !lot.All.Any(l => l.IsBargain), "een lot krijgt 'LOT, zelf bekijken', en enkel wat nieuw is");
    }
}
