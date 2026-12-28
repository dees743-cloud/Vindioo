using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>
/// De vergelijking op elke kaart (<c>PriceIndicator.Lijst.cs</c>). De titels zijn echt: ze kwamen op
/// 28 december 2026 binnen op "denon", "canon", "iphone 13", "cd speler", "nintendo" en "versterker".
/// </summary>
public static class VergelijkChecks
{
    private static readonly SiteDefinition[] Sites = { new() { Name = "A" }, new() { Name = "B" } };

    private static Listing L(string titel, decimal prijs, string verkoper, string site = "A", string beschrijving = "") => new()
    {
        Source = site, ExternalId = $"{verkoper}-{titel}-{prijs}", Url = "https://x/", Title = titel, Price = prijs,
        Seller = verkoper, Description = beschrijving
    };

    /// <summary>Het oordeel over het eerste zoekertje, tussen de andere.</summary>
    private static PriceIndicator.ListVerdict? Eerste(params Listing[] lijst) =>
        PriceIndicator.CompareList(lijst, Sites).GetValueOrDefault(lijst[0].Key);

    private static Listing[] Met(Listing eerste, string titel, params decimal[] prijzen) =>
        prijzen.Select((p, i) => L(titel, p, "ander" + i)).Prepend(eerste).ToArray();

