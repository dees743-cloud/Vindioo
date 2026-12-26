using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>De retro-pc-jacht: Vindioo kiest zelf de zoekwoorden en houdt over wat de moeite is.</summary>
public static class RetroPcChecks
{
    public static async Task RunAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Retro-pc: wat is de moeite, en wat is ruis");
        {
            // Titels zoals ze op 26 december 2026 op de sites stonden.
            string[] goed =
            {
                "Creative Labs Sound Blaster AWE64 GOLD (CT4390) (ISA)", "Soundblaster 16 isa ct2960",
                "Te koop 3dfx voodoo 2 12mb", "Matrox Mystique 4MB PCI", "GeForce 2MX 400 agp vga 64mb",
                "Intel 486DX-33 moederboard", "retro laptop PII 450mhz", "pemtium 3  computer met windows 98",
                "Partij 15 retro PC kaarten: Videokaarten, Sound Blaster, PCI", "3 oude laptops",
                "Pc onderdelen vintage", "Partij 5x Retro PCI Kaarten: Sound Blaster, USB & LAN",
                "Zolderopruiming: doos computeronderdelen", "lot allerlei Ivm computers", "Carte son ISA vintage",
                "Retro ATI Rage 2C AGPNieuw venster of tabblad"
            };
            string[] ruis =
            {
                "Creative Labs Sound Blaster GC7", "Creative Sound Blaster Audigy FX Pro", "HP Laptop 1 jaar oud Antwerpen",
                "Gezocht: oude videokaarten met doos 3dfx", "Asus X552C Laptop - 15 inch - Intel Pentium - 4GB RAM",
                "HP 260 G2 DM - Business PC - Intel Pentium (189)", "Retro Gaming PC, Win XP & 7 Dual-Boot, HD 7950 + 8GB RAM",
                "OUDE PC INRUILEN? NEEM DIRECT EEN NIEUWE MEE", "Jeux vidéos PC vintage", "Grote partij computer spelen",
                "Kyoto / Japan: Temple (Vintage PC 1910s)", "Vintage ms-dos handleiding", "Riva boot 1970", "BMW 486 onderdeel",
                "Partij computer kabels VGA", "Windows 98 de Ruth Maran (1999)", "Ref 18 - CPSM Paris, AGP Assurances",
                "Hole kostenlos alte Computer ab", "PC-Spiel DRIVER, CD, RETRO", "45x kelderbandslot pc verz 60 mm", ""
            };

            var gemist = goed.Where(t => RetroPc.Judge(t) is null).ToList();
            var doorgelaten = ruis.Where(t => RetroPc.Judge(t) is not null).ToList();
            Check.Dat(gemist.Count == 0, $"{goed.Length} goede titels blijven ({string.Join(" / ", gemist)})");
            Check.Dat(doorgelaten.Count == 0, $"{ruis.Length} keer ruis valt af ({string.Join(" / ", doorgelaten)})");

            Check.Dat(RetroPc.Judge("pc geluidskaart", "Sound Blaster 16, ISA") is not null && RetroPc.Judge("pc geluidskaart", "") is null,
                "een nietszeggende titel met het goud in de beschrijving telt mee");
            Check.Dat(RetroPc.Judge("lot computers", "5x Core i5 met Windows 10") is null,
                "een lot dat volgens de beschrijving modern is, niet");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Retro-pc: de zoekwoorden per site");
        {
            SiteDefinition S(string host, bool brug = false) => new() { Name = host, BaseUrl = $"https://www.{host}", UseBridge = brug };

            Check.Dat(RetroPc.Terms(S("a.fr")).Contains("carte isa") && RetroPc.Terms(S("a.de")).Contains("isa karte") &&
                      RetroPc.Terms(S("a.be")).Contains("isa kaart"), "in de taal van de site: Frans, Duits, Nederlands");
            var engels = S("a.com");
            engels.SearchLanguage = "en";
            Check.Dat(RetroPc.Terms(engels).Contains("isa sound card") && !RetroPc.Terms(engels).Contains("isa kaart") &&
                      RetroPc.Terms(S("a.com")).Contains("isa kaart"), "Engels als het sitebestand dat zegt, en anders blijft een .com Nederlands");
            Check.Dat(RetroPc.TermsForTurn(S("a.be"), new[] { "486" }).Count == RetroPc.Terms(S("a.be")).Count,
                "een site die rechtstreeks antwoordt, krijgt ze elke beurt allemaal");

            var traag = S("a.be", brug: true);
            var gedaan = new List<string>();
            var beurten = 0;
            while (gedaan.Distinct().Count() < RetroPc.Terms(traag).Count && beurten < 20)
            {
                var nu = RetroPc.TermsForTurn(traag, gedaan);
                gedaan = gedaan.Except(nu).Concat(nu).ToList();
                beurten++;
            }
            var verwacht = (int)Math.Ceiling(RetroPc.Terms(traag).Count / (double)RetroPc.TermsPerSlowTurn);
            Check.Dat(beurten == verwacht, $"een trage site {RetroPc.TermsPerSlowTurn} per beurt, en na {beurten} beurten alles gehad");
            Check.Dat(RetroPc.TermsForTurn(traag, gedaan).SequenceEqual(gedaan.Take(RetroPc.TermsPerSlowTurn)),
                "daarna opnieuw, wat het langst wacht eerst");

            var metRubriek = S("b.be");
            metRubriek.CustomFilters.Add(new CustomFilter
            {
                Key = "rubriek", Kind = CustomFilterKind.Choice,
                Options = { new() { Label = "Auto's", Value = "1" }, new() { Label = "Computers en Software", Value = "322" } }
            });
            var enkelFilters = S("c.be");
            enkelFilters.AllowsEmptyQuery = true;

            var jacht = RetroPc.CreateSearch(new[] { metRubriek, enkelFilters });
            Check.Dat(jacht.SiteSettings[0].Custom.GetValueOrDefault("rubriek") == "322", "de computerrubriek van een site staat meteen aan");
            Check.Dat(jacht.SiteSettings[0].Enabled && !jacht.SiteSettings[1].Enabled, "een site zonder vrije zoekwoorden doet niet mee");
            Check.Dat(jacht.IsHunt && jacht.IsHourly && jacht.Schedule.NotifyOnNew, "elk uur, met melding");

            jacht.SiteSettings[0].Enabled = false;
            var bij = RetroPc.AddNewSites(jacht, new[] { metRubriek, enkelFilters, S("d.be") });
            Check.Dat(bij.SequenceEqual(new[] { "d.be" }) && jacht.For("d.be")!.Enabled, "een site die er later bijkomt, doet vanzelf mee");
            Check.Dat(!jacht.For("b.be")!.Enabled, "en wat je zelf uitvinkte, blijft uit");
            Check.Dat(RetroPc.AddNewSites(new SavedSearch { Query = "x" }, new[] { metRubriek }).Count == 0, "een gewone zoekopdracht krijgt er niets bij");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Retro-pc: een beurt, en waarover er een melding komt");
        {
            using var site = new Proefsite();
            var aanbod = new ConcurrentDictionary<string, string[]>();
            var gevraagd = new ConcurrentQueue<string>();
            var stuk = "";

            site.Antwoord = adres =>
            {
                var woord = Regex.Match(adres, @"q=([^&]*)").Groups[1].Value.Replace('+', ' ');
                gevraagd.Enqueue(woord);
                var titels = aanbod.GetValueOrDefault(woord) ?? Array.Empty<string>();
                return "<html><body>" + string.Concat(titels.Select(t =>
                    $"<div class='item'><a class='t' href='/x/{t.Replace(' ', '-')}'>{t}</a><span class='p'>€ 5</span></div>")) +
                    "<footer>" + new string('x', 70_000) + "</footer></body></html>";
            };
            site.StatusVoor = adres => stuk != "" && adres.Contains(stuk) ? 500 : null;

            var store = new SiteStore();
            store.Load();
            var def = site.Site("JachtSite");
            store.Add(def);
            var history = new HistoryStore();
            var runner = new SearchRunner(store, history);

            var z = RetroPc.CreateSearch(new[] { def });

            // De sites van de vorige controles staan ook in de map; die uitvinken, anders doen ze
            // sinds AddNewSites vanzelf mee.
            foreach (var ander in store.Sites.Where(s => s.Name != def.Name))
                z.SiteSettings.Add(new SiteSetting { Site = ander.Name, Enabled = false });
            z.TitleOnly = true;
            z.Id = history.Add(z);

            aanbod["3dfx"] = new[] { "3dfx voodoo 2", "3dfx t-shirt" };
            aanbod["agp"] = new[] { "Geforce agp videokaart", "3dfx voodoo 2" };
            stuk = "486";

            var o1 = await runner.RunAsync(z);
            var titels1 = o1.All.Select(l => l.Title).OrderBy(t => t).ToList();
            Check.Dat(titels1.SequenceEqual(new[] { "3dfx voodoo 2", "Geforce agp videokaart" }),
                $"enkel wat de moeite is, en elk maar één keer ({string.Join(", ", titels1)})");
            Check.Dat(o1.ToReport.Count == 0, "de eerste beurt meldt niets");
            Check.Dat(!z.HuntTermsDone["JachtSite"].Contains("486"), "een zoekwoord dat mislukte, telt niet als gedaan");
            Check.Dat(o1.Errors.Count == 0 && gevraagd.Last() == RetroPc.Terms(def).Last(),
                "en het houdt de andere zoekwoorden niet tegen");

            stuk = "";
            aanbod["486"] = new[] { "486dx2 moederbord" };
            aanbod["3dfx"] = new[] { "3dfx voodoo 2", "3dfx voodoo 5" };
            var o2 = await runner.RunAsync(z);
            Check.Dat(gevraagd.Distinct().Count() == RetroPc.Terms(def).Count, "alle zoekwoorden zijn gevraagd");
            Check.Dat(o2.New.Any(l => l.Title == "486dx2 moederbord"), "wat een later zoekwoord meebrengt, is wel nieuw in de lijst");
            Check.Dat(o2.ToReport.Select(l => l.Title).SequenceEqual(new[] { "3dfx voodoo 5" }),
                $"maar de melding gaat enkel over wat er echt bijkwam ({string.Join(", ", o2.ToReport.Select(l => l.Title))})");

            aanbod["486"] = new[] { "486dx2 moederbord", "486sx laptop" };
            var o3 = await runner.RunAsync(z);
            Check.Dat(o3.ToReport.Select(l => l.Title).SequenceEqual(new[] { "486sx laptop" }), "en vanaf dan meldt ook dat zoekwoord");

            history.AddBargain(o3.ToReport[0].Key, "proef");
            var metLabel = await runner.RunAsync(z);
            Check.Dat(metLabel.All.Single(l => l.BargainText != "").Title == "486sx laptop", "wat al als koopje gemeld is, draagt zijn label meteen");

            stuk = "/s";
            var voor = gevraagd.Count;
            var o4 = await runner.RunAsync(z);
            Check.Dat(o4.SiteErrors.ContainsKey("JachtSite") && gevraagd.Count == voor + 2,
                $"weigert de site zelf, dan stopt het na twee verzoeken ({gevraagd.Count - voor})");

            var terug = new HistoryStore().GetAll().Single(s => s.Id == z.Id);
            Check.Dat(terug.IsHunt && terug.HuntTermsDone["JachtSite"].Count == RetroPc.Terms(def).Count,
                "de jacht en wat al gezocht werd, overleven een herstart");
        }

        Stukken();
        await KoopjesAsync();
    }
    private static void Stukken()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Retro-koopje: welk stuk is dit, en telt zijn prijs mee");

        // Titels zoals ze op 26 december 2026 op de sites stonden.
        (string Titel, string? Stuk, bool Vergelijkbaar)[] gevallen =
        {
            ("Voodoo2 SLI Mode 12MB CT6670", "3dfx Voodoo 2", true),
            ("Voodoo 2 3DFX 12MB PCI CT6670 Creative Blaster Retro PC", "3dfx Voodoo 2", true),
            ("3Dfx Voodoo 2 - Lüfterhalterung zur Kühlung", null, false),
            ("SLI-Bridge für 3dfx Voodoo 2, beleuchtet", null, false),
            ("3Dfx Voodoo2 memory upgrade 8MB -> 12MB", null, false),
            ("Suche 3DFX Voodoo 2 oder 3 NUR FAIRE PREISE!!", null, false),
            ("3Dfx Voodoo 3 2000 AGP (defect)", null, false),
            ("2x Creative Labs 3D Blaster 3dfx Voodoo 2 CT6670 SLI", "3dfx Voodoo 2", false),
            ("Windows 98 SE PC mit legendärer 3dfx Voodoo3 3000 Grafikkarte", "3dfx Voodoo 3", false),
            ("3dfx Voodoo Banshee 16MB AGP Grafikkarte (1998) inkl. Treiber CD", "3dfx Voodoo Banshee", true),
            ("Yamaha Banshee plastic kappen set", null, false),
            ("Fillamentum Wizard's Voodoo 1,75mm Filament", null, false),
            ("CT4390 Sound Blaster AWE64 Gold Sound Card", "Sound Blaster AWE64 Gold", true),
            ("Creative Sound Blaster AWE64 Value (CT4380) – ISA", "Sound Blaster AWE64", true),
            ("Creative Sound Blaster Pro, kein AWE 32 AWE 64 oder 16", null, false),
            ("User's guide Creative Sound Blaster AWE32", null, false),
            ("Sound Blaster Pro-Gaming H5 Tournament Edition", null, false),
            ("Soundblaster 16 pci", null, false)
        };

        var fout = gevallen.Where(g => RetroValue.Recognise(g.Titel)?.Name != g.Stuk ||
            (RetroValue.Recognise(g.Titel) is { } p && RetroValue.IsComparable(p, g.Titel)) != g.Vergelijkbaar).ToList();
        Check.Dat(fout.Count == 0, $"{gevallen.Length} echte titels juist gelezen ({string.Join(" / ", fout.Select(f => f.Titel))})");

        Check.Dat(RetroValue.IsComputerSet("3 oude laptops") && RetroValue.IsComputerSet("lot computers.") && !RetroValue.IsComputerSet("small lot post day / services / planes / computers") &&
                  !RetroValue.IsComputerSet("Partij computer kabels") && !RetroValue.IsComputerSet("lot computer onderdelen") &&
                  !RetroValue.IsComputerSet("Oude computer"), "een set computers, en geen kabels, onderdelen of één toestel");

        // Ook echte titels, van 2dehands, Marktplaats en kleinanzeigen.
        (string Titel, string? Spel)[] spellen =
        {
            ("Leisure Suit Larry II Sierra PC Big Box", "Leisure Suit Larry 2"),
            ("PC Big Box - Ultima Underworld II", "Ultima Underworld"),
            ("PC Big Box - Lands Of Lore II : Guardians Of Destiny", "Lands of Lore 2"),
            ("NOX PC Big Box", "Nox"),
            ("Pc games big boxen aqua nox, congueror, grand prix, starwars", null),
            ("Gabriel Knight 2: The Beast Within Big Box PC CD-Rom Game", null),
            ("Diablo II Big Box pc", null),
            ("Diablo pc cd-rom", null),
            ("Lege doos Diablo big box", null),
            ("Magic Carpet Big Box PC Game Classics", null),
            ("Opvouwbare AUER palletbox bigbox met 4 inwerpluiken + deksel", null)
        };
        var misSpel = spellen.Where(g => RetroGames.Recognise(g.Titel)?.Name != g.Spel).ToList();
        Check.Dat(misSpel.Count == 0, $"{spellen.Length} titels van big box-spellen juist gelezen ({string.Join(" / ", misSpel.Select(f => f.Titel))})");
        Check.Dat(RetroGames.Games.Zip(RetroGames.Games.Skip(1)).All(p => p.First.ShopPrice >= p.Second.ShopPrice) &&
                  RetroGames.Recognise("Lot big box: Nox, Diablo")?.Name == "Diablo", "van een lot telt het duurste spel");

        var bod = new Listing { Source = "X", Title = "voodoo 2", Price = 5, TimeLeft = "Nog 2 uur" };
        Check.Dat(!RetroValue.HasPrice(bod, null) && !RetroValue.HasPrice(new Listing { Price = 1 }, null) &&
                  RetroValue.HasPrice(new Listing { Price = 5 }, null), "een lopend bod en € 1 zijn geen vraagprijs");
    }

