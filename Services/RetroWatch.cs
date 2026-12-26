using Vindioo.Models;
using Vindioo.Sources;

namespace Vindioo.Services;

/// <summary>Eén vraagprijs van een gewild stuk, met de sleutel van het zoekertje en wanneer het er stond.</summary>
public sealed record MarketPrice(string Key, decimal Price, DateTime SeenAt);

/// <summary>
/// Zoekt in de uitkomst van de retro-pc-jacht wat ver onder de marktprijs zit, en stuurt daar
/// een melding van. Draait na elke beurt, zie <see cref="SearchScheduler"/>.
///
/// <para><b>Het verkeer.</b> De prijs van een stuk wordt één keer per week opgezocht en
/// bewaard, hoogstens <see cref="LookupsPerTurn"/> stukken per beurt, en enkel voor een stuk
/// waarvan er nu een te koop staat. Meer zoekertjes geven dus niet meer verzoeken.</para>
///
/// <para>Er wordt naar <b>alles</b> gekeken wat er staat, niet enkel naar wat nieuw is: een
/// stuk waarvan de prijs deze beurt nog niet opgezocht kon worden, komt zo de volgende beurt
/// aan bod, en een vraagprijs die zakt valt ook op. Over elk zoekertje komt er één melding.</para>
/// </summary>
public static class RetroWatch
{
    /// <summary>"Ver onder": hoogstens de helft van wat het elders kost.</summary>
    public const decimal Share = 0.5m;

    /// <summary>
    /// Onder dit aantal andere vraagprijzen valt er niets te vergelijken, net als bij de
    /// prijsindicatie. Een AWE64 Gold had er op 26 december 2026 op vier sites precies drie.
    /// </summary>
    public const int MinimumPrices = PriceIndicator.MinimumVoorMarktwaarde;

    /// <summary>
    /// Zijn er te weinig prijzen voor een mediaan, dan telt een stuk pas als koopje onder dit deel
    /// van de LAAGSTE andere. Van de AWE64 stonden er op 26 december 2026 maar twee te koop
    /// (€ 90 en € 100), en dan zweeg Vindioo ook over een van € 10.
    /// </summary>
    public const decimal ShareOfLowest = 0.35m;

    /// <summary>Een topstuk waar niets mee te vergelijken valt: tot dit bedrag hoe dan ook de moeite.</summary>
    public const decimal TopMaximum = 50;

    /// <summary>Zoveel mag een set computers hoogstens kosten. Daar bestaat geen marktprijs voor.</summary>
    public const decimal SetMaximum = 50;

    public const int LookupsPerTurn = 4;

    /// <summary>Zoveel pagina's van een zoekertje met een vage titel per beurt; elke pagina maar één keer.</summary>
    public const int PagesPerTurn = 4;

    /// <summary>Zo staat in <c>readpages</c> dat de beschrijving de titel tegensprak.</summary>
    private const string Denied = "-";

    /// <summary>En zo dat ook de foto's bekeken zijn en niets opleverden.</summary>
    private const string PhotoRead = "foto";

    /// <summary>Boven dit bedrag is een kaart met een vage titel geen pagina waard.</summary>
    public const decimal VagueMaximum = 60;

    private static readonly TimeSpan Houdbaar = TimeSpan.FromDays(7);

    /// <summary>
    /// Zo lang telt een vraagprijs mee nadat het zoekertje voor het laatst gezien werd. Van een
    /// zeldzame kaart staan er zelden meer dan een paar tegelijk te koop; zo groeit de vergelijking.
    /// </summary>
    private static readonly TimeSpan Onthouden = TimeSpan.FromDays(90);

