using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Vindioo.Models;

namespace Vindioo.Sources;

/// <summary>
/// Voert een SiteDefinition uit. Eén klasse die elke site aankan
/// waarvoor een geldige beschrijving bestaat.
/// </summary>
public class GenericSource : ISearchSource, IBrowsableSource, IUntitledReporter
{
    private readonly SiteDefinition _def;

    public GenericSource(SiteDefinition definition)
    {
        _def = definition;

        // Een kapot patroon in een gedeeld sitebestand mag de site niet onbruikbaar maken:
        // dan gewoon de volledige link, zoals zonder patroon.
        if (!string.IsNullOrWhiteSpace(definition.IdPattern))
        {
            try
            {
                // Met een tijdslimiet: dit patroon komt uit een sitebestand. Zie SitePattern.
                _idPattern = SitePattern.Bouw(definition.IdPattern, $"{definition.Name} IdPattern",
                                              RegexOptions.Compiled);
            }
            catch (ArgumentException ex)
            {
                Services.Log.Write($"{definition.Name}: IdPattern ongeldig, de volledige link wordt de identiteit - {ex.Message}");
            }
        }
    }

    private readonly Regex? _idPattern;

    /// <summary>
    /// De kaarten zonder titel, voor de veldcontrole. Bestand tegen meerdere draden: bij de brug
    /// worden drie pagina's tegelijk uitgelezen.
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _untitled = new();

    public IReadOnlyCollection<string> UntitledIds => _untitled.Keys.ToList();

    /// <summary>
    /// Onthoudt een kaart zonder titel, maar enkel als er wel een link op staat. Zonder allebei
    /// is het meestal geen zoekertje maar een advertentie of een leeg vakje dat nog laadt.
    /// </summary>
    private void NoteUntitled(Listing listing)
    {
        if (listing.Url.Length > 0) _untitled.TryAdd(listing.ExternalId, 0);
    }

    /// <summary>
    /// Gezet wanneer deze bron de lijst met <b>veilingen</b> leest
    /// (<see cref="SiteDefinition.AuctionListSite"/>): dan leest elke kaart ook het einde en het
    /// aantal kavels, en wordt ze een veiling in plaats van een kavel.
    /// </summary>
    private readonly AuctionListOptions? _veilinglijst;

    private GenericSource(SiteDefinition definition, AuctionListOptions veilinglijst) : this(definition) =>
        _veilinglijst = veilinglijst;

    /// <summary>
    /// Wat een zoekertje uniek maakt: het id uit de link als het sitebestand een
    /// <see cref="SiteDefinition.IdPattern"/> heeft, anders de link, en zonder link de titel.
    /// </summary>
    private string Identiteit(Listing listing)
    {
        if (string.IsNullOrEmpty(listing.Url)) return listing.Title;
        return IdUitLink(_idPattern, listing.Url);
    }

    /// <summary>
    /// Het id uit een link, of de link zelf als het patroon niet past.
    ///
    /// Duurt het matchen te lang, dan telt dat als "past niet": één zoekertje valt dan terug op
    /// zijn volledige link, en de zoekopdracht loopt door. Zie <see cref="SitePattern"/> voor
    /// waarom een patroon uit een sitebestand een tijdslimiet hoort te hebben.
    /// </summary>
    internal static string IdUitLink(Regex? patroon, string link)
    {
        if (patroon is not null)
        {
            try
            {
                var match = patroon.Match(link);

                if (match.Success && match.Groups.Count > 1 && match.Groups[1].Value.Length > 0)
                    return match.Groups[1].Value;
            }
            catch (RegexMatchTimeoutException)
            {
                SitePattern.Meld($"id-patroon '{patroon}' duurt te lang; de volledige link wordt de identiteit");
            }
        }

        return SchoonAdres(link);
    }