    /// <summary>
    /// Muziek en film (<c>PriceIndicator.Media.cs</c>). De titels kwamen op 28 december 2026 binnen op "abba",
    /// "pink floyd", "def leppard", "nirvana", "backstreet boys" en "disney vhs".
    /// </summary>
    private static void Media()
    {
        Check.Groep("Vergelijken: hetzelfde album of dezelfde film herkennen");
        {
            string? Sleutel(string titel, string url = "https://x/")
            {
                var l = new Listing { Title = titel, Url = url };
                return PriceIndicator.IsMedia(l) ? PriceIndicator.ReadMedia(l)?.Key : null;
            }
            void Zelfde(string a, string b) => Check.Dat(Sleutel(a) is { } x && x == Sleutel(b), $"zelfde: '{a}' en '{b}' ({Sleutel(a)} / {Sleutel(b)})");
            Zelfde("Black Sabbath Mob Rules 1981 LP", "LP 1981 Black Sabbath - Mob Rules");
            Check.Dat(Sleutel("Black Sabbath Mob Rules LP 180g") is not null && Sleutel("Rock 45 LP verzameling") is null, "'LP 180g' is geen toestel, '45 LP' wel een stapel");
            void Ander(string a, string b) => Check.Dat(Sleutel(a) is { } x && Sleutel(b) is { } y && x != y, $"ander: '{a}' en '{b}' ({Sleutel(a)} / {Sleutel(b)})");
            void Niets(string a) => Check.Dat(Sleutel(a) is null, $"geen album of film: '{a}' ({Sleutel(a)})");

            Zelfde("CD - ABBA - Waterloo ( CD )", "ABBA - Waterloo CD");
            Zelfde("Vinyl / LP, ABBA „Greatest Hits Vol. 2“, 1979", "Abba greatest hits vol 2 lp");
            Zelfde("Def Leppard Hysteria (1987) CD gebraucht", "cd - Def Leppard - Hysteria");
            Zelfde("Walt Disney Der König der Löwen VHS", "Der König der Löwen von Walt Disney auf VHS-Kassette");
            Zelfde("ABBA - Gold (Greatest Hits) (CD, 1992)", "cd abba gold greatest hits");
            Ander("Pink Floyd - Animals LP", "Pink Floyd - Animals CD");
            Ander("Star Wars Episode V DVD", "Star Wars Episode V VHS");
            Ander("Def Leppard - Animal 7 inch single", "Def Leppard - Animal LP");
            Ander("ABBA Greatest Hits Vol. 1 LP", "ABBA Greatest Hits Vol. 2 LP");
            Ander("Def Leppard - Hysteria LP picture disc", "Def Leppard - Hysteria LP");
            Ander("lp nieuw - def leppard - Hysteria (nieuw)", "Def Leppard Hysteria Lp");
            Check.Dat(Sleutel("Nirvana - Unplugged in New York CD")?.StartsWith("cd=") == true, "New York is niet nieuw");
            Check.Dat(Sleutel("ABBA – Arrival", "https://www.x.be/v/cd-s-en-dvd-s/vinyl-pop/m2479652397-abba-arrival") == Sleutel("LP Abba Arrival"), "de rubriek in de link zegt de drager");
            Check.Dat(Sleutel("ABBA – Arrival", "https://www.x.be/v/cd-s-en-dvd-s/overige/m2479652397-abba-arrival") is null, "zegt niets de drager, dan staat er niets");

            Niets("Lote 3 CD's Frida (ABBA)");
            Niets("Vinyl 2LP Eurovision Songfestival, 38 CDs / Alben: Lana del Rey, Elvis");
            Niets("Metallica CD verzameling");
            Niets("Carátula VHS Escalofrio 2002");
            Niets("Backstreet Boys Düsseldorf Vinyl & Becher");
            Niets("Nirvana Nevermind LP lege hoes");
            Niets("Nirvana - Nevermind poster cd");

            Check.Dat(!PriceIndicator.IsMedia(new Listing { Title = "Philips CD-304 cd speler" }) && !PriceIndicator.IsMedia(new Listing { Title = "Audio-Technica AT-LP120" }) &&
                      !PriceIndicator.IsMedia(new Listing { Title = "Microsoft Windows 98 cd" }), "een speler, een platenspeler en Windows 98 zijn geen muziek");
        }

        Check.Groep("Vergelijken: een album op de kaart");
        {
            const string Plaat = "Pink Floyd - The Dark Side of the Moon LP";
            var o = Eerste(Met(L(Plaat, 15, "ik"), "Pink Floyd The Dark Side Of The Moon (lp)", 35, 40, 45));
            Check.Dat(o is { BargainText.Length: > 0 } && o.CompareText.Contains("(lp)") && o.CompareText.Contains("(3 andere)"), $"€ 15 tegen € 35 tot 45 is een koopje ({o?.BargainText})");

            var verzonden = L(Plaat, 15, "ik");
            verzonden.ShippingCost = 9;
            Check.Dat(Eerste(Met(verzonden, Plaat, 35, 40, 45)) is { BargainText: "" }, "met € 9 verzending blijft er te weinig over");
            Check.Dat(Eerste(Met(L(Plaat, 15, "ik", beschrijving: "Er staan krassen op kant 2"), Plaat, 35, 40, 45)) is { BargainText: "" }, "een plaat met krassen ook niet");
            Check.Dat(Eerste(Met(L("Vinilo Pink Floyd Animals", 15, "ik"), "Vinile Pink Floyd - Animals", 35, 40, 45)) is { BargainText: "" }, "enkel 'vinyl' kan een singletje zijn: wel vergelijken, geen koopje");
            Check.Dat(Eerste(Met(L(Plaat, 15, "ik"), "Pink Floyd - The Dark Side of the Moon CD", 35, 40, 45)) is null, "een elpee staat nooit naast de cd");

            // "Pink Floyd LP" zegt niet welke, en rond een artiest staan er veel verschillende titels.
            var albums = new[] { "Animals", "Meddle", "Relics", "Ummagumma" }.SelectMany(a => new[] { L($"Pink Floyd - {a} LP", 30, "x" + a), L($"Pink Floyd {a} (lp)", 32, "y" + a) });
            var lijst = Met(L("Pink Floyd LP", 5, "ik"), "Pink Floyd lp", 40, 45, 50).Concat(albums).ToArray();
            Check.Dat(Eerste(lijst) is null, "enkel de naam van de artiest is geen album");
            Check.Dat(PriceIndicator.CompareList(lijst, Sites).Count == 8, "en de albums zelf worden wel vergeleken");
        }
    }

