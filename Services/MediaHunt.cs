using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Een naam waar verzamelaars voor betalen, op één drager. Bij een <paramref name="Theme"/> ("disney", "horror")
/// staat die naam zelf vaak niet in de titel van het zoekertje: dat heet gewoon "The Evil Dead VHS".
/// </summary>
public sealed record MediaName(string Name, PriceIndicator.Carrier Carrier, bool Theme = false)
{
    /// <summary>Hiermee wordt gezocht, op je sites en bij wat er op eBay verkocht is: "black sabbath lp".</summary>
    public string Term { get; } = $"{Name} {PriceIndicator.Naam(Carrier)}";

    /// <summary>Onder deze naam staan de verkopen in de tabel met marktprijzen.</summary>
    public string SoldKey => Term + " (verkocht, media)";

    internal IReadOnlySet<string> Words { get; } = PriceIndicator.MediaWords(Name).ToHashSet();
}

/// <summary>
/// De jacht "Muziek en film": Vindioo kiest zelf wat het zoekt (gevraagd op 28 december 2026).
///
/// <para>Een kaart uit 1996 heeft een typenummer, een plaat niet. Welk album iets waard is, staat daarom niet in
/// een lijst in de code. Hier staan enkel de namen; welke titels daarvan opbrengen, leert Vindioo
/// uit wat er op eBay echt verkocht is, met één pagina per naam (<see cref="MediaWatch.LearnAsync"/>).
/// Daarnaast zijn er de titels uit lijsten met waardevolle stukken: <see cref="MediaTitles"/>.</para>
///
/// <para>Er wordt pas naar een naam gezocht als haar verkopen bekend zijn: zonder prijs is er
/// niets om mee te vergelijken, en zouden er duizenden gewone platen op het scherm staan.</para>
/// </summary>
public sealed class MediaHunt
{
    /// <summary>Het zoekwoord dat op de kaart en in de meldingen staat.</summary>
    public const string Query = "Muziek en film";

    /// <summary>
    /// De namen, met vooraan wat het eerst opgezocht wordt. Vrij gekozen: enkel van Black Sabbath en Pink Floyd is
    /// nagemeten dat er dure platen tussen zitten. Brengt een naam niets op, dan komt er ook geen koopje uit.
    /// Een naam die ook een gewoon woord is ("yes", "can", "death"), geeft vooral ruis en staat er niet bij.
    /// </summary>
    public static readonly IReadOnlyList<MediaName> Names =
        Lijst(PriceIndicator.Carrier.Lp, "black sabbath", "pink floyd", "led zeppelin", "the beatles", "iron maiden", "david bowie",
              "metallica", "king crimson", "miles davis", "john coltrane", "nirvana", "the cure", "joy division", "kraftwerk",
              "rolling stones", "jimi hendrix", "velvet underground", "the smiths", "slayer", "bathory", "judas priest", "motorhead",
              "depeche mode", "radiohead", "the doors", "sonic youth", "misfits", "ramones", "wu-tang clan", "mf doom", "massive attack",
              "portishead", "nick cave", "tom waits", "frank zappa", "neil young", "deep purple", "ennio morricone", "fela kuti",
              "bob marley", "type o negative", "rammstein")
        .Concat(Lijst(PriceIndicator.Carrier.Cd, "bathory", "mayhem", "darkthrone", "type o negative", "wu-tang clan", "iron maiden", "studio ghibli"))
        .Concat(Lijst(PriceIndicator.Carrier.Dvd, "studio ghibli", "dragon ball", "pokemon", "doctor who"))
        .Concat(new[] { "horror", "disney", "star wars", "pokemon", "dragon ball", "manga" }
            .Select(n => new MediaName(n, PriceIndicator.Carrier.Vhs, Theme: n is "horror" or "disney" or "manga")))
        .ToList();

    private static IEnumerable<MediaName> Lijst(PriceIndicator.Carrier drager, params string[] namen) => namen.Select(n => new MediaName(n, drager));

