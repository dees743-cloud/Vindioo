using Vindioo.Models;
using Vindioo.Sources;

namespace Vindioo.Services;

/// <summary>Wat één keer draaien van een zoekopdracht opleverde.</summary>
public class SearchOutcome
{
    /// <summary>Alles wat er gevonden is, na de filters en de verfijning.</summary>
    public List<Listing> All { get; } = new();

    /// <summary>
    /// Wat er bij deze beurt voor het eerst bij was: daarover gaat de melding. Niet hetzelfde
    /// als <see cref="Listing.IsNew"/>, dat zegt of je het al bekeken hebt - dat kan ook iets
    /// zijn wat een vorige beurt vond.
    /// </summary>
    public List<Listing> New { get; } = new();

    /// <summary>
    /// Waarover een melding hoort te vertrekken: <see cref="New"/>, zonder de sites waarvan dit
    /// de eerste geslaagde beurt is. Bij zo'n eerste beurt is alles "nieuw", ook wat er al
    /// maanden staat - dat is het vertrekpunt en geen nieuws. Zie <see cref="FirstRunSites"/>.
    /// </summary>
    public List<Listing> ToReport { get; } = new();

    /// <summary>De sites die deze beurt voor het eerst lukten met dit zoekwoord.</summary>
    public List<string> FirstRunSites { get; } = new();

    /// <summary>Wat er misliep, als één regel per probleem: "site: melding".</summary>
    public List<string> Errors { get; } = new();

    /// <summary>Dezelfde fouten per site, voor de zoekopdracht zelf (zie <see cref="SavedSearch.LastErrors"/>).</summary>
    public Dictionary<string, string> SiteErrors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// De sites die bij deze beurt voor de tweede keer op rij mislukten. Daarover
    /// hoort een melding te komen; zie <see cref="SavedSearch.RecordRun"/>.
    /// </summary>
    public List<string> JustBroken { get; } = new();

    /// <summary>
    /// De sites die dit zoekwoord niet kennen - AutoScout24 bij elk woord dat geen automerk
    /// is. Zie <see cref="Vindioo.Sources.UnsupportedQueryException"/>.
    ///
    /// Ze staan ook in <see cref="SiteErrors"/>, zodat je op hun tab leest waarom er niets
    /// kwam, maar ze tellen <b>niet</b> als mislukking: niet in de regel onderaan, en niet in
    /// <see cref="SavedSearch.RecordRun"/>. Dezelfde aanpak als bij een brugsite die
    /// overgeslagen werd en bij een site die niet meer bestaat.
    ///
    /// Op één geval na: een site die de vorige beurt nog tien of meer gaf en nu 404
    /// antwoordt, is haar zoekwoord niet ineens vergeten. Die telt wél als mislukking, want
    /// dan is er waarschijnlijk iets stuk aan haar zoek-URL (zie <see cref="SavedSearch.VerdachtLeeg"/>).
    /// </summary>
    public List<string> QueryNotSupported { get; } = new();

    /// <summary>Hoe het klaarzetten van de brug afliep; Ready wanneer er geen brugsite meedeed.</summary>
    public BridgeStatus Bridge { get; set; } = BridgeStatus.Ready;

    /// <summary>Hoeveel zoekertjes elke site gaf, ook 0; zie <see cref="SavedSearch.LastCounts"/>.</summary>
    public Dictionary<string, int> SiteCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Waarom er helemaal niet gezocht is (geen site aangevinkt, geen zoekterm), of null
    /// wanneer er wel gezocht werd. Dan is een lege lijst geen uitkomst, en mag ze de vorige
    /// resultaten niet vervangen.
    /// </summary>
    public string? NotRunReason { get; set; }

    /// <summary>
    /// De sites die wel zoekertjes gaven, maar waar plots een prijs, titel, foto of link aan
    /// ontbreekt, met de waarschuwing erbij (<see cref="FieldCheck"/>).
    ///
    /// Los van <see cref="SiteErrors"/>, en met opzet: de site is niet mislukt, haar resultaten
    /// zijn er. Als fout zou ze ook meetellen voor <see cref="SiteRepair"/>, en dat kost geld.
    /// </summary>
    public Dictionary<string, string> FieldWarnings { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>De sites uit <see cref="FieldWarnings"/> waarover nu een melding hoort te komen.</summary>
    public List<string> FieldsToReport { get; } = new();
}

/// <summary>
/// Eén site is klaar (23 september 2026, de derde stap naar één zoeklus). Het scherm zet daarmee
/// de teller op haar tab, de tijd in de statusregel en een eventuele fout op het
/// waarschuwingsteken - en dat meteen, niet pas wanneer de hele beurt klaar is.
///
/// Ook een site die helemaal niet gezocht heeft, komt hier langs: een brugsite die overgeslagen
/// werd omdat de brug niet werkt, en een aangevinkte site die niet meer bestaat. Zonder dat zou
/// het scherm die stil laten vallen, en dat is precies waar de vangnetten van 3c over gaan.
/// </summary>
/// <param name="Site">De naam van de site, zoals ze op haar tab staat.</param>
/// <param name="Aantal">Hoeveel zoekertjes ze gaf; 0 bij een fout.</param>
/// <param name="Duur">Hoelang die site erover deed.</param>
/// <param name="Fout">De melding in gewone taal, of null wanneer het lukte.</param>
public record SiteKlaar(string Site, int Aantal, TimeSpan Duur, string? Fout);

/// <summary>
/// Voert een <see cref="SavedSearch"/> uit zonder ook maar iets van het scherm
/// nodig te hebben. Dat is de kern van het automatisch zoeken: dezelfde code
/// draait of je nu op het vergrootglas klikt of de app in het systeemvak staat.
///
/// Sinds 23 september 2026 is dit de enige plaats waar gezocht wordt. Het hoofdscherm had zijn
/// eigen lus, want het wil resultaten tonen zodra ze binnenkomen, maar dan moest elke regel twee
/// keer geschreven worden - en dat gaf stille verschillen tussen zelf zoeken en een geplande
/// beurt. Wat het scherm nodig had om mee te kunnen, staat in de parameters:
/// <c>delivered</c> met <c>tussentijds</c>, <c>siteKlaar</c>, <c>slotGenomen</c> en
/// <c>logNaam</c>.
///
/// <see cref="Gate"/> laat er maar één tegelijk zoeken: de brug heeft één wachtrij, en twee
/// Playwright-sessies op hetzelfde browserprofiel botsen. <see cref="RunInLanesAsync"/> bepaalt
/// welke sites binnen één beurt tegelijk mogen.
/// </summary>
public class SearchRunner
{
    /// <summary>
    /// Er mag er maar één tegelijk zoeken. Ook het hoofdscherm neemt dit slot,
    /// zodat een geplande zoekopdracht niet dwars door een handmatige loopt.
    /// </summary>
    public static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly SiteStore _store;
    private readonly HistoryStore _history;