    private static async Task KoopjesAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Retro-koopje: vergelijken, één melding, en weinig verkeer");

        using var site = new Proefsite();
        var gevraagd = 0;
        var prijzen = new[] { 200, 210, 220, 250 };
        site.Antwoord = _ =>
        {
            Interlocked.Increment(ref gevraagd);
            return "<html><body>" + string.Concat(prijzen.Select(p =>
                $"<div class='item'><a class='t' href='/m/{p}'>3dfx Voodoo 2 kaart {p}</a><span class='p'>€ {p}</span></div>")) +
                "<footer>" + new string('x', 70_000) + "</footer></body></html>";
        };

        var def = site.Site("KoopjesSite");
        var sites = new[] { def };
        var history = new HistoryStore();
        var z = RetroPc.CreateSearch(sites);

        Listing L(string id, string titel, decimal? prijs) =>
            new() { Source = "KoopjesSite", ExternalId = id, Title = titel, Price = prijs, Url = "https://x/" + id };

        var goedkoop = L("1", "3dfx Voodoo 2 12MB", 90);
        var gewoon = L("2", "Voodoo2 12MB", 180);
        var bieden = L("3", "Trust 3dfx Voodoo2", null);
        var oudBieden = L("4", "Diamond Monster 3D II", null);
        var set = L("5", "3 oude laptops", 40);
        var dureSet = L("6", "4 oude computers", 250);
        var spel = L("7", "Grim Fandango PC big box", 30);
        var duurSpel = L("8", "Nox PC big box", 50);
        var spelBieden = L("9", "Diablo PC big box", null);
        var oudSpelBieden = L("10", "Dune 2000 PC big box", null);
        var uitkomst = new SearchOutcome();
        uitkomst.All.AddRange(new[] { spel, duurSpel, spelBieden, oudSpelBieden });
        uitkomst.ToReport.Add(spelBieden);
        uitkomst.All.AddRange(new[] { goedkoop, gewoon, bieden, oudBieden, set, dureSet });
        uitkomst.ToReport.Add(bieden);

