using System.IO;
using System.Net.Http;
using Vindioo.Models;
using Vindioo.Services;
using Vindioo.Sources;

namespace Vindioo.Checks;

/// <summary>Prijzen in een andere munt (<see cref="SiteDefinition.Currency"/>), zonder het net op te gaan.</summary>
internal static class WisselkoersChecks
{
    private const string Ecb =
        "<?xml version=\"1.0\"?><e:Envelope xmlns:e=\"a\" xmlns=\"b\"><Cube><Cube time='2026-12-24'>" +
        "<Cube currency='PLN' rate='4.4243'/><Cube currency='CZK' rate='24.493'/></Cube></Cube></e:Envelope>";

    // Zoals een kaartje van Allegro Lokalnie op 27 december 2026.
    private static string Kaart(int id, string prijs, string soort, string einde = "") =>
        $"<article><a href='/oferta/kaart-{id}'><h3>kaart {id}</h3><span class='soort'>{soort}</span><span class='prijs'>{prijs}\n <i> zł</i></span>" +
        (einde == "" ? "" : $"<span class='klok' data-t='{{\"endingAt\":\"{einde}\"}}'></span>") + "<address>Wrocław</address></a></article>";

    public static async Task RunAsync()
    {
        Check.Groep("Prijzen in zloty omrekenen naar euro (Currency)");

        using var site = new Proefsite();
        var gevraagd = new List<string>();
        var einde = DateTime.UtcNow.AddDays(3);
        site.Antwoord = adres =>
        {
            gevraagd.Add(adres);
            return "<html><body>" + Kaart(1, "900", "Kup teraz") + Kaart(2, "1 200", "Ogłoszenie") + Kaart(3, "9<b>,99</b>", "Kup teraz") +
                   Kaart(4, "100", "Licytacja", einde.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ")) + Kaart(5, "85", "aukcja z allegro") +
                   new string('x', 70_000) + "</body></html>";
        };

        var def = site.Site("Zlotysite");
        (def.ItemSelector, def.TitleSelector, def.PriceSelector, def.UrlSelector, def.LocationSelector) = ("article", "h3", ".prijs", "a@href", "address");
        (def.PageTemplate, def.Currency, def.ShippingNote) = ("", "PLN", "verzending navragen");
        def.TimeLeftSelector = ".soort::replace(Licytacja,veiling)::replace(aukcja,veiling)::match(^(veiling))";
        def.EndDateSelector = ".klok@data-t::match(\"endingAt\":\"([^\"]+)\")";
        def.Filters = new() { ["priceMin"] = "&van={value}", ["priceMax"] = "&tot={value}" };

        var opgehaald = 0;
        ExchangeRates.Reset();
        ExchangeRates.VoorControles = () => throw new HttpRequestException("geen net");
        try
        {
            var fout = "";
            try { await SourceFactory.Create(def).SearchAsync("x", 100, null, null, default); }
            catch (InvalidOperationException ex) { fout = ex.Message; }
            Check.Dat(fout.Contains("PLN") && gevraagd.Count == 0, $"zonder koers een duidelijke fout, en nooit 900 zloty als € 900 ('{fout}')");

            ExchangeRates.Reset();
            ExchangeRates.VoorControles = () => { opgehaald++; return Task.FromResult(Ecb); };
            var filters = new SearchFilters { PriceMin = 10, PriceMax = 50, Postcode = "8650" };
            filters.Custom["k"] = "v";
            var lijst = await SourceFactory.Create(def).SearchAsync("x", 100, filters, null, default);
            decimal? P(int n) => lijst.FirstOrDefault(l => l.Title == $"kaart {n}")?.Price;

            Check.Dat(P(1) == 203 && P(2) == 271 && P(3) == 2.26m, $"900 zł is € 203, 1 200 zł € 271 en 9,99 zł € 2,26 ({P(1)}, {P(2)}, {P(3)})");
            Check.Dat(lijst[0].Location == "900 PLN · Wrocław · verzending navragen" && lijst[2].Location.StartsWith("9,99 PLN"), $"het bedrag van de site staat voor de plaats ('{lijst[0].Location}')");
            Check.Dat(gevraagd[^1].Contains("&van=44&tot=222"), $"de prijsfilter gaat in zloty naar de site ({gevraagd[^1]})");
            Check.Dat(filters.PriceMin == 10 && ExchangeRates.ForSite(def, filters) is { Postcode: "8650" } mee && mee.Custom["k"] == "v",
                "en jouw eigen filter blijft in euro staan, met de rest erbij");

            Check.Dat(lijst[3].EndsAt is { } e && Math.Abs((e - einde.ToLocalTime()).TotalSeconds) < 1 && lijst[3].TimeLeft == "", "het exacte einde van een veiling komt van de zoekpagina");
            Check.Dat(lijst[4].TimeLeft == "veiling" && lijst[4].EndsAt is null && lijst[0].TimeLeft == "", "zonder einde blijft het een veiling, en een vaste prijs is er geen");
            Check.Dat(RetroValue.IsAuction(lijst[3], def) && RetroValue.IsAuction(lijst[4], def) && !RetroValue.IsAuction(lijst[0], def), "een bod telt dus niet als koopje");

            // PauseSeconds: twee zoekopdrachten tegelijk komen toch na elkaar.
            var rustig = site.Site("Rustig");
            (rustig.ItemSelector, rustig.TitleSelector, rustig.UrlSelector, rustig.PageTemplate, rustig.PauseSeconds) = ("article", "h3", "a@href", "", 1);
            var klok = System.Diagnostics.Stopwatch.StartNew();
            await Task.WhenAll(SourceFactory.Create(rustig).SearchAsync("a", 5), SourceFactory.Create(rustig).SearchAsync("b", 5), SourceFactory.Create(rustig).SearchAsync("c", 5));
            Check.Dat(klok.ElapsedMilliseconds is >= 1900 and < 8000, $"drie verzoeken met een pauze van een seconde duren er twee ({klok.ElapsedMilliseconds} ms)");
            Check.Dat(RetroPc.TermsForTurn(rustig, new List<string>()).Count == RetroPc.EveryTurn.Count + RetroPc.TermsPerSlowTurn && rustig.PageLimit() == 5,
                "en zo'n site krijgt minder zoekwoorden en minder pagina's");

            await SourceFactory.Create(def).SearchAsync("y", 100, null, null, default);
            Check.Dat(opgehaald == 1, $"de koers wordt één keer opgehaald ({opgehaald})");

            ExchangeRates.Reset(keepFile: true);
            ExchangeRates.VoorControles = () => throw new HttpRequestException("geen net");
            await ExchangeRates.EnsureAsync(def);
            Check.Dat(ExchangeRates.ToEuro(def, 900) == 203, "na een herstart zonder net geldt de bewaarde koers");

            def.DetailPriceSelector = ".prijs";
            var pagina = "<html><body><span class='prijs'>450 zł</span></body></html>";
            Check.Dat(await FavoriteWatch.PrijsAsync(def, pagina) == 102, "ook de prijs op de pagina van een favoriet");
            Check.Dat(ExchangeRates.Steady(def, 204, null, 203) == 203 && ExchangeRates.Steady(def, 180, null, 203) == 180,
                "een koers die schommelt is geen prijswijziging, een lagere prijs wel");

            def.Currency = "XYZ";
            fout = "";
            try { await ExchangeRates.EnsureAsync(def); } catch (InvalidOperationException ex) { fout = ex.Message; }
            Check.Dat(fout.Contains("XYZ"), "een munt die niet bestaat, geeft een duidelijke fout");

            def.Currency = "";
            Check.Dat(ExchangeRates.ToEuro(def, 12.34m) == 12.34m && ExchangeRates.ForSite(def, filters) == filters &&
                      ExchangeRates.Steady(def, 204, 203) == 204, "een site in euro blijft zoals ze was");
        }
        finally
        {
            ExchangeRates.VoorControles = null;
            ExchangeRates.Reset();
        }
    }
}
