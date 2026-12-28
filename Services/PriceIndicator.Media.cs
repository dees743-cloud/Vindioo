using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Hetzelfde album of dezelfde film herkennen, voor <see cref="CompareList"/>. Een cd heeft geen
/// typenummer; hij heet naar zijn artiest en titel. "CD - ABBA - Arrival" en "Abba arrival (cd)" zijn
/// hetzelfde: de woorden die overblijven, in welke volgorde ook, en dezelfde drager.
///
/// <para><b>De drager moet vaststaan</b> (<see cref="ReadCarrier"/>). Een elpee en een cd van hetzelfde
/// album kosten iets heel anders. Zegt de titel het niet, dan zegt de rubriek in de link het soms.</para>
///
/// <para><b>De uitgave ook.</b> Een woord als "picture disc", "promo" of "japan" blijft in de naam staan, en
/// nieuw staat apart van tweedehands. Zo staat een gewone plaat nooit naast een zeldzame persing.</para>
/// </summary>
public static partial class PriceIndicator
{
    /// <summary>Waar de muziek of de film op staat.</summary>
    public enum Carrier { Cd, CdSingle, Lp, Single, Maxi, Cassette, Dvd, BluRay, Vhs }

    private static Regex M(string patroon) => new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// De dragers, in de talen van de sites. Een cijfer erachter is een toestel ("CD-304", "LP120"), en
    /// "cd-speler" ook. Een jaartal of een gewicht ("LP 1981", "LP 180g") niet. Losse "single" en "maxi" zeggen pas iets samen met vinyl of cd.
    /// </summary>
    private const string GeenApparaat = @"(?![\p{L}\d])(?![\s\-]?(?!(19|20)\d\d\b|1[2458]0 ?gr?)\d{2,})";

    private static readonly Regex CdWoord = M(@"(?<!\p{L})(cd|compact ?disc|sacd)" + GeenApparaat);
    private static readonly Regex VinylWoord = M(@"\b(vinyle?|vinilo?|vinile|schallplatte|langspielplatte|elpee|plaat|disque|disco|winyl)\b");
    private static readonly Regex LpWoord = M(@"(?<!\p{L})[23]?(lp)" + GeenApparaat + @"|\b(elpee|langspielplatte|33 ?(t|tours|giri|rpm|toeren))\b");
    private static readonly Regex KleinWoord = M(@"\b(7 ?inch|45 ?(t|tours|giri|rpm|toeren)|vinyl[ \-]singles?|singles?[ \-]vinyl)\b|(?<!\d)7 ?(""|''|”|“|″)");
    private static readonly Regex MaxiWoord = M(@"\b(12 ?inch|maxi([ \-]?single)?)\b|(?<!\d)12 ?(""|''|”|“|″)");
    private static readonly Regex SingleWoord = M(@"\b(singles?|maxi|singolo|sencillo)\b");
    private static readonly Regex TapeWoord = M(@"\b(cassettes?|musicassett[ae]|cassettebandjes?|kassette|musikkassette|mc|k7|tape)\b");
    private static readonly Regex DvdWoord = M(@"(?<!\p{L})dvd" + GeenApparaat);
    private static readonly Regex BluRayWoord = M(@"\bblu[ \-]?ray\b|\b(4k )?uhd\b");
    private static readonly Regex VhsWoord = M(@"\b(vhs|videoband|videocassett[ae]|videokassette|video ?cassette)\b");

