using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Wat Vindioo zelf weet over retro-pc's: met welke zoekwoorden je ze vindt, en welke
/// zoekertjes daarvan de moeite zijn. Zo hoeft de gebruiker geen lijst woorden in te vullen
/// (gevraagd op 26 december 2026).
///
/// <para>Twee helften die elkaar nodig hebben. De zoekwoorden zijn met opzet breed, want wie
/// een doos oude kaarten verkoopt, weet zelf niet wat erin zit. Breed zoeken geeft vooral ruis:
/// van 1303 zoekertjes op 2dehands en Marktplaats was ruim vier vijfde een gaming-pc, een
/// usb-geluidskaart of een spel. Die gaan er hier uit, op de titel en de beschrijving.</para>
///
/// <para>Geen AI: dit zijn vaste regels, dus gratis, meteen klaar en na te lezen waarom iets
/// wel of niet meetelt (<see cref="Judge"/> geeft de reden).</para>
/// </summary>
public static class RetroPc
{
    /// <summary>Het zoekwoord dat op de kaart en in de meldingen staat.</summary>
    public const string Query = "Retro pc-koopjes";

    /// <summary>Hoeveel zoekertjes er per zoekwoord en per site hoogstens opgehaald worden.</summary>
    public const int PerTerm = 100;

    /// <summary>
    /// Zoveel zoekwoorden krijgt een site die via een browser of de brug gaat per beurt, naast de
    /// vaste uit <see cref="EveryTurn"/>; de volgende beurt zijn de volgende aan de beurt. Daar
    /// kost een zoekwoord 2 tot 14 seconden, en alles elk uur zou te veel verkeer zijn vanuit je
    /// eigen browser. Op 27 december 2026 gaf eBay na vijftien pagina's kort na elkaar een foutpagina.
    /// </summary>
    public const int TermsPerSlowTurn = 2;

    /// <summary>
    /// En zoveel een site die rechtstreeks antwoordt. Tot 27 december 2026 kreeg die elke beurt alle
    /// zeventien woorden, en Vinted weigerde telkens na het vijftiende: "partij computers" en "lot
    /// computers" kwamen daar nooit aan bod.
    /// </summary>
    public const int TermsPerTurn = 10;

    /// <summary>
    /// Deze zoekt ook een trage site elke beurt: daar zitten de stukken die het snelst weg zijn.
    /// Een AWE64 van € 10 was binnen de drie dagen bezet. "awe64" staat er apart bij omdat een site
    /// ook in de beschrijving zoekt: dat zoekertje heette enkel "Carte Son Soundblaster".
    /// </summary>
    public static readonly IReadOnlyList<string> EveryTurn = new[] { "awe64", "sound blaster", "3dfx" };

    /// <summary>Zo lang blijft staan wat een site met een ander zoekwoord vond: ruim een hele ronde.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromHours(48);

    // Creative is het merk achter de Sound Blasters, maar los geeft dat woord bijna enkel moderne
    // luidsprekers en knutselspullen. Hun oude kaarten heten CT en een nummer: "creative ct" gaf op
    // 27 december 2026 negentien keer raak op 25 bij kleinanzeigen, "creative" nul keer.
    private static readonly string[] Everywhere =
        { "awe64", "sound blaster", "3dfx", "creative ct", "creative isa", "486", "pentium", "ms-dos", "windows 98",
          "matrox", "tnt2", "vlb", "retro hardware", RetroGames.SearchTerm };

    private static readonly string[] Dutch =
        { "isa kaart", "agp", "retro pc", "oude computer", "vintage computer", "vintage pc", "oude computeronderdelen", "partij computers", "lot computers",
          "lot pc onderdelen", "partij pc onderdelen", "partij videokaarten" };

    private static readonly string[] French =
        { "carte isa", "carte agp", "carte son isa", "pc retro", "ancien ordinateur", "ordinateur vintage", "lot ordinateur", "lot cartes pc", "lot composants pc" };

    private static readonly string[] German =
        { "isa karte", "agp grafikkarte", "soundkarte isa", "retro pc", "alter computer", "konvolut pc", "socket 7", "mainboard slot 1",
          "konvolut grafikkarten", "konvolut karten pc", "konvolut pc teile" };

