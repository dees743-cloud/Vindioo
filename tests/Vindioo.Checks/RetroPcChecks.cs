using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Vindioo.Models;
using Vindioo.Services;
using Vindioo.Sources;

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
            var meer = S("b.be");
            meer.SearchLanguage = "nl, it,es,PT";
            var woorden = RetroPc.Terms(meer);
            Check.Dat(new[] { "isa kaart", "scheda audio isa", "tarjeta de sonido isa", "placa de som isa" }.All(woorden.Contains) &&
                      woorden.Distinct().Count() == woorden.Count, "meer talen in het sitebestand: de woorden van allemaal, zonder dubbels");

            // Echte titels van Vinted, 27 december 2026.
            string[] zuidGoed =
            {
                "Scheda audio per bus ISA per vecchi PC", "Lotto 9 schede vintage retro pc ISA video vga 3com", "Scheda madre vintage 486 dx2 66mhz",
                "Lote 10 tarjetas pc retro pci isa", "Tarjeta de sonido expertcolor med3931 isa", "Lote tarjetas antiguas pc", "PC antigo", "Placa de som isa aztech pro 16v",
                "Placa grafica antiga ati agp", "Scheda controller isa vintage con cavi"
            };
            string[] zuidRuis =
            {
                "Rivista pc world italia n 1 gennaio 1995", "Ordenador hp", "Teclado compaq antiguo", "Lotto 8 cd-r verbatim nuovi", "Tastiera pc vintage chicony",
                "Placa base h61 lga1155 ddr3", "Cerco scheda audio isa", "Lotto riviste giochi per il mio computer"
            };
            var zuidFout = zuidGoed.Where(t => RetroPc.Judge(t) is null).Concat(zuidRuis.Where(t => RetroPc.Judge(t) is not null)).ToList();
            Check.Dat(zuidFout.Count == 0, $"{zuidGoed.Length} goede titels en {zuidRuis.Length} keer ruis in het Italiaans, Spaans en Portugees ({string.Join(" / ", zuidFout)})");

            // Echte titels van Allegro Lokalnie, 27 december 2026.
            meer.SearchLanguage = "pl";
            Check.Dat(RetroPc.Terms(meer).Contains("karta dźwiękowa isa") && !RetroPc.Terms(meer).Contains("isa kaart"), "Poolse woorden voor een Poolse site");
            string[] poolsGoed =
            {
                "Karta dźwiękowa ISA", "Karta dzwiekowa AA1815B ISA", "Stara karta muzyczna Sound Blaster model 4171 ISA z 1997 roku", "Stara plyta główna na slot",
                "Płyta pod 486 i 5x86 Gigabyte GA-5486AL retro", "Stare karty komputerowe ISA", "Zestaw starych procesorów 4szt", "Komputer retro AcerEntra Intel Pentium MMX"
            };
            string[] poolsRuis =
            {
                "Kraków Brama ulica Floriańska 1912r. 486v", "Podręcznik Windows 98 instrukcja, książka jak nowa - klucz", "mix starych płyt głównych do rafinacji i odzysku e-waste 4,34 kg",
                "Złom komputerowy, Stare części komputerowe", "Głośniki komputerowe aktywne retro pc vintage lata 90-te", "Emergency - Gra komputerowa Fighters For Life - Windows 95 / 98 - PC",
                "Retro Klawiatura 2N Nk-558 PS2 Windows 98", "Kupię stare karty graficzne AGP", "STARA KARTA TELEWIZYJNA AVERTV"
            };
            var poolsFout = poolsGoed.Where(t => RetroPc.Judge(t) is null).Concat(poolsRuis.Where(t => RetroPc.Judge(t) is not null)).ToList();
            Check.Dat(poolsFout.Count == 0, $"{poolsGoed.Length} goede titels en {poolsRuis.Length} keer ruis in het Pools ({string.Join(" / ", poolsFout)})");

            string?[] Stukken(params string[] titels) => titels.Select(t => RetroValue.Recognise(t)?.Name).ToArray();
            Check.Dat(Stukken("Diamond Monster II 12MB PCI 3DFX Voodoo 2", "CREATIVE CT6670 3DFX VOODOO 2 12MB",
                              "Karta do PC Pentium - PCI 3dfx Voodoo 2 Procomp G111 REV 1.0, 12MB PCI").All(n => n == "3dfx Voodoo 2") &&
                      Stukken("Karta dźwiękowa Creative Sound Blaster AWE64 CT4380 ISA + kabel CD-Audio")[0] == "Sound Blaster AWE64" &&
                      Stukken("Płyta główna Chicony CH-486S-20", "Płyta główna 486 Socket 3 SiS Green PC ISA VLB – retro komputer")[1] == "486-moederbord",
                "Poolse titels van gewilde stukken worden herkend");
            var poolsBij = new[]
            {
                "3dfx Voodoo 2 mostek SLI Żółty na PCB - RETRO", "Kabel VooDoo 2 3dfx VGA 30 cm", "Sound Blaster AWE64 GOLD,VALUE rozszerzenie pamięci 28MB - RETRO PC",
                "Creative AWE64 GOLD, VALUE CT1950 rozbudowa pamięci 24MB - RETRO PC", "3dfx Voodoo 3 3000 uszkodzona", "Puste pudełko 3dfx Voodoo 3", "Kupię 3dfx Voodoo 5",
                "Płyta główna Gigabyte GA-G33M-S2 + Core2Quad Q6600 s.775 nr 486"
            }.Where(t => RetroValue.Recognise(t) is not null).ToList();
            Check.Dat(poolsBij.Count == 0, $"een SLI-bruggetje, een kabel, extra geheugen of een lege doos is geen kaart ({string.Join(" / ", poolsBij)})");
            Check.Dat(RetroValue.IsUntested("Stara karta, stan nieznany") && RetroValue.IsVague("Karta dźwiękowa ISA") && RetroValue.IsVague("Karta graficzna na złącze Agp"),
                "ongetest en vaag ook in het Pools");

            string[] geenKaart =
            {
                "CD-ROM instalacion Sound Blaster AWE64 original ISA", "Scatola vuota Sound Blaster AWE64", "3dfx Voodoo 3 solo caja", "Ventilador para 3dfx Voodoo 3",
                "Manuale Sound Blaster 16", "3dfx Voodoo 2 non funzionante", "3dfx Voodoo 3 para piezas", "Placa 3dfx Voodoo 3 avariada", "Dissipatore per Voodoo 3"
            };
            string[] welKaart =
            {
                "Scheda audio vintage ISA Creative CT2960", "Tarjeta de sonido Sound Blaster 16 ISA CT4170", "Placa som Creative Sound Blaster AWE64",
                "Tarjeta grafica 3dfx Voodoo3 3000 AGP 16MB", "Scheda audio Sound Blaster Pro CT1600 completa in scatola", "Scheda video 3dfx Voodoo 3 funzionante con cavo"
            };
            var kaartFout = geenKaart.Where(t => RetroValue.Recognise(t) is not null).Concat(welKaart.Where(t => RetroValue.Recognise(t) is null)).ToList();
            Check.Dat(kaartFout.Count == 0, $"en {geenKaart.Length} keer een doos, cd of defect ding, {welKaart.Length} keer een kaart ({string.Join(" / ", kaartFout)})");
            Check.Dat(RetroValue.IsVague("Tarjeta de sonido") && RetroValue.IsVague("Scheda audio vintage") && RetroValue.IsUntested("placa não testada"),
                "een vage titel laat ook in die talen de beschrijving lezen");

            // Echte titels van zes sites, 27 december 2026. De eerste is het lot dat de eigenaar zelf vond.
            string[] loten =
            {
                "Lote componentes PC retro para revisar", "Lote de 4 tarjetas antiguas para PC", "Lotto 13 Schede Video Vintage AGP ATI S3", "Lotto componenti PC vintage",
                "Lot retro PC onderdelen/Vintage hardware", "Partij 15 retro PC kaarten: Videokaarten, Sound Blaster, PCI", "Diverse PCI und ISA Karten (Konvolut)",
                "Konvolut Retro Grafikkarten (6 Stück)", "Retro Computer Teile Konvolut", "Lote de 3 Placas Base Vintage para restaurar"
            };
            string[] geenLot =
            {
                "Lote 8 Memorias RAM SIMM 72 pines", "Lote 5 Tarjetas de Red Antiguas", "Lot PCI netwerkkaarten TP-Link Netgear", "Lote de 27 Tarjetas PCMCIA Variadas",
                "Konvolut:10x ATX PC-Netzteile / Retro Hardware", "Grafikkarten Konvolut \"defekt \"", "8 Stück Alte PCie Grafikkarten Konvolut", "Partij laptop videokaarten NVIDIA ATI",
                "Lote de Juegos PC Retro (2004-2006)", "GEZOCHT: Partij / Losse Videokaarten", "Oude ISA geluidskaart", "Lotto riviste giochi per il mio computer",
                // Gemeld op 28 en 29 december 2026.
                "Lote 8 Tarjetas Telefónicas Alemanas Vintage (1991-1993) - Deutsche Telekom", "E19-LOTE 4 TARJETAS COMERCIALES ANTIGUAS SIN CIRCULAR,CUIOSAS.HISTORIA POSTAL",
                "Lot de 7 anciennes cartes postales, couple, amour, PC Paris, Sapho, JDA", "Lotto: 3 masterizzatori/lettori  e lettore schede", "Lot oude ansichtkaarten"
            };
            var lotFout = loten.Where(t => !RetroValue.IsVagueLot(t)).Concat(geenLot.Where(t => RetroValue.IsVagueLot(t))).ToList();
            Check.Dat(lotFout.Count == 0, $"{loten.Length} loten oude kaarten herkend, {geenLot.Length} keer iets anders niet ({string.Join(" / ", lotFout)})");

            // De topmodellen onder de gamekaarten. De skijas en de Titan X, Xp en V stonden er echt bij, op 28 december 2026.
            var topkaarten = new (string Titel, string? Naam)[]
            {
                ("XFX GeForce 8800 GTX 768MB GDDR3 Videokaart", "GeForce 8800 GTX"), ("NVIDIA GeForce 8800 Ultra Videokaart", "GeForce 8800 Ultra"),
                ("Asus GTX 8800 Ultra 768MB", "GeForce 8800 Ultra"), ("Zotac GTX295 1792MB", "GeForce GTX 295"),
                ("NVIDIA GeForce GTX 690 4GB Grafische Kaart zeer zeldzaam!!", "GeForce GTX 690"), ("Asus GeForce GTX Titan 6GB", "GeForce GTX Titan"),
                ("NVIDIA GeForce GTX Titan X - 12 Go VRAM", null), ("GTX Titan Xp 12GB", null), ("NVIDIA TITAN V - 12GB HBM2 Videokaart", null),
                ("Nvidia GeForce GTX Titan Black met waterblock", null), ("Spyder TITAN GTX skijas maat L", null), ("Spyder GTX Titan skijas", null),
                ("MSI TITAN GAMING 17,3 inch GTX 1080", null), ("Gezocht: GTX 8800 Ultra, Geforce 6800 Ultra", null), ("GeForce 8800 GTS 512MB", null),
                ("Backplate GTX Titan", null), ("Waterblock voor GTX 690", null), ("Nvidia Quadro K4200 4GB", null)
            };
            var topFout = topkaarten.Where(t => RetroValue.Recognise(t.Titel)?.Name != t.Naam).Select(t => t.Titel).ToList();
            Check.Dat(topFout.Count == 0, $"de topmodellen onder de gamekaarten herkend, en hun naamgenoten niet ({string.Join(" / ", topFout)})");

            Check.Dat(RetroPc.TermsForTurn(S("a.be"), new[] { "486" }).Count == RetroPc.EveryTurn.Count + RetroPc.TermsPerTurn &&
                      !RetroPc.TermsForTurn(S("a.be"), new[] { "486" }).Contains("486"),
                "een site die rechtstreeks antwoordt, krijgt er dertien per beurt, wat al gedaan is het laatst");
            Check.Dat(RetroValue.Products.All(p => RetroPc.Terms(S("a.de")).Contains(p.SearchTerm)) &&
                      RetroPc.Terms(S("a.de")).Distinct().Count() == RetroPc.Terms(S("a.de")).Count, "elk gewild stuk is vanzelf ook een zoekwoord, zonder dubbels");

            var traag = S("a.be", brug: true);
            var gedaan = new List<string>();
            var beurten = 0;
            while (gedaan.Distinct().Count() < RetroPc.Terms(traag).Count && beurten < 40)
            {
                var nu = RetroPc.TermsForTurn(traag, gedaan);
                gedaan = gedaan.Except(nu).Concat(nu).ToList();
                beurten++;
            }
            var vast = RetroPc.EveryTurn;
            var verwacht = (int)Math.Ceiling((RetroPc.Terms(traag).Count - vast.Count) / (double)RetroPc.TermsPerSlowTurn);
            Check.Dat(beurten == verwacht, $"een trage site {RetroPc.TermsPerSlowTurn} per beurt naast de vaste, en na {beurten} beurten alles gehad");
            Check.Dat(RetroPc.TermsForTurn(traag, gedaan).SequenceEqual(vast.Concat(gedaan.Except(vast).Take(RetroPc.TermsPerSlowTurn))),
                "daarna opnieuw, wat het langst wacht eerst, en awe64, sound blaster en 3dfx elke beurt");
            Check.Dat(RetroPc.KeepFor > TimeSpan.FromHours(beurten * 1.5), "wat gevonden is, blijft langer staan dan een hele ronde duurt");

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
            aanbod["vlb"] = new[] { "Geforce agp videokaart", "3dfx voodoo 2" };
            aanbod["matrox"] = new[] { "Roland sc 55 module sound canvas original" };
            stuk = "486";

            var o1 = await runner.RunAsync(z);
            var titels1 = o1.All.Select(l => l.Title).OrderBy(t => t).ToList();
            Check.Dat(titels1.SequenceEqual(new[] { "3dfx voodoo 2", "Geforce agp videokaart", "Roland sc 55 module sound canvas original" }),
                $"enkel wat de moeite is, en elk maar één keer ({string.Join(", ", titels1)})");
            Check.Dat(o1.ToReport.Count == 0, "de eerste beurt meldt niets");
            Check.Dat(!z.HuntTermsDone["JachtSite"].Contains("486"), "een zoekwoord dat mislukte, telt niet als gedaan");
            Check.Dat(o1.Errors.Count == 0 && gevraagd.Last() == RetroPc.TermsForTurn(def, Array.Empty<string>()).Last(),
                "en het houdt de andere zoekwoorden niet tegen");

            stuk = "";
            aanbod["486"] = new[] { "486dx2 moederbord" };
            aanbod["3dfx"] = new[] { "3dfx voodoo 2", "3dfx voodoo 5" };
            var o2 = await runner.RunAsync(z);
            Check.Dat(o2.New.Any(l => l.Title == "486dx2 moederbord"), "wat een later zoekwoord meebrengt, is wel nieuw in de lijst");
            Check.Dat(o2.ToReport.Select(l => l.Title).SequenceEqual(new[] { "3dfx voodoo 5" }),
                $"maar de melding gaat enkel over wat er echt bijkwam ({string.Join(", ", o2.ToReport.Select(l => l.Title))})");

            aanbod["486"] = new[] { "486dx2 moederbord", "486sx laptop" };
            var rondes = 0;
            SearchOutcome o3;
            do o3 = await runner.RunAsync(z); while (o3.ToReport.Count == 0 && ++rondes < 10);
            Check.Dat(gevraagd.Distinct().Count() == RetroPc.Terms(def).Count, $"alle zoekwoorden komen aan de beurt ({rondes + 1} beurten verder)");
            Check.Dat(o3.ToReport.Select(l => l.Title).SequenceEqual(new[] { "486sx laptop" }), "en komt 486 opnieuw aan de beurt, dan meldt ook dat zoekwoord");

            history.AddBargain(o2.ToReport[0].Key, "proef");
            var metLabel = await runner.RunAsync(z);
            Check.Dat(metLabel.All.Single(l => l.BargainText != "").Title == "3dfx voodoo 5", "wat al als koopje gemeld is, draagt zijn label meteen");

            stuk = "/s";
            var voor = gevraagd.Count;
            var o4 = await runner.RunAsync(z);
            Check.Dat(o4.SiteErrors.ContainsKey("JachtSite") && gevraagd.Count == voor + 2,
                $"weigert de site zelf, dan stopt het na twee verzoeken ({gevraagd.Count - voor})");

            var terug = new HistoryStore().GetAll().Single(s => s.Id == z.Id);
            Check.Dat(terug.IsHunt && terug.HuntTermsDone["JachtSite"].Count == RetroPc.Terms(def).Count,
                "de jacht en wat al gezocht werd, overleven een herstart");
        }

        await TrageSiteAsync();
        Stukken();
        await KoopjesAsync();
        await OuderdomAsync();
    }

    private static async Task TrageSiteAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Retro-pc: een trage site, waar een beurt maar enkele zoekwoorden krijgt");
        RetroPhoto.VoorControles = _ => Task.FromResult<IReadOnlyList<string>?>(null);

        using var site = new Proefsite();
        var paginas = 0;
        var kaart = "Carte Son Soundblaster";
        site.Antwoord = adres =>
        {
            if (adres.Contains("/x/"))
            {
                Interlocked.Increment(ref paginas);
                return "<html><body><div class='uitleg'>Carte son AWE64 Gold, elle fonctionne.</div>" + new string('x', 70_000) + "</body></html>";
            }

            var woord = Regex.Match(adres, @"q=([^&]*)").Groups[1].Value.Replace('+', ' ');
            var titel = woord == "awe64" ? kaart : woord == "486" ? "486dx2 moederbord" : "";
            return "<html><body>" + (titel == "" ? "" : $"<div class='item'><a class='t' href='/x/{titel.Length}'>{titel}</a><span class='p'>€ 10</span></div>") +
                   "<footer>" + new string('x', 70_000) + "</footer></body></html>";
        };

        var def = site.Site("TrageSite");
        def.DetailDescriptionSelector = ".uitleg";
        def.Engine = SiteEngine.Generic;
        var store = new SiteStore();
        store.Load();
        store.Add(def);
        var history = new HistoryStore();
        var z = RetroPc.CreateSearch(new[] { def });
        z.Id = history.Add(z);

        var beurt = await new SearchRunner(store, history).RunAsync(z);
        history.SaveOutcome(z.Id, beurt.All);
        var bewaard = history.GetOutcome(z.Id);
        var geluid = bewaard.Single(l => l.Title == kaart);
        var bord = bewaard.Single(l => l.Title == "486dx2 moederbord");
        Check.Dat(geluid.HuntTerm == "awe64" && bord.HuntTerm == "486", "bij elk zoekertje blijft bewaard welk zoekwoord het vond");

        var traag = new SiteDefinition { Name = "TrageSite", BaseUrl = def.BaseUrl, UseBridge = true };
        Check.Dat(RetroPc.Stays(bord, traag, new[] { "awe64" }) && !RetroPc.Stays(bord, traag, new[] { "486" }) && RetroPc.Stays(bord, def, new[] { "awe64" }),
            "het blijft staan tot dat zoekwoord opnieuw aan de beurt was");
        bord.HuntFoundAt = DateTime.Now - RetroPc.KeepFor;
        Check.Dat(!RetroPc.Stays(bord, traag, new[] { "awe64" }), "en niet langer dan twee dagen");

        await RetroWatch.CheckAsync(z, beurt, history, new[] { def }, false);
        Check.Dat(beurt.All.Single(l => l.Title == kaart).BargainText.StartsWith("Sound Blaster AWE64 Gold"),
            $"een vage titel van € 10 wordt een koopje dankzij de beschrijving ({beurt.All.Single(l => l.Title == kaart).BargainText})");
        Check.Dat(paginas == 1 && history.GetReadPages().Count(p => p.Key.StartsWith("TrageSite")) == 1, $"met één pagina, en maar één keer ({paginas})");

        // Zoals eBay: een grote pagina, met vooraan een reclamekaart zonder titel.
        var opgehaald = 0;
        site.Antwoord = _ =>
        {
            Interlocked.Increment(ref opgehaald);
            return "<html><body><div class='item'></div>" + string.Concat(Enumerable.Range(1, 60).Select(i =>
                $"<div class='item'><a class='t' href='/k/{i}'>kaart {i}</a><span class='p'>€ 10</span></div>")) + new string('x', 70_000) + "</body></html>";
        };
        var metPaginas = site.Site("ReclameSite");
        metPaginas.PageTemplate = "&p={page}";
        var kaarten = await SourceFactory.Create(metPaginas).SearchAsync("x", 25, null, null, default);
        Check.Dat(kaarten.Count == 25 && opgehaald == 1, $"een reclamekaart vooraan kost geen extra pagina's ({kaarten.Count} zoekertjes, {opgehaald} pagina)");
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
            ("Soundblaster 16 pci", null, false),
            ("PS2 RAM SIMMconn Wavetable Memory AWE32 AWE64 bis 32MB #GETESTET", null, false),
            ("Asus cavo sli interno 34 pin per 3dfx voodoo 2 custom ricambio", null, false),
            ("3dfx Voodoo 2 12MB, kabel erbij", "3dfx Voodoo 2", true),
            ("Geforce2 gts voodoo5 retro", null, false),
            ("AWE 64 Gold - Soundkarte - Soundblaster ISA", "Sound Blaster AWE64 Gold", true),
            ("Creative Labs CT4500 ISA geluidskaart", "Sound Blaster AWE64", true),
            ("Carte son Creative CT2760 ISA", "Sound Blaster AWE32", true),

            // Verkocht op eBay in december 2026, of daar te koop.
            ("Matrox Millennium II 4MB One of the best video cards to pair with 3dfx Voodoo 1", null, false),
            ("3DFX Creative CT6670 Voodoo 2 12MB SLI Pair", "3dfx Voodoo 2", true),
            ("VSA-100 Chip for 3Dfx Voodoo4/5 Repair", null, false),
            ("P&D 30+5 Pin VGA Adapter Kabel kompatibel mit 3dfx Voodoo 3", null, false),
            ("3dfx Voodoo III 3000 16MB SDRAM AGP graphics card", "3dfx Voodoo 3", true),
            ("ADAM AND THE ANTS - THAT VOODOO 5-TRACK 12\" US", null, false),
            ("Roland SCC-1 GS Sound Canvas ISA Card | 100% Tested", "Roland SCC-1", true),
            ("Roland MT32", "Roland MT-32", true),
            ("Carte graphique 3dfx Voodoo1 2000 AGP 16 Mo – Biostar – Rétrogaming", "3dfx Voodoo 3", false),
            ("NEC Versa S/50C G8RFA Mainboard i486DX2 50MHz Japan", null, false),
            ("Creative Labs CT1600 ISA vintage sound adapter card", "Sound Blaster Pro", true),
            ("HP Creative Labs CT2860 Vibra 16S ISA Sound Card", "Sound Blaster 16", true),
            ("Original Roland E20 Main Board PCB Assembly MT-32", null, false),
            ("Pokemon Card Slowking Holo Aquapolis H22/H32 NM-MT", null, false),
            ("Roland SC-55mkII Sound Canvas MIDI Sound Module", "Roland Sound Canvas", true),
            ("Genuine Vintage 1990 Adlib ISA Sound Card - OPL2 8 bit DOS", "AdLib", true),
            ("Vintage Audio Magician Plus 8-Bit ISA Sound Card AdLib Compatible", null, false),
            ("1988 Creative Music System (C/MS) / Game Blaster (CT-1300A) 8-bit ISA", "Creative Game Blaster", true),
            ("Pro Analog Audio Spectrum Analyzer VU Meter", null, false),
            ("Diamond Monster Sound MX300 Aureal Vortex 2 PCI", "Aureal Vortex 2", true)
        };

        var fout = gevallen.Where(g => RetroValue.Recognise(g.Titel)?.Name != g.Stuk ||
            (RetroValue.Recognise(g.Titel) is { } p && RetroValue.IsComparable(p, g.Titel)) != g.Vergelijkbaar).ToList();
        Check.Dat(fout.Count == 0, $"{gevallen.Length} echte titels juist gelezen ({string.Join(" / ", fout.Select(f => f.Titel))})");

        // Foute meldingen van 26 tot 28 december 2026. Links wat Vindioo ervan maakte.
        string[] geenStuk =
        {
            "Intex wave blaster vintage inflatetable", "Yamaha protege guidon jet ski wave blaster 3", "Bestway bouee rose wave blaster", "Penn wave blaster stc hengel 6 12 lbs 7 ft",
            "Despiece Yamaha wave blaster 2", "Avance Logic ALS100 Plus+, Wave Blaster-Anschluss, ISA 16 Bit", "Manuel utilisateur Helios 3D Voodoo Rush Edition P/N 160-247",
            "AMI BIOS 486 DX Mainboard PC ISA BIOS AA0417591 ZZ002373", "Comando para Roland Sound Canvas SC-55", "Pines 3dfxlegacy y tarjetas 3dfx Voodoo",
            "ESS AudioDrive ES688FC ISA Soundkarte Sound Blaster Pro AdLib"
        };
        var tochStuk = geenStuk.Where(t => RetroValue.Recognise(t) is not null).ToList();
        Check.Dat(tochStuk.Count == 0, $"{geenStuk.Length} foute meldingen van december 2026 komen niet terug ({string.Join(" / ", tochStuk)})");
        string[] welWave = { "Creative Wave Blaster CT1910 MIDI Wave-Table Board", "Creative Wave Blaster II", "Wave Blaster 2 daughterboard for Sound Blaster 16", "Yamaha DB50XG Wave Blaster MIDI" };
        Check.Dat(welWave.All(t => RetroValue.Recognise(t) is not null), "een echte Wave Blaster blijft er een");

        string[] anderModel =
        {
            "Tarjeta Gráfica ATI Rage LT PRO AGP 8MB", "Tarjeta Gráfica ATI Rage 128 PROII 16MB AGP", "Scheda Video AMD ATi Radeon 7200 64MB SDR AGP R100", "Creative sound blaster live value modele ct4830",
            "Scheda Audio Creative PCI ES1371 -Chip ES1373-", "Scheda audio Labs Sound Blaster PCI CT4810", "Karta dźwiękowa retro MS-Tech Soundcard 4.1 PCI C-Media CMI8738"
        };
        string[] nietGezegd = { "TARJETA SONIDO SOUND BLASTER", "Carte graphique ATI AGP 64MB 1999", "Geforce agp videokaart", "Grafikkarte 486 VLB", "3dfx kaart 128 MB" };
        Check.Dat(anderModel.All(t => RetroValue.NamesOtherModel(t) && !RetroValue.IsVague(t)) && nietGezegd.All(t => !RetroValue.NamesOtherModel(t)),
            $"een titel met een ander model is niet vaag ({string.Join(" / ", anderModel.Where(t => !RetroValue.NamesOtherModel(t) || RetroValue.IsVague(t)).Concat(nietGezegd.Where(RetroValue.NamesOtherModel)))})");
        var isaKaart = RetroValue.Products.Single(p => p.Name == "Sound Blaster AWE64");
        Check.Dat(!RetroValue.Fits(isaKaart, "Tarjeta de sonido pci Creative SoundBlaster") && RetroValue.Fits(isaKaart, "Carte Son Soundblaster"), "en een PCI-kaart is geen AWE64");

        // Wat er enkel bij hoort, in de talen van de sites. De eerste acht meldde Vindioo op 26
        // december 2026 als koopje.
        string[] bijhorend =
        {
            "+++ 3Dfx Voodoo 2 - Lüfterhalterung zur Kühlung +++", "Vintage 1997 Creative Sound Blaster 16 Installation Disc Win9x DOS NEW Unused",
            "3dfx Voodoo3 Voodoo4 Voodoo5 Coaster Set of 4 + Stand Retro PC Gaming Gift", "3DFX Voodoo 5 AGP Tested to POST - Bad VRAM?",
            "MIDI Forge Sonata 28MB Creative Sound Blaster AWE64 Gold Memory Expansion Module", "1997 Sound Blaster AWE 64 Original Advertisement v4",
            "Creative Labs Sound Blaster Pro floppy disks 3,5\" set van 2", "3DFX VOODOO 2 SLI (LOGO #4 ORAGNE - SHORT W/FANS)",
            "Voodoo 3 3000 koeler", "Heatsink and fan for 3dfx Voodoo 3 16MB", "Ventilateur pour carte graphique Voodoo 3", "Lüfter für 3dfx Voodoo 5 Grafikkarte",
            "Ventola dissipatore Voodoo 3", "Sound Blaster AWE64 driver cd", "Treiber CD Sound Blaster 16", "Disquettes Sound Blaster Pro", "Lege doos 3dfx Voodoo 3",
            "Voodoo 3 3000 nur OVP", "3dfx Voodoo 2 boîte vide", "Sound Blaster AWE32 mode d'emploi", "Voodoo 5 5500 box only, no card", "3dfx Voodoo3 Voodoo4 Voodoo5 art print", "3dfx Voodoo 2 SLI Kabel", "3Dfx Voodoo 4 4800 und Voodoo 5 5500 Slotblenden",
            // Gemeld op 27 december 2026: een muismat met "winst tot € 457", en een losse installatieschijf.
            "3dfx Voodoo5 6000 AGP Retro PC - Gaming Mouse Pad 9.5\" x 7.75\" Vintage Graphics", "3dfx Voodoo2 STB BlackMagic 3D - Retro PC Mouse Pad - 9.5\" x 7.75\"",
            "Voodoo3 3dfx Version 1.3 Graphics Card Software Install Disc Only"
        };
        string[] weleenkaart =
        {
            "3dfx Voodoo 3 3000 AGP 16MB, neuer Lüfter", "3dfx Voodoo 5 5500 AGP with fans and driver CD", "Voodoo 2 12MB PCI met doos en handleiding",
            "Carte graphique 3DFX Voodoo3 3500 TV – 16 Mo AGP – 1999 – Avec boîtier et câble d'origine – Rare", "Creative Sound Blaster AWE64 Gold sound card, original box and disks",
            "+++ 3dfx Voodoo 2 12MB +++", "Voodoo 3 2000 PCI Grafikkarte passiver Kühler", "Sound Blaster 16 ISA geluidskaart in doos, cd-rom", "Voodoo 2 in box", "Lot 3dfx Voodoo 2, Voodoo 3 en Voodoo 5", "3dfx Voodoo 3 2000 AGP Boxed",
            "Placa Gráfica Retro 3dfx Voodoo2 12MB PCI + Cabo Pass-Through VGA", "3dfx Voodoo 3 3000 w/ heatsink"
        };
        var tochEen = bijhorend.Where(t => RetroValue.Recognise(t) is not null || RetroValue.IsVague(t)).ToList();
        var gemist = weleenkaart.Where(t => RetroValue.Recognise(t) is null).ToList();
        Check.Dat(tochEen.Count == 0, $"{bijhorend.Length} keer een houder, cd, doos, reclame of onderzetter is geen kaart ({string.Join(" / ", tochEen)})");
        Check.Dat(gemist.Count == 0, $"en {weleenkaart.Length} kaarten mét zo'n extra blijven kaarten ({string.Join(" / ", gemist)})");
        Check.Dat(RetroPc.WithoutScreenReaderTail("Creative AWE64 Value ISANieuw venster of tabblad") == "Creative AWE64 Value ISA",
            "de tekst voor schermlezers van eBay staat niet meer achter de titel");

        Check.Dat(RetroValue.WorthPhoto("Soundkarte Sound Blaster") && RetroValue.WorthPhoto("Partij 15 retro PC kaarten: Videokaarten, Sound Blaster, PCI") &&
                  !RetroValue.WorthPhoto("Creative Labs Sound Blaster Live! (CT4670)") && !RetroValue.WorthPhoto("Oude laptop"), "enkel een vage titel is een blik op de foto waard");
        Check.Dat(RetroValue.RecognisePhoto(new[] { "Sound Blaster", "Audigy 2 ZS" })?.Name == "Sound Blaster Audigy 2 ZS" &&
                  RetroValue.RecognisePhoto(new[] { "Audigy 2 ZS Notebook", "Sound Blaster Audigy 2 ZS" }) is null && RetroValue.RecognisePhoto(new[] { "OPTi" }) is null,
            "van de foto telt enkel wat erop staat, en een kaart voor een laptop niet");
        string[] creative = { "Creative Labs CT 4750 - Retro Soundkarte", "Creative Wave Blaster CT1910 MIDI Wave-Table Board", "Creative 3D Blaster VLB", "Creative Sound Blaster 32 PnP CT3670" };
        string[] modern = { "Creative Pebble V3", "Creative Labs Stage Air V2 Zwart", "Creative stamping 83", "Wacom Intuos Creative Pen Tablet", "Webcam Creative Live! Cam Sync V3", "Creative Inspire T10 luidsprekers" };
        Check.Dat(creative.All(t => RetroPc.Judge(t) is not null) && modern.All(t => RetroPc.Judge(t) is null) && RetroPc.Terms(new SiteDefinition()).Contains("creative ct"),
            $"oude kaarten van Creative blijven, moderne spullen niet ({string.Join(" / ", creative.Where(t => RetroPc.Judge(t) is null).Concat(modern.Where(t => RetroPc.Judge(t) is not null)))})");

        string[] geenLot = { "Lot ordinateurs et imprimantes pour pièces", "Lot chargeurs ordinateurs", "Lot ordinateurs, tablettes et liseuse pour pièces",
            "LOT 40 BATTERIES POUR PC ET ORDINATEURS PORTABLES", "Vintage affiche limited edition 50 pcs" };
        Check.Dat(geenLot.All(t => !RetroValue.IsComputerSet(t)) && RetroValue.IsComputerSet("Lot ordinateurs tours +écrans") &&
                  RetroValue.DeniesSet("Lot ordinateurs portables", "Windows 10, core i5") && RetroValue.DeniesSet("Lot ordinateurs", "Le tout est HS") &&
                  !RetroValue.DeniesSet("Lot ordinateurs", "Vieux PC du grenier"), "een lot voor onderdelen, enkel laders of van gisteren is geen koopje");

        Check.Dat(RetroValue.IsVague("Carte Son Soundblaster") && RetroValue.IsVague("Creative geluidskaart") &&
                  !RetroValue.IsVague("Sound Blaster AWE64 Value") && !RetroValue.IsVague("Moederbord Asus") &&
                  !RetroValue.IsVague("Micrófono Vintage Creative Labs - Conector Jack 3.5mm"),
            "een titel die niet zegt welke kaart het is, wordt herkend");
        Check.Dat(RetroValue.RecogniseDescription("Carte Creative\nAWE64 Gold, fonctionne.")?.Name == "Sound Blaster AWE64 Gold" &&
                  RetroValue.RecogniseDescription("sound blaster 16, awe32, awe64, voodoo 2") is null &&
                  RetroValue.RecogniseDescription("Vieille carte son") is null,
            "de beschrijving zegt het dan, en een rij zoekwoorden telt niet");

        var kaart64 = RetroValue.Products.Single(p => p.Name == "Sound Blaster AWE64");
        Check.Dat(RetroValue.Denies(kaart64, "originele driver- en software-cd voor de Creative Sound Blaster AWE64 Value") &&
                  RetroValue.Denies(kaart64, "Sound Blaster AWE64, defect") &&
                  !RetroValue.Denies(kaart64, "Creative Sound Blaster AWE64, met driver cd. Een mooi stuk.") &&
                  !RetroValue.Denies(kaart64, "Goed"), "de beschrijving kan een koopje tegenspreken: enkel de cd, of defect");

        // Echte links van Vinted.
        Check.Dat(RetroPc.FullTitle("3DFx", "https://www.vinted.be/items/11221063396-3dfx-voodoo-3000-agp?referrer=catalog") == "3DFx voodoo 3000 agp" &&
                  RetroPc.FullTitle("Creative", "https://www.vinted.be/items/11315932168-soundblaster-awe64?referrer=catalog") == "Creative soundblaster awe64" &&
                  RetroPc.FullTitle("Windows 98", "https://www.vinted.be/items/6933054765-windows-98") == "Windows 98" &&
                  RetroPc.FullTitle("Sound Blaster", "https://x.de/s-anzeige/abc/3605815796-225-4119") == "Sound Blaster" &&
                  RetroPc.FullTitle("Oude kaart met doos", "https://x.be/v/m123456-iets-heel-anders-dus") == "Oude kaart met doos",
            "een titel van één of twee woorden krijgt de woorden uit de link erbij");

        var awe = RetroValue.Products.Single(p => p.Name == "Sound Blaster AWE64");
        var voodoo = RetroValue.Products.Single(p => p.Name == "3dfx Voodoo 5");
        MarketPrice[] twee = { new("a", 90, DateTime.Now), new("b", 100, DateTime.Now) };
        Check.Dat(RetroWatch.Reason(awe, 10, twee, "c") == "elders vanaf € 90" && RetroWatch.Reason(awe, 45, twee, "c") is null &&
                  RetroWatch.Reason(awe, 10, null, "c") is null, "met maar twee andere prijzen telt een AWE64 van € 10, en een van € 45 niet");
        MarketPrice[] Rond(params decimal[] p) => p.Select((x, i) => new MarketPrice("r" + i, x, DateTime.Now)).ToArray();
        Check.Dat(RetroWatch.Reason(awe, 20, Rond(45, 47, 50), "c") is null && RetroWatch.Reason(awe, 17, Rond(45, 47, 50), "c") == "elders ± € 47" &&
                  RetroWatch.Reason(awe, 12, Rond(40, 41), "c") is null, "ook tegen vraagprijzen moet er € 30 tussen zitten");
        Check.Dat(RetroWatch.SoldValue(Rond(5.59m, 251.64m, 279.13m, 700.11m)) > 250 && RetroWatch.Reason(voodoo, 40, Rond(5, 250), "c") is null &&
                  RetroWatch.Reason(voodoo, 40, Rond(5, 250, 260), "c") == "elders vanaf € 250", "één verkoop van € 5,59 tussen drie van meer dan € 250 telt niet mee");
        Check.Dat(RetroWatch.Reason(voodoo, 40, null, "c") is not null && RetroWatch.Reason(voodoo, 400, null, "c") is null,
            "een topstuk zonder één vergelijking telt enkel als het bijna niets kost");

        Check.Dat(RetroValue.IsComputerSet("3 oude laptops") && RetroValue.IsComputerSet("lot computers.") && !RetroValue.IsComputerSet("small lot post day / services / planes / computers") &&
                  !RetroValue.IsComputerSet("Partij computer kabels") && !RetroValue.IsComputerSet("lot computer onderdelen") &&
                  !RetroValue.IsComputerSet("Viquel lot de 2 fassions brand for computers") && !RetroValue.IsComputerSet("lot allerlei Ivm computers") &&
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
            ("Alone in the Dark : La Trilogie 1+2+3 sans le 1 (Big Box PC CD-ROM 1995)", null),
            ("Lege doos Diablo big box", null),
            ("Magic Carpet Big Box PC Game Classics", null),
            ("Alone In The Dark Limited Edition Big Box Pc Dvd", null),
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

    /// <summary>Een zoekertje dat al jaren staat, is geen koopje: zie RetroWatch.Verjaart.</summary>
    private static async Task OuderdomAsync()
    {
        Check.Groep("Retro-koopje: een zoekertje dat er al jaren staat");

        var nu = new DateTime(2026, 12, 31, 18, 0, 0);
        var teksten = new (string Tekst, DateTime? Datum)[]
        {
            ("il y a 3 ans à 13:06", nu.AddYears(-3)), ("il y a un an", nu.AddYears(-1)), ("een jaar geleden", nu.AddYears(-1)),
            ("vor 2 Monaten", nu.AddMonths(-2)), ("vor einem Monat", nu.AddMonths(-1)), ("10 maanden geleden", nu.AddMonths(-10)),
            ("6 weken geleden", nu.AddDays(-42)), ("plus de 30 jours", nu.AddDays(-30)), ("an hour ago", nu.AddHours(-1)),
            ("33 min. geleden", nu.AddMinutes(-33)), ("Vandaag 14:25", nu.Date), ("avant-hier", nu.Date.AddDays(-2)), ("Hier, 09:12", nu.Date.AddDays(-1)),
            ("2020-11-28", new DateTime(2020, 11, 28)), ("23.08.2022", new DateTime(2022, 8, 23)), ("03.12.2026", new DateTime(2026, 12, 3)),
            ("3 annonces", null), ("99999 ans", null), ("5000 jaar geleden", null), ("Topzoekertje", null), ("", null), (null!, null)
        };
        var mis = teksten.Where(x => ZoekertjeOuderdom.Datum(x.Tekst, nu) != x.Datum).ToList();
        Check.Dat(mis.Count == 0, $"{teksten.Length} datumteksten juist gelezen ({string.Join(" / ", mis.Select(x => $"{x.Tekst} -> {ZoekertjeOuderdom.Datum(x.Tekst, nu)}"))})");

        var gewoon = new SiteDefinition { Name = "X" };
        Listing Van(DateTime? d) => new() { Source = "X", Title = "voodoo 2", Date = d };
        Check.Dat(RetroWatch.Verouderd(Van(nu.AddDays(-275)), gewoon, nu) && !RetroWatch.Verouderd(Van(nu.AddDays(-273)), gewoon, nu) &&
                  !RetroWatch.Verouderd(Van(null), gewoon, nu) && !RetroWatch.Verouderd(Van(nu.AddYears(-3)), new SiteDefinition { Name = "X", IsAuction = true }, nu),
            "ouder dan negen maanden telt niet meer; een onbekende datum en een veiling wel");

        // Zoals leboncoin: geen datum in de lijst, wel op de pagina van het zoekertje.
        using var site = new Proefsite();
        var gelezen = 0;
        site.Antwoord = pad =>
        {
            if (pad.Contains("/oud") || pad.Contains("/vers")) Interlocked.Increment(ref gelezen);
            return "<html><body><i class='sinds'>" + (pad.Contains("/oud") ? "2020-11-28" : DateTime.Now.AddDays(-5).ToString("yyyy-MM-dd")) +
                   "</i><footer>" + new string('x', 70_000) + "</footer></body></html>";
        };

        var def = site.Site("OudeSite");
        def.DetailPostedSelector = "i.sinds";
        var sites = new[] { def };
        var history = new HistoryStore();
        var z = RetroPc.CreateSearch(sites);
        Listing L(string id, string titel, decimal prijs) =>
            new() { Source = def.Name, ExternalId = id, Title = titel, Price = prijs, Url = def.BaseUrl.TrimEnd('/') + "/" + id };

        var lijstOud = L("lijst", "3dfx Voodoo 2 PCI", 20);
        lijstOud.Date = DateTime.Now.AddYears(-3);
        SearchOutcome Beurt()
        {
            var o = new SearchOutcome();
            o.All.AddRange(new[] { L("oud", "3dfx Voodoo 2 12MB", 20), L("oudset", "3 oude laptops", 40), L("oudlot", "Lot de 2 cartes AGP", 15), L("vers", "3dfx Voodoo 2 8MB", 20), lijstOud });
            return o;
        }

        var beurt = Beurt();
        await RetroWatch.CheckAsync(z, beurt, history, sites, false);
        string Label(string id) => beurt.All.Single(l => l.ExternalId == id).BargainText;
        Check.Dat(Label("vers").StartsWith("3dfx Voodoo 2"), $"een vers zoekertje blijft een koopje ('{Label("vers")}')");
        Check.Dat(new[] { "oud", "oudset", "oudlot", "lijst" }.All(i => Label(i) == ""),
            $"een kaart, een set, een lot en een datum in de lijst van jaren oud niet ('{Label("oud")}', '{Label("oudset")}', '{Label("oudlot")}', '{Label("lijst")}')");

        var eerst = gelezen;
        await RetroWatch.CheckAsync(z, Beurt(), history, sites, false);
        Check.Dat(eerst >= 4 && gelezen == eerst, $"en die pagina's worden maar één keer gelezen ({eerst}, daarna {gelezen - eerst})");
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

        RetroValue.UseStartValues = false;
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
            RetroValue.UseStartValues = true;
            (instellingen.Tray, instellingen.Telegram, instellingen.Email) = (tray, telegram, email);
        }

        Check.Dat(new[] { "MIDI Forge Minuet Expansão 8MB Creative AWE64", "Actualização CMS para Sound Blaster 2.0 CT1350B" }.All(t => RetroValue.Recognise(t) is not { } p || !RetroValue.IsComparable(p, t)) &&
                  RetroValue.Recognise("Placa de Som Creative Sound Blaster CT4180") is { } kaartPt && RetroValue.IsComparable(kaartPt, "Placa de Som Creative Sound Blaster CT4180"),
            "een uitbreiding voor een kaart is de kaart niet, een Portugese kaart wel");

        // Verkoopprijzen gaan voor vraagprijzen, en verzending en invoer tellen mee.
        Listing V(string plaats, decimal? verzending) => new() { Price = 20, Location = plaats, ShippingCost = verzending };
        Check.Dat(RetroWatch.Cost(V("Duitsland", 10)) == 30 && RetroWatch.Cost(V("", null)) == 20 && RetroWatch.Cost(V("Verenigde Staten", 30)) == 60.5m,
            "de prijs tot bij je thuis: met verzending, en met btw van buiten de EU");

        MarketPrice[] Verkocht(params decimal[] p) => p.Select((x, i) => new MarketPrice("v" + i, x, DateTime.Now)).ToArray();
        Check.Dat(RetroWatch.SoldValue(Verkocht(32, 34, 40, 150, 170, 179)) < 40 && RetroWatch.SoldValue(Verkocht(50, 55)) is null &&
                  RetroWatch.SoldValue(Enumerable.Range(1, 11).Select(i => new MarketPrice("v" + i, 100 + i, DateTime.Now)).ToArray()) == 106,
            "bij weinig verkopen telt het laagste kwart, vanaf tien de mediaan");

        prijzen = Enumerable.Range(105, 11).ToArray();
        def.SoldSearchUrlTemplate = def.SearchUrlTemplate + "&verkocht=1";
        var verkocht = L("30", "3dfx Voodoo 2 12MB", 50);
        var duurVerzonden = L("31", "3dfx Voodoo 2 8MB", 50);
        duurVerzonden.ShippingCost = 30;
        var ongetest = L("32", "3dfx Voodoo 2 PCI untested", 30);
        ongetest.ShippingCost = 10;
        uitkomst.All.AddRange(new[] { verkocht, duurVerzonden, ongetest });
        var voorVerkocht = gevraagd;
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(verkocht.BargainText == "3dfx Voodoo 2: verkocht voor ± € 110, winst vóór verzending tot € 60", $"een echte verkoopprijs gaat voor de vraagprijzen ('{verkocht.BargainText}')");
        Check.Dat(duurVerzonden.BargainText == "", "met dure verzending is het geen koopje");
        Check.Dat(ongetest.BargainText == "3dfx Voodoo 2: verkocht voor ± € 110, met verzending ± € 40, winst tot € 70, ongetest", $"en 'untested' staat erbij ('{ongetest.BargainText}')");
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(gevraagd == voorVerkocht + 1, $"de verkoopprijs wordt één keer opgezocht ({gevraagd - voorVerkocht})");
        Check.Dat(history.GetBargains().ContainsKey(verkocht.Key) && !history.GetBargains().ContainsKey(goedkoop.Key),
            "en een oud koopje van € 90 verliest zijn label nu het stuk maar € 110 opbrengt");

        // Wat bij de Wave Blaster bewaard is van toen jetski's nog meetelden, geldt niet meer; van de Voodoo 2 wel.
        var golf = RetroValue.Products.Single(p => p.Name == "Creative Wave Blaster");
        var v2 = RetroValue.Products.Single(p => p.Name == "3dfx Voodoo 2");
        history.SaveMarketPrices("proef", new List<MarketPrice> { new("a", 90, DateTime.Now), new("b", 95, DateTime.Now) });
        Check.Dat(RetroWatch.Saved(history, golf, "proef") is null && RetroWatch.Saved(history, v2, "proef")?.Prices.Count == 2, "oude prijzen zonder titel tellen bij de Wave Blaster niet meer mee");
        history.SaveMarketPrices("proef", new List<MarketPrice> { new("a", 90, DateTime.Now, "Yamaha wave blaster 3"), new("b", 95, DateTime.Now, "Creative Wave Blaster II") });
        Check.Dat(RetroWatch.Saved(history, golf, "proef")?.Prices.Single().Key == "b", "en met een titel enkel wat het stuk echt is");
        def.SoldSearchUrlTemplate = "";

        // Wie al een koper heeft, verliest zijn label; komt hij weer vrij, dan telt hij opnieuw.
        verkocht.IsReserved = true;
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(verkocht.BargainText == "" && !history.GetBargains().ContainsKey(verkocht.Key), "een gereserveerd zoekertje is geen koopje meer");
        verkocht.IsReserved = false;
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(verkocht.IsBargain, "en komt het weer vrij, dan wel");

        // Hetzelfde zoekertje komt terug met zijn label, maar zonder tweede melding.
        Listing Terug(decimal? prijs, string label = "3dfx Voodoo 2: elders ± € 200") => new() { Source = "KoopjesSite", ExternalId = "30", Title = "3dfx Voodoo 2 12MB", Price = prijs, BargainText = label };
        history.RemoveBargain(verkocht.Key);
        Check.Dat(BargainLessons.Fresh(new[] { Terug(50) }, history).Count == 0 && history.GetBargains().ContainsKey(verkocht.Key), "wat al gemeld was, krijgt zijn label terug zonder tweede melding");
        Check.Dat(BargainLessons.Fresh(new[] { Terug(48) }, history).Count == 0 && BargainLessons.Fresh(new[] { Terug(45) }, history).Count == 1 &&
                  BargainLessons.Fresh(new[] { L("99", "nooit gemeld", 5) }, history).Count == 1, "wel als de prijs minstens een tiende zakte, of als het nieuw is");
        var bieding = L("98", "3dfx Voodoo 2 bieden", null);
        history.LogBargain(bieding, HuntKind.Retro, "3dfx Voodoo 2, zonder prijs", "");
        bieding.Price = 40;
        bieding.BargainText = "3dfx Voodoo 2: elders ± € 200";
        Check.Dat(BargainLessons.Fresh(new[] { bieding }, history).Count == 1, "en als er nu wel een prijs bij staat");

        // Een site die niet naar België verzendt: de winst is die vóór verzending, en dat staat erbij.
        def.ShippingNote = "verzending navragen";
        var verweg = L("34", "3dfx Voodoo 2 12MB ver weg", 50);
        uitkomst.All.Add(verweg);
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(verweg.BargainText == "3dfx Voodoo 2: verkocht voor ± € 110, winst vóór verzending tot € 60, verzending navragen",
            $"zonder bekende verzendkost geen beloofde winst ('{verweg.BargainText}')");
        def.ShippingNote = "";

        // Een site die het pas op de pagina zelf zegt.
        def.DetailReservedSelector = ".bezet";
        var gewoonAntwoord = site.Antwoord;
        site.Antwoord = adres => adres.Contains("/bezet/")
            ? "<html><body><p class='bezet'>Achat en cours</p>" + new string('x', 70_000) + "</body></html>" : gewoonAntwoord!(adres);
        var bezet = L("33", "3dfx Voodoo 2 12MB bezet", 40);
        bezet.Url = def.BaseUrl + "/bezet/33";
        uitkomst.All.Add(bezet);
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(bezet.BargainText == "" && !history.GetBargains().ContainsKey(bezet.Key), $"ook als enkel de pagina het zegt ('{bezet.BargainText}')");
        site.Antwoord = gewoonAntwoord;
        def.DetailReservedSelector = "";

        // leboncoin zet al zijn vaste zinnen in een script, ook op de pagina van een vrij zoekertje.
        const string zin = "Un achat est en cours sur cet article";
        const string kiezer = "body::match((" + zin + "))";
        var vrij = "<html><body><h1>Voodoo 2</h1><script>{\"text\":\"" + zin + "\",\"status\":\"vrij\"}</script></body></html>";
        Check.Dat(await GenericSource.ReadFieldAsync(vrij, kiezer) == "" && await GenericSource.ReadFieldAsync(vrij.Replace("<h1>", "<div><p>" + zin + "</p></div><h1>"), kiezer) == zin,
            "een vrij zoekertje op leboncoin heet niet meer gereserveerd, een echt gereserveerd wel");
        Check.Dat(await GenericSource.ReadFieldAsync(vrij, ".::match(status\":\"(\\w+))") == "vrij" && await GenericSource.ReadFieldAsync(vrij, "script::match(status\":\"(\\w+))") == "vrij",
            "wie in de scripts zelf wil zoeken, kan dat nog");

        // Het veld zelf: tekst in HTML, en true of false in JSON.
        var gereserveerd = site.Site("BezetSite");
        gereserveerd.ReservedSelector = ".vlag";
        site.Antwoord = _ => "<html><body><div class='item'><a class='t' href='/k/1'>vrij</a></div>" +
                             "<div class='item'><a class='t' href='/k/2'>weg</a><i class='vlag'>Gereserveerd</i></div>" + new string('x', 70_000) + "</body></html>";
        var html = await SourceFactory.Create(gereserveerd).SearchAsync("x", 20, null, null, default);
        gereserveerd.Kind = SiteKind.Json;
        (gereserveerd.ItemSelector, gereserveerd.TitleSelector, gereserveerd.UrlSelector, gereserveerd.ReservedSelector) = ("lijst", "naam", "link", "reserved");
        site.Antwoord = _ => """{"lijst":[{"naam":"vrij","link":"/k/1","reserved":false},{"naam":"weg","link":"/k/2","reserved":true}]}""";
        var uitJson = await SourceFactory.Create(gereserveerd).SearchAsync("y", 20, null, null, default);
        Check.Dat(new[] { html, uitJson }.All(r => r.Count == 2 && r.Single(l => l.IsReserved).Title == "weg"), "gereserveerd wordt gelezen, uit HTML en uit JSON");
        site.Antwoord = gewoonAntwoord;

        // Wat vroeger ten onrechte gemeld is, verliest zijn label zodra de regel strenger wordt.
        var houder = L("20", "+++ 3Dfx Voodoo 2 - Lüfterhalterung zur Kühlung +++", 5);
        history.AddBargain(houder.Key, "3dfx Voodoo 2: elders ± € 200");
        uitkomst.All.Add(houder);
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(houder.BargainText == "" && !history.GetBargains().ContainsKey(houder.Key) && history.GetBargains().ContainsKey(verkocht.Key),
            "een oude valse treffer verliest zijn label, een echte houdt het");

        // De titel en de beschrijving zeggen niets, de foto wel.
        var foto = L("21", "Oude geluidskaart", 10);
        var leeg = L("22", "Vintage geluidskaart", 11);
        var gekeken = 0;
        uitkomst.All.AddRange(new[] { foto, leeg });
        RetroPhoto.VoorControles = _ => Task.FromResult<IReadOnlyList<string>?>(null);
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(foto.BargainText == "" && !history.GetReadPages().ContainsKey(foto.Key), "staat Ollama uit, dan komt de foto een volgende beurt opnieuw aan bod");
        if (!RetroPhoto.ScreenIsBusy())
        {
            RetroPhoto.VoorControles = l => { gekeken++; return Task.FromResult<IReadOnlyList<string>?>(l == foto ? new[] { "CREATIVE", "MODEL: CT4390" } : new[] { "OPTi" }); };
            await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
            await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
            Check.Dat(foto.BargainText.StartsWith("Sound Blaster AWE64 Gold") && foto.BargainText.EndsWith("(gelezen op de foto)") && leeg.BargainText == "",
                $"een AWE64 Gold herkend aan het typenummer op de foto ({foto.BargainText})");
            Check.Dat(gekeken == 2, $"elk zoekertje wordt maar één keer bekeken ({gekeken})");
        }

        var z2 = new SavedSearch { Query = "x" };
        z2.Id = history.Add(z2);
        history.SaveOutcome(z2.Id, new[] { verkocht });
        Check.Dat(history.GetOutcome(z2.Id)[0].BargainText == verkocht.BargainText, "het label overleeft een herstart");
        Check.Dat(history.GetAll().Single(s => s.Id == z2.Id) is { BargainCount: 1, BargainLabel: "1 koopje" },
            "en het bolletje bij de zoekopdracht telt het");

        // Een lot van wie niet weet wat het is: een eigen label, en geen koopje.
        RetroPhoto.VoorControles = _ => Task.FromResult<IReadOnlyList<string>?>(null);
        var lot = L("40", "Lote componentes PC retro para revisar", 0);
        var duurLot = L("41", "Lotto componenti PC vintage", 150);
        var lotMetNaam = L("42", "Partij oude pc kaarten", 70);
        uitkomst.All.AddRange(new[] { lot, duurLot, lotMetNaam });
        if (!RetroPhoto.ScreenIsBusy())
            RetroPhoto.VoorControles = l => Task.FromResult<IReadOnlyList<string>?>(l == lotMetNaam ? new[] { "3dfx Voodoo 2" } : new[] { "OPTi" });
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(lot is { BargainText: Listing.LotLabel, IsLot: true, IsBargain: false, BargainHeading: "LOT" } && duurLot.BargainText == "",
            $"een vaag lot van € 0 krijgt 'zelf bekijken', een van € 150 niet ('{lot.BargainText}')");
        if (!RetroPhoto.ScreenIsBusy())
            Check.Dat(lotMetNaam.IsLot && lotMetNaam.BargainText.Contains("misschien met een 3dfx Voodoo 2"), $"staat er een gewilde naam op de foto, dan zegt het label dat ('{lotMetNaam.BargainText}')");
        await RetroWatch.CheckAsync(z, uitkomst, history, sites, false);
        Check.Dat(lot.IsLot && history.GetBargains().ContainsKey(lot.Key), "en de volgende beurt staat het label er nog");
        history.SaveOutcome(z2.Id, new[] { verkocht, lot });
        Check.Dat(history.GetAll().Single(s => s.Id == z2.Id).BargainCount == 1, "het bolletje telt een lot niet als koopje");
        Check.Dat(string.Join(",", ListingComparer.BargainsFirst(new[] { L("a", "x", 1), lot, verkocht }).Select(l => l.ExternalId)) == "30,40,a",
            "in de lijst staat een lot onder de koopjes en boven de rest");

        // Zoals de eigenaar het had: 690 zoekertjes op laagste prijs, en de koopjes ertussen.
        var opPrijs = new[] { L("a", "x", 1), L("b", "y", 5), verkocht, L("c", "z", 200), set };
        Check.Dat(string.Join(",", ListingComparer.BargainsFirst(opPrijs).Select(l => l.ExternalId)) == "30,5,a,b,c",
            "koopjes staan bovenaan in elke volgorde, en de rest blijft staan zoals het stond");
    }
}