    /// <summary>De loten, in de taal van de site. Gemeten op 28 december 2026: zes zulke woorden gaven op vijf sites 951 loten.</summary>
    private static IEnumerable<string> LotTerms(SiteDefinition site) => RetroPc.Languages(site).SelectMany(taal => taal switch
    {
        "fr" => new[] { "lot vinyles", "lot vinyles rock", "lot vhs" },
        "de" => new[] { "konvolut schallplatten", "schallplatten sammlung", "konvolut vhs" },
        "en" => new[] { "vinyl collection", "vhs lot" },
        "it" => new[] { "lotto vinili", "lotto vhs" },
        "es" => new[] { "lote vinilos", "lote vhs" },
        "pt" => new[] { "lote discos vinil" },
        "pl" => new[] { "zestaw płyt winylowych" },
        _ => new[] { "partij lp", "doos platen", "verzameling lp", "lot vhs" }
    });

    // ---------- één beurt ----------

    private readonly Dictionary<MediaName, List<Sold>> _sold = new();

    /// <summary>Wat een titel uit <see cref="MediaTitles"/> opbrengt, en uit hoeveel eigen verkopen dat blijkt (0: nog geen drie).</summary>
    private readonly Dictionary<MediaTitle, (decimal Value, int Sales)> _titles = new();

    /// <summary>Alles waarvan de verkopen opgezocht worden: de titels en de namen, om en om.</summary>
    internal static readonly IReadOnlyList<MediaName> ToLearn = Names
        .Select((n, i) => (Naam: n, Plaats: 2 * i)).Concat(MediaTitles.All.Select((t, i) => (Naam: t.Name, Plaats: 2 * i + 1)))
        .OrderBy(x => x.Plaats).Select(x => x.Naam).ToList();

    /// <summary>Eén verkoop, al in woorden geknipt.</summary>
    private sealed record Sold(MarketPrice Price, IReadOnlySet<string> Words, bool IsNew, string? Language);

    /// <summary>Bij een film telt de taal mee: een Italiaanse vhs brengt iets anders op dan een Engelstalige.</summary>
    private static bool IsFilm(PriceIndicator.Carrier drager) =>
        drager is PriceIndicator.Carrier.Vhs or PriceIndicator.Carrier.Dvd or PriceIndicator.Carrier.BluRay;

    /// <summary>
    /// Mag deze verkoop naast dit zoekertje? Een film in een andere taal enkel naast verkopen in diezelfde taal, en een
    /// Engelstalige nooit naast een verkoop in een andere. Weten we het niet van het zoekertje, dan telt alles, zoals vroeger.
    /// </summary>
    internal static bool SameLanguage(string? listing, string? sold) => listing switch
    {
        null => true,
        "en" => sold is null or "en",
        _ => sold == listing
    };

    /// <summary>Leest de bewaarde verkopen in. Eén keer per beurt, want het knippen gaat over duizenden titels.</summary>
    public MediaHunt(HistoryStore history)
    {
        foreach (var naam in Names)
            if (history.GetMarketPrices(naam.SoldKey) is { } bewaard)
                _sold[naam] = bewaard.Prices.Where(p => Counts(naam, p.Title))
                    .Select(p => new Sold(p, PriceIndicator.MediaWords(p.Title).ToHashSet(), PriceIndicator.IsNieuweMedia(p.Title),
                                       IsFilm(naam.Carrier) ? ListingLanguage.Spoken(p.Title) : null)).ToList();

        foreach (var titel in MediaTitles.All)
        {
            // Enkel wat zeker de dure uitgave is: van een bekend album worden er veel meer heruitgaven verkocht.
            var echt = (history.GetMarketPrices(titel.Name.SoldKey)?.Prices ?? new())
                .Where(p => Counts(titel.Name, p.Title) && titel.IsProven(p.Title) && !PriceIndicator.IsNieuweMedia(p.Title)).ToList();
            _titles[titel] = RetroWatch.SoldValue(echt) is { } waarde ? (waarde, echt.Count) : (titel.Sold, 0);
        }
    }

    /// <summary>Van hoeveel namen de verkopen bekend zijn.</summary>
    public int Learned => _sold.Count;

    /// <summary>Is dit één plaat, cd of film van deze naam, en geen stapel, poster of lege hoes?</summary>
    internal static bool Counts(MediaName naam, string titel) =>
        MediaTitles.All.FirstOrDefault(t => ReferenceEquals(t.Name, naam)) is { } uitLijst
            ? uitLijst.Matches(titel, PriceIndicator.ReadCarrier(titel, out _) ?? naam.Carrier) :
        PriceIndicator.IsEenTitel(titel) &&
        // Er is op de drager gezocht. Zegt de titel niets, dan klopt hij; zegt hij iets anders, dan niet.
        (PriceIndicator.ReadCarrier(titel, out _) is not { } drager || drager == naam.Carrier) &&
        (naam.Theme || naam.Words.IsSubsetOf(PriceIndicator.MediaWords(titel)));

