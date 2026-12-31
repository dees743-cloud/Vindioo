using Vindioo.Models;
using Vindioo.Sources;

namespace Vindioo.Services;

/// <summary>
/// Eén prijs van een gewild stuk, met de sleutel van het zoekertje en wanneer het er stond. De titel staat er
/// enkel bij muziek en film bij: daar geeft één pagina de verkopen van veel albums tegelijk.
/// </summary>
public sealed record MarketPrice(string Key, decimal Price, DateTime SeenAt, string Title = "");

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

    /// <summary>
    /// Zoveel stukken per beurt opzoeken bij wat al verkocht is, en elk om de twee weken. Weinig, want
    /// eBay gaf op 27 december 2026 na vijftien zulke pagina's een foutpagina, en een kwartier later nog altijd.
    /// </summary>
    public const int SoldLookupsPerTurn = 1;

    private static readonly TimeSpan SoldHoudbaar = TimeSpan.FromDays(14);

    /// <summary>Wat je bij de invoer van buiten de EU bijbetaalt: de btw, op prijs en verzending samen.</summary>
    public const decimal ImportShare = 0.21m;

    private static readonly System.Text.RegularExpressions.Regex OutsideEu = new(
        @"\b(verenigde staten|united states|usa|[eé]tats-unis|verenigd koninkrijk|united kingdom|zwitserland|schweiz|suisse|noorwegen|canada|china|hong ?kong|taiwan|japan|zuid-korea|australi[eë]|isra[eë]l|oekra[iï]ne|turkije|servi[eë]|brazili[eë]|argentini[eë]|india)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Wat dit zoekertje je kost tot bij je thuis: de prijs, de verzending als de site die toont, en
    /// de btw als het van buiten de EU komt. Een AWE64 van € 14,43 uit Engeland kwam zo op € 40.
    /// </summary>
    public static decimal Cost(Listing listing)
    {
        var som = (listing.Price ?? 0) + (listing.ShippingCost ?? 0);
        return Math.Round(OutsideEu.IsMatch(listing.Location) ? som * (1 + ImportShare) : som, 2);
    }

    /// <summary>
    /// Wat een stuk opbrengt, uit wat er verkocht is. Bij minder dan tien verkopen het laagste kwart in plaats van de
    /// mediaan: van de Audigy 2 ZS stonden er zes, van € 32 tot € 179, en met de mediaan heetten er
    /// ineens zes van € 20 tot € 30 een koopje.
    /// </summary>
    public static decimal? SoldValue(IReadOnlyList<MarketPrice>? prijzen) =>
        Median(prijzen, "") is { } r ? (r.Count >= 10 ? r.Median : r.Low) : null;

    /// <summary>Zoveel moet er minstens tussen kost en opbrengst zitten, anders is doorverkopen de moeite niet.</summary>
    public const decimal MinimumGain = 30;

    /// <summary>
    /// Een gemeld stuk houdt zijn label tot er minder dan dit overblijft. Iets lager dan <see cref="MinimumGain"/>, anders komt en gaat het
    /// label van beurt tot beurt.
    /// </summary>
    private const decimal KeepGain = MinimumGain - 5;

    /// <summary>
    /// Onder dit deel van de mediaan is een prijs niet te geloven. Eén Voodoo 4 van € 5,59 tussen € 251, € 279 en € 700 maakte dat Vindioo met
    /// € 5,59 rekende, en dan is geen enkele nog een koopje (28 december 2026).
    /// </summary>
    public const decimal ShareOfMedian = 0.2m;

    /// <summary>Onder deze naam staan de verkoopprijzen van een stuk, naast de vraagprijzen, in dezelfde tabel.</summary>
    public static string SoldKey(RetroProduct product) => product.Name + " (verkocht)";

    /// <summary>Zoveel pagina's van een zoekertje met een vage titel per beurt; elke pagina maar één keer.</summary>
    public const int PagesPerTurn = 4;

    /// <summary>Zo staat in <c>readpages</c> dat de beschrijving de titel tegensprak.</summary>
    private const string Denied = "-";

    /// <summary>En zo dat ook de foto's bekeken zijn en niets opleverden.</summary>
    private const string PhotoRead = "foto";

    /// <summary>Boven dit bedrag is een kaart met een vage titel geen pagina waard.</summary>
    public const decimal VagueMaximum = 60;

    /// <summary>
    /// Boven dit bedrag is een lot zonder uitleg geen gok meer waard. Gemeten op 27 december 2026: van
    /// 83 loten op zes sites stonden er 73 eronder of zonder prijs.
    /// </summary>
    public const decimal LotMaximum = 75;

    /// <summary>Zoveel loten krijgen er per beurt hun label: elk kost één pagina, en meer meldingen lees je niet.</summary>
    public const int LotsPerTurn = 4;

    private static readonly TimeSpan Houdbaar = TimeSpan.FromDays(7);

    /// <summary>
    /// Zo lang telt een vraagprijs mee nadat het zoekertje voor het laatst gezien werd. Van een
    /// zeldzame kaart staan er zelden meer dan een paar tegelijk te koop; zo groeit de vergelijking.
    /// </summary>
    private static readonly TimeSpan Onthouden = TimeSpan.FromDays(90);

    /// <summary>
    /// Zo oud mag een zoekertje zijn voor het nog als koopje telt. Negen maanden, de keuze van de
    /// eigenaar (31 december 2026).
    ///
    /// <para>Waarom: tweedehandssites halen oude zoekertjes niet offline. Staat er iets al jaren,
    /// dan is het vrijwel altijd allang verkocht en bleef enkel de advertentie staan - mét de oude
    /// prijs, die er in de cijfers uitziet als een koopje. Nagemeten op leboncoin: een Diamond
    /// 3Dfx voor € 25 (van 15 mei 2023) en een Voodoo 2 voor € 100 (van 28 november 2020).</para>
    ///
    /// <para>Leboncoin en andere sites tonen de datum niet in de zoekresultaten, enkel op de pagina
    /// van het zoekertje zelf. Daarom wordt er twee keer gekeken: meteen, en nog eens zodra die
    /// pagina toch al gelezen is, vlak voor het melden. Zie <see cref="TeOud"/>.</para>
    ///
    /// <para>Geldt NIET voor een veiling: een lot heeft een sluitingsdatum, daar zegt ouderdom
    /// niets. En niet als de datum onbekend is - dan verandert er niets aan het oude gedrag.</para>
    ///
    /// <para>NOG TE DOEN: de eigenaar wil er ook "verkoper meer dan 30 dagen inactief" bij, zodat
    /// een oud zoekertje van een actieve verkoper wel blijft. Die laatste activiteit wordt vandaag
    /// nergens uitgelezen; daar is een nieuw veld in <see cref="SiteDefinition"/> en in
    /// <see cref="Listing"/> voor nodig. Tot dan beslist de ouderdom alleen.</para>
    /// </summary>
    public static readonly TimeSpan Verjaart = TimeSpan.FromDays(274);

    /// <summary>Staat dit zoekertje er te lang om nog te geloven? Zie <see cref="Verjaart"/>.</summary>
    internal static bool Verouderd(Listing listing, SiteDefinition? def, DateTime nu) =>
        listing.Date is { } gezet && !PriceIndicator.IsVeiling(listing, def) && nu - gezet > Verjaart;

    /// <summary>
    /// Zegt de net gelezen pagina dat het zoekertje te oud is? Dan ook onthouden, zodat dezelfde
    /// pagina niet elke beurt opnieuw opgehaald wordt.
    /// </summary>
    private static bool TeOud(Listing listing, SiteDefinition? def, DetailFetcher.ListingDetails pagina, HistoryStore history)
    {
        listing.Date ??= ZoekertjeOuderdom.Datum(pagina.Sinds, DateTime.Now);
        if (!Verouderd(listing, def, DateTime.Now)) return false;

        Log.Write($"retro-koopjes: '{listing.Title.Trim()}' overgeslagen - zoekertje staat er sinds {listing.Date:d}");
        history.AddReadPage(listing.Key, Denied);
        listing.BargainText = "";
        return true;
    }

    /// <summary>
    /// Kijkt de uitkomst na en meldt wat opvalt. Geeft terug of de melding vertrok (ook true als
    /// er niets te melden was). Wat niet vertrok, komt de volgende beurt opnieuw.
    /// </summary>
    public static async Task<bool> CheckAsync(SavedSearch search, SearchOutcome outcome, HistoryStore history,
        IReadOnlyList<SiteDefinition> sites, bool notify, CancellationToken ct = default)
    {
        var bekend = history.GetBargains();
        SiteDefinition? Site(Listing l) => sites.FirstOrDefault(s => s.Name == l.Source);

        // Wat deze beurt zelf al binnenbracht, telt gratis mee: ook van de sites via de browser, waar we niet extra voor zoeken.
        var hierPerStuk = new Dictionary<string, List<MarketPrice>>();
        List<MarketPrice> Hier(RetroProduct p) =>
            hierPerStuk.TryGetValue(p.Name, out var al) ? al : hierPerStuk[p.Name] = outcome.All
                .Where(l => RetroValue.HasPrice(l, Site(l)) && RetroValue.IsComparable(p, l.Title))
                .Select(l => new MarketPrice(l.Key, l.Price!.Value, DateTime.Now, l.Title)).ToList();

        var gevonden = new List<Listing>();
        var stukken = new List<(Listing Listing, RetroProduct Product)>();
        var nieuw = outcome.ToReport.Select(l => l.Key).ToHashSet();

        var gelezen = history.GetReadPages();
        var afgekeurd = history.GetRejectedBargains();
        var (paginas, sets) = (0, 0);

        // Welk stuk het vorige keer volgens de beschrijving of de foto was, als de titel dat niet tegenspreekt.
        RetroProduct? Gelezen(Listing l) =>
            gelezen.GetValueOrDefault(l.Key) is { Length: > 0 } naam && RetroValue.Products.FirstOrDefault(p => p.Name == naam) is { } p &&
            RetroValue.Fits(p, l.Title) ? p : null;

        // Wat via "awe64" kwam eerst, en dan het goedkoopste: er zijn maar enkele pagina's per beurt.
        foreach (var listing in outcome.All.OrderBy(l => l.HuntTerm != RetroPc.EveryTurn[0])
                                           .ThenBy(l => l.Price ?? decimal.MaxValue).ToList())
        {
            // Wie al een koper heeft, is geen koopje meer. Komt het weer vrij, dan telt het opnieuw. En ook
            // niet wat jij afkeurde, of een regel die daaruit kwam: zie BargainLessons.
            if (listing.IsReserved || afgekeurd.Contains(listing.Key))
            {
                listing.BargainText = "";
                if (bekend.ContainsKey(listing.Key)) history.RemoveBargain(listing.Key);
                continue;
            }

            // Een zoekertje dat er al maanden staat, is zelden nog te koop: de verkoper is vertrokken
            // en de advertentie bleef staan, met haar oude prijs. Zie Verjaart.
            if (Verouderd(listing, Site(listing), DateTime.Now))
            {
                if (!listing.IsBargain && !bekend.ContainsKey(listing.Key))
                    Log.Write($"retro-koopjes: '{listing.Title.Trim()}' overgeslagen - zoekertje staat er sinds {listing.Date:d}");
                listing.BargainText = "";
                if (bekend.ContainsKey(listing.Key)) history.RemoveBargain(listing.Key);
                continue;
            }

            if (bekend.TryGetValue(listing.Key, out var eerder))
            {
                // Een strengere regel haalt ook weg wat er vroeger doorglipte.
                var blijft = RetroValue.Recognise(listing.Title) is not null || RetroValue.IsComputerSet(listing.Title) ||
                             RetroGames.Recognise(listing.Title, listing.Description) is not null ||
                             eerder.Contains(": winkel ±") ||
                             (eerder.StartsWith(Listing.LotLabel) && RetroValue.IsVagueLot(listing.Title, listing.Description, oud: true)) || Gelezen(listing) is not null;

                // En wat met de verzending erbij, of tegen een echte verkoopprijs, geen koopje blijkt. Met
                // een marge, zodat een label niet van de ene beurt op de andere komt en gaat.
                // Met dezelfde prijzen als bij het melden: vroeger telde hier enkel wat bewaard was, en dan ging het label
                // eraf en kwam hetzelfde zoekertje een beurt later opnieuw als koopje binnen.
                if (blijft && !eerder.StartsWith(Listing.LotLabel) && (RetroValue.Recognise(listing.Title) ?? Gelezen(listing)) is { } stuk &&
                    RetroValue.HasPrice(listing, Site(listing)) && Reference(stuk, history, Hier(stuk), listing.Key) is { } waarde &&
                    (Cost(listing) > waarde * Share * 1.5m || waarde - Cost(listing) < KeepGain)) blijft = false;

                listing.BargainText = blijft ? eerder : "";
                if (!blijft) history.RemoveBargain(listing.Key);
                continue;
            }

            if (RetroValue.Recognise(listing.Title) is { } product)
            {
                stukken.Add((listing, product));
            }
            // Een vorige beurt al van de foto of uit de beschrijving gelezen.
            else if (Gelezen(listing) is { } bewaardStuk)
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

                    naam = RetroValue.RecogniseDescription(tekst) is { } volgens && RetroValue.Fits(volgens, listing.Title) ? volgens.Name : "";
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
                if (pagina.Bezet || TeOud(listing, Site(listing), pagina, history)) continue;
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
                .Where(l => !bekend.ContainsKey(l.Key) && !l.IsBargain && !l.IsReserved && !afgekeurd.Contains(l.Key) && RetroValue.WorthPhoto(l.Title) &&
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
        var verkochtOpgezocht = 0;
        foreach (var product in RetroValue.Products)
        {
            var kandidaten = stukken.Where(s => s.Product == product).Select(s => s.Listing).ToList();
            if (kandidaten.Count == 0) continue;

            var bewaard = Saved(history, product, product.Name);
            var hier = Hier(product);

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

            var prijzen = Together(hier, bewaard?.Prices);

            // Wat het stuk echt opbracht zegt meer dan wat iemand ervoor vraagt.
            var verkocht = Saved(history, product, SoldKey(product));
            if ((verkocht is null || DateTime.Now - verkocht.Value.CheckedAt > SoldHoudbaar) && verkochtOpgezocht < SoldLookupsPerTurn &&
                kandidaten.Any(l => RetroValue.HasPrice(l, Site(l))))
            {
                verkochtOpgezocht++;
                if (await LookupSoldAsync(product, search, outcome, sites, ct) is { } vers)
                {
                    vers = vers.Concat((verkocht?.Prices ?? new()).Where(p => DateTime.Now - p.SeenAt < Onthouden)).DistinctBy(p => p.Key).ToList();
                    history.SaveMarketPrices(SoldKey(product), vers);
                }
                // Weigert de site, dan deze beurt niet nog eens proberen.
                else verkochtOpgezocht = SoldLookupsPerTurn;
            }

            var opbrengst = Proceeds(product, history);

            foreach (var listing in kandidaten)
            {
                var markt = Median(prijzen, listing.Key);

                if (RetroValue.HasPrice(listing, Site(listing)))
                {
                    var kost = Cost(listing);
                    var reden = opbrengst is { } o
                        ? kost <= o * Share && o - kost >= MinimumGain ? $"verkocht voor ± {PriceRange.Euro(o)}" : null
                        : Reason(product, kost, prijzen, listing.Key);
                    if (reden is null) continue;

                    listing.BargainText = $"{product.Name}: {reden}" +
                                          (kost > listing.Price ? $", met verzending ± {PriceRange.Euro(kost)}" : "") +
                                          // "Tot": wat verkopen zelf kost, verschilt per site en zit er niet in.
                                          // Verzendt de site niet hierheen, dan weten we die kost niet: zeg het erbij.
                                          (opbrengst is { } w ? $", winst {(listing.ShippingCost is null ? "vóór verzending " : "")}tot {PriceRange.Euro(w - kost)}" : "");
                }
                // Een topstuk zonder prijs: enkel als het er net bijkwam, anders krijg je de
                // hele voorraad "bieden" in één keer.
                else if (product.Top && nieuw.Contains(listing.Key) && !RetroValue.IsAuction(listing, Site(listing)))
                {
                    listing.BargainText = $"{product.Name}, zonder prijs" +
                                          (opbrengst is { } o ? $": verkocht voor ± {PriceRange.Euro(o)}" :
                                           markt is { } m ? $": elders ± {PriceRange.Euro(m.Median)}" : "");
                }
                else continue;

                // Eerst de beschrijving, dan pas roepen dat het een koopje is. Dat is één pagina per
                // koopje. Lukt het lezen niet, dan telt de titel: liever een valse dan een gemiste.
                if (gelezen.GetValueOrDefault(listing.Key) == Denied) { listing.BargainText = ""; continue; }

                var details = await DetailFetcher.DetailsAsync(listing, sites, ct);

                // Niet onthouden als "geen koopje": een reservering kan nog afspringen.
                if (details.Bezet)
                {
                    Log.Write($"retro-koopjes: '{listing.Title.Trim()}' is al gereserveerd of verkocht");
                    listing.BargainText = "";
                    continue;
                }

                if (TeOud(listing, Site(listing), details, history)) continue;

                if (RetroValue.Denies(product, details.Beschrijving is { Length: > 0 } b ? b : listing.Description))
                {
                    Log.Write($"retro-koopjes: '{listing.Title.Trim()}' toch niet - de beschrijving zegt iets anders");
                    history.AddReadPage(listing.Key, Denied);
                    listing.BargainText = "";
                    continue;
                }

                if (RetroValue.IsUntested(listing.Title + " " + listing.Description + " " + details.Beschrijving)) listing.BargainText += ", ongetest";
                if (Site(listing)?.ShippingNote is { Length: > 0 } opmerking) listing.BargainText += $", {opmerking}";
                if (vanFoto.Contains(listing.Key)) listing.BargainText += " (gelezen op de foto)";
                gevonden.Add(listing);
            }
        }

        // Wat overblijft aan loten waarvan niemand zegt wat erin zit. Geen koopje, want er is niets om mee
        // te vergelijken: het label zegt enkel dat je zelf de foto's moet bekijken. Een lot zonder prijs
        // ("€ 0", "bieden", "VB") telt mee, dat zijn net de verkopers die er geen idee van hebben.
        var loten = outcome.All
            .Where(l => l.BargainText == "" && !l.IsReserved && !afgekeurd.Contains(l.Key) && !bekend.ContainsKey(l.Key) && gelezen.GetValueOrDefault(l.Key) != Denied &&
                        !RetroValue.IsAuction(l, Site(l)) && (l.Price ?? 0) <= LotMaximum && RetroValue.IsVagueLot(l.Title, l.Description))
            .OrderByDescending(l => nieuw.Contains(l.Key)).ThenBy(l => l.Price ?? 0).Take(LotsPerTurn).ToList();

        foreach (var listing in loten)
        {
            var pagina = await DetailFetcher.DetailsAsync(listing, sites, ct);
            // Lukt het lezen niet, dan telt de titel: liever een lot te veel dan een gemist.
            if (pagina.Bezet || TeOud(listing, Site(listing), pagina, history)) continue;

            var tekst = pagina.Beschrijving is { Length: > 0 } b ? b : listing.Description;
            if (!RetroValue.IsVagueLot(listing.Title, tekst, oud: true))
            {
                history.AddReadPage(listing.Key, Denied);
                continue;
            }

            // Leest het model een gewilde naam op de foto's, dan is dat een aanwijzing om eerst te kijken.
            var gezien = stukken.Where(s => s.Listing.Key == listing.Key).Select(s => s.Product.Name).FirstOrDefault();
            if (gezien is null && !gelezen.ContainsKey(listing.Key) && !vanFoto.Contains(listing.Key) && !RetroPhoto.ScreenIsBusy() &&
                await RetroPhoto.ReadAsync(listing, sites, ct) is { } namen)
            {
                gezien = RetroValue.RecognisePhoto(namen)?.Name;
                history.AddReadPage(listing.Key, gezien ?? PhotoRead);
            }

            listing.BargainText = Listing.LotLabel + (gezien is null ? "" : $", misschien met een {gezien}") +
                                  (RetroValue.IsUntested(listing.Title + " " + tekst) ? ", ongetest" : "") +
                                  (Site(listing)?.ShippingNote is { Length: > 0 } opmerking ? $", {opmerking}" : "");
            gevonden.Add(listing);
        }

        gevonden = BargainLessons.Fresh(BargainLessons.Filter(gevonden, HuntKind.Retro, history, sites), history);
        if (gevonden.Count == 0) return true;
        Log.Write($"retro-koopjes: {string.Join("; ", gevonden.Select(l => $"'{l.Title.Trim()}' €{l.Price:0.##} ({l.BargainText})"))}");

        if (notify && !await Notifier.NotifyBargainsAsync(gevonden, history: history)) return false;

        BargainLessons.Remember(gevonden, HuntKind.Retro, history);
        return true;
    }

    /// <summary>
    /// Waarom deze prijs een koopje is, of null. Met genoeg andere prijzen telt de mediaan, met
    /// één of twee de laagste daarvan, en zonder enkele prijs enkel een topstuk.
    /// </summary>
    public static string? Reason(RetroProduct product, decimal price, IReadOnlyList<MarketPrice>? prijzen, string eigen)
    {
        if (Median(prijzen, eigen) is { } m)
            return price <= m.Median * Share && m.Median - price >= MinimumGain ? $"elders ± {PriceRange.Euro(m.Median)}" : null;

        var andere = Credible((prijzen ?? Array.Empty<MarketPrice>()).Where(p => p.Key != eigen)).Select(p => p.Price).ToList();
        if (andere.Count > 0)
            return price <= andere.Min() * ShareOfLowest && andere.Min() - price >= MinimumGain ? $"elders vanaf {PriceRange.Euro(andere.Min())}" : null;

        return product.Top && price <= TopMaximum ? "niets om mee te vergelijken" : null;
    }

    /// <summary>De waarde van een stuk uit wat al bewaard is: de verkoopprijs, en anders de vraagprijs.</summary>
    /// <param name="hier">Wat er deze beurt te koop staat.</param>
    private static decimal? Reference(RetroProduct product, HistoryStore history, IReadOnlyList<MarketPrice> hier, string eigen) =>
        Proceeds(product, history) ??
        Median(Together(hier, Saved(history, product, product.Name)?.Prices), eigen)?.Median;

    /// <summary>
    /// Wat een stuk opbrengt: uit de verkopen op eBay en die van jezelf, en zolang die er te weinig zijn uit de
    /// startprijs (<see cref="RetroValue.StartValue"/>).
    /// </summary>
    internal static decimal? Proceeds(RetroProduct product, HistoryStore history)
    {
        var eigen = history.GetOwnSales(HuntKind.Retro).Where(p => p.Price >= 3 && RetroValue.IsComparable(product, p.Title));
        return SoldValue((Saved(history, product, SoldKey(product))?.Prices ?? new()).Concat(eigen).ToList()) ?? RetroValue.StartValue(product);
    }

    /// <summary>De prijzen van nu en de bewaarde samen, elk zoekertje één keer.</summary>
    private static List<MarketPrice> Together(IEnumerable<MarketPrice> hier, IEnumerable<MarketPrice>? bewaard) =>
        hier.Concat(bewaard ?? Array.Empty<MarketPrice>()).DistinctBy(p => GenericSource.SchoonAdres(p.Key)).ToList();

    /// <summary>
    /// De bewaarde prijzen van een stuk, zonder wat er volgens de regels van nu niet bij hoort. Bij de Wave Blaster stonden er prijzen van jetski's
    /// en hengels tussen; van voor 29 december 2026 is de titel niet bewaard, dus daar tellen die oude niet meer mee.
    /// </summary>
    internal static (DateTime CheckedAt, List<MarketPrice> Prices)? Saved(HistoryStore history, RetroProduct product, string key)
    {
        if (history.GetMarketPrices(key) is not { } bewaard) return null;

        var goed = bewaard.Prices.Where(p => p.Title == "" ? product.Name != "Creative Wave Blaster" : RetroValue.IsComparable(product, p.Title)).ToList();

        // Bleef er niets over van wat er stond, dan is de prijs nog niet gekend en mag hij opnieuw opgezocht worden.
        return goed.Count == 0 && bewaard.Prices.Count > 0 ? null : (bewaard.CheckedAt, goed);
    }

    /// <summary>Zonder de prijzen die te laag zijn om waar te zijn. Vanaf drie, want met twee weet je niet welke de vreemde is.</summary>
    private static List<MarketPrice> Credible(IEnumerable<MarketPrice> prijzen)
    {
        var alle = prijzen.ToList();
        if (alle.Count < 3) return alle;

        var midden = PriceIndicator.Kwantiel(alle.Select(p => p.Price).OrderBy(p => p).ToList(), 0.5m);
        return alle.Where(p => p.Price >= midden * ShareOfMedian).ToList();
    }

    /// <summary>De mediaan van de andere zoekertjes, zonder uitschieters. Null bij te weinig prijzen.</summary>
    public static PriceRange? Median(IReadOnlyList<MarketPrice>? prijzen, string eigen)
    {
        var groep = Credible((prijzen ?? Array.Empty<MarketPrice>()).Where(p => p.Key != eigen))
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
                        prijzen.TryAdd($"{PriceIndicator.Normaal(l.Title)}|{l.Price}", new(l.Key, l.Price!.Value, DateTime.Now, l.Title));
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

    /// <summary>
    /// Voor hoeveel een stuk de laatste tijd echt verkocht is, op de sites die dat tonen
    /// (<see cref="SiteDefinition.SoldSearchUrlTemplate"/>). Null als er geen zo'n site is of als ze niets gaf.
    /// </summary>
    private static async Task<List<MarketPrice>?> LookupSoldAsync(RetroProduct product, SavedSearch search,
        SearchOutcome outcome, IReadOnlyList<SiteDefinition> sites, CancellationToken ct)
    {
        var actief = search.ActiveSites.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var binnen = new List<Listing>();

        await SearchRunner.Gate.WaitAsync(ct);
        try
        {
            foreach (var def in sites.Where(s => actief.Contains(s.Name) && s.SoldSearchUrlTemplate.Trim() != "" &&
                                                 // Weigerde ze daarnet al, dan niet nog eens aandringen.
                                                 !outcome.SiteErrors.ContainsKey(s.Name) &&
                                                 (!s.UseBridge || BridgeServer.Instance.ExtensionAlive)))
            {
                try
                {
                    binnen.AddRange(await SourceFactory.Create(def.SoldSite()).SearchAsync(product.SearchTerm, RetroPc.PerTerm,
                                                                                         new SearchFilters(), null, ct));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Log.Write($"verkoopprijs: {def.Name} mislukte voor '{product.SearchTerm}' - {ex.Message}");
                }
            }
        }
        finally
        {
            SearchRunner.Gate.Release();
        }

        // Helemaal niets, ook geen ruis: dan antwoordde de site niet echt.
        if (binnen.Count == 0) return null;

        // Een geveild stuk telt hier wel mee: het bod is de verkoopprijs. Wat kapot was, niet.
        var lijst = binnen
            .Where(l => l.Price >= 3 && RetroValue.IsComparable(product, l.Title) && !RetroValue.Denies(product, l.Description))
            .DistinctBy(l => l.Key).Select(l => new MarketPrice(l.Key, l.Price!.Value, DateTime.Now, l.Title)).ToList();

        Log.Write($"verkoopprijs {product.Name}: {lijst.Count} van de {binnen.Count} verkopen tellen mee" +
                  (Median(lijst, "") is { } r ? $", mediaan €{r.Median:0.##}" : ", te weinig om te vergelijken"));
        return lijst;
    }
}