    /// <summary>
    /// Parameters die niets over het zoekertje zeggen, enkel over hoe je er terechtkwam.
    ///
    /// De lijst is met opzet kort en bij naam: <c>ref</c>, <c>source</c> en <c>id</c> staan er
    /// <b>niet</b> in, want op sommige sites dragen die wél betekenis. Liever een dubbel zoekertje
    /// dan twee verschillende kavels die als één tellen.
    /// </summary>
    private static readonly HashSet<string> Volgparameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
        "fbclid", "gclid", "dclid", "msclkid", "twclid", "igshid", "yclid", "ttclid",
        "mc_cid", "mc_eid", "srsltid", "_ga", "_gl", "li_fat_id"
    };

    /// <summary>Negen cijfers of meer als laatste stuk van het pad: een nummer dat maar één keer bestaat.</summary>
    private static readonly Regex NummerAchteraan = new(@"/\d{9,}/?$", RegexOptions.Compiled);

    /// <summary>
    /// Een link zonder volgparameters en zonder het stuk achter <c>#</c>, voor sites waar de
    /// link zélf de identiteit is (geen <see cref="SiteDefinition.IdPattern"/>).
    ///
    /// Waarom dit er sinds 2 oktober 2026 is: je kan nu ook in Chrome op een zoekertje
    /// rechtsklikken om het bij je favorieten te zetten. Het adres dat daar meekomt, is het adres
    /// zoals jij het voor je hebt - en daar hangt vaak een <c>?fbclid=...</c> of een <c>#foto2</c>
    /// aan die in het zoekresultaat niet staat. Zonder dit zou dezelfde kavel twee kaarten
    /// krijgen: één van het zoekresultaat en één van Chrome.
    ///
    /// <b>Enkel de identiteit wordt opgeschoond, niet de link zelf</b> - die blijft staan zoals
    /// hij is, want hij moet het nog doen als je hem aanklikt.
    ///
    /// Met tekstbewerking en niet via <c>Uri</c>: dat laatste schrijft een adres soms anders terug
    /// (een standaardpoort, andere hoofdletters in een escape), en dan zou élke identiteit
    /// veranderen in plaats van alleen die met een volgparameter. Nagemeten op 2 oktober 2026:
    /// van de 2763 bewaarde "al gezien"-sleutels die een volledig adres zijn, droeg er geen
    /// enkele een volgparameter of een <c>#</c>. Deze regel raakt dus niets wat er al stond.
    /// </summary>
    internal static string SchoonAdres(string link)
    {
        var zonderHek = link.Split('#', 2)[0];
        var delen = zonderHek.Split('?', 2);

        if (delen.Length == 1) return zonderHek;

        // Eindigt het pad op het nummer van het zoekertje, dan zegt de rest niets meer over wélk
        // zoekertje het is. eBay hangt daar per zoekopdracht andere kenmerken achter: dezelfde
        // kaart stond er drie keer, en was elke beurt opnieuw "nieuw" (27 december 2026).
        if (NummerAchteraan.IsMatch(delen[0])) return delen[0];

        var houden = delen[1]
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(paar => !Volgparameters.Contains(paar.Split('=', 2)[0]))
            .ToList();

        return houden.Count == 0 ? delen[0] : delen[0] + "?" + string.Join("&", houden);
    }

    public string Name => _def.Name;

    private static readonly HttpClient Http = CreateClient();

    /// <summary>
    /// Dertig seconden: dit is de zoekpagina zelf, en daar wacht de gebruiker op.
    /// Waarom gecomprimeerd en met koekjespot, staat bij <see cref="Services.HttpFactory"/>.
    /// </summary>
    private static HttpClient CreateClient() =>
        Services.HttpFactory.MaakClient(TimeSpan.FromSeconds(30));

    /// <summary>Voor een site met <see cref="SiteDefinition.PlainRequest"/>.</summary>
    private static readonly HttpClient PlainHttp =
        Services.HttpFactory.MaakGewoneClient(TimeSpan.FromSeconds(30));

    public Task<List<Listing>> SearchAsync(string query, int maxResults,
        SearchFilters? filters = null, IProgress<List<Listing>>? progress = null,
        CancellationToken ct = default) =>
        ZoekAsync(query, maxResults, filters, progress, ct);

    /// <summary>Eerst de wisselkoers (enkel bij een site buiten de eurozone), dan zoeken.</summary>
    private async Task<List<Listing>> ZoekAsync(string query, int maxResults, SearchFilters? filters,
        IProgress<List<Listing>>? progress, CancellationToken ct)
    {
        await Services.ExchangeRates.EnsureAsync(_def, ct);
        return await HaalPaginasAsync(query, blader: null, maxResults,
                                      Services.ExchangeRates.ForSite(_def, filters), progress, ct);
    }

    /// <summary>
    /// Bladeren: zonder zoekwoord, langs <see cref="SiteDefinition.BrowseUrlTemplate"/>, in de
    /// gevraagde volgorde (<see cref="SiteDefinition.BrowseOrderFor"/>). Ligt het begin van die
    /// volgorde achteraan (<see cref="BrowseOrder.FromBack"/>), dan begint het daar en gaat het
    /// terug; anders is het dezelfde paginalus als bij zoeken.
    /// </summary>
    public async Task<List<Listing>> BrowseAsync(int maxResults, SearchFilters? filters = null,
        IProgress<List<Listing>>? progress = null, BrowseRequest? request = null,
        CancellationToken ct = default)
    {
        request ??= new BrowseRequest();

        // Bij veilingen rekent de zoekopdracht eronder zelf om.
        if (request.OverVeilingen) return await BladerVeilingenAsync(request, maxResults, filters, progress, ct);

        if (!_def.CanBrowse())
            throw new InvalidOperationException("heeft geen adres om te bladeren (BrowseUrlTemplate in het sitebestand).");

        await Services.ExchangeRates.EnsureAsync(_def, ct);
        filters = Services.ExchangeRates.ForSite(_def, filters);

        var sort = request.Sort;
        var volgorde = _def.BrowseOrderFor(sort);
        Services.Log.Write($"{_def.Name}: bladeren in volgorde {volgorde.Sort}" +
                           (volgorde.Sort == sort ? "" : $" (de site kent {sort} niet)"));

        // Van achteren kan enkel met een selector voor de paginaknoppen; zonder valt het terug
        // op vooraan beginnen, zoals een site zonder paginaknoppen.
        return volgorde.FromBack && !string.IsNullOrWhiteSpace(_def.BrowseLastPageSelector)
            ? await BladerVanAchterAsync(volgorde, maxResults, filters, progress, ct)
            : await HaalPaginasAsync("", volgorde, maxResults, filters, progress, ct);
    }

    /// <summary>
    /// De lijst met veilingen, of de kavels van één veiling. Allebei met de gewone paginalus,
    /// op een afgeleide sitebeschrijving (<see cref="SiteDefinition.AuctionListSite"/>,
    /// <see cref="SiteDefinition.AuctionLotsSite"/>): zo werken de rem, de controle op een
    /// controlepagina en het tussentijds tonen zoals bij zoeken.
    /// </summary>
    private Task<List<Listing>> BladerVeilingenAsync(BrowseRequest request, int maxResults,
        SearchFilters? filters, IProgress<List<Listing>>? progress, CancellationToken ct)
    {
        if (!_def.CanBrowseAuctions())
            throw new InvalidOperationException("heeft geen lijst met veilingen (AuctionList in het sitebestand).");

        if (request.Auctions)
        {
            // De filters gaan mee; of ze in het adres terechtkomen, beslist AuctionListSite
            // (UseSiteFilters). Zonder dat vinkje heeft de kopie geen filters om in te vullen.
            Services.Log.Write($"{_def.Name}: bladeren door de veilingen");
            return new GenericSource(_def.AuctionListSite(), _def.AuctionList!)
                .SearchAsync("", maxResults, filters, progress, ct);
        }

        // Het adres komt uit de pagina van de site, niet uit het sitebestand. Enkel volgen als
        // het bij de site zelf hoort: een kaart met een link naar elders laat de app anders
        // eender welke pagina ophalen - bij een brugsite in je eigen Chrome.
        // HoortBijSite eist ook http of https.
        var adres = request.AuctionUrl;
        if (!Services.SiteUrlCheck.HoortBijSite(adres, _def))
            throw new InvalidOperationException("die veiling staat niet op deze site; ze wordt niet geopend.");

        Services.Log.Write($"{_def.Name}: de kavels van één veiling");
        return new GenericSource(_def.AuctionLotsSite(adres)).SearchAsync("", maxResults, null, progress, ct);
    }

    /// <summary>
    /// De URL voor één pagina: die van het zoeken, of - met een volgorde - die van het
    /// bladeren.
    /// </summary>
    private string Url(string query, SearchFilters? filters, int page, BrowseOrder? blader) =>
        blader is not null ? SearchUrlBuilder.BuildBrowse(_def, filters, page, blader)
                           : SearchUrlBuilder.Build(_def, query, filters, page);

    /// <summary>
    /// De paginalus van zoeken, en van bladeren wanneer dat vooraan begint. Met
    /// <paramref name="blader"/> null is het zoeken; anders bladeren in die volgorde.
    /// </summary>
    private async Task<List<Listing>> HaalPaginasAsync(string query, BrowseOrder? blader, int maxResults,
        SearchFilters? filters, IProgress<List<Listing>>? progress, CancellationToken ct)
    {
        var sjabloon = SearchUrlBuilder.Template(_def, blader is not null);

        // Eén browser voor alle pagina's én voor alle sites van deze zoekopdracht.
        // Hij komt uit BrowserPool en wordt hier dus NIET afgesloten: de zoekopdracht
        // die hem geleend heeft doet dat.
        var browser = _def.NeedsBrowser && !_def.UseBridge
            ? Services.BrowserPool.Get()
            : null;

        var all = new List<Listing>();
        var known = new HashSet<string>();

        // Hoeveel zoekertjes er op de eerste pagina stonden. Een latere pagina met
        // veel minder is de laatste; zie de stopregel verderop.
        var eerstePagina = 0;

        // Veiligheidsrem: nooit meer pagina's dan dit, ook niet bij een site die blijft
        // antwoorden. 20 bij een site die rechtstreeks antwoordt, anders 10.
        var maxPages = _def.PageLimit();

        // Bij een site zonder paginanummers: de sleutel van de volgende pagina, uit het vorige antwoord.
        var opSleutel = _def.PagesByKey();
        var sleutel = "";

        for (var page = 1; page <= maxPages; page++)
        {
            var url = sleutel.Length > 0 ? SearchUrlBuilder.BuildNext(_def, sleutel) : Url(query, filters, page, blader);

            // De zoek-URL in het logboek: dat is de snelste manier om na te gaan of de
            // filters er wel echt in terechtkomen. Zonder de waarden die een plaats
            // verraden: de app verwijst de gebruiker bij een fout zélf naar dit logboek,
            // en dit is een openbare repo die issues uitnodigt (zie Log.Url).
            // Een sleutel zegt niets en kan een plaats verraden: die komt er niet in.
            Services.Log.Write($"{_def.Name}: pagina {page} -> " +
                               (sleutel.Length > 0 ? "met de sleutel van de vorige" : Services.Log.Url(url, sjabloon)));

            var content = await FetchAsync(url, browser, maxResults, progress, vervolgpagina: page > 1, ct);
            if (opSleutel) sleutel = VolgendeSleutel(content);

            // Een handvol extra lezen: bij eBay is de eerste kaart reclame zonder titel. Met precies
            // honderd kaarten bleven er 99 over, en voor die ene haalde de app bij elk zoekwoord nog twee
            // pagina's van 2 MB op (27 december 2026). Wat te veel is, valt hieronder weg.
            var listings = await ParseAsync(content, maxResults > int.MaxValue - 10 ? maxResults : maxResults + 10, ct);

            if (page == 1)
            {
                eerstePagina = listings.Count;

                // Geen enkel zoekertje, en de pagina is een controlepagina of bijna leeg: dat
                // is geen "niets gevonden", maar een site die de app niet binnenlaat. Een
                // echte resultatenpagina - ook zonder resultaten - is groot. Zo kwam eBay in
                // september 2026 met 0 resultaten "klaar", na "uitlezen 2ms".
                if (listings.Count == 0 && !_def.AnswersJson())
                    ControleerLegePagina(content);
            }

            // Enkel wat we nog niet hadden. Een site die het paginanummer negeert
            // geeft dezelfde lijst terug; dan stoppen we hier vanzelf.
            var fresh = listings.Where(l => known.Add(l.Key)).ToList();

            if (page > 1)
                Services.Log.Write($"{_def.Name}: pagina {page} -> {fresh.Count} nieuwe resultaten");

            if (fresh.Count == 0)
            {
                // Met een sleutel zegt een lege pagina niets: enkel zonder sleutel is het gedaan.
                if (sleutel.Length > 0) continue;
                break;
            }

            // Niet meer teruggeven dan gevraagd.
            if (all.Count + fresh.Count > maxResults)
                fresh = fresh.Take(maxResults - all.Count).ToList();

            all.AddRange(fresh);

            // Elke pagina meteen melden, ook de eerste. Die kwam vroeger pas met de
            // returnwaarde terug, dus na de laatste pagina: bij AlleVeilingen stond pagina 1
            // 10,6 s later in beeld dan nodig, en achter pagina 2 tot 10. Wie meeleest,
            // ontdubbelt zelf; wat later nog eens terugkomt, vult enkel aan.
            if (fresh.Count > 0) progress?.Report(fresh);

            if (all.Count >= maxResults) break;

            // De stopregels hieronder rekenen op pagina's die even vol zijn, en dat zijn ze hier niet.
            if (opSleutel)
            {
                if (sleutel.Length == 0) break;
                continue;
            }

            if (!SearchUrlBuilder.SupportsPaging(_def, sjabloon)) break;   // site kent geen paginering

            // Een eerste pagina met maar een handvol zoekertjes is de enige. Geen enkele site
            // toont er minder dan tien per pagina, en een pagina voorbij het einde kostte
            // telkens een lege wachttijd: bij AlleVeilingen 2 zoekertjes en daarna nog 10 s.
            if (page == 1 && listings.Count < MinimumVoorVervolgpagina) break;

            // Een pagina met minder dan de helft van de eerste is de laatste. Zonder deze
            // regel vroeg de app nog een pagina voorbij het einde, en die wachtte op
            // zoekertjes die nooit kwamen: bij AlleVeilingen 10 van de 13 seconden. De
            // helft en niet "minder dan de eerste": een gewone vervolgpagina levert vaak
            // net iets minder op, door dubbels of advertenties.
            if (page > 1 && listings.Count < eerstePagina / 2) break;

            // Na de eerste pagina weten we hoeveel zoekertjes er op een pagina
            // passen, en dus hoeveel pagina's er nog nodig zijn. Bij de brug halen
            // we die SAMEN op in plaats van een voor een: elke ronde kost daar ruim
            // vier seconden, en Catawiki heeft er met 24 kavels per pagina vijf
            // nodig voor honderd. Ze wachten enkel op elkaar omdat wij ze een voor
            // een vroegen, niet omdat het moet.
            //
            // Enkel bij de brug. Playwright deelt één browserprofiel, en een
            // rechtstreekse site levert doorgaans alles in één keer.
            if (page == 1 && _def.UseBridge && fresh.Count > 0)
            {
                // Eén pagina marge. Een latere pagina levert vaak net iets minder op
                // (dubbels, advertenties), en dan kom je een handvol tekort: bij
                // leboncoin gaf de kale schatting 97 van de 100. Die extra pagina
                // gaat toch in dezelfde ronde mee en kost dus geen tijd.
                var nog = (int)Math.Ceiling((maxResults - all.Count) / (double)fresh.Count) + 1;
                var laatste = Math.Min(maxPages, 1 + nog);

                // In golven van drie - zoveel neemt de extensie er tegelijk aan - en na elke
                // golf dezelfde stopregel als hierboven: een lege of korte pagina is de
                // laatste. Tot september 2026 gingen pagina 2 tot 10 in één keer de deur uit,
                // ook als pagina 1 er maar twee gaf: bij leboncoin twaalf seconden aan lege
                // pagina's, en negen verzoeken vanuit je eigen browser op een paar seconden -
                // precies wat een robotbeveiliging opvalt.
                for (var van = 2; van <= laatste; van += GolfGrootte)
                {
                    var tot = Math.Min(laatste, van + GolfGrootte - 1);
                    var golf = await HaalPaginasSamenAsync(query, blader, filters, van, tot, ct);

                    var nieuwInGolf = new List<Listing>();
                    var stoppen = false;

                    foreach (var pagina in golf)
                    {
                        var vers = pagina.Where(l => known.Add(l.Key)).ToList();

                        foreach (var listing in vers)
                        {
                            if (all.Count >= maxResults) break;

                            all.Add(listing);
                            nieuwInGolf.Add(listing);
                        }

                        // Een mislukte pagina komt hier ook als lege pagina aan; ook dan stoppen.
                        if (vers.Count == 0 || pagina.Count < eerstePagina / 2) stoppen = true;
                    }

                    // Meteen melden, zodat het op het scherm staat voor de volgende golf vertrekt.
                    if (nieuwInGolf.Count > 0) progress?.Report(nieuwInGolf);

                    Services.Log.Write($"{_def.Name}: pagina {van} t/m {tot} samen -> " +
                                       $"{nieuwInGolf.Count} nieuwe resultaten");

                    if (stoppen || all.Count >= maxResults) break;
                }

                break;
            }
        }

        return all;
    }

    /// <summary>De sleutel van de volgende pagina (<see cref="SiteDefinition.NextPageSelector"/>), of leeg als dit de laatste was.</summary>
    private string VolgendeSleutel(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(JsonUitPagina(_def, content));
            return Read(doc.RootElement, _def.NextPageSelector);
        }
        catch (JsonException)
        {
            // Geen JSON: ParseJson klaagt daar zelf over, met een duidelijkere melding.
            return "";
        }
    }

    /// <summary>De plaats, met erachter wat er voor deze hele site over de verzending te weten valt.</summary>
    private string MetVerzending(string plaats) =>
        string.Join(" · ", new[] { plaats, _def.ShippingNote }.Where(deel => !string.IsNullOrWhiteSpace(deel)));

    /// <summary>
    /// Haalt een reeks pagina's tegelijk op en geeft ze terug in paginavolgorde, per pagina
    /// apart: de aanroeper beslist per pagina of het de laatste was. Een pagina die faalt,
    /// komt terug als lege pagina; de rest is nog altijd bruikbaar.
    /// </summary>
    private async Task<List<List<Listing>>> HaalPaginasSamenAsync(string query, BrowseOrder? blader,
        SearchFilters? filters, int van, int tot, CancellationToken ct)
    {
        var taken = new List<Task<List<Listing>>>();

        for (var page = van; page <= tot; page++)
        {
            var url = Url(query, filters, page, blader);
            Services.Log.Write($"{_def.Name}: pagina {page} -> " +
                               $"{Services.Log.Url(url, SearchUrlBuilder.Template(_def, blader is not null))}");

            taken.Add(HaalEenPaginaAsync(url, ct));
        }

        var uit = new List<List<Listing>>();
        foreach (var taak in taken) uit.Add(await taak);

        return uit;
    }

    private async Task<List<Listing>> HaalEenPaginaAsync(string url, CancellationToken ct)
    {
        try
        {
            var content = await Services.BridgeServer.Instance.FetchAsync(url, ct,
                waitSelector: _def.WaitSelector(), itemTimeoutMs: VervolgWachttijdMs);

            return await ParseAsync(content, int.MaxValue, ct);
        }
        catch (Exception ex)
        {
            Services.Log.Write($"{_def.Name}: pagina mislukt - {ex.Message}");
            return new List<Listing>();
        }
    }

    // ---------- bladeren van achter naar voor ----------

    /// <summary>
    /// Bladeren op een site waar de nieuwste zoekertjes achteraan staan. Eerst pagina 1, maar
    /// enkel om te lezen hoeveel pagina's er zijn; dan de laatste pagina, de voorlaatste, en
    /// zo verder terug. Binnen elke pagina wordt de volgorde omgedraaid, want ook daar staat
    /// het oudste vooraan. Zo staat het nieuwste zoekertje bovenaan, en het volgende eronder.
    ///
    /// <para><b>De rem telt elk verzoek, ook pagina 1.</b> Dezelfde
    /// <see cref="SiteDefinition.PageLimit"/> als bij zoeken: bij AlleVeilingen met de browser
    /// 10 verzoeken, dus pagina 1 en daarna 9 pagina's van achteren (zo'n 270 kavels). Die rem
    /// gaat over het aantal verzoeken na elkaar aan één site, en het eerste is er ook een.</para>
    ///
    /// <para><b>Zonder paginaknoppen</b> (één pagina, of de selector vindt niets) blijft het bij
    /// pagina 1, omgedraaid. Dat staat dan in het logboek: een selector die niets meer vindt,
    /// is meestal een site die haar opmaak veranderde.</para>
    ///
    /// <para>Pagina's na elkaar en niet in golven zoals bij de brug: tot nu toe bladert enkel
    /// AlleVeilingen zo, en die loopt niet via de brug.</para>
    /// </summary>
    private async Task<List<Listing>> BladerVanAchterAsync(BrowseOrder volgorde, int maxResults,
        SearchFilters? filters, IProgress<List<Listing>>? progress, CancellationToken ct)
    {
        var browser = _def.NeedsBrowser && !_def.UseBridge
            ? Services.BrowserPool.Get()
            : null;

        var sjabloon = _def.BrowseUrlTemplate;

        var eersteUrl = SearchUrlBuilder.BuildBrowse(_def, filters, 1, volgorde);
        Services.Log.Write($"{_def.Name}: bladeren, pagina 1 -> {Services.Log.Url(eersteUrl, sjabloon)}");

        var eerste = await FetchAsync(eersteUrl, browser, maxResults, progress: null, vervolgpagina: false, ct);
        var eersteLijst = await ParseAsync(eerste, int.MaxValue, ct);

        // Dezelfde controle als bij zoeken: geen zoekertjes én een kleine pagina is geen lege
        // site maar een controlepagina.
        if (eersteLijst.Count == 0 && !_def.AnswersJson())
            ControleerLegePagina(eerste);

        var laatste = LaatstePagina(eerste, _def.BrowseLastPageSelector);
        Services.Log.Write($"{_def.Name}: bladeren, {laatste} pagina('s) volgens de paginaknoppen");

        if (laatste <= 1)
        {
            if (laatste == 0)
                Services.Log.Write($"{_def.Name}: geen paginaknoppen gevonden met " +
                                   $"'{_def.BrowseLastPageSelector}'; enkel pagina 1");

            eersteLijst.Reverse();
            var enige = eersteLijst.Take(maxResults).ToList();
            if (enige.Count > 0) progress?.Report(enige);
            return enige;
        }

        var all = new List<Listing>();
        var known = new HashSet<string>();

        // Pagina 1 telt mee voor de rem; de rest gaat naar de pagina's van achteren.
        var vervolg = Math.Max(1, _def.PageLimit() - 1);
        var tot = Math.Max(1, laatste - vervolg + 1);

        for (var page = laatste; page >= tot; page--)
        {
            // Pagina 1 is al binnen; die vragen we geen tweede keer.
            List<Listing> listings;

            if (page == 1)
            {
                listings = eersteLijst;
            }
            else
            {
                var url = SearchUrlBuilder.BuildBrowse(_def, filters, page, volgorde);
                Services.Log.Write($"{_def.Name}: bladeren, pagina {page} -> {Services.Log.Url(url, sjabloon)}");

                var content = await FetchAsync(url, browser, maxResults, progress: null, vervolgpagina: true, ct);
                listings = await ParseAsync(content, int.MaxValue, ct);
            }

            // Ook binnen de pagina staat het oudste vooraan.
            listings = Enumerable.Reverse(listings).ToList();

            // Een kavel dat tussen twee pagina's verschuift - er kwam er net een bij - komt
            // anders twee keer.
            var fresh = listings.Where(l => known.Add(l.Key)).ToList();
            Services.Log.Write($"{_def.Name}: bladeren, pagina {page} -> {fresh.Count} nieuwe resultaten");

            if (all.Count + fresh.Count > maxResults)
                fresh = fresh.Take(maxResults - all.Count).ToList();

            all.AddRange(fresh);
            if (fresh.Count > 0) progress?.Report(fresh);

            if (all.Count >= maxResults) break;
        }

        return all;
    }

    /// <summary>
    /// Het hoogste paginanummer in de paginaknoppen: alle elementen die
    /// <paramref name="selector"/> aanwijst, met enkel hun cijfers. Zo telt "1.164" als 1164 en
    /// valt "..." of een pijltje vanzelf weg. 0 als er niets gevonden is, of als de selector
    /// zelf ongeldig is - dat laatste mag een bladerbeurt niet laten vallen.
    /// </summary>
    internal static int LaatstePagina(string html, string selector)
    {
        try
        {
            var hoogste = 0;

            foreach (var knop in new HtmlParser().ParseDocument(html).QuerySelectorAll(selector))
            {
                var cijfers = new string(knop.TextContent.Where(char.IsAsciiDigit).ToArray());

                if (cijfers.Length is > 0 and < 7 && int.TryParse(cijfers, out var nummer) && nummer > hoogste)
                    hoogste = nummer;
            }

            return hoogste;
        }
        catch (Exception ex)
        {
            Services.Log.Write($"paginaknoppen: '{selector}' is geen bruikbare selector - {ex.Message}");
            return 0;
        }
    }

    /// <summary>Kleiner dan dit, en zonder één zoekertje, is geen echte resultatenpagina.</summary>
    internal const int KleinstePagina = 20_000;

    /// <summary>Gooit een fout als een lege eerste pagina geen echte resultatenpagina is.</summary>
    private static void ControleerLegePagina(string content)
    {
        if (Services.SiteAnalyzer.LooksBlocked(content))
            throw new InvalidOperationException(
                "toonde een controlepagina tegen robots in plaats van resultaten. " +
                "Probeer in Sites beheren 'Browser gebruiken' of de brug, of meld je aan.");

        if (content.Length < KleinstePagina)
            throw new InvalidOperationException(
                $"gaf een bijna lege pagina terug ({content.Length} tekens) in plaats van resultaten. " +
                "Mogelijk een controlepagina tegen robots; probeer de site in Sites beheren met Testen.");
    }

    /// <summary>
    /// Zoveel zoekertjes moet pagina 1 minstens hebben voor er een pagina 2 gevraagd wordt.
    /// De sites van nu tonen er 20 tot 240 per pagina; minder dan tien is een zoekterm met
    /// weinig resultaten, geen volle pagina.
    /// </summary>
    internal const int MinimumVoorVervolgpagina = 10;

    /// <summary>Hoeveel vervolgpagina's de brug tegelijk vraagt: zoveel neemt de extensie aan (MAX_TEGELIJK).</summary>
    private const int GolfGrootte = 3;

    /// <summary>
    /// Hoe lang een vervolgpagina op haar eerste zoekertje wacht. Pagina 1 heeft dan
    /// al bewezen dat de selector werkt, en in het logboek staat een zoekertje er
    /// mediaan na 48 ms (p90 130 ms). Een vervolgpagina waar het na drie seconden nog
    /// niet staat, is leeg - en die kostte met de gewone acht seconden telkens bijna
    /// tien seconden.
    /// </summary>
    private const int VervolgWachttijdMs = 3000;

    /// <summary>Haalt één pagina op, langs de weg die deze site nodig heeft.</summary>
    private async Task<string> FetchAsync(string url, Services.BrowserFetcher? browser,
        int maxResults, IProgress<List<Listing>>? progress, bool vervolgpagina, CancellationToken ct)
    {
        // Via de brug en een JSON-API: dan vragen we de ruwe tekst in plaats van de
        // HTML van een tabblad, en sturen we de kopregels van de site mee. Een API
        // laat zich niet als pagina openen - dan krijg je de JSON in een <pre> en
        // kan je geen kopregels meegeven.
        if (_def.UseBridge && _def.AnswersJson())
        {
            return await Services.BridgeServer.Instance.FetchAsync(url, ct,
                headers: _def.Headers, rawText: true);
        }

        if (_def.UseBridge)
        {
            // De extensie stuurt tussentijdse versies van de pagina terwijl ze laadt.
            // Die lezen we meteen uit, zodat de eerste zoekertjes al in beeld komen.
            return await Services.BridgeServer.Instance.FetchAsync(url, ct,
                waitSelector: _def.WaitSelector(),
                itemTimeoutMs: vervolgpagina ? VervolgWachttijdMs : null,
                // Geen melder, dan ook geen ontvanger: de brug zegt de extensie dan dat ze
                // niet hoeft te streamen. Tot september 2026 was deze ontvanger er altijd,
                // en keek hij pas binnenin of iemand meelas - dus streamde de extensie ook
                // voor de planner, voor niemand.
                // Een half scriptblok is geen JSON, dus daar valt onderweg niets uit te lezen.
                onPartial: progress is null || _def.Kind == SiteKind.Json ? null : async partialHtml =>
            {
                var partial = await ParseAsync(partialHtml, maxResults, ct);
                Services.Log.Write($"{_def.Name}: tussentijdse pagina uitgelezen -> {partial.Count} resultaten");

                if (partial.Count > 0) progress.Report(partial);
            });
        }

        if (browser is not null)
        {
            // Een JSON-API laat zich niet als pagina openen: dan zie je de JSON wel
            // staan, maar kan je geen kopregels meesturen. Daarom haalt de browser
            // ze in dat geval op vanuit de pagina van die site.
            return _def.AnswersJson()
                ? await browser.GetJsonAsync(url, _def.Headers, ct)
                : await browser.GetHtmlAsync(url, _def.WaitSelector(), ct, vervolgpagina);
        }

        HttpRequestMessage Verzoek()
        {
            // Een JSON-API vraagt om application/json; een HTML-pagina om text/html.
            var v = new HttpRequestMessage(HttpMethod.Get, url);
            v.Headers.Accept.ParseAdd(_def.AnswersJson() ? "application/json" : "text/html");

            // Wat de site verder nog eist. Een onbruikbare kopregel mag de zoekopdracht
            // niet laten vallen, dus die wordt overgeslagen in plaats van te werpen.
            foreach (var (naam, waarde) in _def.Headers ?? new Dictionary<string, string>())
            {
                if (!v.Headers.TryAddWithoutValidation(naam, waarde))
                    Services.Log.Write($"{_def.Name}: kopregel '{naam}' werd niet aanvaard");
            }

            return v;
        }

        var http = _def.PlainRequest ? PlainHttp : Http;
        await Services.RequestPace.WaitAsync(_def, url, ct);
        var response = await http.SendAsync(Verzoek(), ct);

        // Sommige sites sturen een eerste bezoek naar een tussenpagina op een ánder
        // domein: een toestemmingsmuur. Die zet een sessiecookie en laat het volgende
        // verzoek gewoon door - bij Tweakers is dat myprivacy.dpgmedia.nl, en het tweede
        // verzoek geeft de echte pagina. De HttpClient houdt zijn cookies bij, dus één
        // keer opnieuw proberen volstaat. Zonder dit kwam er van zo'n site nooit een
        // resultaat binnen, hoe vaak je ook zocht: elk verzoek belandde op de muur.
        var beland = response.RequestMessage?.RequestUri?.Host ?? "";
        var gevraagd = new Uri(url).Host;

        if (!string.Equals(beland, gevraagd, StringComparison.OrdinalIgnoreCase))
        {
            Services.Log.Write($"{_def.Name}: kwam op {beland} uit in plaats van {gevraagd}; nog eens proberen");
            response.Dispose();
            response = await http.SendAsync(Verzoek(), ct);
        }

        using var _ = response;

        // Een 404 op een zoek-URL betekent niet dat er iets stuk is, maar dat de
        // site dit woord niet kent. AutoScout24 doet dat bij elk woord dat geen
        // automerk is, en "Response status code does not indicate success: 404
        // (Not Found)" zegt de gebruiker daar niets over.
        //
        // Een eigen soort uitzondering, en niet zomaar een HttpRequestException met een
        // vriendelijke tekst: de zoeklus moet dit kunnen ONDERSCHEIDEN van een echte
        // mislukking. Anders zou een bewaarde zoekopdracht naar "cd speler" met deze site
        // erbij elke beurt opnieuw "mislukken", na twee beurten een melding sturen en daarna
        // voor altijd rood blijven staan. Zie UnsupportedQueryException.
        // Maar een 404 op pagina 2 of verder is geen onbekend woord: dan was de vorige pagina de
        // laatste. AlleVeilingen antwoordt zo op de pagina na de laatste van een veiling of van
        // de lijst met veilingen (gemeten op 5 december 2026: na 438 veilingen en na 202 kavels
        // van één veiling stond er anders "mislukte: kent dit zoekwoord niet", terwijl alles
        // binnen was). Een lege pagina laat de paginalus gewoon stoppen.
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound && vervolgpagina)
        {
            Services.Log.Write($"{_def.Name}: 404 op een vervolgpagina - de vorige was de laatste");

            // Een lege lijst in de vorm die de site anders geeft: een lege JSON-tekst zou bij
            // het uitlezen een fout geven, een lege lijst niet.
            return _def.Kind == SiteKind.Json ? "[]" : "";
        }

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // Zonder de sitenaam: de aanroeper zet die er al voor.
            throw new UnsupportedQueryException(
                "kent dit zoekwoord niet."
                + (_def.AllowsEmptyQuery
                    ? " Deze site zoekt op een vaste lijst; laat de zoekbalk leeg en gebruik de filters."
                    : ""));
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// <summary>
    /// Leest de opgehaalde inhoud uit, als JSON of als HTML, op een achtergronddraad.
    ///
    /// Waarom niet gewoon hier: de zoekopdracht start op de schermdraad, en zonder
    /// Task.Run liep het uitlezen daar ook. Een pagina van leboncoin is ruim een
    /// miljoen tekens; dat deed het scherm haperen terwijl je al door de eerste
    /// resultaten scrolde, en de "tegelijk" zoekende sites lazen in feite na elkaar
    /// uit. Wat na de await komt, loopt weer op de draad van de aanroeper - het
    /// samenvoegen van resultaten blijft dus op de schermdraad, waar het hoort.
    /// </summary>
    private Task<List<Listing>> ParseAsync(string content, int maxResults, CancellationToken ct) =>
        Task.Run(() => _def.Kind == SiteKind.Json
            ? Task.FromResult(ParseJson(content, maxResults))
            : ParseHtmlAsync(content, maxResults, ct), ct);

    /// <summary>
    /// Leest een pagina uit die al opgehaald is. Bedoeld voor de analyse van een
    /// nieuwe site: die telt met exact deze motor na wat de AI voorstelt, in plaats
    /// van het antwoord op zijn woord te geloven.
    /// </summary>
    public async Task<List<Listing>> ReadPageAsync(string content, CancellationToken ct = default)
    {
        await Services.ExchangeRates.EnsureAsync(_def, ct);
        return await ParseAsync(content, int.MaxValue, ct);
    }

    /// <summary>
    /// Hoeveel resultaten de ItemSelector (HTML) of het pad ernaartoe (JSON) vindt,
    /// ook de resultaten waar geen titel uit komt. Het verschil met wat
    /// <see cref="ReadPageAsync"/> oplevert, wijst aan welke selector niet deugt.
    /// </summary>
    public static int CountItems(SiteDefinition def, string content)
    {
        if (string.IsNullOrWhiteSpace(def.ItemSelector)) return 0;

        if (def.Kind == SiteKind.Json)
        {
            using var doc = JsonDocument.Parse(JsonUitPagina(def, content));
            return TryWalk(doc.RootElement, def.ItemSelector, out var array) && array.ValueKind == JsonValueKind.Array
                ? array.GetArrayLength()
                : 0;
        }

        return new HtmlParser().ParseDocument(content).QuerySelectorAll(def.ItemSelector).Length;
    }

    /// <summary>
    /// Leest één veld uit een losse pagina — niet uit een zoekpagina met resultaten, maar
    /// uit de pagina van één zoekertje. Dezelfde notatie als elders (<c>@attribuut</c>,
    /// <c>::replace</c>, <c>::match</c>), zodat er maar één manier is om een veld aan te
    /// wijzen. Gebruikt door <c>DetailFetcher</c> voor de einddatum van een veiling.
    /// </summary>
    public static async Task<string> ReadFieldAsync(string html, string selector, CancellationToken ct = default)
    {
        var wortel = await WortelAsync(html, ct);
        return wortel is null ? "" : Pick(wortel, selector);
    }

    /// <summary>
    /// Hetzelfde, maar dan alles wat past in plaats van het eerste. Voor de foto's van
    /// één zoekertje (<see cref="SiteDefinition.DetailImagesSelector"/>): daar wil je ze
    /// allemaal, in de volgorde waarin ze op de pagina staan.
    ///
    /// Lege waarden en dubbels vallen weg. Dubbels komen er echt: een site zet dezelfde foto
    /// vaak twee keer op de pagina, één keer als miniatuur in het rijtje eronder en één keer
    /// groot bovenaan.
    /// </summary>
    public static async Task<List<string>> ReadFieldsAsync(string html, string selector,
                                                           CancellationToken ct = default)
    {
        var wortel = await WortelAsync(html, ct);
        return wortel is null ? new List<string>() : PickAll(wortel, selector);
    }

    /// <summary>
    /// Waar de twee hierboven in zoeken: de hele pagina, dus <c>&lt;html&gt;</c> en niet
    /// <c>&lt;body&gt;</c>. Op een zoekpagina maakt dat niets uit, maar op de pagina van één
    /// zoekertje wel: 2dehands zet al zijn foto's in het blok
    /// <c>application/ld+json</c> - de webstandaard die ook Google leest - en dat staat in de
    /// <c>&lt;head&gt;</c>. Met alleen de body vond de selector daar nul elementen, terwijl de
    /// foto's er gewoon stonden.
    /// </summary>
    private static async Task<AngleSharp.Dom.IElement?> WortelAsync(string html, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;

        var document = await new HtmlParser().ParseDocumentAsync(html, ct);
        return document.DocumentElement;
    }

    // ---------- HTML ----------

    private async Task<List<Listing>> ParseHtmlAsync(string html, int maxResults, CancellationToken ct)
    {
        var results = new List<Listing>();
        var document = await new HtmlParser().ParseDocumentAsync(html, ct);
        var overgeslagen = 0;

        foreach (var node in document.QuerySelectorAll(_def.ItemSelector).Take(maxResults))
        {
            var listing = new Listing
            {
                Source = _def.Name,
                Title = Services.RetroPc.WithoutScreenReaderTail(Pick(node, _def.TitleSelector)),
                Description = Pick(node, _def.DescriptionSelector),
                Location = MetVerzending(Pick(node, _def.LocationSelector)),
                TimeLeft = Pick(node, _def.TimeLeftSelector),
                Seller = Pick(node, _def.SellerSelector),
                Url = MakeAbsolute(Pick(node, _def.UrlSelector))
            };

            if (VanEenVeilinghuis(listing))
            {
                overgeslagen++;
                continue;
            }

            ZetEinde(listing, Pick(node, _def.EndDateSelector));
            listing.ShippingCost = InEuro(ParsePrice(Pick(node, _def.ShippingSelector)));
            listing.IsReserved = ZegtJa(Pick(node, _def.ReservedSelector));
            var priceText = Pick(node, _def.PriceSelector);
            listing.PriceLabel = priceText;
            ZetPrijs(listing, ParsePrice(priceText));

            var image = MakeAbsolute(Pick(node, _def.ImageSelector));
            if (!string.IsNullOrEmpty(image)) listing.ImageUrls.Add(image);

            var largeImage = MakeAbsolute(Pick(node, _def.LargeImageSelector));
            if (!string.IsNullOrEmpty(largeImage)) listing.LargeImageUrl = largeImage;

            var datumTekst = Pick(node, _def.DateSelector);
            if (DateTime.TryParse(datumTekst, out var date)) listing.Date = date;
            else if (Services.ZoekertjeOuderdom.Lees(datumTekst, DateTime.Now) is { } geschat) listing.Date = geschat;

            // De link is uniek genoeg om dubbels te herkennen, of het id eruit (IdPattern).
            listing.ExternalId = Identiteit(listing);

            if (_veilinglijst is { } v) MaakVeiling(listing, node, v);

            if (!string.IsNullOrWhiteSpace(listing.Title))
                results.Add(listing);
            else
                NoteUntitled(listing);
        }

        MeldOvergeslagen(overgeslagen);
        return results;
    }

    /// <summary>
    /// Van een kaart uit de lijst met veilingen een veiling maken: het einde staat er al op (bij
    /// een kavel moet dat van zijn eigen pagina komen), en het aantal kavels komt waar anders de
    /// prijs staat. Het id krijgt "veiling-" ervoor, zodat het nooit samenvalt met dat van een
    /// kavel - die hebben bij AlleVeilingen een eigen nummering, maar dat is toeval.
    /// </summary>
    private static void MaakVeiling(Listing listing, AngleSharp.Dom.IElement node, AuctionListOptions v)
    {
        listing.IsAuctionGroup = true;
        listing.ExternalId = "veiling-" + listing.ExternalId;
        listing.EndsAt = Services.DetailFetcher.LeesDatum(Pick(node, v.EndDateSelector));

        var cijfers = Regex.Match(Pick(node, v.LotCountSelector), @"\d+");
        if (cijfers.Success && int.TryParse(cijfers.Value, out var aantal)) listing.LotCount = aantal;
    }

    /// <summary>
    /// Een advertentie van een veilinghuis dat op deze site adverteert (zie
    /// <see cref="SiteDefinition.AuctionSellers"/>). Die slaan we over: het is dezelfde kavel als
    /// op de veilingsite zelf, met een bod in plaats van een vraagprijs. Gemeten op 17 september
    /// 2026 was bij "marantz" een kwart van 2dehands en een derde van Marktplaats zo'n advertentie.
    /// </summary>
    private bool VanEenVeilinghuis(Listing listing) =>
        _def.AuctionSellers.Count > 0 &&
        !string.IsNullOrWhiteSpace(listing.Seller) &&
        _def.AuctionSellers.Any(s => string.Equals(s.Trim(), listing.Seller.Trim(), StringComparison.OrdinalIgnoreCase));

    private void MeldOvergeslagen(int aantal)
    {
        if (aantal > 0)
            Services.Log.Write($"{_def.Name}: {aantal} advertentie(s) van " +
                      $"{string.Join(", ", _def.AuctionSellers)} overgeslagen (veilinghuis)");
    }

    /// <summary>
    /// Herkent een vervangregel achter een selector: <c>::replace(oud,nieuw)</c>.
    /// De vorm lijkt op een CSS-pseudo-element, maar bestaat daar niet, dus hij
    /// botst nergens mee.
    /// </summary>
    private static readonly Regex RewritePattern =
        new(@"::replace\(([^,()]*),([^,()]*)\)", RegexOptions.Compiled);

    /// <summary>
    /// Herkent een patroonregel achter een selector: <c>::match(patroon)</c>. Een
    /// reguliere expressie zit vol komma's en haakjes, dus hier wordt alles tot het
    /// láátste haakje genomen — een patroonregel staat dus altijd achteraan.
    /// </summary>
    private static readonly Regex MatchRule =
        new(@"::match\((.*)\)\s*$", RegexOptions.Compiled);

    /// <summary>
    /// Herkent <c>::append(tekst)</c>, helemaal achteraan: plakt iets achter een waarde die niet leeg is.
    /// Subito geeft het adres van een foto zonder formaat, en zonder "?rule=..." erachter antwoordt zijn
    /// fotoserver 400.
    /// </summary>
    private static readonly Regex AppendRule =
        new(@"::append\(([^()]*)\)\s*$", RegexOptions.Compiled);

    /// <summary>Wat er na het uitlezen nog met de waarde gebeurt: vervangen, uitknippen en/of iets erachter plakken.</summary>
    private sealed record Opschoning(List<(string Van, string Naar)> Vervangingen, string Patroon, string Achteraan)
    {
        public string Afgewerkt(string waarde) => waarde.Length > 0 ? waarde + Achteraan : waarde;
    }

    /// <summary>
    /// Splitst de opschoonregels van een selector af, en geeft de kale selector
    /// terug plus wat er achteraf met de waarde moet gebeuren.
    ///
    /// Waarvoor <c>::replace(oud,nieuw)</c> dient: verschillende sites zetten het
    /// formaat van een foto in het pad van de URL. De zoekpagina toont een miniatuur,
    /// maar dezelfde URL met een ander stukje erin geeft de grote versie — bij
    /// AutoScout24 gaat 250x188 (8 kB) zo naar 1024x768 (124 kB), bij eBay s-l500
    /// naar s-l1600, bij Catawiki cw_lot_card_ext naar cw_large en bij AlleVeilingen
    /// _S.webp naar _L.webp. Zonder deze regel konden de selectors enkel een
    /// attribuut uitlezen en was die grote foto onbereikbaar.
    ///
    /// Waarvoor <c>::match(patroon)</c> dient: soms staat het gezochte stuk middenin
    /// een langere tekst, en is er geen apart element voor. AlleVeilingen zet de
    /// plaats als "Rijksweg 2, 9681 Maarkedal, België" — wij willen enkel "Maarkedal"
    /// — en eBay zet het land als "van Nederland" in dezelfde soort regel als de
    /// verzendkosten. Een vervangregel helpt daar niet, want elke keer staat er iets
    /// anders. Wat in groep 1 van het patroon staat, blijft over.
    ///
    /// Meerdere vervangregels achter elkaar mag; ze worden op volgorde toegepast,
    /// en het patroon komt daarna.
    /// </summary>
    private static (string Selector, Opschoning Regels) SplitRewrites(string selector)
    {
        var achteraan = "";
        var plakken = AppendRule.Match(selector);
        if (plakken.Success)
        {
            achteraan = plakken.Groups[1].Value;
            selector = selector.Remove(plakken.Index, plakken.Length);
        }

        var patroon = "";
        var uitknippen = MatchRule.Match(selector);
        if (uitknippen.Success)
        {
            patroon = uitknippen.Groups[1].Value;
            selector = selector.Remove(uitknippen.Index, uitknippen.Length);
        }

        var regels = new List<(string, string)>();

        for (var match = RewritePattern.Match(selector); match.Success; match = RewritePattern.Match(selector))
        {
            regels.Add((match.Groups[1].Value, match.Groups[2].Value));
            selector = selector.Remove(match.Index, match.Length);
        }

        return (selector.Trim(), new Opschoning(regels, patroon, achteraan));
    }

    /// <summary>Patronen die al eens fout bleken; zo staat een kapot sitebestand één keer in het logboek en niet per zoekertje.</summary>
    private static readonly HashSet<string> GemeldePatronen = new();

    private static string ApplyRewrites(string value, Opschoning regels)
    {
        foreach (var (van, naar) in regels.Vervangingen)
            if (van.Length > 0) value = value.Replace(van, naar);

        if (regels.Patroon.Length == 0) return value;

        try
        {
            // Past het patroon niet, dan hoort dit veld hier niet: bij eBay staat er
            // op een advertentiekaart geen land, en dan is leeg beter dan de
            // verzendkosten die toevallig op dezelfde plaats staan.
            var treffer = Regex.Match(value, regels.Patroon, RegexOptions.None, SitePattern.Grens);
            if (!treffer.Success) return "";

            return (treffer.Groups.Count > 1 ? treffer.Groups[1].Value : treffer.Value).Trim();
        }
        catch (RegexMatchTimeoutException)
        {
            SitePattern.Meld($"::match({regels.Patroon}) duurt te lang; de waarde blijft zoals ze was");
            return value;
        }
        catch (ArgumentException ex)
        {
            // Een ongeldig patroon in een sitebestand mag de zoekopdracht niet laten
            // vallen; de waarde blijft dan zoals ze was, en het logboek zegt het.
            lock (GemeldePatronen)
                if (GemeldePatronen.Add(regels.Patroon))
                    Services.Log.Write($"::match({regels.Patroon}) is geen geldig patroon - {ex.Message}");

            return value;
        }
    }

    /// <summary>
    /// Zoals <see cref="ApplyRewrites"/>, maar dan élke treffer van het patroon in plaats van de
    /// eerste. Enkel voor <see cref="PickAll"/>: daar betekent "alles wat past" ook echt alles, en
    /// dat maakt één blok met veel waarden erin bruikbaar.
    ///
    /// Dat is geen randgeval maar de gewone manier waarop sites hun foto's neerzetten: 2dehands
    /// heeft op de pagina van een zoekertje maar één <c>img</c> in de HTML - de rest zet
    /// JavaScript erin - terwijl álle foto's netjes in het <c>application/ld+json</c>-blok staan,
    /// de webstandaard die ook Google leest. Met dit gedrag wijs je dat blok aan en haal je ze er
    /// alle vijf uit; zonder zou je er één krijgen.
    /// </summary>
    private static List<string> ApplyRewritesAll(string value, Opschoning regels)
    {
        foreach (var (van, naar) in regels.Vervangingen)
            if (van.Length > 0) value = value.Replace(van, naar);

        if (regels.Patroon.Length == 0)
            return value.Length > 0 ? new List<string> { value } : new List<string>();

        try
        {
            return Regex.Matches(value, regels.Patroon, RegexOptions.None, SitePattern.Grens)
                        .Select(t => (t.Groups.Count > 1 ? t.Groups[1].Value : t.Value).Trim())
                        .Where(t => t.Length > 0)
                        .ToList();
        }
        catch (RegexMatchTimeoutException)
        {
            SitePattern.Meld($"::match({regels.Patroon}) duurt te lang; de waarde blijft zoals ze was");
            return new List<string> { value };
        }
        catch (ArgumentException ex)
        {
            lock (GemeldePatronen)
                if (GemeldePatronen.Add(regels.Patroon))
                    Services.Log.Write($"::match({regels.Patroon}) is geen geldig patroon - {ex.Message}");

            return new List<string> { value };
        }
    }

    /// <summary>Een ja/nee-veld: tekst als "Gereserveerd" is ja; leeg, "false" en 0 zijn nee.</summary>
    internal static bool ZegtJa(string waarde) =>
        waarde.Trim() is { Length: > 0 } w && w != "0" && !w.Equals("false", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Leest één veld uit. Schrijf "a@href" of "img@src" om een attribuut te nemen
    /// in plaats van de tekst. Hang er "::replace(oud,nieuw)" achter om in de
    /// gevonden waarde nog iets te vervangen, of "::match(patroon)" om er enkel een
    /// stuk uit te knippen — zie <see cref="SplitRewrites"/>.
    /// Laat leeg om het veld over te slaan.
    ///
    /// Zonder patroon is het altijd het eerste element dat past, zoals in CSS. **Mét een
    /// patroon** wordt het eerste element genomen waar dat patroon ook echt op past. Dat
    /// scheelt: op een kavelpagina van AlleVeilingen staat `div[title='Einddatum']` twee
    /// keer — de eerste bevat het kavelnummer (een foutje van de site), pas de tweede de
    /// datum — en bij eBay zien de regel met de verzendkosten en die met het land er
    /// hetzelfde uit. Zo hoef je daar geen bange selector als <c>:last-child</c> voor te
    /// verzinnen die bij de volgende opmaakwijziging omvalt.
    /// </summary>
    private static string Pick(AngleSharp.Dom.IElement node, string selector)
    {
        if (string.IsNullOrWhiteSpace(selector)) return "";

        // Eerst de vervangregels eraf: anders zou het apenstaartje van
        // "img@src::replace(a,b)" de hele staart als attribuutnaam nemen.
        var (kaal, regels) = SplitRewrites(selector);
        selector = kaal;

        string? attribute = null;
        var at = selector.LastIndexOf('@');
        if (at > 0)
        {
            attribute = selector[(at + 1)..];
            selector = selector[..at];
        }

        // Een punt betekent: het resultaat zelf, niet een kind ervan.
        var kandidaten = selector.Trim() == "."
            ? new[] { node }
            : node.QuerySelectorAll(selector).ToArray();

        foreach (var target in kandidaten)
        {
            var waarde = regels.Afgewerkt(
                ApplyRewrites(Regex.Replace(Ruw(target, attribute), @"\s+", " ").Trim(), regels));

            // Zonder patroon telt het eerste element, ook als er niets in staat. Met een
            // patroon betekent leeg "dit is het niet", en mag het volgende geprobeerd worden.
            if (regels.Patroon.Length == 0 || waarde.Length > 0) return waarde;
        }

        return "";
    }

    /// <summary>
    /// Zoals <see cref="Pick"/>, maar dan alles wat past, ontdubbeld en zonder lege. Er is met
    /// opzet maar één plaats waar de notatie van een selector uitgelegd wordt
    /// (<c>@attribuut</c>, <c>::replace</c>, <c>::match</c>), dus dit deelt die uitpakkerij.
    ///
    /// Twee verschillen met <see cref="Pick"/>, en allebei betekenen ze "alles":
    /// élk element dat de selector vindt, en met <c>::match</c> élke treffer binnen zo'n element
    /// in plaats van enkel de eerste (zie <see cref="ApplyRewritesAll"/>).
    /// </summary>
    internal static List<string> PickAll(AngleSharp.Dom.IElement node, string selector)
    {
        var uit = new List<string>();
        if (string.IsNullOrWhiteSpace(selector)) return uit;

        var (kaal, regels) = SplitRewrites(selector);
        selector = kaal;

        string? attribute = null;
        var at = selector.LastIndexOf('@');
        if (at > 0)
        {
            attribute = selector[(at + 1)..];
            selector = selector[..at];
        }

        var kandidaten = selector.Trim() == "."
            ? new[] { node }
            : node.QuerySelectorAll(selector).ToArray();

        var gezien = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var target in kandidaten)
        {
            var ruw = Regex.Replace(Ruw(target, attribute), @"\s+", " ").Trim();

            foreach (var waarde in ApplyRewritesAll(ruw, regels).Select(regels.Afgewerkt))
                if (waarde.Length > 0 && gezien.Add(waarde)) uit.Add(waarde);
        }

        return uit;
    }

    /// <summary>De tekst of het attribuut van één element, nog zonder opschoonregels.</summary>
    private static string Ruw(AngleSharp.Dom.IElement target, string? attribute)
    {
        var value = attribute is null
            ? target.LocalName == "body" ? ZichtbareTekst(target) : target.TextContent
            : target.GetAttribute(attribute) ?? "";

        // Bij lazy loading staat de foto soms in data-src en soms al in src.
        // Is het gevraagde attribuut leeg, dan het andere proberen.
        if (string.IsNullOrWhiteSpace(value) && attribute is not null)
        {
            var fallback = attribute == "data-src" ? "src"
                         : attribute == "src" ? "data-src"
                         : null;

            if (fallback is not null)
                value = target.GetAttribute(fallback) ?? "";
        }

        return value;
    }

    /// <summary>
    /// De tekst van de hele pagina zonder wat er in scripts staat. leboncoin zet al zijn vaste zinnen in een script, ook "Un achat
    /// est en cours sur cet article": met <c>body::match(...)</c> heette daardoor elk zoekertje gereserveerd (28 december 2026).
    /// Wie net wel in de scripts wil zoeken, schrijft <c>.</c> (de hele pagina) of <c>script</c>.
    /// </summary>
    private static string ZichtbareTekst(AngleSharp.Dom.INode node)
    {
        var uit = new System.Text.StringBuilder();
        void Loop(AngleSharp.Dom.INode n)
        {
            foreach (var kind in n.ChildNodes)
            {
                if (kind is AngleSharp.Dom.IText tekst) uit.Append(tekst.Data);
                else if (kind is AngleSharp.Dom.IElement { LocalName: not ("script" or "style" or "template" or "noscript") }) Loop(kind);
            }
        }

        Loop(node);
        return uit.ToString();
    }

    // ---------- JSON ----------

    /// <summary>De eerste foutmelding uit een antwoord zoals {"errors":[{"message":"..."}]}, of niets.</summary>
    private static string ApiFout(JsonElement root)
    {
        try
        {
            if (root.TryGetProperty("errors", out var fouten) && fouten.ValueKind == JsonValueKind.Array &&
                fouten.GetArrayLength() > 0 && fouten[0].TryGetProperty("message", out var bericht))
                return $" (de site zegt: {bericht.GetString()})";

            if (root.TryGetProperty("error", out var fout) && fout.ValueKind == JsonValueKind.String)
                return $" (de site zegt: {fout.GetString()})";
        }
        catch
        {
            // Een foutmelding in een onverwachte vorm: dan zonder.
        }

        return "";
    }

    /// <summary>
    /// De JSON uit een HTML-pagina (<see cref="SiteDefinition.JsonScriptSelector"/>), of de tekst zelf
    /// als het antwoord al JSON is. Staat het blok er niet, dan is dat nooit "niets gevonden", want
    /// deze sites zetten het er ook bij nul zoekertjes op: het is een controlepagina of een vernieuwde site.
    /// </summary>
    private static string JsonUitPagina(SiteDefinition def, string content)
    {
        if (def.AnswersJson() || content.TrimStart() is ['[' or '{', ..]) return content;

        var (selector, regels) = SplitRewrites(def.JsonScriptSelector);
        var blok = ApplyRewrites(new HtmlParser().ParseDocument(content).QuerySelector(selector)?.TextContent ?? "", regels);

        // OLX zet zijn JSON als tekst tussen aanhalingstekens in een script: window.X = "{\"listing\":...}".
        // Dat is JSON in JSON, dus één keer extra uitpakken.
        if (blok.StartsWith('"')) blok = JsonSerializer.Deserialize<string>(blok) ?? "";

        if (!string.IsNullOrWhiteSpace(blok)) return blok;

        // Voorbij de laatste pagina (404) komt er een lege tekst binnen.
        if (content.Length == 0) return "[]";

        ControleerLegePagina(content);
        throw new InvalidOperationException(
            $"heeft geen {selector} met zoekertjes meer op de pagina. Misschien is de site veranderd.");
    }

    private List<Listing> ParseJson(string json, int maxResults)
    {
        var results = new List<Listing>();
        using var doc = JsonDocument.Parse(JsonUitPagina(_def, json));

        if (!TryWalk(doc.RootElement, _def.ItemSelector, out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            // Ontbreekt het pad al bij de eerste stap, dan is dit een ander soort antwoord
            // dan het sitebestand beschrijft - bij Discogs een GraphQL-fout wanneer de
            // opgeslagen zoekopdracht verlopen is. Tot september 2026 gaf dat stil 0
            // resultaten. Ontbreekt pas een dieper stuk, dan kan het een API zijn die een
            // lege lijst weglaat; dat blijft gewoon "niets gevonden".
            var eerste = _def.ItemSelector.Split('.')[0];
            if (doc.RootElement.ValueKind == JsonValueKind.Object && !doc.RootElement.TryGetProperty(eerste, out _))
                throw new InvalidOperationException(
                    "gaf een ander antwoord dan het sitebestand verwacht" + ApiFout(doc.RootElement) +
                    ". Misschien is de site veranderd.");

            return results;
        }

        var overgeslagen = 0;

        foreach (var item in array.EnumerateArray().Take(maxResults))
        {
            var listing = new Listing
            {
                Source = _def.Name,
                Title = Read(item, _def.TitleSelector),
                Description = Read(item, _def.DescriptionSelector),
                Location = MetVerzending(Read(item, _def.LocationSelector)),
                TimeLeft = Read(item, _def.TimeLeftSelector),
                Seller = Read(item, _def.SellerSelector),
                Url = MakeAbsolute(Read(item, _def.UrlSelector))
            };

            if (VanEenVeilinghuis(listing))
            {
                overgeslagen++;
                continue;
            }

            ZetEinde(listing, Read(item, _def.EndDateSelector));
            listing.ShippingCost = InEuro(ParsePrice(Read(item, _def.ShippingSelector)));
            listing.IsReserved = ZegtJa(Read(item, _def.ReservedSelector));
            var priceText = Read(item, _def.PriceSelector);
            listing.PriceLabel = priceText;
            var price = ParsePrice(priceText);
            ZetPrijs(listing, _def.PriceInCents && price.HasValue ? price / 100m : price);

            var image = MakeAbsolute(Read(item, _def.ImageSelector));
            if (!string.IsNullOrEmpty(image)) listing.ImageUrls.Add(image);

            var largeImage = MakeAbsolute(Read(item, _def.LargeImageSelector));
            if (!string.IsNullOrEmpty(largeImage)) listing.LargeImageUrl = largeImage;

            var datumTekst = Read(item, _def.DateSelector);
            if (DateTime.TryParse(datumTekst, out var date)) listing.Date = date;
            else if (Services.ZoekertjeOuderdom.Lees(datumTekst, DateTime.Now) is { } geschat) listing.Date = geschat;

            listing.ExternalId = Identiteit(listing);

            if (!string.IsNullOrWhiteSpace(listing.Title))
                results.Add(listing);
            else
                NoteUntitled(listing);
        }

        MeldOvergeslagen(overgeslagen);
        return results;
    }

    /// <summary>
    /// Volgt een pad als "priceInfo.priceCents" door de JSON heen. Bij een lijst telt het eerste element,
    /// tenzij er staat welk: <c>attribute.[name=PRICE].values</c> neemt het element waarvan "name" gelijk is
    /// aan "PRICE". Zo zetten Willhaben en OLX hun velden neer, in een volgorde die per zoekertje verschilt.
    /// </summary>
    internal static bool TryWalk(JsonElement start, string path, out JsonElement result)
    {
        result = start;
        if (string.IsNullOrWhiteSpace(path)) return false;

        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part is ['[', .., ']'] && part.IndexOf('=') is > 1 and var isgelijk)
            {
                if (result.ValueKind != JsonValueKind.Array) return false;

                var (naam, waarde) = (part[1..isgelijk], part[(isgelijk + 1)..^1]);
                var treffer = result.EnumerateArray().FirstOrDefault(e =>
                    e.ValueKind == JsonValueKind.Object && e.TryGetProperty(naam, out var v) && v.ToString() == waarde);
                if (treffer.ValueKind == JsonValueKind.Undefined) return false;

                result = treffer;
                continue;
            }

            if (result.ValueKind == JsonValueKind.Array)
            {
                // Bij een lijst nemen we het eerste element, bv. de eerste foto.
                var first = result.EnumerateArray().FirstOrDefault();
                if (first.ValueKind == JsonValueKind.Undefined) return false;
                result = first;
            }

            if (result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty(part, out result))
            {
                return false;
            }
        }

        return true;
    }

    private static string Read(JsonElement item, string path)
    {
        // Dezelfde opschoonregels als bij HTML: een JSON-API kan net zo goed een
        // fotoformaat in het pad van de URL zetten, of een plaats met straat erbij.
        var (kaal, regels) = SplitRewrites(path);

        if (!TryWalk(item, kaal, out var value)) return "";

        var tekst = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.ToString(),
            // "reserved": true bij 2dehands. False blijft leeg, zoals een veld dat er niet is.
            JsonValueKind.True => "true",
            JsonValueKind.Array => value.EnumerateArray().FirstOrDefault().ToString(),
            _ => ""
        };

        return regels.Afgewerkt(ApplyRewrites(tekst, regels));
    }

    // ---------- hulpjes ----------

    /// <summary>Haalt een bedrag uit tekst als "€ 1.499,00", "1499", "Bieden".</summary>
    /// <summary>
    /// De prijs uit de tekst van de site. Het lezen zelf staat in <see cref="PriceParser"/>,
    /// want de linkmotor doet precies hetzelfde en die twee waren uit elkaar gegroeid.
    /// </summary>
    private static decimal? ParsePrice(string text) => PriceParser.Parse(text);

    /// <summary>Het exacte einde van een veiling, als de zoekpagina het toont. Dan vervalt de tekst van de site.</summary>
    private static void ZetEinde(Listing listing, string tekst)
    {
        if (Services.DetailFetcher.LeesDatum(tekst) is not { } einde) return;
        listing.EndsAt = einde;
        listing.TimeLeft = "";
    }

    private decimal? InEuro(decimal? bedrag) => Services.ExchangeRates.ToEuro(_def, bedrag);

    /// <summary>
    /// De prijs in euro. Bij een site in een andere munt komt het bedrag van de site zelf voor de plaats
    /// te staan ("450 PLN · Wrocław"): daarover praat je met de verkoper, en zo is te zien dat de
    /// europrijs omgerekend is.
    /// </summary>
    private void ZetPrijs(Listing listing, decimal? bedrag)
    {
        listing.Price = InEuro(bedrag);
        if (bedrag is null || !Services.ExchangeRates.Applies(_def)) return;

        var eigen = $"{bedrag.Value.ToString(bedrag.Value % 1 == 0 ? "N0" : "N2", CultureInfo.GetCultureInfo("nl-BE"))} {_def.Currency.Trim().ToUpperInvariant()}";
        listing.Location = listing.Location.Length > 0 ? $"{eigen} · {listing.Location}" : eigen;
    }

    private string MakeAbsolute(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        if (url.StartsWith("//")) return "https:" + url;
        if (url.StartsWith("http")) return url;
        return _def.BaseUrl.TrimEnd('/') + "/" + url.TrimStart('/');
    }
}