    private static readonly string[] English =
        { "isa sound card", "agp graphics card", "vintage motherboard", "retro pc", "vintage computer", "vintage laptop", "computer lot", "pc cards lot" };

    // Gemeten op Vinted, 27 december 2026. "Ordenador antiguo", "lotto computer", "computador antigo"
    // en "placa base antigua" vielen af: laptops van gisteren, kabels en lege dvd's.
    private static readonly string[] Italian =
        { "scheda audio isa", "schede isa", "schede video agp", "scheda madre 486", "lotto schede pc", "lotto componenti pc" };

    private static readonly string[] Spanish =
        { "tarjeta de sonido isa", "tarjeta grafica agp", "placa base 486", "lote tarjetas pc", "lote componentes pc retro" };

    private static readonly string[] Portuguese =
        { "placa de som isa", "placa grafica agp", "lote placas pc" };

    // Gemeten op Allegro Lokalnie, 27 december 2026. "Stary komputer" gaf vooral Commodores en Amiga's,
    // "zestaw komputerów" enkel spul van nu.
    private static readonly string[] Polish =
        { "karta dźwiękowa isa", "karta isa", "karta graficzna agp", "płyta główna 486", "płyta główna socket 7",
          "stare podzespoły komputerowe", "retro komputer" };

    /// <summary>
    /// De zoekwoorden voor een site, in haar taal. Die staat in het sitebestand
    /// (<see cref="SiteDefinition.SearchLanguage"/>) of volgt uit het adres: .fr, .de, en anders Nederlands.
    /// Een site die verkopers uit meer landen toont, noemt er meer dan één: "nl,it,es,pt".
    ///
    /// <para>Achteraan komt de naam van elk gewild stuk (<see cref="RetroValue.Products"/>). Zo zoekt
    /// de jacht vanzelf naar wat er aan die lijst toegevoegd wordt. "486 mainboard" en "radeon 9800" gaven
    /// op kleinanzeigen samen 36 gewilde stukken die geen enkel breed woord vond (27 december 2026).</para>
    /// </summary>
    public static IReadOnlyList<string> Terms(SiteDefinition site) =>
        Everywhere.Concat(Languages(site).SelectMany(taal => taal switch
        {
            "fr" => French,
            "de" => German,
            "en" => English,
            "it" => Italian,
            "es" => Spanish,
            "pt" => Portuguese,
            "pl" => Polish,
            _ => Dutch
        })).Concat(RetroValue.Products.Select(p => p.SearchTerm)).Distinct().ToList();

    /// <summary>De talen waarin de verkopers op deze site schrijven.</summary>
    internal static IReadOnlyList<string> Languages(SiteDefinition site)
    {
        var host = Uri.TryCreate(site.BaseUrl, UriKind.Absolute, out var url) ? url.Host : "";

        var talen = (site.SearchLanguage ?? "").ToLowerInvariant()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return talen.Length > 0 ? talen : new[] { host.EndsWith(".fr", StringComparison.OrdinalIgnoreCase) ? "fr" :
                            host.EndsWith(".de", StringComparison.OrdinalIgnoreCase) ? "de" : "nl" };
    }

    /// <summary>
    /// De zoekwoorden van deze beurt: de vaste, en die het langst geleden aan de beurt waren. Een
    /// trage site krijgt er minder.
    /// </summary>
    /// <param name="done">Wat al gelukt is, met het langst geledene vooraan.</param>
    /// <param name="productive">
    /// Woorden die al iets opleverden. Eén plaats per beurt gaat naar zo'n woord, anders komt het op een trage site maar om de 2,5
    /// tot 5 dagen aan bod. Er komt geen verzoek bij: het neemt de plaats van een ander woord in.
    /// </param>
    public static IReadOnlyList<string> TermsForTurn(SiteDefinition site, IReadOnlyList<string> done, IReadOnlySet<string>? productive = null)
    {
        var alles = Terms(site);
        // IndexOf geeft -1 voor een woord dat nog nooit aan de beurt was: dat komt dus eerst.
        var volgorde = done.ToList();
        var plaatsen = Rotates(site) ? TermsPerSlowTurn : TermsPerTurn;
        var rij = alles.Except(EveryTurn).OrderBy(t => volgorde.IndexOf(t)).ToList();
        var beurt = rij.Take(plaatsen).ToList();

        // Niet wat er al tussen zit, en niet wat de laatste paar beurten al aan bod kwam.
        var recent = done.TakeLast(plaatsen * 3 + EveryTurn.Count).ToHashSet();
        if (productive is not null && !beurt.Any(productive.Contains) &&
            rij.FirstOrDefault(t => productive.Contains(t) && !recent.Contains(t)) is { } goed) beurt[^1] = goed;

        return EveryTurn.Concat(beurt).ToList();
    }

