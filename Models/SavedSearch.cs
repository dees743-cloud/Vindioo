using CommunityToolkit.Mvvm.ComponentModel;

namespace Vindioo.Models;

/// <summary>Wat Vindioo zelf zoekt. Retro staat op nul: een jacht van voor 28 december 2026 bewaarde dit niet.</summary>
public enum HuntKind
{
    /// <summary>Oude computers en kaarten, zie <see cref="Services.RetroPc"/>.</summary>
    Retro = 0,

    /// <summary>Platen, cd's en films, zie <see cref="Services.MediaHunt"/>.</summary>
    Media = 1
}

/// <summary>
/// Een vastgezette zoekopdracht: wat er gezocht wordt, waar, met welke filters,
/// hoe vaak hij vanzelf opnieuw draait en of je een melding krijgt.
///
/// Dit is het enige object dat de planner nodig heeft. Alles wat één zoekopdracht
/// bepaalt zit erin, zodat hij ook kan draaien terwijl er niemand naar het scherm
/// kijkt — de app in het systeemvak, of geminimaliseerd.
///
/// Waarneembaar, want de lijst met zoekopdrachten moet meebewegen wanneer de
/// planner op de achtergrond iets vindt.
/// </summary>
public class SavedSearch : ObservableObject
{
    public int Id { get; set; }

    /// <summary>
    /// Het woord waarop gezocht wordt. Dit is het enige dat een zoekopdracht
    /// echt bepaalt; alles eromheen (sites, filters, schema) hangt eraan vast.
    /// </summary>
    private string _query = "";
    public string Query
    {
        get => _query;
        set
        {
            if (!SetProperty(ref _query, value)) return;

            OnPropertyChanged(nameof(Name));

            // Een ander zoekwoord maakt het ijkpunt waardeloos: dat een site er vorige beurt
            // 240 gaf voor "matras", zegt niets over "fiets". Zonder dit zou een site die het
            // nieuwe woord gewoon niet kent, meteen als stuk gelden - zie VerdachtLeeg, dat
            // sinds 4 oktober 2026 ook een 404 beoordeelt. Het ijkpunt wordt vanzelf opnieuw
            // gezet bij de eerste beurt die wél lukt.
            //
            // Veilig bij het inlezen uit de databank: daar wordt Query gezet op een vers
            // object en pas daarna LastCounts gevuld (HistoryStore.ReadConfig).
            LastCounts.Clear();
        }
    }

    /// <summary>
    /// Hoe de zoekopdracht in lijsten en meldingen heet: gewoon het zoekwoord
    /// met een hoofdletter. Er is bewust geen apart naamveld — twee namen voor
    /// hetzelfde ding bijhouden levert alleen maar verwarring op.
    /// </summary>
    public string Name => Query.Length > 0
        ? char.ToUpper(Query[0]) + Query[1..]
        : "Nieuwe zoekopdracht";

    /// <summary>Alleen resultaten met minstens één foto.</summary>
    public bool PhotosOnly { get; set; }

    /// <summary>
    /// Alleen resultaten waarvan de <b>titel</b> alle woorden van de zoekterm bevat.
    ///
    /// Waarvoor: zoek je "matras 140x200", dan geven de sites ook alles terug waar die woorden
    /// érgens staan - in de beschrijving, bij de verzendkosten, in een opsomming van andere
    /// maten die de verkoper ook heeft. Wat jij zocht is een matras van die maat, en dat staat
    /// in de titel.
    ///
    /// <para>Nagemeten op 3 oktober 2026 met precies die zoekterm: van 300 resultaten houden er
    /// 238 (2dehands) en 245 (Marktplaats) alle woorden in hun titel. Een vijfde ruis weg dus.
    /// En belangrijker: <b>geen enkel</b> zoekertje dat onterecht wegviel. De maat staat in die
    /// titels als <c>140x200</c> (244x) of <c>140X200</c> (8x), en dat verschil is enkel een
    /// hoofdletter - waar <see cref="InTitel"/> doorheen kijkt.</para>
    ///
    /// <para><b>Wat het niet doet.</b> Dit zeeft wat er binnenkwam; het haalt niets extra op.
    /// Geeft een site 2000 resultaten en zit jouw titeltreffer op plaats 2500, dan vind je hem
    /// hiermee ook niet. Sommige sites kunnen zelf al op titel zoeken (Marktplaats heeft
    /// <c>searchInTitleAndDescription</c> in zijn zoek-URL); dat zou beter zijn, maar het
    /// verschilt per site en hoort dus in het sitebestand.</para>
    /// </summary>
    public bool TitleOnly { get; set; }