    /// <summary>
    /// Meer dan één titel voor die prijs, of een keuze eruit. "2 LP" hoort daar niet bij: een
    /// dubbelalbum is één titel. Een meervoud wel: "cd's Abba".
    /// </summary>
    private static readonly Regex Stapel = M(
        @"\b(lot(je|s)?|lott[oi]|lotes?|konvolut|partij\w*|bund(el|le)|pa[ck]k?et|pack|stapel|doos|kiste?|diverse|verschillende|verschiedene|vari[eo]?|varios|varias|divers(es)?|" +
        @"collecti\w+|collezione|colecci[oó]n|cole[cç][aã]o|\w*sammlung\w*|\w*verzameling\w*|raccolta|kolekcja|cds|dvds|lps|elpees|platen|\w*schallplatten|vinyls|vinili|vinilos|vinyles|disques|discos|dischi|" +
        @"videobanden|videocassette[ns]|videokassetten|kassetten|singles|alben|albums|films|filme|pel[ií]culas|peliculas|per stuk|je stuk|zu je|st[uü]ck|keuze|stuks|cadauno|cad|each|a scelta|etc|enz)\b|" +
        @"\b(cd|dvd|lp)\s?['’`´]\s?s\b|(?<![\p{L}\d])([5-9]|[1-9]\d{1,2}) ?x? ?(cd|dvd|lp|vhs|vinyl|vinil|k7)|\btrilog\w+|\b(deel|vol|episode) ?\d ?(en|t/?m|tot|[-&+/]) ?\d");

    /// <summary>Er staat een drager in de titel, en toch is het geen plaat, cd of film.</summary>
    private static readonly Regex GeenMedia = M(
        @"\b(kast(je)?|rek(je)?|regal|st[aä]nder|houder|frame|lijst|rahmen|cornice|klok|wanduhr|uhr|orologio|reloj|lamp|onderzetters?|untersetzer|tas|tasche|" +
        @"t-?shirt|shirt|hoodie|pullover|jas|jacke|camiseta|maglia|pet|cap|mok|mug|becher|tasse|taza|tazza|poster|plakat|affiche|p[oó]ster|manifesto|sticker|aufkleber|pin|button|badge|patch|aufn[aä]her|puzzle|puzzel|spel|spiel|game|juego|gioco|cd-?rom|cd-?i|video ?cd|" +
        @"boek|buch|book|livre|libro|biografie|tijdschrift|zeitschrift|magazine|magazin|revista|rivista|revue|krant|programma|tour ?book|songbook|partituur|noten|partitions?|spartit\w+|partituras?|" +
        @"tickets?|karten|eintritt\w*|konzert ?karten?|kaarten|entradas?|biglietti|funko|figuur|figur\w*|lego|postkaart|postcard|ansichtkaart|postkarte|cartolina|carte postale|stamps?|briefmarken?|postzegels?|" +
        @"leeg|lege|leer|leere|leerh[uü]lle|empty|vuot[oai]|vac[ií]a|vide|custodia|car[aá]tula|fodera|sleeve only|nur (das )?cover|nur h[uü]lle|enkel hoes|alleen (de )?hoes|solo (la )?(copertina|portada|custodia)|sin disco|senza disco|zonder (cd|lp|plaat|disc)|ohne (cd|lp|platte)|booklet only|inlay|" +
        @"kopie|copie|copy|gebrannt|gebrande?|cd-?r|dvd-?r|bootleg|promo ?poster|replica|reproducti\w+|h[oö]rbuch|h[oö]rspiel|luisterboek|audiobook|karaoke|hologra\w+|goldene schallplatte|gouden plaat|disco d'oro|award|display)\b");

    /// <summary>
    /// Een speler, een spelcomputer, iets voor een pc of een merk dat enkel toestellen maakt. Dan leest <see cref="ReadModel"/> de
    /// titel, zoals voordien: "Philips CD-304", "cd speler Volvo V50".
    /// </summary>
    private static readonly Regex Toestel = M(
        @"\b(\w*spelers?|\w*players?|\w*recorders?|\w*spieler|lecteur|lettore|reproductor|lector|leitor|odtwarzacz|\w*radio|\w*deck|\w*wisselaar|\w*wechsler|changer|walkman|discman|tv|combi|televisie|" +
        @"\w*versterker|receiver|tuner|hifi|hi-fi|stereo ?(set|toren|anlage)|platine|plattenspieler|giradischi|tocadiscos|gira-?discos|xbox|playstation|ps[1-5]|wii|switch|nintendo|sega|camcorder|laptop|pcs?|computer|drive|brander|brenner|" +
        @"windows|drivers?|treiber|sound ?blaster|3dfx|radeon|geforce|matrox|athlon|pentium|agp|pcie?|isa|disco duro|grafikkarte|videokaart|carte graphique|(placa|tarjeta) \w+|amstrad|commodore|atari|msx|" +
        @"denon|marantz|technics|pioneer|yamaha|kenwood|onkyo|panasonic|jvc|aiwa|akai|teac|sansui|thorens|harman|rotel|nad|luxman|grundig|blaupunkt|audio-?technica|pro-?ject|lenco|dual|canon|nikon|volvo|bmw|audi|volkswagen|vw|mercedes)\b");