    /// <summary>
    /// Blijft dit zoekertje van een vorige beurt staan? Enkel als zijn zoekwoord nu niet aan de
    /// beurt was: anders is het er gewoon niet meer.
    /// </summary>
    /// <param name="doneNow">De zoekwoorden die deze beurt lukten op die site.</param>
    public static bool Stays(Listing listing, SiteDefinition site, IReadOnlyCollection<string> doneNow) =>
        Terms(site).Contains(listing.HuntTerm) && !doneNow.Contains(listing.HuntTerm) &&
        DateTime.Now - listing.HuntFoundAt < KeepFor;

    /// <summary>Gaat deze site via een browser, of vraagt ze een pauze tussen twee verzoeken? Dan krijgt ze maar een paar zoekwoorden per beurt.</summary>
    public static bool Rotates(SiteDefinition site) =>
        site.UseBridge || site.NeedsBrowser || site.Engine == SiteEngine.LinkText || site.PauseSeconds > 0;

    /// <summary>
    /// De zoekopdracht zelf, klaar om te bewaren: elk uur, met melding, op elke site die een
    /// zoekwoord aankan. Heeft een site een filter met een keuze "Computers ...", dan staat dat
    /// meteen goed; zonder dat gaat "486" vooral over autotypes.
    /// </summary>
    public static SavedSearch CreateSearch(IEnumerable<SiteDefinition> sites) => new()
    {
        Query = Query,
        IsHunt = true,
        SiteSettings = sites.Select(SettingFor).ToList(),
        Schedule = new SearchSchedule { Mode = ScheduleMode.Interval, IntervalMinutes = 60, NotifyOnNew = true }
    };

    /// <summary>
    /// Laat een site die er na het maken van de jacht bijkwam, vanzelf meedoen. Een site die je
    /// zelf uitvinkte, staat wel in de lijst en blijft dus uit.
    /// </summary>
    /// <returns>De namen van de sites die erbij kwamen.</returns>
    public static IReadOnlyList<string> AddNewSites(SavedSearch search, IEnumerable<SiteDefinition> sites)
    {
        if (!search.IsHunt) return Array.Empty<string>();

        var nieuw = sites.Where(s => search.For(s.Name) is null)
            .Select(s => search.HuntKind == HuntKind.Media ? MediaHunt.SettingFor(s) : SettingFor(s)).ToList();
        search.SiteSettings.AddRange(nieuw);
        return nieuw.Select(s => s.Site).ToList();
    }

    private static SiteSetting SettingFor(SiteDefinition site) => new()
    {
        Site = site.Name,

        // Een site die op filters alleen zoekt, kent geen vrije zoekwoorden (AutoScout24).
        Enabled = !site.AllowsEmptyQuery,
        Custom = ComputerCategory(site)
    };

    private static Dictionary<string, string> ComputerCategory(SiteDefinition site)
    {
        foreach (var filter in site.CustomFilters.Where(f => f.Kind == CustomFilterKind.Choice))
        {
            var keuze = filter.Options.FirstOrDefault(o =>
                o.Label.StartsWith("Computer", StringComparison.OrdinalIgnoreCase));

            if (keuze is not null) return new() { [filter.Key] = keuze.Value };
        }

        return new();
    }

    // ---------- de titel ----------

    private static readonly Regex Words = R(@"[\p{L}\p{N}]+");