    /// <summary>
    /// Zoekt Vindioo hier zelf uit wat het zoekt? Dan is <see cref="Query"/> enkel de naam, en
    /// komen de zoekwoorden en het oordeel uit <see cref="Services.RetroPc"/>.
    /// </summary>
    public bool IsHunt { get; set; }

    /// <summary>Welke jacht het is, als <see cref="IsHunt"/> aanstaat.</summary>
    public HuntKind HuntKind { get; set; }

    /// <summary>
    /// Per site de zoekwoorden die al minstens één keer lukten, met het langst geledene
    /// vooraan. Eén lijst voor twee vragen: welke zijn nu aan de beurt
    /// (<see cref="Services.RetroPc.TermsForTurn"/>), en van welk zoekwoord is dit de eerste
    /// beurt - want dan is alles wat het geeft het vertrekpunt, en geen nieuws.
    /// </summary>
    public Dictionary<string, List<string>> HuntTermsDone { get; set; } = new();

    // ---------- sites en hun filters ----------

    /// <summary>
    /// Per site: of hij meezoekt en met welke filters. Dit vervangt de oude
    /// <see cref="Sites"/> plus één gedeelde prijs; elke site heeft nu zijn
    /// eigen postcode, straal, provincies en prijsgrenzen.
    /// </summary>
    public List<SiteSetting> SiteSettings { get; set; } = new();

    /// <summary>De instellingen van één site, of null wanneer die er niet in zit.</summary>
    public SiteSetting? For(string site) =>
        SiteSettings.FirstOrDefault(s => string.Equals(s.Site, site, StringComparison.OrdinalIgnoreCase));

    /// <summary>De namen van de sites die meezoeken.</summary>
    public List<string> ActiveSites =>
        SiteSettings.Where(s => s.Enabled).Select(s => s.Site).ToList();

    // ---------- timing en melding ----------

    public SearchSchedule Schedule { get; set; } = new();

    /// <summary>
    /// Zoekt deze zoekopdracht minstens elk uur, met een melding? Dat is het kernlijstje: wat
    /// zo snel weg is dat één keer per dag kijken te traag is.
    /// </summary>
    public bool IsHourly => Schedule is { Mode: ScheduleMode.Interval, IntervalMinutes: <= 60, NotifyOnNew: true };

    /// <summary>
    /// Het wekkertje op de kaart: elk uur zoeken en melden, of weer enkel met de hand. Een
    /// korter ritme en de uren ("alleen tussen") die je zelf instelde, blijven staan.
    /// </summary>
    public void ToggleHourly()
    {
        if (IsHourly)
        {
            Schedule.Mode = ScheduleMode.Off;
        }
        else
        {
            // Enkel een ritme dat al liep en korter was, blijft; de rest wordt een uur.
            if (Schedule.Mode != ScheduleMode.Interval || Schedule.IntervalMinutes > 60)
                Schedule.IntervalMinutes = 60;

            Schedule.Mode = ScheduleMode.Interval;
            Schedule.NotifyOnNew = true;
        }

        RefreshStatus();
    }

    // ---------- stand van zaken ----------