    public static async Task RunAsync()
    {
        Check.Groep("Vergelijken: hetzelfde toestel herkennen");
        {
            string? Sleutel(string titel) => PriceIndicator.ReadModel(titel)?.Key;
            void Zelfde(string a, string b) => Check.Dat(Sleutel(a) is { } x && x == Sleutel(b), $"zelfde toestel: '{a}' en '{b}' ({Sleutel(a)} / {Sleutel(b)})");
            void Ander(string a, string b) => Check.Dat(Sleutel(a) is { } x && Sleutel(b) is { } y && x != y, $"ander toestel: '{a}' en '{b}' ({Sleutel(a)} / {Sleutel(b)})");

            Zelfde("Denon DCD 520 AE", "DENON DCD-520AE cd-speler");
            Zelfde("Denon AVR-1802 AV receiver", "Denon AVR-1802");
            Zelfde("Technics SL-1200 MKII", "Technics SL1200 mk 2 platenspeler");
            Zelfde("iPhone 13 Pro 128 GB", "Apple iPhone 13 Pro 128GB zwart");
            Ander("iPhone 13 Pro 128GB", "iPhone 13 128GB");
            Ander("Denon DCD-520", "Denon DCD-720AE");
            Check.Dat(Sleutel("Denon AVR-X1200W receiver") is not null, "de W van AVR-X1200W is geen watt");

            Check.Dat(Sleutel("Denon versterker") is null, "zonder nummer is het een soort, geen toestel");
            Check.Dat(Sleutel("Denon AVR-1912 receiver en DCD-520AE cd-speler") is null, "twee toestellen in één titel: geen oordeel");
            Check.Dat(Sleutel("Canon EF 70-200mm f/4 L") != "ef70", "het bereik van een zoomlens is geen modelnummer");

            Check.Dat(PriceIndicator.IsToebehoren("Muurbeugel voor Denon Home 250") && PriceIndicator.IsToebehoren("Denon RC-1168 afstandsbedieing") &&
                      PriceIndicator.IsToebehoren("Denon AVR-X1000 Anleitung"), "een beugel, een afstandsbediening en een handleiding zijn toebehoren");
            Check.Dat(!PriceIndicator.IsToebehoren("Denon DCD-520 met afstandsbediening"), "zit ze erbij, dan is het toestel wel te koop");
        }

        Check.Groep("Vergelijken: wat er op de kaart staat");
        {
            var o = Eerste(Met(L("Denon DCD-520AE", 100, "ik"), "Denon DCD 520 AE cd-speler", 80, 125));
            Check.Dat(o is { BargainText: "" } && o.CompareText.StartsWith("DCD-520AE: 2 andere, voor "), $"twee andere: de prijzen, en geen oordeel ({o?.CompareText})");

            o = Eerste(Met(L("Denon DCD-520AE", 50, "ik"), "Denon DCD 520 AE cd-speler", 110, 120, 130));
            Check.Dat(o is not null && o.CompareText.Contains("(3 andere)") && o.BargainText == $"DCD-520AE: elders ± {PriceRange.Euro(120)}", $"ver onder drie andere: een koopje ({o?.BargainText})");

            Check.Dat(Eerste(L("Denon DCD-520AE", 50, "ik")) is null, "geen andere: er staat niets");
            Check.Dat(Eerste(L("Denon DCD-520AE", 50, "ik"), L("Denon DCD-520AE", 50, "ik2", "B")) is null, "hetzelfde zoekertje op een tweede site is geen vergelijking");
            Check.Dat(Eerste(L("Denon SC-100", 50, "ik"), L("Sony SC-100", 90, "jij")) is null, "hetzelfde nummer van een ander merk telt niet");
        }

        Check.Groep("Vergelijken: wat geen koopje is");
        {
            void Geen(Listing[] lijst, string wat) => Check.Dat(Eerste(lijst) is null or { BargainText: "" }, wat);
            const string Naam = "Denon AVR-2113 receiver";

            // De tegenproef: dezelfde prijzen zonder reden om te twijfelen geven wél een koopje.
            Check.Dat(Eerste(Met(L(Naam, 50, "ik"), Naam, 115, 129, 150)) is { BargainText.Length: > 0 }, "tegenproef: € 50 tegen € 115 tot 150 is er een");
            Geen(Met(L(Naam, 50, "ik", beschrijving: "Funktioniert bis auf den Radioteil der kaputt ist"), Naam, 115, 129, 150), "stuk volgens de beschrijving");
            Geen(Met(L(Naam + " gereserveerd", 50, "ik"), Naam, 115, 129, 150), "gereserveerd volgens de titel");
            Geen(Met(L(Naam, 90, "ik"), Naam, 100, 150, 160), "niet duidelijk onder de goedkoopste andere");
            Geen(Met(L(Naam, 20, "ik"), Naam, 34, 35, 36), "minder dan € 20 verschil");
            Geen(Met(L(Naam, 20, "ik"), Naam, 60, 200, 400), "de andere liggen te ver uiteen");
            Geen(new[] { L("Cd speler Volvo V50", 40, "ik") }.Concat(new[] { 75m, 100, 125, 125 }.Select(p => L("CD Speler van een Volvo V50", p, "sloper"))).ToArray(),
                "één verkoper met vier prijzen is geen markt");
            Check.Dat(Eerste(Met(L("Denon AVR-1312 Receiver en Luidsprekersysteem", 325, "ik"), "Denon AVR-1312", 30, 60)) is null, "een set wordt niet vergeleken met het toestel alleen");
            Check.Dat(Eerste(Met(L("Denon SC6000 x2", 1500, "ik"), "Denon SC6000", 900, 950)) is null, "en twee stuks niet met één");
        }

        Media();

        Check.Groep("Vergelijken: een beurt, bewaren en onthouden");
        {
            using var site = new Proefsite();
            var aanbod = Array.Empty<(string Titel, int Prijs)>();
            site.Antwoord = _ => "<html><body>" + string.Concat(aanbod.Select(a =>
                $"<div class='item'><a class='t' href='/x/{a.Titel.Replace(' ', '-')}-{a.Prijs}'>{a.Titel}</a><span class='p'>€ {a.Prijs}</span></div>")) +
                "<footer>" + new string('x', 70_000) + "</footer></body></html>";

            var store = new SiteStore();
            store.Load();
            var def = site.Site("VergelijkSite");
            store.Add(def);
            var history = new HistoryStore();
            var runner = new SearchRunner(store, history);

            SavedSearch Zoek(string term)
            {
                var z = new SavedSearch { Query = term };
                foreach (var s in store.Sites) z.SiteSettings.Add(new SiteSetting { Site = s.Name, Enabled = s.Name == def.Name });
                z.Id = history.Add(z);
                return z;
            }

            aanbod = new[] { ("Denon PMA-777 versterker", 200), ("Denon PMA-777", 210), ("Denon PMA 777 zwart", 220) };
            var eerst = await runner.RunAsync(Zoek("denon"));
            Check.Dat(eerst.All.Count == 3 && eerst.All.All(l => l.CompareText.Contains("2 andere")), $"elke kaart krijgt haar vergelijking ({string.Join(" | ", eerst.All.Select(l => l.CompareText))})");

            aanbod = new[] { ("Denon PMA-777 met doos", 90), ("Denon versterker", 40) };
            var later = Zoek("versterker");
            var tweede = await runner.RunAsync(later);
            var koopje = tweede.All.Single(l => l.Price == 90);
            Check.Dat(koopje.IsBargain && koopje.CompareText.Contains("(3 andere)"), $"een andere zoekopdracht vergelijkt met de prijzen die ze zelf niet zag ({koopje.CompareText})");
            Check.Dat(tweede.All.Single(l => l.Price == 40).CompareText == "", "zonder model in de titel staat er niets");

            history.SaveOutcome(later.Id, tweede.All);
            var terug = history.GetOutcome(later.Id).Single(l => l.Key == koopje.Key);
            Check.Dat(terug.CompareText == koopje.CompareText && terug.BargainText == koopje.BargainText, "vergelijking en label komen terug na een herstart");
            Check.Dat(new HistoryStore().GetAll().Single(s => s.Id == later.Id).BargainCount == 1, "en het bolletje telt het koopje");
        }
    }
}