    /// <summary>
    /// Een titel van hoogstens twee woorden aangevuld met de woorden uit de link. Bij Vinted is de
    /// titel vaak enkel het merk ("3DFx"), terwijl de link het hele verhaal vertelt
    /// ("/items/11221063396-3dfx-voodoo-3000-agp"). Zo'n kaart kon nooit als koopje herkend worden.
    /// </summary>
    public static string FullTitle(string title, string url)
    {
        var inTitel = Words.Matches(title).Select(m => m.Value).ToList();
        if (inTitel.Count > 2 || !Uri.TryCreate(url, UriKind.Absolute, out var adres)) return title;

        // Het laatste stuk van het pad, zonder het nummer van het zoekertje ervoor.
        var stuk = Regex.Replace(Uri.UnescapeDataString(adres.Segments[^1].Trim('/')), @"^[a-z]?\d{5,}-", "");
        var inLink = Words.Matches(stuk).Select(m => m.Value).ToList();
        if (inLink.Count <= inTitel.Count || inLink.Count(w => w.Any(char.IsLetter)) < 2) return title;

        var rest = inLink.Where(w => !inTitel.Contains(w, StringComparer.OrdinalIgnoreCase));
        return $"{title.Trim()} {string.Join(" ", rest)}".Trim();
    }

    // ---------- het oordeel ----------

    private static Regex R(string patroon) =>
        new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Wie zelf zoekt of ophaalt, verkoopt niets.</summary>
    private static readonly Regex Wanted = R(
        @"\b(gezocht|gevraagd|wanted|recherche|achète|gesucht|suche|inkoop|opkoop\w*|ik zoek|wij kopen|ik haal|inruilen|kopen wij|direct geld|gratis ophalen|hole|cerco|busco|procuro|compro|kupi[ęe]|skup\w*|szukam|poszukuj[ęe]|kostenlos(e abholung)?)\b");

    /// <summary>Te nieuw. Eén zo'n woord in de titel beslist, ook als er "retro" bij staat.</summary>
    private static readonly Regex Modern = R(
        @"\b(ryzen|threadripper|epyc|[rg]tx ?\d*|rx ?[4-9]\d{2,3}|core[ -]?(i[3579]|ultra|2|duo)|i[3579]([- ]?\d{3,5}\w*)?|xeon|" +
        @"pentium ?(gold|silver|dual|[ng]\d{4})|ddr ?[345]|nvme|m\.2|usb[- ]?c|displayport|" +
        @"(windows|win) ?(7|8|10|11)|w1[01]|am[345]\+?|lga ?\d{3,4}|socket (am\d|1\d{3}|775)|quad ?core|" +
        @"chromebook|macbook|imac|elitebook|probook|optiplex|elitedesk|prodesk|refurbished|raspberry|mining|" +
        @"(4|6|8|12|16|24|32|64) ?gb(?! ?(ide|scsi|hdd))( ddr\d?| ram)?)\b");

    /// <summary>
    /// Woorden die maar één ding kunnen betekenen, ook zonder rubriek eromheen.
    /// </summary>
    private static readonly (string Reason, Regex Pattern)[] Certain =
    {
        ("geluidskaart uit de ISA-tijd", R(
            @"\b(awe ?-?(32|64)\w*|aw64|sound ?blaster ?(1\.\d|2(\.0)?|16|32|pro|vibra|awe\w*|live|audigy\w*(?! (labs )?fx)|pci|isa)\b(?! studio)|vibra ?16\w*|" +
            @"gravis ultra\w*|ultrasound (max|pnp|ace)|ad-?lib (gold|\w*kaart|card|isa|music)|pro ?audio ?spectrum|opl ?[23]|" +
            @"ess ?(audiodrive|18[68]\d)|mt-?32|sc-?55\w*|lapc-?i?|wave ?blaster|creative (labs )?ct-?\d{4}|aureal|monster sound)\b")),
        ("3D-kaart uit de jaren 90", R(
            @"\b(3dfx|(3d|video) ?blaster|vo+doo ?[1-5]|voodoo (banshee|rush|graphics)|riva ?(128|tnt)\w*|tnt ?2|geforce ?(256|2|3|4)\b( ?(mx|ti)\w*)?|" +
            @"matrox (mystique|millennium|g\d+)|s3 (trio|virge|savage|vision)\w*|trio ?64\w*|tseng|et ?[46]000\w*|cirrus logic|ati (rage|mach|wonder)\w*)\b")),
        ("ISA-, VLB- of AGP-hardware", R(
            @"\b((8|16)[- ]?bits? isa|isa[- ]?(bus|kaart|card|karte|slot\w*|vga)|vlb|vesa local bus|agp)\b")),
        ("moederbord of processor van toen", R(
            @"\b(80[2345]?86|i[34]86|[2345]86 ?-?(dx|sx)\d?|socket ?(3|5|7|8|370)|slot ?1|baby ?at|pentium ?(1|2|3|i{1,3}|mmx|pro)|" +
            @"am5x86|k6-?[23]|cyrix|30[- ]?pins? simms?|simms?)\b")),
        ("pc uit de DOS- of Windows 9x-tijd", R(
            @"\b(ms-?dos|pc-?dos|(windows|win) ?(3\.\d+|95|98)(se)?|win9x|ibm (pc[- /]?(xt|at)|ps/?[12]|aptiva|thinkpad [3567]\d\d\w*)|" +
            @"deskpro|compaq (lte|contura|portable)|p200mmx)\b"))
    };