    private DateTime? _lastRun;
    public DateTime? LastRun
    {
        get => _lastRun;
        set
        {
            if (SetProperty(ref _lastRun, value)) OnPropertyChanged(nameof(StatusLabel));
        }
    }

    /// <summary>
    /// Hoeveel zoekertjes van de laatste beurt je nog niet bekeken hebt: de teller in de
    /// lijst met zoekopdrachten. Dat is niet hetzelfde als "nieuw bij de laatste beurt".
    /// Tot september 2026 was het dat wel, en dan wiste elke volgende beurt de vorige
    /// nieuwe: de planner om 8u vond er 48, jij drukte op het driehoekje, en de teller
    /// stond op 0 zonder dat je er één gezien had. Zie <see cref="IsUnviewed"/>.
    /// </summary>
    private int _newCount;
    public int NewCount
    {
        get => _newCount;
        set => SetProperty(ref _newCount, value);
    }

    /// <summary>Hoeveel koopjes er in de laatste beurt zitten, van een jacht of van een gewone zoekopdracht. Geteld uit wat bewaard is, dus zelf niet bewaard.</summary>
    public int BargainCount
    {
        get => _bargainCount;
        set
        {
            if (SetProperty(ref _bargainCount, value)) OnPropertyChanged(nameof(BargainLabel));
        }
    }

    private int _bargainCount;

    public string BargainLabel => _bargainCount == 1 ? "1 koopje" : $"{_bargainCount} koopjes";

    /// <summary>
    /// Wanneer je deze zoekopdracht laatst opende (dubbelklik, Enter of de teller). Leeg:
    /// nog nooit, en dan is alles nieuw. Staat in een eigen kolom en niet in het JSON-blokje
    /// <c>config</c>: dat blokje schrijft ook een beurt die al liep voor je keek, en die zou
    /// het tijdstip anders terugzetten.
    /// </summary>
    public DateTimeOffset? LastViewed { get; set; }

    /// <summary>
    /// Heb je een zoekertje nog niet bekeken? Ja als het nooit eerder gezien werd
    /// (<paramref name="firstSeen"/> leeg), of voor het eerst opdook nadat je de
    /// zoekopdracht laatst opende. Zo stapelen de nieuwe op over de beurten heen, tot je
    /// kijkt - en een zoekertje dat één beurt ontbrak (een site die mislukte) is nog
    /// altijd nieuw wanneer het terugkomt.
    /// </summary>
    public bool IsUnviewed(DateTimeOffset? firstSeen) =>
        firstSeen is null || LastViewed is null || firstSeen > LastViewed;