    /// <summary>
    /// Kijkt de uitkomst na en meldt wat opvalt. Geeft terug of de melding vertrok (ook true als
    /// er niets te melden was). Wat niet vertrok, komt de volgende beurt opnieuw.
    /// </summary>
    public static async Task<bool> CheckAsync(SavedSearch search, SearchOutcome outcome, HistoryStore history,
        IReadOnlyList<SiteDefinition> sites, bool notify, CancellationToken ct = default)
    {
        var bekend = history.GetBargains();
        SiteDefinition? Site(Listing l) => sites.FirstOrDefault(s => s.Name == l.Source);

        var gevonden = new List<Listing>();
        var stukken = new List<(Listing Listing, RetroProduct Product)>();
        var nieuw = outcome.ToReport.Select(l => l.Key).ToHashSet();

        var gelezen = history.GetReadPages();
        var (paginas, sets) = (0, 0);

        // Wat via "awe64" kwam eerst, en dan het goedkoopste: er zijn maar enkele pagina's per beurt.
        foreach (var listing in outcome.All.OrderBy(l => l.HuntTerm != RetroPc.EveryTurn[0])
                                           .ThenBy(l => l.Price ?? decimal.MaxValue).ToList())
        {
            if (bekend.TryGetValue(listing.Key, out var eerder))
            {
                // Een strengere regel haalt ook weg wat er vroeger doorglipte.
                var blijft = RetroValue.Recognise(listing.Title) is not null || RetroValue.IsComputerSet(listing.Title) ||
                             RetroGames.Recognise(listing.Title, listing.Description) is not null ||
                             eerder.Contains(": winkel ±") || RetroValue.Products.Any(p => p.Name == gelezen.GetValueOrDefault(listing.Key));

                listing.BargainText = blijft ? eerder : "";
                if (!blijft) history.RemoveBargain(listing.Key);
                continue;
            }

            if (RetroValue.Recognise(listing.Title) is { } product)
            {
                stukken.Add((listing, product));
            }
            // Een vorige beurt al van de foto of uit de beschrijving gelezen.
            else if (RetroValue.Products.FirstOrDefault(p => p.Name == gelezen.GetValueOrDefault(listing.Key)) is { } bewaardStuk)
            {
                stukken.Add((listing, bewaardStuk));
            }
            else if (RetroPc.EveryTurn.Contains(listing.HuntTerm) && RetroValue.IsVague(listing.Title) &&
                     RetroValue.HasPrice(listing, Site(listing)) && listing.Price <= VagueMaximum)
            {
                if (!gelezen.TryGetValue(listing.Key, out var naam))
                {
                    var tekst = listing.Description;
                    if (RetroValue.RecogniseDescription(tekst) is null)
                    {
                        if (paginas >= PagesPerTurn) continue;
                        paginas++;

                        // Lukt het niet (brug dicht, site weigert), dan volgende beurt opnieuw.
                        var pagina = await DetailFetcher.DetailsAsync(listing, sites, ct);
                        if (pagina.Fout is not null) continue;
                        tekst = pagina.Beschrijving;
                    }

                    naam = RetroValue.RecogniseDescription(tekst)?.Name ?? "";
                    history.AddReadPage(listing.Key, naam);
                    if (naam != "") Log.Write($"retro-koopjes: '{listing.Title.Trim()}' is volgens de beschrijving een {naam}");
                }

                if (RetroValue.Products.FirstOrDefault(p => p.Name == naam) is { } stuk) stukken.Add((listing, stuk));
            }
            // Een big box-spel: tegen de winkelprijs uit de lijst, dus zonder iets op te zoeken.
            else if (RetroGames.Recognise(listing.Title, listing.Description) is { } spel)
            {
                var metPrijs = RetroValue.HasPrice(listing, Site(listing));

                if (metPrijs ? listing.Price > spel.ShopPrice * Share
                             : !nieuw.Contains(listing.Key) || RetroValue.IsAuction(listing, Site(listing))) continue;

                listing.BargainText = $"{spel.Name}{(metPrijs ? "" : ", zonder prijs")}: winkel ± {PriceRange.Euro(spel.ShopPrice)}";
                gevonden.Add(listing);
            }
            else if (RetroValue.IsComputerSet(listing.Title) && RetroValue.HasPrice(listing, Site(listing)) &&
                     listing.Price <= SetMaximum && gelezen.GetValueOrDefault(listing.Key) != Denied)
            {
                // De titel zegt niet of het lot werkt en hoe oud het is; de pagina vaak wel. Wat
                // deze beurt niet meer gelezen raakt, komt de volgende aan de beurt.
                if (sets >= PagesPerTurn) continue;
                sets++;

                var pagina = await DetailFetcher.DetailsAsync(listing, sites, ct);
                if (RetroValue.DeniesSet(listing.Title, pagina.Beschrijving is { Length: > 0 } tekst ? tekst : listing.Description))
                {
                    Log.Write($"retro-koopjes: '{listing.Title.Trim()}' toch niet - de beschrijving zegt stuk of modern");
                    history.AddReadPage(listing.Key, Denied);
                    continue;
                }

                listing.BargainText = $"set computers voor {PriceRange.Euro(listing.Price!.Value)}";
                gevonden.Add(listing);
            }
        }

        // Zegt ook de beschrijving niet welke kaart het is, dan staat het misschien op de foto. Als
        // laatste, want dit duurt het langst. Niet terwijl er een spel op volledig scherm draait.
        var vanFoto = new HashSet<string>();
        if (!RetroPhoto.ScreenIsBusy())
        {
            var kijken = outcome.All
                .Where(l => !bekend.ContainsKey(l.Key) && !l.IsBargain && RetroValue.WorthPhoto(l.Title) &&
                            gelezen.GetValueOrDefault(l.Key, "") == "" && RetroValue.RecogniseDescription(l.Description) is null &&
                            stukken.All(s => s.Listing.Key != l.Key) &&
                            (RetroValue.HasPrice(l, Site(l)) ? l.Price <= VagueMaximum
                                                             : nieuw.Contains(l.Key) && !RetroValue.IsAuction(l, Site(l))))
                .OrderBy(l => l.Price ?? decimal.MaxValue).Take(RetroPhoto.ListingsPerTurn).ToList();

            foreach (var listing in kijken)
            {
                // Ollama staat uit: dan de rest ook niet proberen.
                if (await RetroPhoto.ReadAsync(listing, sites, ct) is not { } namen) break;

                var stuk = RetroValue.RecognisePhoto(namen);
                history.AddReadPage(listing.Key, stuk?.Name ?? PhotoRead);
                if (stuk is null) continue;

                Log.Write($"retro-koopjes: '{listing.Title.Trim()}' is volgens de foto een {stuk.Name}");
                stukken.Add((listing, stuk));
                vanFoto.Add(listing.Key);
            }
        }

        // In de volgorde van de lijst: het waardevolste eerst, voor als de limiet bereikt wordt.
        var opgezocht = 0;
        foreach (var product in RetroValue.Products)
        {
            var kandidaten = stukken.Where(s => s.Product == product).Select(s => s.Listing).ToList();
            if (kandidaten.Count == 0) continue;

            var bewaard = history.GetMarketPrices(product.Name);

            // Wat deze beurt zelf al binnenbracht, telt gratis mee: ook van de sites via de
            // browser, waar we niet extra voor zoeken.
            var hier = outcome.All
                .Where(l => RetroValue.HasPrice(l, Site(l)) && RetroValue.IsComparable(product, l.Title))
                .Select(l => new MarketPrice(l.Key, l.Price!.Value, DateTime.Now)).ToList();

            if ((bewaard is null || DateTime.Now - bewaard.Value.CheckedAt > Houdbaar) && opgezocht < LookupsPerTurn)
            {
                opgezocht++;
                if (await LookupAsync(product, search, sites, ct) is { } vers)
                {
                    // En wat we vroeger zagen.
                    vers = vers.Concat(hier)
                        .Concat((bewaard?.Prices ?? new()).Where(p => DateTime.Now - p.SeenAt < Onthouden))
                        .DistinctBy(p => p.Key).ToList();

                    history.SaveMarketPrices(product.Name, vers);
                    bewaard = (DateTime.Now, vers);
                }
            }

            var prijzen = hier.Concat(bewaard?.Prices ?? new()).DistinctBy(p => p.Key).ToList();

            foreach (var listing in kandidaten)
            {
                var markt = Median(prijzen, listing.Key);

                if (RetroValue.HasPrice(listing, Site(listing)))
                {
                    if (Reason(product, listing.Price!.Value, prijzen, listing.Key) is not { } reden) continue;
                    listing.BargainText = $"{product.Name}: {reden}";
                }
                // Een topstuk zonder prijs: enkel als het er net bijkwam, anders krijg je de
                // hele voorraad "bieden" in één keer.
                else if (product.Top && nieuw.Contains(listing.Key) && !RetroValue.IsAuction(listing, Site(listing)))
                {
                    listing.BargainText = $"{product.Name}, zonder prijs" +
                                          (markt is { } m ? $": elders ± {PriceRange.Euro(m.Median)}" : "");
                }
                else continue;

                // Eerst de beschrijving, dan pas roepen dat het een koopje is. Dat is één pagina per
                // koopje. Lukt het lezen niet, dan telt de titel: liever een valse dan een gemiste.
                if (gelezen.GetValueOrDefault(listing.Key) == Denied) { listing.BargainText = ""; continue; }

                var details = await DetailFetcher.DetailsAsync(listing, sites, ct);
                if (RetroValue.Denies(product, details.Beschrijving is { Length: > 0 } b ? b : listing.Description))
                {
                    Log.Write($"retro-koopjes: '{listing.Title.Trim()}' toch niet - de beschrijving zegt iets anders");
                    history.AddReadPage(listing.Key, Denied);
                    listing.BargainText = "";
                    continue;
                }

                if (vanFoto.Contains(listing.Key)) listing.BargainText += " (gelezen op de foto)";
                gevonden.Add(listing);
            }
        }

        if (gevonden.Count == 0) return true;
        Log.Write($"retro-koopjes: {string.Join("; ", gevonden.Select(l => $"'{l.Title.Trim()}' €{l.Price:0.##} ({l.BargainText})"))}");

        if (notify && !await Notifier.NotifyBargainsAsync(gevonden)) return false;

        foreach (var listing in gevonden) history.AddBargain(listing.Key, listing.BargainText);
        return true;
    }

    /// <summary>
    /// Waarom deze prijs een koopje is, of null. Met genoeg andere prijzen telt de mediaan, met
    /// één of twee de laagste daarvan, en zonder enkele prijs enkel een topstuk.
    /// </summary>
    public static string? Reason(RetroProduct product, decimal price, IReadOnlyList<MarketPrice>? prijzen, string eigen)
    {
        if (Median(prijzen, eigen) is { } m)
            return price <= m.Median * Share ? $"elders ± {PriceRange.Euro(m.Median)}" : null;

        var andere = (prijzen ?? Array.Empty<MarketPrice>()).Where(p => p.Key != eigen).Select(p => p.Price).ToList();
        if (andere.Count > 0)
            return price <= andere.Min() * ShareOfLowest ? $"elders vanaf {PriceRange.Euro(andere.Min())}" : null;

        return product.Top && price <= TopMaximum ? "niets om mee te vergelijken" : null;
    }

    /// <summary>De mediaan van de andere zoekertjes, zonder uitschieters. Null bij te weinig prijzen.</summary>
    public static PriceRange? Median(IReadOnlyList<MarketPrice>? prijzen, string eigen)
    {
        var groep = (prijzen ?? Array.Empty<MarketPrice>()).Where(p => p.Key != eigen)
            .Select(p => new PriceComparable { Listing = new Listing { Price = p.Price } }).ToList();

        return PriceIndicator.Reeks(groep) is { } reeks && reeks.Count >= MinimumPrices ? reeks : null;
    }

    /// <summary>
    /// Zoekt de vraagprijzen van één stuk, op de sites van de jacht die rechtstreeks antwoorden.
    /// Zonder rubriek, want de rubrieken verschillen. Null als geen enkele site antwoordde.
    ///
    /// <para>Niet enkel de sites voor de prijsindicatie: 2dehands en Marktplaats hadden samen
    /// voor de meeste stukken nul tot drie prijzen (gemeten op 26 december 2026).</para>
    /// </summary>
    private static async Task<List<MarketPrice>?> LookupAsync(RetroProduct product, SavedSearch search,
        IReadOnlyList<SiteDefinition> sites, CancellationToken ct)
    {
        var actief = search.ActiveSites.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var bronnen = sites.Where(s => actief.Contains(s.Name) && !RetroPc.Rotates(s) && !s.IsAuction).ToList();
        var prijzen = new Dictionary<string, MarketPrice>();
        var gelukt = 0;

        // Hetzelfde slot als een gewone zoekopdracht, zodat een site nooit twee keer tegelijk bevraagd wordt.
        await SearchRunner.Gate.WaitAsync(ct);
        try
        {
            foreach (var def in bronnen)
            {
                try
                {
                    var binnen = await SourceFactory.Create(def).SearchAsync(product.SearchTerm, RetroPc.PerTerm,
                                                                             new SearchFilters(), null, ct);
                    gelukt++;

                    // Dezelfde titel en prijs is één verkoper die op twee sites staat.
                    foreach (var l in binnen) l.Title = RetroPc.FullTitle(l.Title, l.Url);
                    foreach (var l in binnen.Where(l => RetroValue.HasPrice(l, def) && RetroValue.IsComparable(product, l.Title)))
                        prijzen.TryAdd($"{PriceIndicator.Normaal(l.Title)}|{l.Price}", new(l.Key, l.Price!.Value, DateTime.Now));
                }
                catch (UnsupportedQueryException) { gelukt++; }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Log.Write($"marktprijs: {def.Name} mislukte voor '{product.SearchTerm}' - {ex.Message}");
                }
            }
        }
        finally
        {
            SearchRunner.Gate.Release();
        }

        if (gelukt == 0) return null;

        var lijst = prijzen.Values.ToList();
        Log.Write($"marktprijs {product.Name}: {lijst.Count} vraagprijzen" +
                  (Median(lijst, "") is { } r ? $", mediaan €{r.Median:0.##}" : ", te weinig om te vergelijken"));
        return lijst;
    }
}