    /// <summary>
    /// Woorden die ook iets anders kunnen zijn: een Riva is een boot, een Hercules een fiets en
    /// 486 een onderdeelnummer. Ze tellen enkel naast een woord uit <see cref="Hardware"/>.
    /// </summary>
    private static readonly Regex Ambiguous = R(
        @"\b([2345]86|pentium ?(4|iv|[67]5|\d{2,3} ?mhz|[1-2]\d\d)|celeron|athlon( xp)?|duron|isa|vesa|eisa|voodoo|banshee|riva|hercules|trident|matrox|mystique|cirrus|s3|" +
        @"radeon ?(7[025]00|8500|9[0-8][05]0)\w*|sound ?blaster|roland|aztech|terratec|compaq|tulip|escom|olivetti|tandy|amstrad|highscreen|" +
        @"presario|aptiva|xt|dos|sdram|edo|crt)\b");

    private static readonly Regex Hardware = R(
        @"\b(pc'?s?|\w*computer(s|kast|behuizing|onderdelen)?|desktops?|laptops?|notebooks?|towers?|geheugen\w*|barrettes|\w*kaart(en)?|\w*moederbord(en)?|cartes?|\w*karten?|\w*cards?|" +
        @"mainboards?|motherboards?|cpu'?s?|processors?|vga|pci|isa|gpu'?s?|ordinateurs?|rechner|hardware|"+
        @"sched[ae]|tarjetas?|placas?|ordenador(es)?|computador(es)?|port[aá]til(es|i)?|processor[ei]|komputer\w*|kart[ay]?|p[łl]yt[ay] (g[łl][óo]wn\w+|pod)|procesor\w*|podzespo[łl]\w*|cz[ęe][śs]ci komputerow\w+|procesador(es)?|processador(es)?)\b");

    private static readonly Regex Old = R(
        @"\b(oude?|oudere|ouwe|vintage|r[eé]tro|antieke?|ancien(ne)?s?|vieux|vieil(le)?s?|alte[rs]?|zolder\w*|kelder(vondst|opruiming)?|antigu?[oa]s?|vecchi[oae]?|viej[oa]s?|d['’]epoca|star(y|a|e|ych)|zabytkow\w*|zabytek|" +
        @"(jaren|ann[eé]es|anni|a[nñ]os|anos|lata?) ['‘’]?[89]0|19[89]\d)\b");

    private static readonly Regex ScreenReaderTail = R(
        @"\s*(Nieuw venster of tabblad|Wordt in een nieuw venster of op een nieuw tabblad geopend|Opens in a new window or tab|" +
        @"Wird in neuem Fenster oder Tab geöffnet|La page s['’]ouvre dans (une nouvelle fenêtre|un nouvel onglet).*)\s*$");

    /// <summary>
    /// eBay plakt de tekst voor schermlezers aan de titel vast: "Sound Blaster 16Nieuw venster of
    /// tabblad". Die hoort niet op de kaart.
    /// </summary>
    public static string WithoutScreenReaderTail(string title) => ScreenReaderTail.Replace(title, "");

    private static readonly Regex Age = R(@"\b\d+ ?(jaar|jaren|maand(en)?|weken) oude?\b");