    /// <summary>
    /// De sites waarmee deze lus werkt. De planner heeft ze nodig voor <see cref="PriceAlert"/>:
    /// die leest de pagina van een favoriet, en dat gaat via het sitebestand.
    /// </summary>
    internal IReadOnlyList<SiteDefinition> Sites => _store.Sites;

    public SearchRunner(SiteStore store, HistoryStore history)
    {
        _store = store;
        _history = history;
    }

    /// <summary>
    /// Doorzoekt sites in drie rijstroken die tegelijk lopen:
    ///
    ///   - de rechtstreekse sites, allemaal samen: ze delen niets;
    ///   - de browsersites, na elkaar: ze delen één Chrome met één profiel;
    ///   - de brugsites, na elkaar: de brug heeft één wachtrij.
    ///
    /// Binnen een rijstrook blijft het na elkaar, maar een browsersite en een brugsite
    /// hebben niets met elkaar te maken. Tot september 2026 wachtten ze toch op elkaar,
    /// en toen duurde "marantz" over acht sites 53,7 seconden; met rijstroken zo'n 27.
    ///
    /// <paramref name="work"/> moet zijn eigen fouten opvangen: een site die mislukt,
    /// mag de andere rijstroken niet laten vallen.
    /// </summary>
    public static Task RunInLanesAsync<T>(IReadOnlyCollection<T> items, Func<T, SiteDefinition> def,
                                          Func<T, Task> work)
    {
        var rechtstreeks = items.Where(i => !IsBridgeSite(def(i)) && !IsBrowserSite(def(i))).ToList();
        var browser = items.Where(i => IsBrowserSite(def(i))).ToList();
        var brug = items.Where(i => IsBridgeSite(def(i))).ToList();

        return Task.WhenAll(
            Task.WhenAll(rechtstreeks.Select(work)),
            NaElkaarAsync(browser, work),
            NaElkaarAsync(brug, work));
    }

    private static bool IsBridgeSite(SiteDefinition def) => def.UseBridge;

    /// <summary>
    /// Gebruikt deze site de gedeelde Chrome van Playwright? De linkmotor doet dat
    /// altijd, ook als het vinkje "browser" in het bestand vergeten is.
    /// </summary>
    private static bool IsBrowserSite(SiteDefinition def) =>
        !def.UseBridge && (def.NeedsBrowser || def.Engine == SiteEngine.LinkText);

    private static async Task NaElkaarAsync<T>(IEnumerable<T> items, Func<T, Task> work)
    {
        foreach (var item in items) await work(item);
    }

    /// <summary>
    /// Draait de zoekopdracht: elke aangevinkte site af, de resultaten
    /// samenvoegen, de verfijning toepassen en bepalen wat er nieuw is.
    /// </summary>
    /// <param name="markSeen">
    /// Onthouden dat deze resultaten gezien zijn. Bij een echte beurt hoort dat
    /// te gebeuren; bij een proefdraai (de knop "Nu uitvoeren" in de
    /// instellingen) niet, anders is alles de volgende keer plots niet nieuw meer.
    /// </param>
    /// <param name="delivered">
    /// Krijgt na elke site de zoekertjes die die site nieuw aanbracht, met
    /// IsNew al ingevuld. Zo kan het scherm ze tonen terwijl de
    /// volgende site nog bezig is. Wordt aangeroepen op de draad waarop deze
    /// methode loopt — bij de planner is dat de schermdraad.
    /// </param>
    /// <summary>
    /// Een zoekopdracht die niet kan draaien, toch als "gedraaid" noteren. Zonder dat
    /// tijdstip blijft ze voor de planner altijd aan de beurt: hij neemt de eerste die aan
    /// de beurt is, dus elke halve minuut weer deze, en de zoekopdrachten na haar in de
    /// lijst draaiden nooit meer. Zo gaat het nu één keer per schema mis, met de reden in
    /// de statusregel en het logboek.
    /// </summary>
    private SearchOutcome NietUitgevoerd(SavedSearch search, bool markSeen, SearchOutcome outcome, string reden,
                                         string logNaam, IReadOnlyList<string>? verdwenen = null)
    {
        outcome.NotRunReason = reden;
        outcome.Errors.Add(reden);
        Log.Write($"{logNaam}: '{search.Name}' niet uitgevoerd - {reden}");

        // Bij "Nu uitvoeren" in het venster van de zoekopdracht (markSeen uit) is het een
        // proefbeurt, en die verzet het schema niet. Een zoekopdracht zonder Id is niet
        // bewaard en heeft geen rij om in te schrijven (zie RunAsync).
        if (markSeen && search.Id > 0)
        {
            // De teller blijft staan: wat je nog niet bekeek, is door deze mislukte beurt
            // niet minder nieuw geworden.
            _history.SetLastRun(search.Id, DateTime.Now, search.NewCount);
            search.LastRun = DateTime.Now;

            // Verdwenen sites tellen als mislukte beurt: zo komt er na twee keer een melding.
            if (verdwenen is { Count: > 0 })
            {
                outcome.JustBroken.AddRange(search.RecordRun(verdwenen, outcome.SiteErrors));
                _history.Update(search);
            }
        }

        return outcome;
    }