        var instellingen = AppSettings.Current.Notify;
        var (tray, telegram, email) = (instellingen.Tray, instellingen.Telegram, instellingen.Email);
        (instellingen.Tray, instellingen.Telegram, instellingen.Email) = (true, false, false);
        var berichten = new List<string>();

        try
        {
            // Eerst een kanaal dat faalt: dan geldt er niets als gemeld.
            Notifier.ShowTrayBalloon = null;
            Check.Dat(!await RetroWatch.CheckAsync(z, uitkomst, history, sites, true) && !history.GetBargains().ContainsKey(goedkoop.Key),
                "een melding die niet vertrok, komt de volgende beurt opnieuw");

            Notifier.ShowTrayBalloon = (titel, tekst) => berichten.Add(titel + "\n" + tekst);
            foreach (var l in uitkomst.All) l.BargainText = "";
            await RetroWatch.CheckAsync(z, uitkomst, history, sites, true);

            Check.Dat(goedkoop.BargainText == "3dfx Voodoo 2: elders ± € 210", $"€ 90 is een koopje ('{goedkoop.BargainText}')");
            Check.Dat(gewoon.BargainText == "" && dureSet.BargainText == "", "€ 180 niet, en een set van € 250 ook niet");
            Check.Dat(bieden.BargainText.Contains("zonder prijs") && oudBieden.BargainText == "",
                "een topstuk zonder prijs telt enkel als het er net bijkwam");
            Check.Dat(spel.BargainText == "Grim Fandango: winkel ± € 80" && duurSpel.BargainText == "" &&
                      spelBieden.BargainText.Contains("zonder prijs") && oudSpelBieden.BargainText == "",
                $"een big box-spel aan minder dan de helft van de winkelprijs, of net nieuw zonder prijs ('{spel.BargainText}')");
            Check.Dat(set.BargainText == "set computers voor € 40", "een set computers voor weinig geld ook");
            Check.Dat(berichten.Count == 1 && berichten[0].Contains("5 retro-koopjes") && berichten[0].Contains("winkel ± € 80"),
                $"samen in één bericht, met de vergelijking erbij ({berichten.Count})");

            var opnieuw = L("1", "3dfx Voodoo 2 12MB", 90);
            uitkomst.All[uitkomst.All.IndexOf(goedkoop)] = opnieuw;
            await RetroWatch.CheckAsync(z, uitkomst, history, sites, true);
            Check.Dat(berichten.Count == 1 && opnieuw.BargainText == goedkoop.BargainText, "daarna geen tweede bericht, wel nog het label");
            Check.Dat(gevraagd == 1, $"en de prijs is maar één keer opgezocht ({gevraagd})");

            uitkomst.All[uitkomst.All.IndexOf(gewoon)] = L("2", "Voodoo2 12MB", 95);
            await RetroWatch.CheckAsync(z, uitkomst, history, sites, true);
            Check.Dat(berichten.Count == 2 && berichten[1].Contains("€95") && berichten[1].Contains("elders ± €"), "een vraagprijs die zakt, wordt alsnog gemeld");
        }
        finally
        {
            Notifier.ShowTrayBalloon = null;
            (instellingen.Tray, instellingen.Telegram, instellingen.Email) = (tray, telegram, email);
        }

        var z2 = new SavedSearch { Query = "x" };
        z2.Id = history.Add(z2);
        history.SaveOutcome(z2.Id, new[] { goedkoop });
        Check.Dat(history.GetOutcome(z2.Id)[0].BargainText == goedkoop.BargainText, "het label overleeft een herstart");
        Check.Dat(history.GetAll().Single(s => s.Id == z2.Id) is { BargainCount: 1, BargainLabel: "1 koopje" },
            "en het bolletje bij de zoekopdracht telt het");

        // Zoals de eigenaar het had: 690 zoekertjes op laagste prijs, en de koopjes ertussen.
        var opPrijs = new[] { L("a", "x", 1), L("b", "y", 5), goedkoop, L("c", "z", 200), set };
        Check.Dat(string.Join(",", ListingComparer.BargainsFirst(opPrijs).Select(l => l.ExternalId)) == "1,5,a,b,c",
            "koopjes staan bovenaan in elke volgorde, en de rest blijft staan zoals het stond");
    }
}