    /// <summary>Draait deze zoekopdracht op dit moment?</summary>
    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetProperty(ref _isRunning, value)) OnPropertyChanged(nameof(StatusLabel));
        }
    }

    /// <summary>Regel onder de naam in de lijst: het schema en wanneer hij laatst liep.</summary>
    public string StatusLabel
    {
        get
        {
            if (IsRunning) return "bezig met zoeken...";

            var stuk = Schedule.Describe();

            if (LastRun is { } run)
            {
                var geleden = DateTime.Now - run;

                stuk += geleden switch
                {
                    { TotalMinutes: < 1 } => " · net gedraaid",
                    { TotalMinutes: < 60 } => $" · {(int)geleden.TotalMinutes} min geleden",
                    { TotalHours: < 24 } => $" · {(int)geleden.TotalHours} uur geleden",
                    _ => $" · {run:d MMM HH:mm}"
                };
            }

            if (LastErrors.Count > 0)
                stuk += LastErrors.Count == 1 ? " · 1 site mislukt" : $" · {LastErrors.Count} sites mislukt";

            return stuk;
        }
    }

    /// <summary>Meldt de lijst dat de tekst onder het zoekwoord herberekend moet worden.</summary>
    public void RefreshStatus()
    {
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(ErrorSummary));
        OnPropertyChanged(nameof(IsHourly));
    }

    // ---------- wat er misliep ----------

    /// <summary>
    /// Welke sites bij de laatste beurt mislukten, met hun melding. Staat in het
    /// JSON-blokje van de zoekopdracht, zodat de lijst het ook na een herstart toont.
    ///
    /// Waarom dit er is: een geplande zoekopdracht draait zonder dat iemand kijkt. De
    /// fouten stonden enkel in het logboek, dus een verlopen aanmelding bij Facebook
    /// bleef wekenlang onopgemerkt - en zonder berichten leek het gewoon alsof er
    /// niets nieuws te koop was.
    /// </summary>
    public Dictionary<string, string> LastErrors { get; set; } = new();

    /// <summary>Hoeveel beurten na elkaar elke site mislukte. Een site die weer lukt, valt eruit.</summary>
    public Dictionary<string, int> FailureStreaks { get; set; } = new();

    /// <summary>Na zoveel mislukte beurten op rij komt er een melding.</summary>
    public const int MeldenNaMislukkingen = 2;

    /// <summary>
    /// Hoeveel zoekertjes elke site bij de laatste beurt zonder fout gaf. Daaraan is te zien
    /// dat een site die ineens niets meer vindt, waarschijnlijk stuk is (zie
    /// <see cref="VerdachtLeeg"/>). Staat in het JSON-blokje, net als de fouten.
    /// </summary>
    public Dictionary<string, int> LastCounts { get; set; } = new();

    /// <summary>Vanaf zoveel zoekertjes vorige keer is "nu niets" verdacht.</summary>
    public const int VerdachtVanaf = 10;

    /// <summary>Na zoveel verdachte beurten op rij geldt "niets" als het nieuwe normaal.</summary>
    public const int LeegAanvaardNa = 3;

    /// <summary>
    /// Is het verdacht dat deze site nu niets vond? Dan de melding, anders null.
    ///
    /// Waarom dit er is: een site die haar opmaak wijzigt, geeft geen fout maar een lege
    /// lijst. De selector vindt niets, de zoekopdracht "lukt", en een geplande zoekopdracht
    /// meldt wekenlang niets nieuws. Nul terwijl het vorige keer tien of meer waren, telt
    /// daarom als fout: op de tab, in de lijst, en na twee beurten als melding.
    ///
    /// Maar een zoekterm kan ook echt uitverkocht raken. Na drie verdachte beurten op rij
    /// (de melding is dan al verstuurd) wordt nul aanvaard, anders blijft die waarschuwing
    /// voor altijd staan.
    /// </summary>
    public string? VerdachtLeeg(string site, int aantal)
    {
        if (aantal > 0) return null;
        if (!LastCounts.TryGetValue(site, out var vorige) || vorige < VerdachtVanaf) return null;
        if (FailureStreaks.GetValueOrDefault(site) >= LeegAanvaardNa) return null;

        return $"vond niets, terwijl de vorige beurt er {vorige} gaf. " +
               "De site is misschien veranderd of toont een controlepagina; probeer ze in Sites beheren met Testen.";
    }

    public bool HasErrors => LastErrors.Count > 0;

    /// <summary>
    /// De meldingen onder elkaar, voor de tooltip op de regel in de lijst. Null
    /// zonder fouten: een lege tekst gaf een leeg tooltipvakje.
    /// </summary>
    public string? ErrorSummary => LastErrors.Count == 0
        ? null
        : string.Join(Environment.NewLine, LastErrors.Select(p => $"{p.Key}: {p.Value}"));

    /// <summary>
    /// Verwerkt wat er bij een beurt misliep, en geeft de sites terug die nu voor de
    /// tweede keer op rij mislukten. Daarover hoort één melding te komen: één
    /// mislukte beurt kan een haperende verbinding zijn, twee op rij wijst op iets dat
    /// de gebruiker moet oplossen. Daarna blijft het stil tot de site weer lukt, anders
    /// krijg je elk uur hetzelfde bericht.
    /// </summary>
    /// <param name="ranSites">De sites die in deze beurt meededen (ook de overgeslagen).</param>
    /// <param name="errors">Per mislukte site de melding.</param>
    /// <param name="counts">Per site hoeveel zoekertjes ze gaf; zie <see cref="LastCounts"/>.</param>
    public List<string> RecordRun(IEnumerable<string> ranSites, IReadOnlyDictionary<string, string> errors,
                                  IReadOnlyDictionary<string, int>? counts = null)
    {
        var netKapot = new List<string>();

        foreach (var site in ranSites)
        {
            if (errors.ContainsKey(site))
            {
                var opRij = FailureStreaks.GetValueOrDefault(site) + 1;
                FailureStreaks[site] = opRij;

                if (opRij == MeldenNaMislukkingen) netKapot.Add(site);
            }
            else
            {
                FailureStreaks.Remove(site);

                // Enkel een beurt zonder fout wordt het nieuwe ijkpunt.
                if (counts is not null && counts.TryGetValue(site, out var aantal))
                    LastCounts[site] = aantal;
            }
        }

        LastErrors = new Dictionary<string, string>(errors);
        RefreshStatus();

        return netKapot;
    }

    /// <summary>Mag dit zoekertje meetellen voor deze zoekopdracht?</summary>
    public bool Matches(Listing listing) =>
        (!PhotosOnly || listing.ImageUrls.Count > 0) &&
        // Bij een jacht is Query enkel een naam, en die staat in geen enkele titel.
        (!TitleOnly || IsHunt || InTitel(Query, listing.Title));

    /// <summary>
    /// Staan alle woorden van de zoekterm in deze titel? Hoofdletters tellen niet mee.
    ///
    /// <para>Eén regel, en met opzet een simpele: élk woord moet erin staan, ergens. Geen
    /// volgorde, geen hele woorden. Dat laatste is belangrijk - "140x200" zit in "matras
    /// 140x200cm", en een controle op hele woorden zou dat net wegfilteren.</para>
    ///
    /// <para>Staat hier als één methode, en niet twee keer, omdat het hoofdscherm dezelfde
    /// vraag stelt zonder bewaarde zoekopdracht: wie gewoon iets intypt, verwacht hetzelfde.
    /// Twee lezers van dezelfde regel groeien uit elkaar - zie <c>PriceParser</c> voor hoe dat
    /// afloopt.</para>
    ///
    /// <para>Een lege zoekterm laat alles door: er is dan niets om op te zoeken, en dan is
    /// "niets tonen" een rare uitkomst van een schakelaar die "enkel in de titel" heet.</para>
    /// </summary>
    public static bool InTitel(string query, string titel)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        if (string.IsNullOrWhiteSpace(titel)) return false;

        foreach (var woord in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (!titel.Contains(woord, StringComparison.OrdinalIgnoreCase))
                return false;

        return true;
    }

    // ---------- oud formaat ----------

    /// <summary>
    /// Namen van de aangevinkte bronnen. Enkel nog voor zoekopdrachten die
    /// bewaard zijn voor <see cref="SiteSettings"/> bestond; bij het inlezen
    /// worden ze daarnaar omgezet.
    /// </summary>
    public List<string> Sites { get; set; } = new();

    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public string Postcode { get; set; } = "";
    public int RadiusKm { get; set; }

    /// <summary>
    /// Zet een zoekopdracht uit het oude formaat om: één gedeelde prijs en een
    /// lijstje sitenamen worden instellingen per site.
    /// </summary>
    public void MigrateLegacySites()
    {
        if (SiteSettings.Count > 0 || Sites.Count == 0) return;

        SiteSettings = Sites.Select(naam => new SiteSetting
        {
            Site = naam,
            Enabled = true,
            PriceMin = MinPrice,
            PriceMax = MaxPrice,
            Postcode = Postcode,
            RadiusKm = RadiusKm
        }).ToList();
    }
}