    /// <param name="tussentijds">
    /// Ook doorgeven wat er binnenkomt terwijl een site nog bezig is - per pagina, en bij de brug
    /// zelfs terwijl de pagina laadt - in plaats van pas wanneer die site helemaal klaar is. Enkel
    /// zinvol wanneer iemand meekijkt: het scherm toont dan de eerste zoekertjes na een seconde in
    /// plaats van na een site. Staat het uit, dan vraagt de app de brug ook niet om tussentijdse
    /// versies, en dat scheelde in september 2026 111 van de 159 miljoen gekopieerde tekens.
    /// De planner weet het van het scherm, via <see cref="SearchScheduler.WordtGetoond"/>.
    /// </param>
    /// <param name="siteKlaar">
    /// Krijgt per site te horen dat ze klaar is, met haar aantal, haar tijd en haar fout (zie
    /// <see cref="SiteKlaar"/>). Zo kan het scherm de tab meteen bijwerken in plaats van te
    /// wachten tot de hele beurt klaar is. Wordt, net als <paramref name="delivered"/>,
    /// aangeroepen op de draad waarop deze methode loopt.
    /// </param>
    /// <param name="slotGenomen">
    /// De aanroeper heeft <see cref="Gate"/> al genomen en geeft het zelf weer vrij. Dat doet het
    /// hoofdscherm: het wil de statusregel al op "wachten tot de zoekopdracht op de achtergrond
    /// klaar is" kunnen zetten, en het houdt het slot vast tot de resultaten bewaard zijn, zodat
    /// de volgende zoekopdracht nooit tegelijk in de databank schrijft.
    /// </param>
    /// <param name="logNaam">
    /// Waarmee de regels in het logboek beginnen: "planner" voor een geplande beurt, "zoeken"
    /// wanneer je zelf op het vergrootglas klikt. Dezelfde code, maar in het logboek wil je kunnen
    /// zien wie er aan het werk was.
    /// </param>
    /// <param name="bladeren">
    /// Niet zoeken maar bladeren, en wat: kavels in een volgorde, de lijst met veilingen of de
    /// kavels van één veiling (<see cref="BrowseRequest"/>). Zonder zoekwoord, langs
    /// <see cref="IBrowsableSource.BrowseAsync"/>. Enkel de sites die het kunnen
    /// (<see cref="SiteDefinition.CanBrowse"/>, <see cref="SiteDefinition.CanBrowseAuctions"/>)
    /// doen mee. Door dezelfde lus als zoeken, zodat de filters, het slot, de stopknop en het
    /// tonen gewoon meewerken. Null: gewoon zoeken.
    /// </param>
    public async Task<SearchOutcome> RunAsync(SavedSearch search, bool markSeen = true,
                                              IProgress<string>? status = null,
                                              Action<IReadOnlyList<Listing>>? delivered = null,
                                              bool tussentijds = false,
                                              Action<SiteKlaar>? siteKlaar = null,
                                              bool slotGenomen = false,
                                              string logNaam = "planner",
                                              BrowseRequest? bladeren = null,
                                              CancellationToken ct = default)
    {
        var outcome = new SearchOutcome();

        // Een zoekopdracht zonder Id is niet bewaard: zo zoekt het zoekscherm los, met enkel
        // wat er op dat moment op het scherm staat (23 september 2026, de tweede stap naar één
        // zoeklus). Dan is er geen rij in de databank om in te schrijven, en bestaat "nieuw"
        // niet: dat gaat over wat je bij díe zoekopdracht nog niet bekeek. Zonder deze regel
        // zou alles als nieuw gemarkeerd worden, want wat niet in "al gezien" staat, is nieuw.
        var bewaard = search.Id > 0;
        var onthouden = markSeen && bewaard;

        // Een jacht zoekt op alles wat er is, dus ook op een site die er later bijkwam.
        var bijgekomen = RetroPc.AddNewSites(search, _store.Sites);
        if (bijgekomen.Count > 0)
            Log.Write($"{logNaam}: doet voortaan mee met '{search.Name}': {string.Join(", ", bijgekomen)}");

        var gekozen = search.SiteSettings
            .Where(s => s.Enabled)
            .Select(s => (Setting: s, Def: _store.Sites.FirstOrDefault(
                d => string.Equals(d.Name, s.Site, StringComparison.OrdinalIgnoreCase))))
            .ToList();

        var werk = gekozen
            .Where(p => p.Def is not null)
            .Select(p => (p.Setting, Def: p.Def!))
            .ToList();

        // Aangevinkt, maar niet meer in Sites beheren: verwijderd, of een bestand met een
        // andere naam. Vroeger viel zo'n site stil weg; nu is het een fout van die site, en
        // na twee beurten een melding.
        var verdwenen = gekozen.Where(p => p.Def is null).Select(p => p.Setting.Site).ToList();
        const string verdwenenMelding = "bestaat niet meer in Sites beheren (verwijderd of hernoemd).";

        foreach (var site in verdwenen)
        {
            outcome.SiteErrors[site] = verdwenenMelding;
            outcome.Errors.Add($"{site}: {verdwenenMelding}");

            // Ze heeft geen tab meer, maar wie meekijkt mag weten dat ze eruit ligt.
            siteKlaar?.Invoke(new SiteKlaar(site, 0, TimeSpan.Zero, verdwenenMelding));
        }

        if (werk.Count == 0)
            return NietUitgevoerd(search, markSeen, outcome, verdwenen.Count > 0
                ? $"de aangevinkte site{(verdwenen.Count > 1 ? "s bestaan" : " bestaat")} niet meer: {string.Join(", ", verdwenen)}"
                : "geen site aangevinkt", logNaam, verdwenen);

        // Bladeren: enkel de sites die een bladerURL hebben. Een andere regel dan zoeken zonder
        // zoekterm, want dat is iets anders - daar bepalen de filters wat je krijgt, hier de
        // volgorde van de site.
        if (bladeren is not null)
        {
            bool Kan(SiteDefinition d) => bladeren.OverVeilingen ? d.CanBrowseAuctions() : d.CanBrowse();

            var kanNiet = werk.Where(p => !Kan(p.Def)).Select(p => p.Setting.Site).ToList();
            werk = werk.Where(p => Kan(p.Def)).ToList();

            if (werk.Count == 0)
                return NietUitgevoerd(search, markSeen, outcome,
                    "geen van de gekozen sites kan bladeren", logNaam);

            if (kanNiet.Count > 0)
                Log.Write($"{logNaam}: kan niet bladeren, overgeslagen: {string.Join(", ", kanNiet)}");
        }
        // Zonder zoekterm blijven enkel de sites over die op filters alleen kunnen
        // zoeken (AutoScout24). Dezelfde regel als in het hoofdscherm, want een
        // zoekopdracht moet hetzelfde doen of je nu kijkt of niet.
        else if (string.IsNullOrWhiteSpace(search.Query))
        {
            var overgeslagen = werk.Where(p => !p.Def.AllowsEmptyQuery).Select(p => p.Setting.Site).ToList();
            werk = werk.Where(p => p.Def.AllowsEmptyQuery).ToList();

            if (werk.Count == 0)
                return NietUitgevoerd(search, markSeen, outcome,
                    "geen zoekterm, en geen enkele aangevinkte site kan zoeken op filters alleen", logNaam);

            if (overgeslagen.Count > 0)
                Log.Write($"{logNaam}: geen zoekterm, overgeslagen: {string.Join(", ", overgeslagen)}");
        }

        // Een fout bij een site. De rijstroken lopen tegelijk, dus onder een slot.
        void Fout(string site, string melding)
        {
            lock (outcome)
            {
                outcome.SiteErrors[site] = melding;
                outcome.Errors.Add($"{site}: {melding}");
            }
        }

        if (!slotGenomen) await Gate.WaitAsync(ct);

        // Alle browsersites van deze beurt delen één Chrome.
        using var browserLease = BrowserPool.Lease();

        try
        {
            Log.Write($"{logNaam}: '{search.Name}' gestart op {werk.Count} site(s)");

            // Sites via de brug hebben een draaiende Chrome nodig. Werkt de brug niet,
            // dan slaan we die sites meteen over: anders wacht elke brugsite nog
            // anderhalve minuut op een antwoord waarvan al vaststaat dat het niet komt.
            if (werk.Any(p => p.Def.UseBridge))
            {
                status?.Report("Chrome klaarzetten voor de brug...");

                // De meldingen onderweg gaan mee naar de statusregel: dit kan dertig seconden
                // duren, en dan hoort er te staan waarop gewacht wordt.
                outcome.Bridge = await ChromeLauncher.EnsureBridgeAsync(TimeSpan.FromSeconds(30), status);

                if (outcome.Bridge != BridgeStatus.Ready)
                {
                    var reden = "overgeslagen, " + ChromeLauncher.Describe(outcome.Bridge);

                    foreach (var (setting, _) in werk.Where(p => p.Def.UseBridge))
                    {
                        Fout(setting.Site, reden);
                        Log.Write($"{logNaam}: {setting.Site} {reden}");

                        // Ook een site die niet eens gezocht heeft, hoort op het scherm te komen.
                        siteKlaar?.Invoke(new SiteKlaar(setting.Site, 0, TimeSpan.Zero, reden));
                    }
                }
            }

            // Per sleutel één zoekertje. Latere leveringen van dezelfde site
            // vullen aan wat nog ontbrak, net als in het hoofdscherm.
            var gevonden = new Dictionary<string, Listing>();

            // Vooraf ophalen en niet pas op het einde: elke site geeft zijn
            // zoekertjes meteen door, en dan moet al vaststaan wat nieuw is.
            var eerderGezien = bewaard ? _history.GetSeen(search.Id) : new Dictionary<string, DateTimeOffset>();
            if (bewaard) search.LastViewed = _history.GetLastViewed(search.Id);

            DateTimeOffset? EerstGezien(Listing l) =>
                eerderGezien.TryGetValue(l.Key, out var t) ? t : null;

            // Bij een jacht (SavedSearch.IsHunt): welke zoekwoorden deze beurt lukten, en welke
            // zoekertjes via een zoekwoord kwamen dat al eerder lukte. Enkel over die laatste
            // komt er een melding; zie ToReport.
            var jachtGelukt = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var viaGekendWoord = new HashSet<string>();

            // Het groene label van wat al als koopje gemeld is, meteen mee op de kaart (RetroWatch).
            var koopjes = search.IsHunt ? _history.GetBargains() : new();

            // De jacht op muziek en film heeft haar eigen zoekwoorden en oordeel, uit wat er verkocht is.
            var media = search is { IsHunt: true, HuntKind: HuntKind.Media } ? new MediaHunt(_history) : null;

            // Haalt alle zoekwoorden van deze beurt op bij één site. Na elk zoekwoord wordt
            // geleverd wat de moeite is, zodat een site die halverwege weigert niet alles
            // meeneemt. Geeft alles terug wat er binnenkwam, ook de ruis: de veldcontrole en het
            // ijkpunt meten de site, en niet het oordeel.
            var leverdeOp = search.IsHunt && media is null ? _history.GetProductiveTerms() : null;

            async Task<List<Listing>> JaagAsync(ISearchSource bron, SiteDefinition def, SearchFilters filters,
                                                Action<IReadOnlyList<Listing>> lever)
            {
                var gedaan = search.HuntTermsDone.GetValueOrDefault(def.Name) ?? new();
                var gelukt = new List<string>();
                var alles = new Dictionary<string, Listing>();
                Exception? eersteFout = null;

                lock (jachtGelukt) jachtGelukt[def.Name] = gelukt;

                foreach (var woord in media?.TermsForTurn(def, gedaan) ?? RetroPc.TermsForTurn(def, gedaan, leverdeOp))
                {
                    ct.ThrowIfCancellationRequested();
                    status?.Report($"{def.Name}: {woord}...");

                    // Even wachten tussen twee zoekwoorden: dertien verzoeken in één ruk aan
                    // dezelfde site is geen beleefd bezoek.
                    if (alles.Count > 0 || gelukt.Count > 0) await Task.Delay(500, ct);

                    // Spellen staan niet in de rubriek Computers. Prijs en postcode blijven gelden.
                    var filtersVoorWoord = woord != RetroGames.SearchTerm ? filters : new SearchFilters
                    {
                        PriceMin = filters.PriceMin, PriceMax = filters.PriceMax,
                        Postcode = filters.Postcode, RadiusKm = filters.RadiusKm
                    };

                    List<Listing> binnen;
                    try
                    {
                        binnen = await bron.SearchAsync(woord, Math.Min(RetroPc.PerTerm, def.ResultLimit()),
                                                        filtersVoorWoord, null, ct);
                    }
                    // Een site met een vaste zoeklijst kent sommige woorden niet. Dat is geen storing: het
                    // woord is aan de beurt geweest, en de andere gaan door.
                    catch (UnsupportedQueryException) when (search.IsHunt)
                    {
                        lock (jachtGelukt) gelukt.Add(woord);
                        continue;
                    }
                    // Eén zoekwoord mag mislukken, bij een tweede stopt de site voor deze beurt.
                    // Zonder die ene kans zou een woord dat een site nooit aankan, elke beurt
                    // vooraan staan en alle andere tegenhouden.
                    catch (Exception ex) when (!ct.IsCancellationRequested && eersteFout is null)
                    {
                        eersteFout = ex;
                        Log.Write($"{logNaam}: {def.Name} mislukte voor '{woord}': {ex.Message}");
                        continue;
                    }

                    foreach (var l in binnen)
                    {
                        l.Title = RetroPc.FullTitle(l.Title, l.Url);
                        alles.TryAdd(l.Key, l);
                    }

                    // Een gewild stuk is altijd goed: "Roland sound canvas sc 88" zegt nergens dat het bij een pc hoort.
                    // Bij muziek en film moet het zoekwoord er al op staan: van "horror vhs" noemt de titel enkel de film.
                    if (media is not null) foreach (var l in binnen) l.HuntTerm = woord;

                    var goed = media is not null ? binnen.Where(l => media.IsWorthwhile(l, def)).ToList() : binnen.Where(l => RetroPc.Judge(l.Title, l.Description) is not null ||
                                                RetroValue.Recognise(l.Title) is not null ||
                                                RetroGames.Recognise(l.Title, l.Description) is not null).ToList();

                    foreach (var l in goed) (l.HuntTerm, l.HuntFoundAt) = (woord, DateTime.Now);

                    if (gedaan.Contains(woord))
                        lock (viaGekendWoord) viaGekendWoord.UnionWith(goed.Select(l => l.Key));

                    lock (jachtGelukt) gelukt.Add(woord);
                    lever(goed);
                }

                if (gelukt.Count == 0 && eersteFout is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(eersteFout);

                return alles.Values.ToList();
            }

            var uitTeVoeren = werk
                .Where(p => outcome.Bridge == BridgeStatus.Ready || !p.Def.UseBridge)
                .ToList();

            // De veldcontrole: hebben de zoekertjes van deze site nog een prijs, titel, foto en
            // link? Enkel op wat er toch al binnen is, dus zonder een verzoek extra.
            void ControleerVelden(SiteDefinition def, ISearchSource bron, List<Listing> resultaten)
            {
                // De samengevoegde versie, want die staat op het scherm: bij Catawiki komt de
                // prijs soms pas met een latere levering van dezelfde pagina mee (MergeFrom).
                List<Listing> samen;
                lock (gevonden)
                    samen = resultaten.Select(l => gevonden.GetValueOrDefault(l.Key, l)).ToList();

                // Een kaart die eerst nog geen titel had en later wel, is niet weggevallen.
                var metTitel = samen.Select(l => l.ExternalId).ToHashSet();
                var zonderTitel = (bron as IUntitledReporter)?.UntitledIds.Count(id => !metTitel.Contains(id)) ?? 0;

                var meting = FieldCheck.Record(_history, def, samen, zonderTitel);
                if (meting is null || meting.Warning.Length == 0) return;

                lock (outcome) outcome.FieldWarnings[def.Name] = meting.Warning;
            }

            await RunInLanesAsync(uitTeVoeren, p => p.Def, async p =>
            {
                var (setting, def) = p;

                ct.ThrowIfCancellationRequested();
                status?.Report($"{setting.Site} doorzoeken...");

                // Wat er binnenkomt samenvoegen en doorgeven. Wordt tijdens het ophalen
                // aangeroepen (per pagina, als er iemand meekijkt) en op het einde met alles
                // van deze site; wat al binnen was, komt er niet twee keer in.
                void Lever(IReadOnlyList<Listing> binnen)
                {
                    var vers = new List<Listing>();

                    // De rijstroken komen hier samen. Bij de planner lopen ze allemaal
                    // verder op de schermdraad, maar een slot kost niets en maakt het
                    // ook veilig wanneer iemand deze methode van elders aanroept.
                    lock (gevonden)
                    {
                        foreach (var listing in binnen)
                        {
                            if (gevonden.TryGetValue(listing.Key, out var bestaand))
                            {
                                bestaand.MergeFrom(listing);
                                continue;
                            }

                            listing.BargainText = koopjes.GetValueOrDefault(listing.Key, "");
                            gevonden[listing.Key] = listing;
                            vers.Add(listing);
                        }
                    }

                    if (delivered is null || vers.Count == 0) return;

                    // De vlaggen nu al zetten, met dezelfde regels als op het einde. IsNew
                    // meldt geen wijziging aan het scherm: een kaart leest hem één keer, bij
                    // het tekenen. Achteraf zetten is dus te laat — dan verschijnt het
                    // NIEUW-label nooit.
                    foreach (var listing in vers)
                    {
                        listing.IsNew = bewaard &&
                                        search.IsUnviewed(EerstGezien(listing)) &&
                                        search.Matches(listing) &&
                                        BinnenPrijs(search, listing);
                    }

                    delivered(vers);
                }

                // Buiten de try: ook een mislukte site heeft een tijd, en die hoort op het scherm.
                var start = DateTime.Now;

                try
                {
                    var bron = SourceFactory.Create(def);

                    // Enkel wanneer iemand meekijkt: zonder melder vraagt de app de brug ook
                    // geen tussentijdse versies (zie de parameter tussentijds).
                    var melder = tussentijds && delivered is not null
                        ? new Progress<List<Listing>>(Lever)
                        : null;

                    var resultaten = search.IsHunt
                        ? await JaagAsync(bron, def, setting.ToFilters(), Lever)
                        : bladeren is not null && bron is IBrowsableSource blader
                        ? await blader.BrowseAsync(def.ResultLimit(), setting.ToFilters(), melder, bladeren, ct)
                        : await bron.SearchAsync(search.Query, def.ResultLimit(), setting.ToFilters(), melder, ct);

                    lock (outcome) outcome.SiteCounts[setting.Site] = resultaten.Count;

                    // Niet bij een jacht, want die gebruikt elke beurt andere zoekwoorden: 0 voor "3dfx" na
                    // 40 voor "pentium" zegt niets over de site.
                    var verdacht = search.IsHunt
                        ? null
                        : search.VerdachtLeeg(setting.Site, resultaten.Count);

                    if (verdacht is not null)
                    {
                        Fout(setting.Site, verdacht);
                        Log.Write($"{logNaam}: {setting.Site} {verdacht}");
                    }

                    // Bij een jacht is wat de moeite is al geleverd, per zoekwoord.
                    if (!search.IsHunt) Lever(resultaten);

                    // Niet bij bladeren: dat is een ander soort lijst (de nieuwste kavels, of
                    // hele veilingen), en die zou het normaal van het zoeken verschuiven.
                    if (bladeren is null) ControleerVelden(def, bron, resultaten);

                    Log.Write($"{logNaam}: {setting.Site} gaf {resultaten.Count} resultaten " +
                              $"in {(DateTime.Now - start).TotalSeconds:F1}s");

                    siteKlaar?.Invoke(new SiteKlaar(setting.Site, resultaten.Count, DateTime.Now - start, verdacht));
                }
                // Enkel doorgooien als de zoekopdracht zelf gestopt wordt. Een time-out van
                // HttpClient is óók een OperationCanceledException, en die gooide vroeger de hele
                // beurt om: de resultaten van de andere sites gingen verloren, het tijdstip werd
                // niet bewaard, en de planner nam dezelfde zoekopdracht bij elke tik opnieuw.
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                // Deze site kan met dit zoekwoord niets aanvangen. Dat is een antwoord en geen
                // mislukking, dus het komt wel op haar tab maar telt nergens als fout mee.
                //
                // TENZIJ diezelfde site de vorige beurt nog tien of meer gaf. Een 404 komt er
                // namelijk ook als het pad in haar sitebestand niet meer klopt: de site haalt
                // een stuk uit haar zoek-URL weg, en vanaf dan "kent ze het zoekwoord niet".
                // Zonder deze toets valt ze stil uit elke bewaarde zoekopdracht - geen fout,
                // geen waarschuwingsteken op de kaart, nooit een melding, enkel een zinnetje
                // op haar eigen tab waar je niet kijkt als je niets mist. Dat is precies het
                // stille falen waar VerdachtLeeg ooit voor gebouwd is, langs een nieuwe deur.
                catch (UnsupportedQueryException nvt)
                {
                    // Het oordeel komt uit VerdachtLeeg, zodat de drempel op één plaats staat.
                    // De tekst is hier wel een andere: "vond niets" dekt een 404 niet.
                    if (search.VerdachtLeeg(setting.Site, 0) is not null)
                    {
                        var melding = $"{nvt.Message} Dat is verdacht: de vorige beurt gaf er " +
                                      $"{search.LastCounts.GetValueOrDefault(setting.Site)}. " +
                                      "Waarschijnlijk klopt haar zoek-URL niet meer; probeer ze " +
                                      "in Sites beheren met Testen.";

                        Fout(setting.Site, melding);
                        Log.Write($"{logNaam}: {setting.Site} {melding}");
                        siteKlaar?.Invoke(new SiteKlaar(setting.Site, 0, DateTime.Now - start, melding));
                    }
                    else
                    {
                        lock (outcome)
                        {
                            outcome.SiteErrors[setting.Site] = nvt.Message;
                            outcome.QueryNotSupported.Add(setting.Site);

                            // Nul wordt het nieuwe ijkpunt, net als bij een lege lijst. Dat is
                            // de rem: na drie verdachte beurten wordt "niets" aanvaard, en
                            // zonder deze regel zou de waarschuwing eeuwig blijven wippen
                            // tussen verdacht en aanvaard.
                            outcome.SiteCounts[setting.Site] = 0;
                        }

                        Log.Write($"{logNaam}: {setting.Site} {nvt.Message}");
                        siteKlaar?.Invoke(new SiteKlaar(setting.Site, 0, DateTime.Now - start, nvt.Message));
                    }
                }
                catch (Exception ex)
                {
                    var melding = FriendlyError.Describe(ex);

                    Fout(setting.Site, melding);
                    Log.Write($"{logNaam}: {setting.Site} mislukte - {ex.Message}");

                    siteKlaar?.Invoke(new SiteKlaar(setting.Site, 0, DateTime.Now - start, melding));
                }
            });

            // Waarover er een melding hoort te komen: twee verdachte metingen op rij, en nog
            // niets verstuurd. Versturen doet de planner; zelf zoeken stuurt nooit iets.
            foreach (var site in outcome.FieldWarnings.Keys)
            {
                try
                {
                    if (FieldCheck.ShouldReport(_history.GetFieldMeasurements(site))) outcome.FieldsToReport.Add(site);
                }
                catch (Exception ex)
                {
                    Log.Write($"veldcontrole: de metingen van {site} zijn onleesbaar - {ex.Message}");
                }
            }

            // Elke site krijgt per beurt maar enkele zoekwoorden. Wat de andere woorden eerder
            // vonden, hoort te blijven staan tot dat woord opnieuw aan de beurt was: anders toonde
            // de lijst na een uur geen enkele geluidskaart van leboncoin meer, koopje of niet.
            if (search.IsHunt && bewaard)
            {
                var blijft = _history.GetOutcome(search.Id).Where(l =>
                    werk.FirstOrDefault(p => p.Def.Name == l.Source).Def is { } def &&
                    (media?.Stays(l, def, jachtGelukt.GetValueOrDefault(l.Source) ?? new()) ??
                     RetroPc.Stays(l, def, jachtGelukt.GetValueOrDefault(l.Source) ?? new())) &&
                    gevonden.TryAdd(l.Key, l)).ToList();

                foreach (var l in blijft) l.IsNew = search.IsUnviewed(EerstGezien(l));
                if (blijft.Count > 0) delivered?.Invoke(blijft);
            }

            // Nu pas filteren. De prijsgrens hoort bij de site die hem opgaf, dus
            // die wordt per zoekertje opgezocht; de verfijning met woorden geldt
            // voor de hele zoekopdracht.
            foreach (var listing in gevonden.Values)
            {
                if (!search.Matches(listing)) continue;
                if (!BinnenPrijs(search, listing)) continue;

                outcome.All.Add(listing);
            }

            // Twee soorten nieuw. Voor de melding: wat deze beurt voor het eerst zag, zodat je
            // niet elk uur een melding krijgt over dezelfde zoekertjes. Voor de teller en het
            // NIEUW-label: wat je nog niet bekeek, ook als een vorige beurt het al vond.
            // Enkel bij een bewaarde zoekopdracht: zonder geschiedenis zou alles "voor het eerst
            // gezien" zijn, en daar hoort niemand een melding over te krijgen.
            if (bewaard)
            {
                foreach (var listing in outcome.All)
                {
                    if (!eerderGezien.ContainsKey(listing.Key)) outcome.New.Add(listing);
                }

                // DE EERSTE BEURT IS HET VERTREKPUNT. LastCounts kent een site zodra ze één keer
                // zonder fout antwoordde, ook met nul. Dat "ook met nul" is precies wat het
                // onderscheid maakt: gaf 2dehands vorig uur 0 en nu 1, dan is die ene het
                // koopje waar je op wacht. Per site en niet per zoekopdracht, want een site die
                // de eerste keer mislukte, brengt de keer daarna alsnog haar hele voorraad mee.
                outcome.FirstRunSites.AddRange(outcome.SiteCounts.Keys
                    .Where(site => !search.LastCounts.ContainsKey(site)));

                // Bij een jacht geldt dat per zoekwoord: elk woord brengt de eerste keer zijn
                // eigen voorraad mee, ook op een site die al weken meedoet.
                outcome.ToReport.AddRange(outcome.New.Where(l => search.IsHunt
                    ? viaGekendWoord.Contains(l.Key)
                    : !outcome.FirstRunSites.Contains(l.Source, StringComparer.OrdinalIgnoreCase)));

                if (outcome.ToReport.Count < outcome.New.Count)
                    Log.Write($"{logNaam}: '{search.Name}' - eerste beurt voor {(search.IsHunt ? "sommige zoekwoorden" : string.Join(", ", outcome.FirstRunSites))}: " +
                              $"{outcome.New.Count - outcome.ToReport.Count} zoekertjes zijn het vertrekpunt, zonder melding");
            }

            // EEN HALVE BEURT IS GEEN BEURT. Drukte je op de stopknop, dan is dit niet wat de
            // zoekopdracht opleverde maar wat er toevallig al binnen was. Hieronder wordt
            // weggeschreven dat je dat allemaal "gezien" hebt, wordt het tijdstip verzet (en
            // dus de volgende geplande beurt) en wordt de teller opnieuw berekend. Dat hoort
            // niet te gebeuren: je zou zoekertjes als gezien wegzetten die je nooit zag.
            //
            // Wat al binnen was, blijft gewoon op het scherm staan - het hoofdscherm vangt deze
            // annulering op en toont "Gestopt. N resultaten van de sites die wel klaar waren."
            ct.ThrowIfCancellationRequested();

            // Elk toestel vergelijken met de andere van hetzelfde model. Met alles wat binnenkwam, ook wat
            // buiten je prijsgrens valt: wie tot € 100 zoekt, wil net weten dat de rest € 200 kost.
            // Een jacht vergelijkt zelf (RetroWatch), en bij bladeren zijn het kavels.
            if (!search.IsHunt && bladeren is null)
                await VergelijkPrijzenAsync(outcome, gevonden.Values.ToList(), logNaam);

            if (onthouden)
            {
                if (outcome.All.Count > 0)
                    _history.MarkSeen(search.Id, outcome.All.Select(l => l.Key));

                // Nu pas vastleggen wat je nog niet bekeek, met het tijdstip van nú. Wie de
                // zoekopdracht opende terwijl deze beurt liep, zag de nieuwe van daarvoor al;
                // met het tijdstip van bij de start telden die anders opnieuw mee.
                search.LastViewed = _history.GetLastViewed(search.Id);
            }

            foreach (var listing in outcome.All)
                listing.IsNew = bewaard && search.IsUnviewed(EerstGezien(listing));

            if (onthouden)
            {
                search.NewCount = outcome.All.Count(l => l.IsNew);
                _history.SetLastRun(search.Id, DateTime.Now, search.NewCount);

                search.LastRun = DateTime.Now;

                // Wat er misliep bij de zoekopdracht zelf bijhouden: de lijst toont het,
                // en na twee mislukte beurten op rij komt er een melding (zie SearchScheduler).
                //
                // Zonder de sites die dit zoekwoord niet kennen. Die horen hier niet thuis:
                // ze zouden bij elke beurt opnieuw "mislukken", na twee beurten een melding
                // uitlokken en de zoekopdracht daarna voor altijd rood laten staan - terwijl
                // er niets stuk is.
                outcome.JustBroken.AddRange(
                    search.RecordRun(werk.Select(p => p.Setting.Site).Concat(verdwenen),
                                     EchteFouten(outcome), outcome.SiteCounts));

                // Achteraan zetten wat nu aan de beurt was; vooraan staat dan wat het langst wacht.
                foreach (var (site, woorden) in jachtGelukt)
                    search.HuntTermsDone[site] = (search.HuntTermsDone.GetValueOrDefault(site) ?? new())
                        .Except(woorden).Concat(woorden).ToList();

                _history.Update(search);
            }

            Log.Write($"{logNaam}: '{search.Name}' klaar — {outcome.All.Count} resultaten, " +
                      $"{outcome.New.Count} nieuw, {outcome.All.Count(l => l.IsNew)} nog niet bekeken, " +
                      $"{EchteFouten(outcome).Count} site(s) mislukt" +
                      (outcome.QueryNotSupported.Count > 0
                          ? $", {outcome.QueryNotSupported.Count} site(s) kennen dit zoekwoord niet"
                          : ""));

            return outcome;
        }
        finally
        {
            // Wie het slot zelf nam, geeft het zelf weer vrij - het hoofdscherm houdt het vast
            // tot de resultaten bewaard zijn.
            if (!slotGenomen) Gate.Release();
        }
    }

    /// <summary>
    /// Zet op elk zoekertje wat andere toestellen met dezelfde naam kosten. Op een achtergronddraad,
    /// want bij duizenden titels duurt het een halve seconde. Mislukt het, dan staan de resultaten er
    /// gewoon zonder vergelijking: iets extra's mag een beurt niet omgooien.
    /// </summary>
    private async Task VergelijkPrijzenAsync(SearchOutcome outcome, List<Listing> alles, string logNaam)
    {
        try
        {
            var klok = System.Diagnostics.Stopwatch.StartNew();
            var sites = _store.Sites.ToList();
            var oordelen = await Task.Run(() => PriceIndicator.CompareList(alles, sites, _history));

            foreach (var listing in outcome.All)
            {
                if (!oordelen.TryGetValue(listing.Key, out var oordeel)) continue;
                listing.CompareText = oordeel.CompareText;
                listing.BargainText = oordeel.BargainText;
            }

            Log.Write($"{logNaam}: {outcome.All.Count(l => l.CompareText.Length > 0)} van {outcome.All.Count} vergeleken met " +
                      $"hetzelfde toestel, {outcome.All.Count(l => l.IsBargain)} koopje(s), in {klok.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            Log.Write($"{logNaam}: het vergelijken van de prijzen mislukte - {ex.Message}");
        }
    }

    /// <summary>
    /// De fouten waar de gebruiker iets aan moet doen, dus zonder de sites die dit zoekwoord
    /// gewoon niet kennen. Die staan wél in <see cref="SearchOutcome.SiteErrors"/> - daar leest
    /// de tab van die site uit waarom er niets kwam - maar ze tellen nergens als mislukking.
    /// </summary>
    internal static Dictionary<string, string> EchteFouten(SearchOutcome outcome) =>
        outcome.SiteErrors
            .Where(p => !outcome.QueryNotSupported.Contains(p.Key, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Valt dit zoekertje binnen de prijsgrenzen van zíjn eigen site? Zonder
    /// prijs valt het buiten elke grens, net als in het hoofdscherm.
    /// </summary>
    private static bool BinnenPrijs(SavedSearch search, Listing listing)
    {
        var setting = search.For(listing.Source);
        if (setting is null) return true;

        if (setting.PriceMin is { } min && listing.Price < min) return false;
        if (setting.PriceMax is { } max && listing.Price > max) return false;

        return true;
    }
}