    /// <summary>De zoekwoorden voor een site: de loten, de titels uit de lijsten, en elke naam waarvan de verkopen bekend zijn.</summary>
    public IReadOnlyList<string> Terms(SiteDefinition site) =>
        LotTerms(site).Concat(MediaTitles.All.Select(t => t.SearchTerm)).Concat(Names.Where(_sold.ContainsKey).Select(n => n.Term)).Distinct().ToList();

    /// <summary>De zoekwoorden van deze beurt: wat het langst geleden aan de beurt was. Een trage site krijgt er minder.</summary>
    public IReadOnlyList<string> TermsForTurn(SiteDefinition site, IReadOnlyList<string> done)
    {
        var volgorde = done.ToList();
        return Terms(site).OrderBy(t => volgorde.IndexOf(t))
            .Take(RetroPc.Rotates(site) ? RetroPc.TermsPerSlowTurn : RetroPc.TermsPerTurn).ToList();
    }

    /// <summary>Blijft dit zoekertje van een vorige beurt staan? Zie <see cref="RetroPc.Stays"/>; en het moet nog altijd de moeite zijn.</summary>
    public bool Stays(Listing listing, SiteDefinition site, IReadOnlyCollection<string> doneNow) =>
        Terms(site).Contains(listing.HuntTerm) && !doneNow.Contains(listing.HuntTerm) &&
        DateTime.Now - listing.HuntFoundAt < RetroPc.KeepFor && IsWorthwhile(listing, site, known: true);

    /// <summary>
    /// Komt dit in de lijst? Enkel wat duidelijk onder zijn verkoopprijs zit, en loten. Alles tonen wat er
    /// van Pink Floyd te koop staat, is geen jacht.
    /// </summary>
    /// <param name="known">Stond het al in de lijst? De beschrijving wordt niet bewaard, dus die telt dan niet opnieuw.</param>
    public bool IsWorthwhile(Listing listing, SiteDefinition site, bool known = false) =>
        // Een duurder lot krijgt nooit een label (MediaWatch), dus dan hoort het ook niet in de lijst.
        ((listing.Price ?? 0) <= RetroWatch.LotMaximum && IsVagueLot(listing.Title, listing.Description, known)) ||
        (RetroValue.HasPrice(listing, site) && Appraise(listing, site) is { } w && RetroWatch.Cost(listing) <= w.Value * ShowShare &&
         (known || !w.IsUnproven || RetroWatch.Cost(listing) <= UnprovenMaximum));

    /// <summary>
    /// Zegt de verkoper niet welke persing het is, dan komt een titel uit de lijst er tot dit bedrag toch in. Een heruitgave
    /// brengt zelf zo'n € 20 tot 40 op (gezien op 28 december 2026), dus daaronder kost je vergissing weinig. Een melding
    /// krijgt zoiets pas als de beschrijving een aanwijzing geeft.
    /// </summary>
    public const decimal UnprovenMaximum = 15;

    /// <summary>Tot dit deel van de verkoopprijs komt iets in de lijst; een koopje is het pas onder <see cref="RetroWatch.Share"/>.</summary>
    public const decimal ShowShare = 0.75m;

    // ---------- wat is het waard ----------

    /// <summary>Wat een zoekertje is, en wat dezelfde titel op eBay opbracht.</summary>
    /// <param name="Sure">Onwaar als er enkel "vinyl" staat: dan kan het nog een singletje zijn.</param>
    /// <param name="Known">De titel uit <see cref="MediaTitles"/>, als het er een is.</param>
    public sealed record Appraisal(MediaName Name, string Title, decimal Value, int Sales, bool Sure, MediaTitle? Known = null)
    {
        /// <summary>Een titel uit de lijst waarvan niets erop wijst dat het de dure uitgave is.</summary>
        public bool IsUnproven => Known is not null && !Sure;
    }