    /// <summary>Beschadigd of zonder stuk, in woorden die enkel bij platen en schijven voorkomen.</summary>
    private static readonly Regex Versleten = M(
        @"\b(kras(sen|jes|je)?|bekrast\w*|kratzer|zerkratzt|verkratzt|scratch(es|ed)?|ray(é|ee|ures?)|graffi\w*|rigat\w+|ara[nñ]azos|rayad\w+|springt|tikt|skips?|warped|krom|verwellt|wellig|" +
        @"slechte staat|matige staat|schlechter zustand|zonder (hoes|doosje|boekje)|ohne (h[uü]lle|cover|booklet)|sans (pochette|bo[iî]tier)|sin (caja|portada)|senza (custodia|copertina))\b");

    /// <summary>Nieuw is een andere markt: een winkel vraagt voor een heruitgave meer dan een ander voor een gebruikte.</summary>
    private static readonly Regex Nieuw = M(@"\b(nieuw|nieuwe|neu|neue|neuf|neuve|brand new|nuov[oa]|nuev[oa]|novo|nowy|sealed|geseald|sigillat[oa]|precintad[oa]|versiegelt|ovp|eingeschwei(ss|ß)t|scell[eé]e?)\b(?! ?(staat|order))");

    /// <summary>
    /// Zegt welke uitgave het is. Deze woorden blijven in de naam staan, maar ze maken van "ABBA" nog geen titel.
    /// </summary>
    private static readonly HashSet<string> Uitgave = new(StringComparer.Ordinal)
    {
        "deluxe", "limited", "limitee", "limitiert", "limitierte", "limitata", "limitada", "remaster", "remastered", "remasterd", "reissue", "repress",
        "anniversary", "collectors", "collector", "special", "box", "boxset", "coffret", "cofanetto", "steelbook", "digipack", "digipak", "picture",
        "pictured", "colored", "coloured", "gekleurd", "farbig", "transparent", "marbled", "splatter", "promo", "promotional", "testpressing", "test", "press", "pressing",
        "persing", "pressung", "first", "1st", "eerste", "erstpressung", "erstauflage", "originalpressung", "japan", "japanese", "obi", "uk", "us", "usa", "mono", "quadraphonic",
        "signed", "gesigneerd", "signiert", "gesigneerde", "signe", "firmato", "numbered", "genummerd", "nummeriert", "180g", "180gr", "180", "gram", "audiophile", "mfsl", "mofi",
        "import", "rental", "exrental", "huurvideo", "hartbox", "uncut", "gatefold", "klaphoes", "edition", "editie", "edizione", "edicion", "version", "versie", "extended", "directors", "cut"
    };