    private static readonly Regex Lot = R(
        @"\b(lot(je)?|partij(tje)?|doos|dozen|bak|hoop|stapel|verzameling|collectie|restant|\w*opruiming|konvolut|sammlung|posten|bulk|diverse|allerlei|lott[oi]|lotes?|mix|partia|paczka|karton|zestaw)\b");

    /// <summary>Waar een lot over moet gaan. Zonder laptops: een partij daarvan is bijna altijd kantoorspul van gisteren.</summary>
    private static readonly Regex LotOf = R(
        @"\b(pc'?s|\w*computers?|(pc|computer)[- ]?(onderdelen|spullen|materiaal|gerei|kasten|hardware)|\w*kaarten|moederborden|" +
        @"cartes (son|graphiques|m[eè]res)|ordinateurs?|grafikkarten|soundkarten|mainboards|motherboards|processors|schede|tarjetas|placas|ordenadores|computadores|komputer(y|[óo]w)|kart(y)? (graficzn|d[źz]wi[ęe]kow|muzyczn|komputerow|isa|agp)\w*|p[łl]yt(y)? g[łl][óo]wn\w+|podzespo[łl]\w*|cz[ęe][śs]ci komputerow\w+)\b");

    /// <summary>Hoort bij een computer, maar is er geen.</summary>
    private static readonly Regex Paper = R(
        @"\((19|20)\d\d\)\s*$|\b(\w*boek(en|je)?|handleiding(en)?|manuals?|manuale|notice|d[eé]butants|marabout|handbook|\w*handbuch|guide|magazines?|tijdschrift(en)?|livres?|rivist[ae]|revistas?|libr[oi]s?|livros?|manuales|manuais|b[uü]ch(er)?|cursus|poster|" +
        @"muismat|stickers?|t-?shirt|\w*kabels?|cables?|cd-?roms?|dvd|big ?box|speelkaart\w*|orakel\w*|pok[eé]mon|oracle|kaartspel\w*|catalog\w*|" +
        @"\w*printer|stampant[ei]|impresoras?|impressoras?|tastier[ae]|teclados?|altavoces|colunas|casse (pc|audio|acustiche)|(?<!\bcon )cav[oi]|\w*toetsenbord(en)?|souris|enceintes?|haut[- ]parleurs?|racing wheel|ksi[ąa][żz]k\w*|instrukcj\w*|podr[ęe]cznik\w*|czasopism\w*|gazet\w*|naklejk\w*|plakat\w*|podk[łl]adk\w*|klawiatur\w*|myszk?a?|g[łl]o[śs]nik\w*|s[łl]uchawk\w*|drukark\w*|figurk\w*|kurs|przewodnik\w*|[ćc]wiczenia|praca zbiorowa|w obrazkach|komputer [śs]wiat|cd-action|multimedialn\w*|telewizyjn\w*|encyklopedi\w*|p[łl]yt[ay]? cd|ledlamp\w*|\w*speakers?|\w*lautsprecher|\w*voedingen|power supply|punch cards?|keyboard|joysticks?|muis|mouse)\b");

    /// <summary>Spellen en programma's, tenzij er ook een toestel bij staat ("retro game pc").</summary>
    private static readonly Regex Software = R(
        @"\b(games?|\w*spi?el(en|len|letjes)?|jeux?|gioco|giochi|juegos?|jogos?|videogioc\w*|videojuegos?|spiele?|software|licentie|oem|diskettes?|floppy(['‘’]?s| disk\w*)?|disquettes?|gr[ay]|gier|oprogramowanie|dyskiet\w+)\b");

    private static readonly Regex GamesForPc = R(@"\b(jeux?|gioco|giochi)( vid[eé]os?)?( sur)? pc\b|\bgame for dos|\bpc[- ]?(games?|spi?el\w*|cd\w*)\b(?! ?(pc|computer))|\bgr[ay] komputerow\w+\b(?!.*\b(kart|p[łl]yt)).*|\bgr[ay] (retro |na )?pc\b|\bpc gra\b|\bvoor (de )?pc\b|\bcomputer ?spel\w*");