    /// <summary>Is dit een titel uit de lijsten, en niet duidelijk een heruitgave?</summary>
    private Appraisal? AppraiseTitle(Listing listing, string titel, string beschrijving, SiteDefinition? site)
    {
        if (NotTheArtist.IsMatch(titel)) return null;
        var drager = PriceIndicator.CarrierOf(listing, titel);
        var tekst = $"{titel} {beschrijving}";

        // De banden in de lijst zijn Engelstalig: hun prijs zegt niets over een Italiaanse.
        if (drager == PriceIndicator.Carrier.Vhs && ListingLanguage.Spoken(tekst, site) is not (null or "en")) return null;

        foreach (var (stuk, (waarde, verkopen)) in _titles)
            // Nieuw en toch een oude persing: dat is bijna altijd een heruitgave.
            if (stuk.Matches(titel, drager) && !(stuk.Year > 0 && (stuk.IsLater(beschrijving) || PriceIndicator.IsNieuweMedia(titel))))
                return new(stuk.Name, $"{stuk.Words} ({PriceIndicator.Naam(stuk.Carrier)})", waarde, verkopen, stuk.HasClue(tekst), stuk);

        return null;
    }

    /// <summary>
    /// De waarde van een zoekertje, uit de verkopen waarvan de titel alle woorden van dit album heeft. Een titel op
    /// eBay heeft er veel meer ("Mob Rules 1981 UK Vertigo EX"), dus gelijk zijn ze nooit.
    ///
    /// <para>Bij twijfel null: geen albumtitel, een uitgave die niet te vergelijken valt, of minder dan drie verkopen.</para>
    /// </summary>
    /// <param name="site">Voor de taal van een film, als de tekst die niet verraadt.</param>
    /// <param name="description">De beschrijving van de advertentiepagina, als die al gelezen is.</param>
    public Appraisal? Appraise(Listing listing, SiteDefinition? site = null, string? description = null)
    {
        var beschrijving = description ?? listing.Description;
        if (PriceIndicator.IsVersleten($"{listing.Title} {beschrijving}")) return null;

        var titel = RetroPc.FullTitle(listing.Title, listing.Url);
        if (AppraiseTitle(listing, titel, beschrijving, site) is { } bekend) return bekend;
        if (PriceIndicator.ReadMedia(listing) is not { } model) return null;

        var woorden = PriceIndicator.MediaWords(titel).ToHashSet();
        // Een hulde of een cover is niet van de artiest zelf.
        if (NotTheArtist.IsMatch(titel)) return null;

        foreach (var (naam, verkocht) in _sold)
        {
            if (!model.Key.StartsWith(PriceIndicator.Naam(naam.Carrier), StringComparison.Ordinal) ||
                !(naam.Words.IsSubsetOf(woorden) || (naam.Theme && listing.HuntTerm == naam.Term))) continue;
            // "cd" is ook het begin van "cd-single".
            if (model.Key[PriceIndicator.Naam(naam.Carrier).Length] is '-') continue;

            var album = model.Words.Where(w => !naam.Words.Contains(w) && !SaysNothing(w)).ToHashSet();
            // Enkel "live" of "hits" is geen titel: daar heeft elke artiest er tien van.
            if (!album.Any(w => w.Length >= 3 && w.Any(char.IsLetter) && !Weak.Contains(w)) && album.Count(Weak.Contains) < 2) continue;

            var nieuw = PriceIndicator.IsNieuweMedia(titel);
            var taal = IsFilm(naam.Carrier) ? ListingLanguage.Spoken($"{titel} {beschrijving}", site) : null;
            var heruitgave = woorden.Any(Reissue.Contains);

            var zelfde = verkocht.Where(v => v.IsNew == nieuw && album.IsSubsetOf(v.Words) && SameLanguage(taal, v.Language) &&
                // Een dure persing zegt niets over een gewone, en een oude niets over een heruitgave.
                !v.Words.Any(w => Precious.Contains(w) && !woorden.Contains(w)) &&
                (!heruitgave || v.Words.Any(Reissue.Contains)) &&
                // Verkopers zetten er andere namen bij: "HEAVEN & HELL THE DEVIL YOU KNOW ... BLACK SABBATH" is niet
                // het album Heaven and Hell, en leverde op 28 december 2026 het enige koopje van 1910 zoekertjes op. Fout dus.
                v.Words.Count(w => w.Length >= 3 && w.All(char.IsLetter) && !naam.Words.Contains(w) && !album.Contains(w) &&
                                   !SaysNothing(w) && !Weak.Contains(w) && !Precious.Contains(w) && !Reissue.Contains(w)) <= ExtraWords).Select(v => v.Price).ToList();

            if (RetroWatch.SoldValue(zelfde) is { } waarde)
                return new(naam, model.Display, waarde, zelfde.Count, !model.Key.Contains('?'));
        }

        return null;
    }

