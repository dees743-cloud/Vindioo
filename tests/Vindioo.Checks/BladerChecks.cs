using System.Text;
using Vindioo.Models;
using Vindioo.Sources;

namespace Vindioo.Checks;

/// <summary>
/// Controles op het bladeren: zonder zoekwoord, langs een eigen URL, en bij een site waar de
/// nieuwste zoekertjes achteraan staan van achter naar voor (zie
/// <see cref="SiteDefinition.BrowseLastPageSelector"/>).
///
/// <para>Alles tegen de <see cref="Proefsite"/>: geen netwerk. Wat AlleVeilingen zelf doet, is
/// op 3 december 2026 met de hand gemeten en staat in <c>docs/sites.md</c>.</para>
/// </summary>
public static class BladerChecks
{
    public static async Task RunAsync()
    {
        Check.Groep("Bladeren: de URL");
        {
            // Zoals AlleVeilingen: alles in één base64-blok, de zoekterm en de volgorde samen.
            var def = new SiteDefinition
            {
                Name = "Veilingen",
                UrlStyle = SiteUrlStyle.Base64Json,
                SearchUrlTemplate = "https://x.be/kavels?fi={\"s\":\"{query}\",\"o\":11,\"pg\":{page},\"Type\":2{filters}}",
                BrowseUrlTemplate = "https://x.be/kavels?fi={\"s\":\"{query}\",\"o\":3,\"pg\":{page},\"Type\":2{filters}}",
                FilterJoin = ",",
                CustomFilters =
                {
                    new CustomFilter
                    {
                        Key = "r", Label = "Provincie", Kind = CustomFilterKind.Choice,
                        Fragment = "\"r\":[\"{value}\"]", Multiple = true, Separator = "\",\"",
                        EmptyFragment = "\"r\":[]"
                    }
                }
            };

            var zonder = Blok(SearchUrlBuilder.BuildBrowse(def, null, 7));
            Check.Dat(zonder.Contains("\"o\":3") && zonder.Contains("\"s\":\"\"") && zonder.Contains("\"pg\":7"),
                $"de bladerURL: eigen volgorde, lege zoekterm, paginanummer ({zonder})");
            Check.Dat(zonder.Contains("\"r\":[]"), "en ook zonder keuze het lege filter, net als bij zoeken");

            var filters = new SearchFilters();
            filters.Custom["r"] = "BEWV";
            Check.Dat(Blok(SearchUrlBuilder.BuildBrowse(def, filters, 1)).Contains("\"r\":[\"BEWV\"]"),
                "een gekozen provincie gaat mee bij het bladeren");

            Check.Dat(Blok(SearchUrlBuilder.Build(def, "stoel", null, 1)).Contains("\"o\":11"),
                "zoeken blijft de zoek-URL gebruiken, met zijn eigen volgorde");

            Check.Dat(def.CanBrowse(), "een site met een bladerURL kan bladeren");
            Check.Dat(!new SiteDefinition { SearchUrlTemplate = def.SearchUrlTemplate }.CanBrowse(),
                "zonder bladerURL niet");
            Check.Dat(!new SiteDefinition { BrowseUrlTemplate = "https://x.be/b", Engine = SiteEngine.LinkText }.CanBrowse(),
                "de linkmotor niet: die bouwt geen URL");
        }

        Check.Groep("Bladeren: de volgorde in de URL");
        {
            // Zoals AlleVeilingen sinds 5 december 2026: de volgorde op de plaats van {sort}.
            var def = new SiteDefinition
            {
                Name = "Veilingen",
                UrlStyle = SiteUrlStyle.Base64Json,
                BrowseUrlTemplate = "https://x.be/kavels?fi={\"s\":\"{query}\",\"o\":{sort},\"pg\":{page},\"Type\":2{filters}}",
                BrowseLastPageSelector = "ul.pagination a.page-link",
                BrowseOrders =
                {
                    new BrowseOrder { Sort = ListingSort.Newest, Value = "3", FromBack = true },
                    new BrowseOrder { Sort = ListingSort.EndingSoonest, Value = "1" }
                }
            };

            var einde = Blok(SearchUrlBuilder.BuildBrowse(def, null, 1, def.BrowseOrderFor(ListingSort.EndingSoonest)));
            Check.Dat(einde.Contains("\"o\":1,"), $"de gekozen volgorde komt op de plaats van {{sort}} ({einde})");
            Check.Dat(Blok(SearchUrlBuilder.BuildBrowse(def, null, 1)).Contains("\"o\":3,"),
                "zonder keuze de eerste volgorde van de site");
            Check.Dat(def.BrowseOrderFor(ListingSort.PriceAscending).Sort == ListingSort.Newest,
                "een volgorde die de site niet kent, wordt haar eerste - het bladeren mislukt er niet door");

            // Een sitebestand van vóór de volgordes werkt zoals toen.
            var oud = new SiteDefinition { BrowseUrlTemplate = "https://x.be/b?o=3", BrowseLastPageSelector = "a.p" };
            var keuzes = oud.BrowseOrderChoices();
            Check.Dat(keuzes.Count == 1 && keuzes[0].Sort == ListingSort.Newest && keuzes[0].FromBack,
                "zonder BrowseOrders: één volgorde, de nieuwste, van achteren zoals vroeger");
            oud.BrowseLastPageSelector = "";
            Check.Dat(!oud.BrowseOrderChoices()[0].FromBack, "en zonder paginaknoppen-selector vooraan");
        }

        Check.Groep("Bladeren: het aantal pagina's uit de paginaknoppen");
        {
            const string Knoppen = "<ul class='pagination'><li><a class='page-link'><span></span></a></li>" +
                                   "<li><a class='page-link'>1</a></li><li><a class='page-link'>2</a></li>" +
                                   "<li><a class='page-link'>...</a></li><li><a class='page-link'>1164</a></li></ul>";

            Check.Dat(GenericSource.LaatstePagina(Knoppen, "ul.pagination a.page-link") == 1164,
                "het hoogste getal, zonder '...' en zonder het pijltje");
            Check.Dat(GenericSource.LaatstePagina("<a class='p'>1.164</a>", "a.p") == 1164,
                "een punt als duizendtal-scheiding telt niet");
            Check.Dat(GenericSource.LaatstePagina("<p>geen knoppen</p>", "ul.pagination a") == 0,
                "geen knoppen: 0");
            Check.Dat(GenericSource.LaatstePagina(Knoppen, "ul[[[") == 0,
                "een ongeldige selector valt niet om, maar geeft 0");
        }

        Check.Groep("Bladeren: van achter naar voor");
        using (var site = new Proefsite())
        {
            for (var p = 1; p <= 5; p++) site.PerPagina[p] = 12;
            site.Paginaknoppen = 5;

            var def = BladerSite(site);
            var gemeld = new List<Listing>();

            var lijst = await new GenericSource(def).BrowseAsync(500, null,
                new SynchroneMelder<List<Listing>>(stuk => gemeld.AddRange(stuk)));

            Check.Dat(string.Join(",", site.Gevraagd) == "1,5,4,3,2",
                $"eerst pagina 1 voor het aantal, dan van achter naar voor, en pagina 1 geen tweede keer " +
                $"({string.Join(",", site.Gevraagd)})");
            Check.Dat(lijst.Count == 60, $"alle zoekertjes van de vijf pagina's ({lijst.Count})");
            Check.Dat(lijst.FirstOrDefault()?.Title == "Zoekertje 5-11",
                $"het nieuwste bovenaan: het laatste van de laatste pagina ({lijst.FirstOrDefault()?.Title})");
            Check.Dat(lijst.Count > 1 && lijst[1].Title == "Zoekertje 5-10",
                "en ook binnen een pagina omgekeerd");
            Check.Dat(lijst.LastOrDefault()?.Title == "Zoekertje 1-0", "het oudste helemaal achteraan");
            Check.Dat(gemeld.FirstOrDefault()?.Title == "Zoekertje 5-11",
                "wat gaandeweg gemeld wordt, begint ook bij het nieuwste");
            Check.Dat(site.Koppen.All(k => k.Contains("/bladeren")),
                "elk verzoek gaat naar de bladerURL, geen enkel naar de zoek-URL");
        }

        Check.Groep("Bladeren: de rem telt elk verzoek, ook pagina 1");
        using (var site = new Proefsite())
        {
            for (var p = 1; p <= 50; p++) site.PerPagina[p] = 12;
            site.Paginaknoppen = 50;

            var def = BladerSite(site);
            var lijst = await new GenericSource(def).BrowseAsync(5000);

            // Een rechtstreekse site mag 20 pagina's; pagina 1 is er één van.
            Check.Dat(site.Gevraagd.Count == def.PageLimit(),
                $"hoogstens {def.PageLimit()} verzoeken ({site.Gevraagd.Count})");
            Check.Dat(site.Gevraagd.Skip(1).DefaultIfEmpty(0).Min() == 50 - def.PageLimit() + 2,
                $"de laatste {def.PageLimit() - 1} pagina's, niet de eerste ({site.Gevraagd.Skip(1).DefaultIfEmpty(0).Min()})");
            Check.Dat(lijst.Count == (def.PageLimit() - 1) * 12, $"en hun zoekertjes ({lijst.Count})");

            site.Gevraagd.Clear();
            var tien = await new GenericSource(def).BrowseAsync(10);
            Check.Dat(tien.Count == 10 && string.Join(",", site.Gevraagd) == "1,50",
                $"met een maximum van 10 stopt het na de laatste pagina ({string.Join(",", site.Gevraagd)})");
        }

        Check.Groep("Bladeren: zonder paginaknoppen, of vooraan beginnen");
        using (var site = new Proefsite())
        {
            site.PerPagina[1] = 12;
            site.PerPagina[2] = 12;

            var def = BladerSite(site);
            var enkelEen = await new GenericSource(def).BrowseAsync(500);

            Check.Dat(site.Gevraagd.Count == 1 && enkelEen.Count == 12,
                $"geen knoppen gevonden: enkel pagina 1 ({site.Gevraagd.Count} verzoek(en), {enkelEen.Count})");
            Check.Dat(enkelEen.FirstOrDefault()?.Title == "Zoekertje 1-11", "en ook die omgekeerd");

            // Zonder BrowseLastPageSelector: gewoon vooraan beginnen, zoals bij zoeken.
            site.Gevraagd.Clear();
            def.BrowseLastPageSelector = "";
            var vooraan = await new GenericSource(def).BrowseAsync(500);

            Check.Dat(string.Join(",", site.Gevraagd.Take(2)) == "1,2" && vooraan.FirstOrDefault()?.Title == "Zoekertje 1-0",
                $"zonder paginaknoppen-selector bladert het vooraan, in de volgorde van de site " +
                $"({string.Join(",", site.Gevraagd)})");
        }

        Check.Groep("Bladeren: in de volgorde die je kiest");
        using (var site = new Proefsite())
        {
            for (var p = 1; p <= 5; p++) site.PerPagina[p] = 12;
            site.Paginaknoppen = 5;

            var def = BladerSite(site);
            def.BrowseUrlTemplate = $"http://127.0.0.1:{site.Poort}/bladeren?o={{sort}}";
            def.BrowseOrders.Add(new BrowseOrder { Sort = ListingSort.Newest, Value = "3", FromBack = true });
            def.BrowseOrders.Add(new BrowseOrder { Sort = ListingSort.EndingSoonest, Value = "1" });

            // "Eindigt eerst": de site sorteert, dus vooraan beginnen en niets omdraaien.
            var einde = await new GenericSource(def).BrowseAsync(500, sort: ListingSort.EndingSoonest);

            Check.Dat(site.Gevraagd.Take(5).SequenceEqual(new[] { 1, 2, 3, 4, 5 }),
                $"een volgorde van vooraan: pagina 1, 2, 3... ({string.Join(",", site.Gevraagd)})");
            Check.Dat(einde.FirstOrDefault()?.Title == "Zoekertje 1-0" && einde.Count == 60,
                $"in de volgorde van de site, niet omgedraaid ({einde.FirstOrDefault()?.Title}, {einde.Count})");
            Check.Dat(site.Koppen.All(k => MetVolgorde(k, "1")),
                "en elk verzoek met de waarde van die volgorde in de URL");

            // "Nieuwste eerst" blijft van achteren, met haar eigen waarde.
            site.Gevraagd.Clear();
            site.Koppen.Clear();
            var nieuw = await new GenericSource(def).BrowseAsync(500, sort: ListingSort.Newest);

            Check.Dat(string.Join(",", site.Gevraagd) == "1,5,4,3,2" && nieuw.FirstOrDefault()?.Title == "Zoekertje 5-11",
                $"de nieuwste eerst: van achteren, zoals vroeger ({string.Join(",", site.Gevraagd)})");
            Check.Dat(site.Koppen.All(k => MetVolgorde(k, "3")), "met o=3");

            // Een volgorde die de site niet kent: haar eerste, in plaats van een fout.
            site.Gevraagd.Clear();
            var onbekend = await new GenericSource(def).BrowseAsync(500, sort: ListingSort.PriceAscending);
            Check.Dat(onbekend.FirstOrDefault()?.Title == "Zoekertje 5-11",
                "een volgorde die de site niet kent, bladert in haar eerste");

            // Van achteren zonder selector voor de paginaknoppen kan niet: dan vooraan.
            site.Gevraagd.Clear();
            def.BrowseLastPageSelector = "";
            var zonder = await new GenericSource(def).BrowseAsync(500, sort: ListingSort.Newest);
            Check.Dat(string.Join(",", site.Gevraagd.Take(2)) == "1,2" && zonder.FirstOrDefault()?.Title == "Zoekertje 1-0",
                $"van achteren zonder paginaknoppen-selector: vooraan, zonder fout ({string.Join(",", site.Gevraagd)})");
        }

        Check.Groep("Bladeren: een site die het niet kan");
        {
            var geen = new SiteDefinition { Name = "Gewoon", SearchUrlTemplate = "http://127.0.0.1:1/s?q={query}" };

            try
            {
                await new GenericSource(geen).BrowseAsync(10);
                Check.Dat(false, "een site zonder bladerURL geeft een fout");
            }
            catch (InvalidOperationException ex)
            {
                Check.Dat(ex.Message.Contains("BrowseUrlTemplate"),
                    "een site zonder bladerURL zegt welk veld er ontbreekt, zonder iets op te vragen");
            }
        }
    }

    /// <summary>Een proefsite met een bladerURL en paginaknoppen zoals AlleVeilingen.</summary>
    private static SiteDefinition BladerSite(Proefsite site)
    {
        var def = site.Site("Blader", paginering: true);
        def.BrowseUrlTemplate = $"http://127.0.0.1:{site.Poort}/bladeren?o=3";
        def.BrowseLastPageSelector = "ul.pagination a.page-link";
        return def;
    }

    /// <summary>
    /// Vraagt dit verzoek de bladerURL met deze volgorde? Na pagina 1 komt er "&amp;page=N"
    /// achter (PageTemplate van de proefsite), daarom een spatie of een &amp; erna.
    /// </summary>
    private static bool MetVolgorde(string kop, string waarde) =>
        kop.Contains($"/bladeren?o={waarde} ") || kop.Contains($"/bladeren?o={waarde}&");

    /// <summary>Het JSON-blok uit een base64-URL, leesbaar.</summary>
    private static string Blok(string url)
    {
        var deel = Uri.UnescapeDataString(url[(url.IndexOf("fi=", StringComparison.Ordinal) + 3)..]);
        return Encoding.UTF8.GetString(Convert.FromBase64String(deel));
    }
}