    private static readonly Regex Device = R(
        @"\b(pc'?s?|computers?|laptops?|desktops?|\w*kaart(en)?|\w*moederbord(en)?|set|motherboard|ordinateurs?|rechner|sched[ae]|tarjetas?|placas?|ordenador(es)?|computador(es)?|komputer\w*|kart[ay]?|p[łl]yt[ay] g[łl][óo]wn\w+)\b");

    /// <summary>Geluid van nu: een usb-kastje of een mengpaneel.</summary>
    private static readonly Regex ModernAudio = R(
        @"\b(dj|ddj|djm|mengpaneel|audio ?interface|usb|firewire|scarlett|focusrite|xonar|extern(e|al)?|headset|hoofdtelefoon|speakers?|" +
        @"x-?fi|dac|sound ?blaster ?(gs?\d|gc\d|x\d|z\w?|ae-?\d|audigy (labs )?fx|katana|play|roar|jam))\b");

    /// <summary>Auto's en ander spul waar "computer" of een los getal in voorkomt.</summary>
    private static readonly Regex OtherGoods = R(
        @"\b(motormanagement|ecu|boordcomputer|fiets\w*|duik\w*|audi|bmw|volkswagen|vw|opel|renault|ford|skoda|citro[eë]n|peugeot|volvo|" +
        @"mercedes|toyota|commodore|amiga|atari|z[łl]om|e-?waste|rafinacj\w*|odzysk\w*|macintosh|apple|nintendo|playstation|console|radiocassette|telefoon|horloge|calculator|zakjapanner|[ée]checs|speelgoed|" +
        @"postkaart\w*|postcards?|feldpost|litho\w*|ansicht\w*|wwi+|pc ~?1[89]\d\ds?|cartolina|promocard|filament|boombox|porcelain|borsa|\w*bril|camera|\w*advertenties|\d+-pc|pc-[xw]\w*\d+|\w*lampe?|cpsm|cpa|publicit[eé]|pochette|flamme|assurances|photo|gommes?|pins|tour eiffel|laptoptas\w*)\b");

    /// <summary>
    /// Is dit de moeite voor wie retro-pc's zoekt? De reden, of null.
    ///
    /// <para>De volgorde telt: eerst wat het zeker niet is, dan wat het zeker wel is, en pas
    /// dan de vage titels ("doos computeronderdelen"), want daar zitten de koopjes van wie
    /// niet weet wat hij verkoopt.</para>
    /// </summary>
    public static string? Judge(string title, string description = "")
    {
        if (string.IsNullOrWhiteSpace(title)) return null;

        // Een zoekertje van een vorige beurt kan die staart nog hebben.
        title = WithoutScreenReaderTail(title);

        if (Wanted.IsMatch(title) || Modern.IsMatch(title) || Paper.IsMatch(title) ||
            OtherGoods.IsMatch(title)) return null;

        if (Software.IsMatch(title) && !Device.IsMatch(GamesForPc.Replace(title, " "))) return null;

        foreach (var (reden, patroon) in Certain)
            if (patroon.IsMatch(title)) return reden;

        // "1 jaar oud" is net niet oud.
        var oud = Old.IsMatch(Age.Replace(title, " "));

        // Pas na de zekere woorden, en niet bij iets ouds: in een partij oude kaarten mag er
        // een usb-kaart zitten.
        if (!oud && ModernAudio.IsMatch(title)) return null;

        var hardware = Hardware.IsMatch(title);
        var recent = Modern.IsMatch(description);

        // "Isa kaart": het woord mag zijn eigen gezelschap niet zijn, vandaar het wegknippen.
        if (Ambiguous.IsMatch(title) && !recent && Hardware.IsMatch(Ambiguous.Replace(title, " ")))
            return "oude pc-hardware";

        if (!recent)
        {
            if (hardware && oud) return "oude computer of onderdelen";
            if (Lot.IsMatch(title) && LotOf.IsMatch(title)) return "lot computers of onderdelen";

            // Een nietszeggende titel met het goud in de tekst: "pc geluidskaart", en eronder
            // "Sound Blaster 16, ISA".
            if (hardware)
                foreach (var (reden, patroon) in Certain)
                    if (patroon.IsMatch(description)) return reden + " (staat in de beschrijving)";
        }

        return null;
    }
}