    /// <summary>
    /// Woorden die niets over het album of de film zeggen. Een eigen lijst, want die van de toestellen
    /// gooit ook "gold", "black" en "disc" weg, en dan is ABBA Gold gewoon ABBA.
    /// </summary>
    private static readonly HashSet<string> MediaBijzaak = new((
        "cd cds dvd dvds lp lps vinyl vinyle vinil vinilo vinile winyl schallplatte schallplatten langspielplatte elpee plaat platte disque disco disc discs disk vhs video videoband videocassette videocassetta videokassette " +
        "cassette cassetta cassettebandje musicassette musicassetta musikkassette kassette mc k7 tape blu ray bluray 4k uhd sacd compact 7 12 inch maxi single singolo 33 45 rpm tours giri toeren t 2lp 3lp 2cd 3cd 2dvd 3dvd " +
        "album film movie pelicula muziek musik music musique musica audio stereo the a an of and de het een en van met in la le les el los las il lo gli i un una uno et e y und der die das den dem mit von pour per con " +
        "te koop tk verkaufe vendo vends vendre sale zeer goed goede sehr gut guter gute zustand staat top topstaat nieuwstaat neuwertig nm ex vg mint near excellent excellente bon tres etat buono ottimo ottime ottimo condizioni condizione stato buen estado muy bueno perfecto perfette " +
        "gebruikt gebruikte gebraucht used usato usata usado usada occasion tweedehands 2dehands 2ehands origineel originele original originale originales originalverpackt zgan mooi mooie zeldzaam zeldzame rare raro rara selten " +
        "vintage retro jaren anni annees 60 70 80 90 60s 70s 80s 90s 70er 80er 90er nl ned nederlands nederlandse gesproken ondertiteld deutsch deutsche german italiano italiana ita spanish espanol castellano francais vf " +
        "nieuw nieuwe neu neue neuf neuve nuovo nuova nuevo nueva novo nowy sealed geseald sigillato sigillata precintado precintada versiegelt ovp eingeschweisst scelle scellee und unbespielt " +
        "dubbel dubbele dubbelalbum dubbelelpee double doppel doppelalbum doppio doppia doble duplo compleet complete komplett completo met hoes cover hulle booklet boekje inclusief incl inkl ist is im auf op als ongespeeld gratis verzending versand spedizione getest getestet").Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>
    /// De drager uit een stuk tekst, of null als er geen of meer dan een in staat. <paramref name="sure"/>
    /// is onwaar bij enkel "vinyl": dat kan ook een singletje zijn, en dat is goedkoper dan een elpee.
    /// </summary>
    internal static Carrier? ReadCarrier(string tekst, out bool sure)
    {
        sure = true;
        var soorten = new HashSet<Carrier>();

        if (VhsWoord.IsMatch(tekst)) soorten.Add(Carrier.Vhs);
        if (DvdWoord.IsMatch(tekst)) soorten.Add(Carrier.Dvd);
        if (BluRayWoord.IsMatch(tekst)) soorten.Add(Carrier.BluRay);
        if (CdWoord.IsMatch(tekst)) soorten.Add(SingleWoord.IsMatch(tekst) ? Carrier.CdSingle : Carrier.Cd);
        if (LpWoord.IsMatch(tekst)) soorten.Add(Carrier.Lp);
        if (KleinWoord.IsMatch(tekst)) soorten.Add(Carrier.Single);
        else if (MaxiWoord.IsMatch(tekst) && !soorten.Contains(Carrier.CdSingle) && !soorten.Contains(Carrier.Lp)) soorten.Add(Carrier.Maxi);
        if (soorten.Count == 0 && VinylWoord.IsMatch(tekst))
        {
            soorten.Add(SingleWoord.IsMatch(tekst) ? Carrier.Single : Carrier.Lp);
            sure = false;
        }

        // "Cassette" zegt ook iets bij een video ("VHS cassette"), dus enkel als er niets anders staat.
        if (soorten.Count == 0 && TapeWoord.IsMatch(tekst)) soorten.Add(Carrier.Cassette);

        return soorten.Count == 1 ? soorten.First() : null;
    }

    /// <summary>
    /// De drager uit de rubriek in de link: "/cd-s-en-dvd-s/vinyl-pop/m123-abba-arrival". Het laatste stuk is
    /// de titel zelf en telt niet mee. "cd-s-en-dvd-s" noemt er twee en zegt dus niets.
    /// </summary>
    private static Carrier? CarrierFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var adres)) return null;

        foreach (var stuk in adres.Segments.SkipLast(1).Reverse())
        {
            var woorden = Uri.UnescapeDataString(stuk).Trim('/').Replace('-', ' ');
            if (woorden.Length > 0 && ReadCarrier(woorden.Replace("cassettebandjes", "cassette"), out _) is { } drager) return drager;
        }

        return null;
    }

    /// <summary>De naam van een drager op de kaart.</summary>
    internal static string Naam(Carrier drager) => drager switch
    {
        Carrier.Cd => "cd", Carrier.CdSingle => "cd-single", Carrier.Lp => "lp", Carrier.Single => "7\"", Carrier.Maxi => "12\"",
        Carrier.Cassette => "cassette", Carrier.Dvd => "dvd", Carrier.BluRay => "blu-ray", _ => "vhs"
    };

    /// <summary>
    /// Gaat dit zoekertje over muziek of film? Dan geldt <see cref="ReadMedia"/> en niet
    /// <see cref="ReadModel"/>, ook als daar niets zekers uitkomt.
    /// </summary>
    internal static bool IsMedia(Listing listing) =>
        !Toestel.IsMatch(listing.Title) &&
        !Modelcode.Matches(listing.Title).Any(m => IsEchteCode(m) && m.Groups["sep"].Value is "" or "-") &&
        (ReadCarrier(listing.Title, out _) is not null || CarrierFromUrl(listing.Url) is not null);

    /// <summary>
    /// Welk album of welke film dit is, of null als het er niet zeker staat. Of de titel enkel de artiest
    /// noemt, is hier niet te zien; dat zoekt <see cref="OnlyArtist"/> uit met de hele lijst ernaast.
    /// </summary>
    internal static ModelName? ReadMedia(Listing listing)
    {
        // Bij Vinted is de titel vaak enkel "ABBA", en staat de rest in de link.
        var titel = RetroPc.FullTitle(listing.Title ?? "", listing.Url);
        if (Stapel.IsMatch(titel) || GeenMedia.IsMatch(titel)) return null;

        var zeker = true;
        var drager = ReadCarrier(titel, out zeker);
        var rubriek = CarrierFromUrl(listing.Url);

        // Noemt de titel er twee ("LP + CD"), dan beslist de rubriek niet: het blijft een andere uitgave.
        if (drager is null && (CdWoord.IsMatch(titel) || DvdWoord.IsMatch(titel) || LpWoord.IsMatch(titel) || VhsWoord.IsMatch(titel))) return null;
        if (drager is null || !zeker) (drager, zeker) = rubriek is null ? (drager, zeker) : (rubriek, true);
        if (drager is not { } soort) return null;

        // Tussen haakjes staat een jaartal er enkel als uitleg: "Arrival (LP, 1976)".
        titel = Regex.Replace(titel, @"(?<=\([^()]*)\b(19|20)\d\d\b(?=[^()]*\))", " ");
        var woorden = Normaal(titel).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => (w.Length >= 2 || char.IsDigit(w[0])) && !MediaBijzaak.Contains(w)).Distinct().ToList();

        // Een jaartal is meestal dat van de persing. Blijft er zonder weinig over, dan kan het de titel zijn:
        // "Van Halen 1984".
        bool IsJaar(string w) => w.Length == 4 && w.All(char.IsDigit) && w[..2] is "19" or "20";
        if (woorden.Count(w => !IsJaar(w) && !Uitgave.Contains(w)) >= 3) woorden.RemoveAll(IsJaar);

        var kern = woorden.Where(w => !Uitgave.Contains(w)).ToList();
        if (kern.Count is < 2 or > 9 || !kern.Any(w => w.Length >= 3 && w.All(char.IsLetter)) ||
            kern.Any(w => w.Count(char.IsDigit) > 5)) return null;

        var nieuw = Nieuw.IsMatch(titel);
        var sleutel = $"{Naam(soort)}{(zeker ? "" : "?")}{(nieuw ? "+nieuw" : "")}={string.Join(" ", woorden.Order(StringComparer.Ordinal))}";

        return new ModelName(sleutel, $"{string.Join(" ", woorden)} ({(zeker ? Naam(soort) : "vinyl")}{(nieuw ? ", nieuw" : "")})", kern.ToHashSet());
    }

    // ---------- voor de jacht, zie MediaHunt ----------

    /// <summary>De woorden van een titel, zonder wat niets over het album of de film zegt.</summary>
    internal static IEnumerable<string> MediaWords(string titel) =>
        Normaal(titel).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !MediaBijzaak.Contains(w));

    /// <summary>Eén plaat, cd of film: geen stapel, en geen poster of lege hoes.</summary>
    internal static bool IsEenTitel(string titel) => !Stapel.IsMatch(titel) && !GeenMedia.IsMatch(titel);

    private static readonly Regex LosCdWoord = M(@"\bcd\b");

    /// <summary>
    /// De drager uit de titel, en anders uit de rubriek. "LP + CD" is geen van beide, en "CD 14 titres" in de
    /// rubriek "disco-pop" is geen plaat.
    /// </summary>
    internal static Carrier? CarrierOf(Listing listing, string titel) =>
        ReadCarrier(titel, out _) ?? (LosCdWoord.IsMatch(titel) || CdWoord.IsMatch(titel) || DvdWoord.IsMatch(titel) || LpWoord.IsMatch(titel) || VhsWoord.IsMatch(titel) ? null : CarrierFromUrl(listing.Url));

    internal static bool IsGeenMedia(string titel) => GeenMedia.IsMatch(titel);
    internal static bool IsNieuweMedia(string titel) => Nieuw.IsMatch(titel);
    internal static bool IsVersleten(string tekst) => Versleten.IsMatch(tekst);
    internal static bool IsVersleten(Listing listing) => IsVersleten($"{listing.Title} {listing.Description}");

    private static string Woordsleutel(IReadOnlySet<string> woorden) => string.Join(" ", woorden.Order(StringComparer.Ordinal));

    /// <summary>
    /// Mag hier een koopjeslabel op? Niet bij enkel "vinyl", want dan kan het een singletje tussen de elpees
    /// zijn, en niet bij krassen of een ontbrekende hoes.
    /// </summary>
    private static bool MagKoopje(Listing listing, ModelName model) =>
        !model.Key.Contains('?') && !IsVersleten(listing);

    /// <summary>
    /// De namen die enkel een artiest of een reeks noemen: "Pink Floyd LP", "Disney VHS". Die zijn aan één titel
    /// niet te herkennen, maar in de lijst wel: rond een artiest staan er veel verschillende titels
    /// die met dezelfde woorden beginnen, en rond een album niet.
    /// </summary>
    internal static HashSet<string> OnlyArtist(IEnumerable<ModelName> namen)
    {
        // Dezelfde woorden op een andere drager is dezelfde titel, dus enkel de woorden tellen.
        var lijst = namen.Select(n => n.Words).ToList();
        var aantal = lijst.GroupBy(Woordsleutel).ToDictionary(g => g.Key, g => (Woorden: g.First(), Aantal: g.Count()));

        // Per woord welke titels het hebben: anders is het bij duizenden titels elk met elk vergelijken.
        var perWoord = aantal.SelectMany(a => a.Value.Woorden.Select(w => (w, a.Key))).ToLookup(x => x.w, x => x.Key);

        return aantal.Where(a =>
        {
            var zeldzaamst = a.Value.Woorden.MinBy(w => perWoord[w].Count())!;
            var langer = perWoord[zeldzaamst].Where(k => k != a.Key && a.Value.Woorden.IsProperSubsetOf(aantal[k].Woorden)).ToList();
            var verschillend = langer.Count(k => aantal[k].Aantal >= 2);
            return verschillend >= AlbumsVanaf || langer.Count >= Math.Max(ArtiestVanaf, 2 * a.Value.Aantal);
        }).Select(a => a.Key).ToHashSet();
    }

    /// <summary>Zoveel langere titels die elk meer dan eens te koop staan: dat zijn albums van dezelfde artiest.</summary>
    internal const int AlbumsVanaf = 3;

    /// <summary>
    /// Of zoveel langere titels in het algemeen, en dubbel zoveel als de naam zelf voorkomt. Rond "Pink
    /// Floyd The Wall" staan er ook langere, met de naam van een verkoper of een jaartal erbij.
    /// </summary>
    internal const int ArtiestVanaf = 4;
}
