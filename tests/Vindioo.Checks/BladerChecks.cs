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
            var einde = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Sort = ListingSort.EndingSoonest });

            Check.Dat(site.Gevraagd.Take(5).SequenceEqual(new[] { 1, 2, 3, 4, 5 }),
                $"een volgorde van vooraan: pagina 1, 2, 3... ({string.Join(",", site.Gevraagd)})");
            Check.Dat(einde.FirstOrDefault()?.Title == "Zoekertje 1-0" && einde.Count == 60,
                $"in de volgorde van de site, niet omgedraaid ({einde.FirstOrDefault()?.Title}, {einde.Count})");
            Check.Dat(site.Koppen.All(k => MetVolgorde(k, "1")),
                "en elk verzoek met de waarde van die volgorde in de URL");

            // "Nieuwste eerst" blijft van achteren, met haar eigen waarde.
            site.Gevraagd.Clear();
            site.Koppen.Clear();
            var nieuw = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Sort = ListingSort.Newest });

            Check.Dat(string.Join(",", site.Gevraagd) == "1,5,4,3,2" && nieuw.FirstOrDefault()?.Title == "Zoekertje 5-11",
                $"de nieuwste eerst: van achteren, zoals vroeger ({string.Join(",", site.Gevraagd)})");
            Check.Dat(site.Koppen.All(k => MetVolgorde(k, "3")), "met o=3");

            // Een volgorde die de site niet kent: haar eerste, in plaats van een fout.
            site.Gevraagd.Clear();
            var onbekend = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Sort = ListingSort.PriceAscending });
            Check.Dat(onbekend.FirstOrDefault()?.Title == "Zoekertje 5-11",
                "een volgorde die de site niet kent, bladert in haar eerste");

            // Van achteren zonder selector voor de paginaknoppen kan niet: dan vooraan.
            site.Gevraagd.Clear();
            def.BrowseLastPageSelector = "";
            var zonder = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Sort = ListingSort.Newest });
            Check.Dat(string.Join(",", site.Gevraagd.Take(2)) == "1,2" && zonder.FirstOrDefault()?.Title == "Zoekertje 1-0",
                $"van achteren zonder paginaknoppen-selector: vooraan, zonder fout ({string.Join(",", site.Gevraagd)})");
        }

        Check.Groep("Bladeren: de veilingen zelf");
        using (var site = new Proefsite())
        {
            site.Antwoord = VeilingenOfKavels;
            var def = VeilingSite(site);

            var lijst = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Auctions = true });
            var eerste = lijst.FirstOrDefault();

            Check.Dat(lijst.Count == 18 && lijst.All(l => l.IsAuctionGroup),
                $"achttien veilingen over twee pagina's, allemaal als veiling ({lijst.Count})");
            Check.Dat(string.Join(",", site.Gevraagd) == "1,2,3" && site.Koppen.All(k => k.Contains("/veilingen")),
                $"enkel de lijst met veilingen gevraagd, pagina 1 tot de lege ({string.Join(",", site.Gevraagd)})");
            Check.Dat(eerste is { Title: "Magazijn 11", LotCount: 133, Seller: "Vavato", Location: "Lokeren" },
                $"titel, aantal kavels, veilinghuis en plaats ({eerste?.Title}, {eerste?.LotCount}, {eerste?.Seller}, {eerste?.Location})");
            Check.Dat(eerste?.EndsAt == new DateTime(2026, 12, 7, 15, 0, 0),
                $"het einde staat er meteen op, zonder de pagina van de veiling ({eerste?.EndsAt})");
            Check.Dat(eerste?.LotCountText == "133 kavels" && eerste.PlaceLine.StartsWith("Lokeren · Vavato"),
                $"de kaart toont '133 kavels' en het veilinghuis bij de plaats ({eerste?.LotCountText} | {eerste?.PlaceLine})");
            Check.Dat(eerste?.ExternalId == "veiling-11" && eerste.Url == $"http://127.0.0.1:{site.Poort}/veiling/11/magazijn",
                $"een eigen id en een volledig adres ({eerste?.ExternalId}, {eerste?.Url})");
            Check.Dat(lijst.Any(l => l.LotCountText == "1 kavel") && lijst.Any(l => l.LotCount is null && l.LotCountText == "veiling"),
                "'1 kavel' in het enkelvoud, en zonder aantal gewoon 'veiling'");

            // De kavels van één veiling: haar eigen pagina, met dezelfde kaartjes als de zoekpagina.
            site.Gevraagd.Clear();
            site.Koppen.Clear();
            var kavels = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { AuctionUrl = eerste!.Url });

            Check.Dat(kavels.Count == 17 && kavels.All(k => !k.IsAuctionGroup) && kavels[0].Title == "Kavel 11-1-0",
                $"de kavels van die veiling, als gewone kavels ({kavels.Count}, {kavels.FirstOrDefault()?.Title})");
            Check.Dat(site.Koppen.Count > 1 && site.Koppen[0].Contains("GET /veiling/11/magazijn ") &&
                      site.Koppen[1].Contains("GET /veiling/11/magazijn?page=2 "),
                "pagina 1 is het adres zelf, pagina 2 met ?page=2 erachter");

            // AlleVeilingen antwoordt op de pagina na de laatste met 404. Dat is het einde van de
            // lijst, geen "onbekend zoekwoord" - en dus geen fout.
            site.StatusVoor = adres => adres.Contains("page=2") ? 404 : null;
            var tot404 = await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { AuctionUrl = eerste.Url });
            Check.Dat(tot404.Count == 12, $"een 404 op pagina 2 sluit de lijst af, zonder fout ({tot404.Count})");

            site.StatusVoor = adres => adres.StartsWith("/veiling/11/") && !adres.Contains("page=") ? 404 : null;
            try
            {
                await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { AuctionUrl = eerste.Url });
                Check.Dat(false, "een 404 op pagina 1 blijft een fout");
            }
            catch (UnsupportedQueryException)
            {
                Check.Dat(true, "maar een 404 op pagina 1 blijft wat het was: de site kent het niet");
            }
            site.StatusVoor = null;

            // Een adres op een andere site wordt niet gevolgd, ook al staat het op de pagina.
            site.Koppen.Clear();
            try
            {
                await new GenericSource(def).BrowseAsync(10, request: new BrowseRequest { AuctionUrl = "https://elders.example/veiling/1" });
                Check.Dat(false, "een veiling op een andere site wordt geweigerd");
            }
            catch (InvalidOperationException ex)
            {
                Check.Dat(ex.Message.Contains("niet op deze site") && site.Koppen.Count == 0,
                    $"een veiling op een andere site wordt geweigerd, zonder één verzoek ({ex.Message})");
            }

            // De afgeleide sitebeschrijving is een kopie: het origineel blijft wat het was.
            var zoekUrl = def.SearchUrlTemplate;
            def.CustomFilters.Add(new CustomFilter { Key = "r", Fragment = "&r={value}" });
            _ = def.AuctionListSite();
            _ = def.AuctionLotsSite(eerste.Url);
            Check.Dat(def.SearchUrlTemplate == zoekUrl && def.CustomFilters.Count == 1 && def.AuctionListSite().CustomFilters.Count == 0,
                "de veilingen en een veiling zijn kopieën: de zoek-URL en de filters van de site blijven staan");

            var zonder = site.Site("Zonder");
            Check.Dat(!zonder.CanBrowseAuctions(), "een site zonder AuctionList heeft geen veilingen");
            try
            {
                await new GenericSource(zonder).BrowseAsync(10, request: new BrowseRequest { Auctions = true });
                Check.Dat(false, "zonder AuctionList geeft een fout");
            }
            catch (InvalidOperationException ex)
            {
                Check.Dat(ex.Message.Contains("AuctionList"), "zonder AuctionList zegt de fout welk veld er ontbreekt");
            }
        }

        Check.Groep("Bladeren: de filters van de site bij de veilingen");
        using (var site = new Proefsite())
        {
            site.Antwoord = VeilingenOfKavels;
            var def = VeilingSite(site);
            def.CustomFilters.Add(new CustomFilter { Key = "r", Label = "Provincie", Kind = CustomFilterKind.Choice, Fragment = "&r={value}" });
            def.AuctionList!.UrlTemplate = $"http://127.0.0.1:{site.Poort}/veilingen?page={{page}}{{filters}}";

            var filters = new SearchFilters();
            filters.Custom["r"] = "BEWV";

            // Zonder UseSiteFilters: de lijst kent de filters niet, ze gaan er niet in.
            await new GenericSource(def).BrowseAsync(500, filters, request: new BrowseRequest { Auctions = true });
            Check.Dat(site.Koppen.Count > 0 && site.Koppen.All(k => !k.Contains("r=BEWV")),
                "zonder UseSiteFilters gaat een provincie niet mee naar de lijst met veilingen");

            // Met: elk verzoek met de provincie, zoals AlleVeilingen met "fa" (5 december 2026).
            site.Koppen.Clear();
            def.AuctionList.UseSiteFilters = true;
            await new GenericSource(def).BrowseAsync(500, filters, request: new BrowseRequest { Auctions = true });
            Check.Dat(site.Koppen.Count > 0 && site.Koppen.All(k => k.Contains("/veilingen?page=") && k.Contains("&r=BEWV")),
                $"met UseSiteFilters gaat de provincie mee, op elke pagina ({site.Koppen.Count} verzoeken)");

            // De kavels van één veiling: daar gelden de filters van de site niet.
            site.Koppen.Clear();
            await new GenericSource(def).BrowseAsync(500, filters,
                request: new BrowseRequest { AuctionUrl = $"http://127.0.0.1:{site.Poort}/veiling/11/magazijn" });
            Check.Dat(site.Koppen.Count > 0 && site.Koppen.All(k => !k.Contains("r=BEWV")),
                "binnen één veiling gaat de provincie niet mee");
        }

        Check.Groep("Foto's: een veiling zonder foto krijgt die van een kavel");
        using (var site = new Proefsite())
        {
            site.Antwoord = VeilingenOfKavels;
            var def = VeilingSite(site);

            // Enkel de derde kavelfoto bestaat; de rest geeft een HTML-pagina, zoals een 404 van een CDN.
            site.Fotos["/f/k1-2.jpg"] = FotoChecks.Foto(60, 40);

            var veiling = (await new GenericSource(def).BrowseAsync(500, request: new BrowseRequest { Auctions = true })).First();
            var foto = await Vindioo.Services.DetailFetcher.VeilingFotoAsync(veiling, def);
            Check.Dat(foto == $"http://127.0.0.1:{site.Poort}/f/k1-2.jpg",
                $"de eerste kavelfoto die echt een foto is, niet de eerste in de lijst ({foto})");

            var kavel = new Listing { Source = def.Name, Title = "Een kavel", Url = veiling.Url };
            Check.Dat(await Vindioo.Services.DetailFetcher.VeilingFotoAsync(kavel, def) is null,
                "een gewone kavel krijgt geen andere foto: er is geen andere om te nemen");

            var elders = new Listing { Source = def.Name, Title = "Elders", IsAuctionGroup = true, Url = "https://elders.example/veiling/1" };
            Check.Dat(await Vindioo.Services.DetailFetcher.VeilingFotoAsync(elders, def) is null,
                "een veiling op een andere site wordt niet opgevraagd");

            veiling.VervangFoto(foto!);
            Check.Dat(veiling.Thumbnail == foto && veiling.LargeImage == foto,
                "VervangFoto zet ze vooraan, en de grote versie van de oude foto valt weg");
        }

        Check.Groep("Foto's: de fotolader");
        {
            var groot = Vindioo.Services.FotoLader.Pak(FotoChecks.Foto(1000, 800), 480);
            var klein = Vindioo.Services.FotoLader.Pak(FotoChecks.Foto(200, 150), 480);
            Check.Dat(groot?.PixelWidth == 480 && klein?.PixelWidth == 200,
                $"verkleind tot de gevraagde breedte, maar nooit vergroot ({groot?.PixelWidth}, {klein?.PixelWidth})");
            Check.Dat(Vindioo.Services.FotoLader.Pak(Encoding.UTF8.GetBytes("<html>404</html>"), 480) is null,
                "een HTML-pagina in plaats van een foto geeft geen foto, geen fout");

            // Een kaart die hergebruikt wordt, annuleert haar vorige foto. Dat is geen fout: tot
            // 28 december 2026 kwam ze als melding op het scherm.
            using var gestopt = new CancellationTokenSource();
            gestopt.Cancel();
            var uitkomst = "";
            try
            {
                var beeld = await Vindioo.Services.FotoLader.PakAsync(FotoChecks.Foto(60, 40), 480, gestopt.Token);
                uitkomst = beeld is null ? "geen foto" : "toch een foto";
            }
            catch (Exception ex)
            {
                uitkomst = ex.GetType().Name;
            }
            Check.Dat(uitkomst == "geen foto", $"een geannuleerde foto geeft niets terug, en geen fout ({uitkomst})");
            Check.Dat(await Vindioo.Services.FotoLader.PakAsync(FotoChecks.Foto(60, 40), 480, CancellationToken.None) is { PixelWidth: 60 },
                "en zonder annulering komt de foto gewoon");

            // Foto's met een kleurprofiel, veel meer dan er draden zijn. Tot 28 december 2026 wachtte elke
            // draad daarbij op een tweede uit dezelfde voorraad, en bleven alle kaarten leeg.
            var metProfiel = FotoChecks.Foto(60, 40, metProfiel: true);
            ThreadPool.GetMaxThreads(out var draden, out var io);
            ThreadPool.SetMaxThreads(Environment.ProcessorCount, io);
            try
            {
                var veel = Enumerable.Range(0, Environment.ProcessorCount * 8)
                    .Select(_ => Vindioo.Services.FotoLader.PakAsync(metProfiel, 480, CancellationToken.None)).ToArray();

                // Een gewone draad houdt de tijd bij: de voorraad zelf kan vastzitten.
                var klaar = false;
                var wachter = new Thread(() => klaar = Task.WaitAll(veel, 10_000));
                wachter.Start();
                wachter.Join();
                Check.Dat(klaar && veel.All(t => t.Result is { PixelWidth: 60 }),
                    $"{veel.Length} foto's met een kleurprofiel tegelijk lopen niet vast ({veel.Count(t => t.IsCompleted)} klaar)");
            }
            finally
            {
                ThreadPool.SetMaxThreads(draden, io);
            }

            using var site = new Proefsite();
            site.Fotos["/f/x.jpg"] = FotoChecks.Foto(60, 40);
            Check.Dat(await Vindioo.Services.FotoLader.LaadAsync($"http://127.0.0.1:{site.Poort}/f/x.jpg") is null && site.Koppen.Count == 0,
                "een foto op een adres van je eigen netwerk wordt niet opgevraagd");
            Check.Dat(await Vindioo.Services.FotoLader.LaadAsync("ftp://voorbeeld.be/x.jpg") is null &&
                      await Vindioo.Services.FotoLader.LaadAsync("geen adres") is null,
                "enkel http en https");

            // De client vraagt om br: zonder gaf de beeldserver van AlleVeilingen 404 op een deel
            // van zijn foto's (3 van 30 tegenover 10 van 30, 5 december 2026).
            using var client = Vindioo.Services.HttpFactory.MaakClient(TimeSpan.FromSeconds(10));
            using (await client.GetAsync($"http://127.0.0.1:{site.Poort}/f/x.jpg")) { }
            var kop = site.Koppen.LastOrDefault() ?? "";
            var codering = kop.Split("\r\n").FirstOrDefault(r => r.StartsWith("Accept-Encoding:", StringComparison.OrdinalIgnoreCase)) ?? "";
            Check.Dat(codering.Contains("br"), $"de client van de app vraagt om br, zoals een browser ({codering})");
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

    /// <summary>Een proefsite met een lijst met veilingen, zoals de startpagina van AlleVeilingen.</summary>
    private static SiteDefinition VeilingSite(Proefsite site)
    {
        var def = site.Site("Veilingen");
        def.ImageSelector = "img.i@src";
        def.AuctionList = new AuctionListOptions
        {
            UrlTemplate = $"http://127.0.0.1:{site.Poort}/veilingen?page={{page}}",
            ItemSelector = "article.veiling",
            TitleSelector = "h2 a",
            UrlSelector = "h2 a@href",
            LocationSelector = "p.plaats",
            SellerSelector = "div.huis",
            ImageSelector = "img.f@data-src",
            EndDateSelector = "div.einde::match(Einde op\\s+(.+))",
            LotCountSelector = "div.aantal",
            IdPattern = "/veiling/(\\d+)",
            LotsPageTemplate = "?page={page}"
        };
        return def;
    }

    /// <summary>
    /// Wat de proefsite antwoordt: de lijst met veilingen (drie op pagina 1, twee op pagina 2),
    /// of de kavels van veiling 11 (twaalf, vijf, en dan niets meer). De rest: de gewone pagina.
    /// </summary>
    private static string VeilingenOfKavels(string adres)
    {
        var pagina = System.Text.RegularExpressions.Regex.Match(adres, @"[?&]page=(\d+)") is { Success: true } m
            ? int.Parse(m.Groups[1].Value)
            : 1;
        var html = new StringBuilder("<html><body>");

        if (adres.StartsWith("/veilingen"))
        {
            // Twaalf op pagina 1 en zes op pagina 2: de motor stopt na een eerste pagina met
            // minder dan tien, en na een pagina met minder dan de helft van de eerste.
            var veilingen = pagina switch
            {
                1 => new[] { (11, "Magazijn 11", "133 kavels"), (12, "Steigers 12", "1 kavel"), (13, "Horloges 13", "45 kavels") }
                     .Concat(Enumerable.Range(20, 9).Select(i => (i, $"Veiling {i}", "20 kavels"))).ToArray(),
                2 => new[] { (14, "Keukens 14", "10 kavels"), (15, "Zonder aantal 15", "") }
                     .Concat(Enumerable.Range(30, 4).Select(i => (i, $"Veiling {i}", "8 kavels"))).ToArray(),
                _ => Array.Empty<(int, string, string)>()
            };

            foreach (var (id, titel, aantal) in veilingen)
                html.Append($"<article class='veiling'><img class='f' data-src='/f/{id}.webp'>" +
                            $"<h2><a href='/veiling/{id}/{(id == 11 ? "magazijn" : "x")}'>{titel}</a></h2>" +
                            "<p class='plaats'>Lokeren</p>" +
                            (aantal.Length > 0 ? $"<div class='aantal'>{aantal}</div>" : "") +
                            "<div class='einde'>Einde op 07/12/2026 15:00</div><div class='huis'>Vavato</div></article>");
        }
        else if (adres.StartsWith("/veiling/11/"))
        {
            var aantal = pagina switch { 1 => 12, 2 => 5, _ => 0 };
            for (var i = 0; i < aantal; i++)
                html.Append($"<div class='item'><img class='i' src='/f/k{pagina}-{i}.jpg'>" +
                            $"<a class='t' href='/kavel/11-{pagina}-{i}'>Kavel 11-{pagina}-{i}</a>" +
                            $"<span class='p'>€ {i + 1}</span></div>");
        }
        else
        {
            return null!;   // de gewone pagina van de proefsite
        }

        // Groot genoeg om geen controlepagina te lijken, zoals een echte pagina.
        return html.Append("<footer>").Append('x', 70_000).Append("</footer></body></html>").ToString();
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