    /// <summary>Zoveel onbekende woorden mag een verkoop meer hebben dan het zoekertje; daarboven is het een andere titel.</summary>
    private const int ExtraWords = 1;

    private static Regex R(string patroon) => new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex NotTheArtist = R(@"\b(tributes?|hommage|homenaje|omaggio|covers? (by|of|van|von)|cover ?band|plays|interview\w*|unofficial|sing[ -]?along|various artists)\b");

    private static HashSet<string> W(string woorden) => new(woorden.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>Een persing die meer opbrengt dan de gewone. Staat dat bij een verkoop en niet bij het zoekertje, dan telt die verkoop niet mee.</summary>
    private static readonly HashSet<string> Precious = W(
        "japan japanese obi first 1st eerste erstpressung erstauflage originalpressung promo promotional testpressing test signed gesigneerd gesigneerde signiert signe firmato autographed " +
        "numbered genummerd nummeriert mfsl mofi box boxset coffret cofanetto picture pictured colored coloured gekleurd farbig splatter marbled transparent limited limitee limitiert limitierte " +
        "limitata limitada mono quadraphonic deluxe rental exrental huurvideo hartbox steelbook swirl nos unplayed");

    /// <summary>Een latere uitgave, meestal goedkoper dan het origineel.</summary>
    private static readonly HashSet<string> Reissue = W("reissue repress remaster remastered remasterd heruitgave ristampa reedicion reedition neuauflage 180g 180gr 180 audiophile anniversary");

    /// <summary>Titelwoorden die op zich te weinig zeggen.</summary>
    private static readonly HashSet<string> Weak = W("live best hits greatest collection tour concert original soundtrack ost songs part vol volume");

    /// <summary>Genres, labels, landen en maten: ze staan in een titel, maar ze wijzen geen album aan.</summary>
    private static readonly HashSet<string> Nothing = W(
        "rock metal heavy hard new prog progressive pop punk jazz soul funk hiphop hip hop rap electro electronic wave psych psychedelic classic klassieker " +
        "vertigo emi harvest columbia cbs warner bros wb atlantic parlophone apple polydor philips decca mercury island virgin capitol elektra epic sony rca nems " +
        "germany duitsland holland dutch netherlands belgie belgium france frankrijk italy italie spain europe europa eu usa uk press pressing persing pressung edition editie version versie gatefold " +
        "klaphoes inner insert poster media records record label band group groep nummer cat ref artikel nr no nice cond condition cond. gave prima sleeve plaatje platenspeler langspeelplaat jaar uit van alb nieuwe dlp mint play wbros misprint shrink pressed killer vinyls played tested look rpm");

    private static bool SaysNothing(string w) =>
        Nothing.Contains(w) || (w.Length == 4 && w.All(char.IsDigit) && w[..2] is "19" or "20" && w != "1984");

    // ---------- een lot van wie niet weet wat erin zit ----------

    private static readonly Regex Heap = R(
        @"\b(lot(je)?|partij(tje)?|doos|dozen|bak|stapel|collecti\w+|\w*verzameling|\w*sammlung|konvolut|kiste|karton|lott[oi]|lotes?|raccolta|collezione|colecci[oó]n|cole[cç][aã]o|zestaw|" +
        @"nalatenschap|erfenis|inboedel|nachlass|h[ée]ritage|succession|eredit[aà]|herencia)\b");

    private static readonly Regex VinylHeap = R(@"\b(\w*platen|elpees|lp|lps|lp['’`´]s|vinyls?|vinyles?|vinilos?|vinil[ie]?|\w*schallplatten|disques|discos|dischi|p[łl]yt winylowych)\b");
    private static readonly Regex OtherHeap = R(@"\b(cds|cd['’`´]s|cd[ -]lot|lot cd|dvds|dvd['’`´]s|vhs|video ?banden|video ?cassett\w+|video ?kassetten|blu-?rays?|cassettes)\b");

    /// <summary>Van een zolder of uit een erfenis: daar kijkt de verkoper zelden na wat het waard is.</summary>
    private static readonly Regex Attic = R(
        @"\b(nalatenschap|erfenis|inboedel|zolder\w*|kelder(vondst|opruiming)|opa|oma|nachlass|dachboden\w*|keller(fund|entr[üu]mpelung)|haushaltsaufl[öo]sung|opas?|h[ée]ritage|succession|grenier|d[ée]barras|eredit[aà]|soffitta|cantina|herencia|trastero)\b");

    /// <summary>De genres waar verzamelaars voor komen.</summary>
    private static readonly Regex Wanted = R(
        @"\b(rock|hard ?rock|metal|punk|prog\w*|psych\w*|jazz|blues|soul|funk|reggae|hip ?hop|rap|techno|house|new wave|krautrock|grunge|hardcore|indie|horror|manga|anime|giallo|videotheek|huurvideo\w*)\b");

    private static readonly Regex Worthless = R(
        @"\b(klassi\w+|classic(al|a|he)?|cl[aá]ssic[ao]s?|classiques?|kinder\w*|kids|enfants?|bambini|infantil\w*|schlager\w*|volksm\w+|nederlandstalig\w*|kerst\w*|weihnacht\w*|no[eë]l|natale|navidad|opera|operette\w*|carnaval|karneval|" +
        @"fanfare|orgel|accordeon|smartlappen|gezocht|zoek|gesucht|suche|kaufe|ankauf|ik koop|koop graag|wij kopen|inkoop|opkoop\w*|cerco|busco|procuro|compro|ach[èe]te|recherche|kupi[ęe]|skup|playstation|xbox|wii|nintendo|pc|" +
        @"hoezen|h[üu]llen|pochettes vides|plastic|kast|rek|regal|kisten|opbergdoos|singles?|45 ?(t|tours|giri|toeren|rpm)|leeg|lege|leere?)\b|""|''|" +
        // Een handvol platen, of een prijs per stuk.
        @"\b(lot(je)?|lote|lotto|konvolut|partij(tje)?) (\w+ )?[2-9]\b|\bab \d+ ?(€|eur)|\b(per|je) stuk\b|\bstuk(s)?prijs\b");

    /// <summary>
    /// Een lot waar iets tussen kan zitten. Streng, want er zijn er te veel: van 951 loten op 28 december 2026
    /// stonden er 850 tot € 75 of zonder prijs. Platen van een zolder, of een genre waar verzamelaars voor komen.
    /// </summary>
    /// <param name="attic">Zei de beschrijving vroeger al dat het van een zolder komt?</param>
    public static bool IsVagueLot(string title, string description = "", bool attic = false)
    {
        if (!Heap.IsMatch(title) || Worthless.IsMatch(title) || PriceIndicator.IsGeenMedia(title)) return false;
        var platen = VinylHeap.IsMatch(title);
        return (platen || OtherHeap.IsMatch(title)) && (Wanted.IsMatch(title) || (platen && (attic || Attic.IsMatch(title + " " + description))));
    }

    // ---------- de zoekopdracht ----------

    /// <summary>De zoekopdracht zelf, klaar om te bewaren: elk uur, met melding.</summary>
    public static SavedSearch CreateSearch(IEnumerable<SiteDefinition> sites) => new()
    {
        Query = Query,
        IsHunt = true,
        HuntKind = HuntKind.Media,
        SiteSettings = sites.Select(SettingFor).ToList(),
        Schedule = new SearchSchedule { Mode = ScheduleMode.Interval, IntervalMinutes = 60, NotifyOnNew = true }
    };

    /// <summary>
    /// Een veilingsite doet niet mee, want een bod is geen prijs. De site met de verkopen (eBay) ook niet: die weigert na
    /// een vijftiental pagina's kort na elkaar, en de jacht heeft haar nodig om de prijzen te leren.
    /// </summary>
    internal static SiteSetting SettingFor(SiteDefinition site) => new()
    {
        Site = site.Name,
        Enabled = !site.AllowsEmptyQuery && !site.IsAuction && site.SoldSearchUrlTemplate.Trim() == ""
    };
}
