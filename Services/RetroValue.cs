using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>Eén gewild stuk: hoe je het in een titel herkent en waarmee je de prijs opzoekt.</summary>
/// <param name="Top">Zo gewild dat je er ook van wil horen als er geen prijs bij staat.</param>
public sealed record RetroProduct(string Name, string SearchTerm, Regex Pattern, bool Top = false);

/// <summary>
/// Welke stukken gewild zijn in de retro-pc-wereld, en welke titels echt over zo'n stuk gaan.
/// De keuze komt van de eigenaar (26 december 2026): alles van 3dfx, de populaire Sound
/// Blasters, en een set computers voor weinig geld.
///
/// <para>Waarom een vaste lijst en geen prijsindicatie per zoekertje: een lijst van een twintigtal
/// modellen moet hoogstens één keer per week opgezocht worden, hoeveel zoekertjes er ook
/// binnenkomen. En "Voodoo 2" heeft geen modelnummer dat <see cref="PriceIndicator"/> herkent.</para>
/// </summary>
public static class RetroValue
{
    private static Regex R(string patroon) =>
        new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// "Wave Blaster" is ook een jetski van Yamaha, een zwemband van Bestway en een hengel van Penn: zes van de zeven meldingen tot 28
    /// december 2026 waren fout. Er moet dus iets van geluid of van Creative bij staan. En "Wave Blaster-Anschluss" is een aansluiting.
    /// </summary>
    private const string WaveBlaster = @"\bwave ?blaster\b(?![ -]?(header|connector|aansluiting|anschlu\w*|port|stecker))";

    private const string SoundWord = @"(creative|midi|wave ?table|sound ?blaster|(sound|daughter) ?(card|board)|\w*geluidskaart\w*|soundkarte\w*|carte son|scheda audio|tarjeta de sonido|placa de som|isa|general midi)";

    /// <summary>
    /// De mediaan van wat er in december 2026 op eBay verkocht was (738 verkopen samen, zie docs/jacht.md). Er wordt maar één stuk
    /// per beurt opgezocht, en op 28 december hadden er nog maar 6 een verkoopprijs. Tot die er is, telt deze.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, decimal> StartValues = new Dictionary<string, decimal>
    {
        ["3dfx Voodoo 5"] = 474, ["Gravis Ultrasound"] = 426, ["Roland MT-32"] = 249, ["Sound Blaster AWE64 Gold"] = 238,
        ["3dfx Voodoo 2"] = 224, ["3dfx Voodoo 3"] = 169, ["Aureal Vortex 2"] = 169, ["Roland Sound Canvas"] = 162,
        ["3dfx Voodoo Banshee"] = 140, ["Sound Blaster AWE32"] = 113, ["Sound Blaster AWE64"] = 62, ["Sound Blaster 16"] = 50
    };

    /// <summary>Enkel voor de controles, die nagaan wat er gebeurt met een stuk waar nog niets over gekend is.</summary>
    internal static bool UseStartValues { get; set; } = true;

    public static decimal? StartValue(RetroProduct product) => UseStartValues && StartValues.TryGetValue(product.Name, out var prijs) ? prijs : null;

    /// <summary>De gewilde stukken, het waardevolste eerst: zo wordt ook de prijs eerst opgezocht.</summary>
    public static readonly IReadOnlyList<RetroProduct> Products = new RetroProduct[]
    {
        new("3dfx Voodoo 5", "voodoo 5 5500", R(@"\bvoodoo ?5\b(?!-)|\bvoodoo ?5500\b"), Top: true),
        new("3dfx Voodoo 4", "voodoo 4 4500", R(@"\bvoodoo ?4\b(?![.,]\d)|\bvoodoo ?4500\b"), Top: true),
        new("Sound Blaster AWE64 Gold", "awe64 gold", R(@"\bawe[ -]?64\b.*\bgold\b|\bgold\b.*\bawe[ -]?64\b|\bawe[ -]?64gold\b|\bct-?4390\b"), Top: true),
        new("3dfx Voodoo 2", "3dfx voodoo 2", R(@"\bvoodoo ?(2|ii)\b(?![.,]\d)|\bmonster 3d ?(2|ii)\b|\bvoodoo dragon ?2\b"), Top: true),
        new("3dfx Voodoo 3", "3dfx voodoo 3", R(@"\bvoodoo ?(3|iii)\b|\bvoodoo ?1? ?(2000|3[05]00)\b"), Top: true),
        new("3dfx Voodoo 1", "3dfx voodoo", R(@"\bvoodoo ?(1|graphics)\b(?![.,]\d)|\bmonster 3d\b(?! ?(2|ii)\b)|\bmaxi ?gamer 3d\b(?! ?(2|ii)\b)"), Top: true),
        new("3dfx Voodoo Banshee", "voodoo banshee", R(@"\b(voodoo|3dfx|3d ?blaster)\b.*\bbanshee\b"), Top: true),
        new("3dfx Voodoo Rush", "voodoo rush", R(@"\bvoodoo rush\b"), Top: true),
        new("Gravis Ultrasound", "gravis ultrasound", R(@"\bgravis ultra ?sound\b|\bprimax\b.*\bsound ?storm\b"), Top: true),
        new("Roland SCC-1", "roland scc-1", R(@"\broland\b.*\bscc-?1\b|\bscc-?1\b.*\broland\b"), Top: true),
        new("AdLib", "adlib sound card", R(@"^(?!.*\b(compat\w*|kompat\w*|diy|kit|sergey)).*\bad-?lib\b.*\b(gold|isa|music synth\w*|\w*(card|kaart|karte)|carte|scheda)\b"), Top: true),
        new("Creative Game Blaster", "creative game blaster", R(@"\bcreative\b.*\b(game ?blaster|music system)\b|\bct-?1300a?\b"), Top: true),
        new("Roland MT-32", "roland mt-32", R(@"^(?!.*\b(emulator|raspberry|munt|mt-?32-?pi|main ?board|pcb|knobs?|buttons?)\b).*(\broland\b.*\b(mt-?32|cm-?32l|lapc-?i|lapc-?1)\b|\b(mt-?32|cm-?32l|lapc-?i)\b.*\b(roland|midi)\b)")),
        new("Roland Sound Canvas", "roland sc-55", R(@"\b(roland|sound ?canvas)\b.*\bsc ?-?(33|50|55|88)\w*|\bsc ?-?(33|50|55|88)\w*.*\b(roland|sound ?canvas)\b")),
        new("Aureal Vortex 2", "aureal vortex 2", R(@"\baureal\b.*\bvortex ?2\b|\bvortex ?2\b.*\baureal\b|\bau8830\b|\bmonster sound mx300\b")),
        new("Yamaha XG-kaart", "yamaha db50xg", R(@"\b(db|sw)-?(50|51|60|1000) ?-?xg\b")),
        new("Pro Audio Spectrum", "pro audio spectrum", R(@"\bpro ?audio ?spectrum\b(?!.*\b(analy[sz]\w*|meter)\b)")),
        new("Sound Blaster AWE64", "awe64", R(@"\bawe[ -]?64\b(?!.*\bgold\b)|\bct-?(4380|4500|4520)\b")),
        new("Sound Blaster AWE32", "awe32", R(@"\bawe[ -]?32\b|\b32 awe\b|\bct-?(2760|39[089]0)\b")),
        new("Sound Blaster 32", "sound blaster 32", R(@"\bsound ?blaster ?-?32\b|\bct-?36[0-7]0\b")),
        new("Sound Blaster 1.x of 2.0", "sound blaster 2.0", R(@"\bsound ?blaster ?(1\.[05]|2\.0)\b|\bct-?13[25]0b?\b")),
        new("Sound Blaster Pro", "sound blaster pro isa", R(@"\bct-?(1330a?|1600|2600)\b|\bsound ?blaster ?pro\b(?!.*\b(gaming|extern\w*|usb|sb\d{4}|ae-?\d|h\d)\b)")),
        new("Sound Blaster 16", "sound blaster 16 isa", R(@"\bsound ?blaster ?-?16\b(?!.*\bpci\b)|\bct-?(17[4-7]0|22\d0|2770|2[89]\d0|41\d0)\b")),
        new("Creative Wave Blaster", "wave blaster", R(WaveBlaster + @"(?<=\b" + SoundWord + @"\b.*)|" + WaveBlaster + @"(?=.*\b" + SoundWord + @"\b)|\bct-?19[01]0\b")),
        new("Sound Blaster Audigy 2 ZS", "audigy 2 zs", R(@"\baudigy ?2 ?zs\b(?!.*\b(extern\w*|hub|notebook|pcmcia)\b)")),
        new("GeForce 256", "geforce 256", R(@"\bgeforce ?256\b(?! ?mb)")),
        new("GeForce 3", "geforce 3 ti", R(@"\bgeforce ?3\b")),
        new("GeForce 4 Ti", "geforce 4 ti", R(@"\bgeforce ?4 ?ti\b")),
        new("Radeon 9800", "radeon 9800 agp", R(@"\bradeon ?9800")),
        // Nog geen echte retro, wel de topmodellen van toen (28 december 2026, zie docs/jacht.md). Geen "Top": zonder
        // prijs of zonder vergelijking zeggen ze niets. "Titan GTX" is een skijas van Spyder, en de Titan X, Xp,
        // Black, Z en V zijn andere kaarten.
        new("GeForce 8800 Ultra", "8800 ultra", R(@"\b8800 ?-?ultra\b")),
        new("GeForce 8800 GTX", "8800 gtx", R(@"\b8800 ?-?gtx\b|\bgtx ?-?8800\b(?! ?ultra)")),
        new("GeForce GTX 295", "gtx 295", R(@"\bgtx ?-?295\b")),
        new("GeForce GTX 690", "gtx 690", R(@"\bgtx ?-?690\b")),
        new("GeForce GTX Titan", "gtx titan", R(@"^(?!.*\b(spyder|ski\w*|\w*jas|jack(et)?|jacke|veste?|broek|gore-?tex|maxwell|pascal|12 ?gb?)\b).*\b(gtx|geforce)[ -]?titan\b(?![ -]?(x|xp|z|v|black|rtx)\b)")),
        new("486-moederbord", "486 mainboard", R(@"^(?!.*\b(versa|laptop|notebook|thinkpad|toshiba)\b).*(\b[i8]*486\w*\b.*\b(moederbord|motherboard|mainboard|p[łl]yt[ay] g[łl][óo]wna)\b|\b(moederbord|motherboard|mainboard|p[łl]yt[ay] g[łl][óo]wna)\b.*(?<!\bnr )\b[i8]*486)")),
        new("386-moederbord", "386 mainboard", R(@"\b[i8]*386\w*\b.*\b(moederbord|motherboard|mainboard|p[łl]yt[ay] g[łl][óo]wna)\b|\b(moederbord|motherboard|mainboard|p[łl]yt[ay] g[łl][óo]wna)\b.*(?<!\bnr )\b[i8]*386"))
    };

    /// <summary>
    /// Wat bij zo'n stuk hoort maar het nooit zelf is, in de talen van de sites. Gemeten: een
    /// koelerhouder voor een Voodoo 2 staat voor € 5 te koop, onderzetters met het Voodoo-logo voor
    /// € 18, en een reclame uit een tijdschrift voor € 23.
    /// </summary>
    private static readonly Regex Part = R(
        // houders, deksels en modules
        @"\w*halterung|\bbridge\b|\w*blenden?\b|upgrade|\b(expansion|memory|speicher) (module?|erweiterung)|memory expansion|wavetable memory|\bsimm\w*|" +
        // papier
        @"handleiding|gebruiksaanwijzing|handb[uü]\w+|handbook|anleitung|\bguide\b|\bmanuale?s?\b|\bnotice\b|mode d'emploi|istruzioni|" +
        @"advertisement|advertentie|\bpublicit[eéà]\w*|\bwerbung\b|\bwerbeanzeige|brochure|folder|\bprospe[ck]t\w*|magazine|" +
        // versiering en namaak
        @"poster|sticker|aufkleber|autocollant|\blogo\b|coasters?\b|onderzetter|untersetzer|dessous de verre|sleutelhanger|keychain|schl[uü]sselanh[aä]nger|porte-?cl[eé]s?|" +
        @"mouse ?(pad|mat)|muismat|mau[sz]pad|mausmatte|tapis de souris|tappetino|alfombrilla|desk ?mat|" +
        @"\bmugs?\b|\btasse\b|magnee?t|t-?shirt|\bpins?\b(?! ?(header|isa|simm))|replica|\bkein\b|\bklo+n\b|\bclone\b|" +
        // enkel de schijf, ook als er "Graphics Card" in de titel staat
        @"\b(dis[ck]s?|cds?|software|drivers?|floppy|floppies|disquettes?|disketten?) (only|alleen|seule?s?|leer)\b|\b(only|nur|enkel|alleen|seulement) (the |de |die |le )?(dis[ck]s?|cds?|software|drivers?|treiber)\b|" +
        // hetzelfde in het Italiaans, Spaans en Portugees
        @"\bmanual(es)?\b|\bmanuels?\b|manuais|istruzioni|instrucciones|pubblicit[aà]|publicidad|pegatina|adesiv[oi]|autocolante|portachiavi|llavero|porta-?chaves|" +
        // en in het Pools (Allegro Lokalnie, 27 december 2026): een bruggetje, extra geheugen, papier, een lege doos
        @"\bmost(ek|k\w+)\b|\b(rozszerzenie|rozbudowa|modu[łl]) pami[ęe]ci\b|\binstrukcj\w*|\bnaklejk\w*|\bplakat\w*|\breklam\w*|\bbrelo\w*|\bpodk[łl]adk\w*|\breplika\b|\bzamiennik\w*|" +
        @"\b(puste|samo|tylko) (pude[łl]ko|opakowanie)\b|\bpude[łl]ko (po|bez)\b|\bbez karty\b|\bfigurk\w*|" +
        // een uitbreiding of opwaardering VOOR een kaart (Wallapop, 27 december 2026)
        @"\bmidi forge\b|\bactuali[zs]a[cç]\w*|" +
        @"\b(scatola|caja|caixa) (vuota|vac[ií]a|vazia)\b|\b(solo|s[oó]lo|apenas|s[oó]) (la |a )?(scatola|caja|caixa|cd|disco|dischetti)\b|\b(senza|sin|sem) (la |a )?(scheda|tarjeta|placa)\b|" +
        // enkel de doos, of alles behalve de kaart
        @"\b(lege|empty|leere?|vide) (doos|box|ovp|karton|verpackung|bo[iî]te)\b|\b(doos|box|ovp|karton|bo[iî]te) (alleen|only|vide|leer|seule)\b|\b(enkel|alleen|only|nur|seulement) (de |die |the |la )?(doos|box|ovp|karton|verpackung|bo[iî]te)\b|" +
        @"\b(zonder|ohne|sans|without) (de |die |the |la )?(kaart|karte|carte|card)\b|" +
        // namaak van nu, en een andere kaart die goed bij een Voodoo "past" (Head stopt voor "met")
        @"\bprotector\b|\bdiy\b|\bpico-?gus\b|\bchips? for\b|\bvoodoo ?\d ram\b|\b(kompatibel|compatible|passend|to pair|paired)\s*$|" +
        // een los BIOS-chipje, een afstandsbediening, speldjes, en een kaart die voor de onderdelen uiteengehaald is (28 december 2026)
        @"^((ami|award|phoenix|mr) ?)?bios\b|\bbios[ -]?(chip|eprom|rom)\b|\b(tele)?comando\b.*\b(para|per)\b|\b(remote control|afstandsbediening|fernbedienung|t[ée]l[ée]commande)\b.*\b(for|voor|f[uü]r|pour)\b|" +
        @"\bpines\b|\bdespiece\b|" +
        @"\bgeforce.*\bvoodoo|laptop (moederbord|motherboard|mainboard)");

    /// <summary>
    /// Wat los te koop staat, maar ook bij een kaart kan horen: een koeler, een kabel, de driver-cd.
    /// Zie <see cref="IsAccessory"/> voor het verschil.
    /// </summary>
    private static readonly Regex Extra = R(
        @"l[uü]fter\w*|\w*k[uü]hler\b|k[uü]hlung|\bkoeler|koeling|\bcooler\b|\bcooling\b|heat ?sink|\bfans?\b|ventilat\w+|ventilador\w*|ventol[ae]|disipador\w*|ventirad|dissipat\w+|radiateur|koelblok|water ?block|back ?plate|" +
        @"\bbrackets?\b|\bslotblech|beugel|\bmounts?\b|\bhouder|\bholder|\bshroud|" +
        @"\b(cavo|c[aâ]bles?|kabel|cabo|nappe)\b|\w+kabel\b|adapter(?! card)|adaptateur|" +
        @"\bkab(el|la|le|li)\b|\bprzew[óo]d\w*|\btasiem?k?a\b|\bradiator\w*|\bwentylator\w*|\bch[łl]odzeni\w*|\b[śs]led[źz]\b|\buchwyt\w*|\bsterownik\w*|\bp[łl]yt[ay] cd\b|\bdyskiet\w+|" +
        @"\bdrivers?\b|treiber\w*|pilotes?\b|software|logiciel|dis(k|qu)ett?\w*|dischett\w*|floppy|floppies|\bdis[ck]s?\b|\b(install\w*|original|driver|treiber)[- ]?(cd|dis[ck])|\bcd(-?rom)?s?\b");

    /// <summary>Hier staat de kaart zelf: haar geheugen, of het woord kaart in een van de talen.</summary>
    private static readonly Regex Card = R(
        @"\b\d{1,3} ?(mb|mo)\b|\w*(kaart|karte)\b|\bcarte (son|graphique|vid[eé]o|audio|3d)|\b(sound|graphics?|video|vga|3d|isa|pci|agp)[- ]card\b|\b(scheda|tarjeta|placa|karta) \w+|\baccelerator\b|\bakcelerator\b");

    private static readonly Regex SomeLot = R(
        @"\b(lot(je)?|partij(tje)?|konvolut|sammlung|verzameling|collectie|collection|bundel|bundle|pakket|stuks|lotto|lote|schede|tarjetas|placas|cards|kaarten|karten|cartes|zestaw|komplet|kart(y)?|pc|computer|komputer)\b");

    private static readonly Regex For = R(@"\b(for|f[uü]r|voor|pour|per|para|passend|compatib\w*|kompatib\w*|geschikt|do|dla)\b");

    /// <summary>
    /// Staat hier enkel iets te koop dat bij het stuk hoort? "Voodoo 2 Lüfter" wel, "Voodoo 3 3000
    /// 16MB AGP, neuer Lüfter" niet. Een extra telt als het verkochte wanneer het vóór het stuk
    /// staat, wanneer er "voor" of "für" bij staat, of wanneer niets op de kaart zelf wijst. Wat na
    /// "met" of "incl." komt, zit erbij en telt niet.
    /// </summary>
    private static bool IsAccessory(string title)
    {
        var kop = Head(title);
        if (Part.IsMatch(kop)) return true;

        // Drie modellen in één titel, en niets dat op echte kaarten wijst: iets met het logo erop.
        if (Products.Count(p => p.Pattern.IsMatch(title)) >= 3 && !Card.IsMatch(title) && !SomeLot.IsMatch(title)) return true;

        var extra = Extra.Match(kop);
        if (!extra.Success) return false;

        var stuk = Products.Select(p => p.Pattern.Match(kop)).Where(m => m.Success).Select(m => m.Index).DefaultIfEmpty(-1).Min();
        return extra.Index < stuk || For.IsMatch(kop) || !Card.IsMatch(kop);
    }

    /// <summary>
    /// De titel tot aan "met" of "+". Eerst de versiering eraf: "+++ 3Dfx Voodoo 2 - Lüfterhalterung +++"
    /// begon met een plus, en dan bleef er niets over om na te kijken (26 december 2026).
    /// </summary>
    private static string Head(string title) =>
        Including.Split(Regex.Replace(title, @"^[^\p{L}\p{N}]+", ""))[0];

    private static readonly Regex Broken = R(
        @"\b(defect|defekt|d[eé]fectueu\w*|kapot|stuk|onderdelen|for (parts|repair)|spares|faulty|broken|damaged|dead|bad (v?ram|memory|chip)|ersatzteil\w*|bastler|pour pi[eè]ces|hs|hors service|en panne|averiad\w*|avariad\w*|guast[oaie]|rott[oa]|da riparare|(per|para) (pezzi|ricambi|piezas|repuestos|pe[cç]as)|uszkodz\w+|niesprawn\w+|na cz[ęe][śs]ci|do (naprawy|renowacji))\b|nie dzia[łl]a|non funzion\w*|no funciona|n[aã]o funciona|werkt niet|funktioniert nicht|niet werkend|not working");

    private static readonly Regex Wanted = R(@"\b(gezocht|gevraagd|zoek|suche|gesucht|recherche|cherche|wanted|tausch|cerco|busco|procuro|kupi[ęe]|skup\w*|szukam|poszukuj[ęe])\b");

    /// <summary>"Inclusief", "met": wat erna komt zit erbij, en zegt niet wat het is.</summary>
    private static readonly Regex Including = R(@"\b(incl|inkl|inclusief|met|mit|with|avec|including|includes|inclus|con|com|wraz|plus|ze?)\b|\bw/|(?<!\d)\+|\+(?!\d)");

    /// <summary>Meer dan het stuk alleen: een hele pc, twee kaarten of een doos. Dan zegt de prijs niets over het stuk.</summary>
    private static readonly Regex More = R(
        @"\b\d ?x\b(?! ?(agp|speed))|\bx ?\d\b|\b(2|twee|zwei|drie|3) karten\b|\bsli\b.*\b(set|2x)\b|\b(set|lot|partij|konvolut|bundle|bundel|verzameling|sammlung|lotto|lote|zestaw|komplet)\b|\b([2-9]|dwie|trzy) kart(y)?\b|\b[2-9] ?szt\b");

    /// <summary>
    /// Een hele pc noemt zichzelf vóór het stuk ("Retro PC met Voodoo 3"). Erachter is het
    /// versiering: "Voodoo 2 12MB PCI Retro PC".
    /// </summary>
    private static readonly Regex WholePc = R(@"\b(pc|computer|rechner|laptop|desktop|systeem|ordenador|computador|komputer)\b");

    /// <summary>Over welk gewild stuk gaat dit zoekertje, ook als het in een hele pc of een doos zit?</summary>
    public static RetroProduct? Recognise(string title)
    {
        if (string.IsNullOrWhiteSpace(title) || Wanted.IsMatch(title) || Broken.IsMatch(title)) return null;

        if (IsAccessory(title)) return null;

        return Products.FirstOrDefault(p => p.Pattern.IsMatch(title)) is { } stuk && !IsLookalike(stuk, title) ? stuk : null;
    }

    /// <summary>
    /// Een geluidschip van een ander merk. "ESS ES688 ISA Soundkarte Sound Blaster Pro" werkt zoals een Sound Blaster Pro, maar brengt
    /// lang niet zoveel op (gemeld op 28 december 2026).
    /// </summary>
    private static readonly Regex OtherSoundChip = R(
        @"\b(ess|es-?1?[6-9]\d\d\w*|audiodrive|als-?\d{3}\w*|avance|c-?media|cmi-?\d{4}\w*|opti|ymf-?\d{3}\w*|opl3-?sa\w*|aztech|crystal|cs-?42\d\d\w*)\b");

    private static bool IsLookalike(RetroProduct product, string title) =>
        product.Name.StartsWith("Sound Blaster") && OtherSoundChip.IsMatch(title) && !Regex.IsMatch(title, @"\b(creative|ct-?\d{4})\b", RegexOptions.IgnoreCase);

    /// <summary>Namen van kaarten die niet in de lijst staan. "GeForce" of "ATI" alleen zegt nog niet welke het is.</summary>
    private static readonly Regex OtherName = R(
        @"\b(rage|radeon ?\d|mach ?(32|64)|riva|tnt ?2?|vanta|geforce ?\d|quadro|matrox|mystique|millennium|virge|savage|trident|cirrus|tseng|permedia|audigy|x-?fi|ensoniq|blaster live|sb ?live)\b|\blive!");

    /// <summary>Een typenummer: drie cijfers of meer, maar geen jaartal, geen hoeveelheid geheugen en geen 386 of 486.</summary>
    private static readonly Regex OtherNumber = R(@"(?<!\d)(?!(19|20)\d\d(?!\d)|[2-5]86(?!\d))\d{3,}(?!\d| ?(mb|mo|kb|mhz)\b)");

    /// <summary>
    /// Zegt de titel zelf al welke kaart het is, en staat die niet in de lijst? Dan mag de beschrijving daar niets anders van maken. Een ATI
    /// Rage en een Radeon 7200 werden zo gemeld als Voodoo 2, omdat de verkoper die kaart in zijn tekst noemde (28 december 2026).
    /// </summary>
    public static bool NamesOtherModel(string title) =>
        !Products.Any(p => p.Pattern.IsMatch(title)) && (OtherName.IsMatch(title) || OtherNumber.IsMatch(title) || OtherSoundChip.IsMatch(title));

    /// <summary>Kan dit het stuk uit de beschrijving zijn? Een PCI-kaart is geen AWE64 of Sound Blaster 16, want dat zijn ISA-kaarten.</summary>
    public static bool Fits(RetroProduct product, string title) =>
        !NamesOtherModel(title) &&
        !(product.Name.StartsWith("Sound Blaster") && !product.Name.Contains("Audigy") &&
          Regex.IsMatch(title, @"\bpci\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(title, @"\bisa\b", RegexOptions.IgnoreCase));

    /// <summary>Een titel die zegt dat het een kaart is, maar niet welke.</summary>
    private static readonly Regex SomeCard = R(
        @"sound ?(blaster|card|kart)\w*|\w*geluidskaart\w*|\bcartes? (son|audio|vid[eé]o|graphique)|\bsched[ae] (audio|video|grafic\w*)|\btarjetas? (de )?(sonido|audio|v[ií]deo|gr[aá]ficas?)|\bplacas? (de )?(som|v[ií]deo|gr[aá]ficas?)|\bkart[ay]? (d[źz]wi[ęe]kow|muzyczn|graficzn)\w*|\w*(video|grafi\w*) ?(kaart|karte|card)\w*|\b(3dfx|voodoo|creative)\b");

    /// <summary>Past bij een kaart en noemt haar dus in de beschrijving: een microfoon "voor AWE64".</summary>
    private static readonly Regex Accessory = R(
        @"\bmi[ck]r[oó](ph?|f)\w*|\bmicro\b|headset|\w*speakers?\b|lautsprecher|enceintes?|haut-parleur\w*|webcam|g[łl]o[śs]nik\w*|s[łl]uchawk\w*|mikrofon\w*|joystick|gamepad|modem|\bcd-?roms?\b");

    /// <summary>
    /// Zegt de titel wel "geluidskaart" maar niet welke, dan is de beschrijving het lezen waard.
    /// Op 26 december 2026 stond een AWE64 van € 10 te koop als "Carte Son Soundblaster".
    /// </summary>
    public static bool IsVague(string title) =>
        SomeCard.IsMatch(title) && !Accessory.IsMatch(title) && !Wanted.IsMatch(title) && !Broken.IsMatch(title) && !IsAccessory(title) &&
        !NamesOtherModel(title) && !Products.Any(p => p.Pattern.IsMatch(title));

    /// <summary>
    /// Welk stuk er volgens de beschrijving te koop staat. Noemt ze er drie of meer, dan is het een
    /// opsomming van zoekwoorden of een lijstje van wat past, en zegt ze niets.
    /// </summary>
    public static RetroProduct? RecogniseDescription(string description)
    {
        var tekst = Regex.Replace(description, @"\s+", " ");
        var stukken = Products.Where(p => p.Pattern.IsMatch(tekst)).ToList();
        return stukken.Count is 1 or 2 && !Denies(stukken[0], tekst) ? stukken[0] : null;
    }

    /// <summary>Een hoop losse spullen: "Partij 15 retro pc-kaarten", "Alte Computer Teile".</summary>
    private static readonly Regex Heap = R(
        @"\b(onderdelen|teile|pi[eè]ces|parts|hardware|konvolut|spullen|schede|tarjetas|placas|componenti|componentes|piezas|pe[cç]as|karty|podzespo[łl]y|cz[ęe][śs]ci|p[łl]yty|\w*kaarten|\w*karten|cartes|\w* cards)\b");

    /// <summary>
    /// Is de foto van dit zoekertje het bekijken waard? Enkel als de titel niet zegt welke kaart het
    /// is; van een hele pc of een laptop zie je op de foto toch niet wat erin zit.
    /// </summary>
    public static bool WorthPhoto(string title) =>
        !ModelNumber.IsMatch(title) && (IsVague(title) || Heap.IsMatch(title) && RetroPc.Judge(title) is not null) && !Accessory.IsMatch(title) && !Wanted.IsMatch(title) && !IsAccessory(title) && !Products.Any(p => p.Pattern.IsMatch(title));

    /// <summary>Een getal van drie cijfers of meer is een typenummer: dan zegt de titel het al.</summary>
    private static readonly Regex ModelNumber = R(@"\d{3}(?! ?(mb|mhz)\b)");

    /// <summary>Welk stuk er op de foto ligt, uit de namen die het model op de kaarten las.</summary>
    public static RetroProduct? RecognisePhoto(IEnumerable<string> names) =>
        string.Join(" | ", names) is var tekst && !NotInternal.IsMatch(tekst) ? Products.FirstOrDefault(p => p.Pattern.IsMatch(tekst)) : null;

    private static readonly Regex NotInternal = R(@"\b(notebook|pcmcia|external|usb)\b");

    /// <summary>Strenger dan <see cref="Broken"/>: in een beschrijving is "een mooi stuk" geen defect.</summary>
    private static readonly Regex SaysBroken = R(
        @"\b(defect|defekt|kapot|for parts|bastler|hs|hors service|en panne|pour pi[eè]ces|guast[oa]|averiad[oa]|avariad[oa]|(per|para) (ricambi|piezas|repuestos|pe[cç]as)|uszkodz\w+|niesprawn\w+|na cz[ęe][śs]ci|do naprawy)\b|nie dzia[łl]a|non funziona\b(?!nt)|n[aã]o funciona|werkt niet|funktioniert nicht|niet werkend|ne (fonctionne|marche) (pas|plus)|no funciona|not working|voor onderdelen|(alleen|enkel) onderdelen|niet meer functioneren|parts only");

    private static readonly Regex NotTested = R(@"\b(untested|not tested|ongetest|niet getest|ungetestet|nicht getestet|ungepr[uü]ft|non test[eé]e?s?|pas test[eé]e?s?|non testat[aeio]|sin probar|no probad[oa]s?|n[aã]o testad[oa]s?|nie ?testowan\w+|nie ?sprawdz(on|an)\w+|stan nieznany)\b");

    /// <summary>Zegt de verkoper dat hij het niet uitprobeerde? Dan is het een gok, en dat hoort op de kaart.</summary>
    public static bool IsUntested(string text) => NotTested.IsMatch(text);

    /// <summary>
    /// Spreekt de beschrijving de titel tegen? Een "soundblaster awe64" van € 5 op Vinted was "originele
    /// driver- en software-cd voor de AWE64": wat vóór het stuk genoemd wordt, is wat er te koop staat.
    /// </summary>
    public static bool Denies(RetroProduct product, string description)
    {
        var tekst = Regex.Replace(description, @"\s+", " ");
        if (Wanted.IsMatch(tekst) || SaysBroken.IsMatch(tekst)) return true;

        var stuk = product.Pattern.Match(tekst);
        return stuk.Success && stuk.Index <= 100 && Head(tekst[..stuk.Index]) is var voor &&
               (Part.IsMatch(voor) || (Extra.IsMatch(voor) && !Card.IsMatch(voor)));
    }

    /// <summary>Is dit het stuk en niets meer, zodat de prijs ervan meetelt?</summary>
    public static bool IsComparable(RetroProduct product, string title)
    {
        if (Recognise(title) != product || More.IsMatch(title)) return false;
        if (Products.Count(p => p.Pattern.IsMatch(title)) > 1) return false;

        return !WholePc.IsMatch(title[..product.Pattern.Match(title).Index]);
    }

    /// <summary>
    /// Een prijs die iets zegt. Een bod kan nog stijgen, en € 1 zet iemand die een bod wil.
    /// Op dat eerste ging de koopjesmarkering van september 2026 kapot (docs/resultaten.md).
    /// </summary>
    public static bool HasPrice(Listing listing, SiteDefinition? site) =>
        listing.Price >= 3 && !IsAuction(listing, site);

    /// <summary>Ook een site die veilingen en vaste prijzen mengt: enkel bij een veiling loopt er een klok.</summary>
    public static bool IsAuction(Listing listing, SiteDefinition? site) =>
        PriceIndicator.IsVeiling(listing, site) || listing.EndsAt is not null || listing.TimeLeft.Length > 0;

    // ---------- een lot kaarten van wie niet weet wat het is ----------

    private static readonly Regex Heaped = R(
        @"\b(lot(je|s)?|partij(tje)?|doos|dozen|bak|kist|hoop|stapel|verzameling|collectie|restant\w*|konvolut|sammlung|posten|kiste|karton|bulk|bundle|bundel|" +
        @"lott[oi]|stock|lotes?|pack|scatola|caja|caixa|diverse|allerlei|verschiedene|vari[eo]?|varios|varias|v[aá]rias|divers(es)?)\b");

    private static readonly Regex LooseCards = R(
        @"\b(\w*kaarten|\w*onderdelen|\w*karten|\w*teile|cards|hardware|components?|componenten|komponenten|parts|sched[ae]|componenti|pezzi|tarjetas|placas|componentes|piezas|pe[cç]as|" +
        @"cartes|composants|pi[eè]ces|moederborden|mainboards|motherboards)\b");

    /// <summary>Losse spullen waar geen gewilde kaart tussen zit: geheugen, kabels, netwerkkaarten, processors.</summary>
    private static readonly Regex NotCards = R(
        @"\w*geheugen\w*|\bmemor\w*|m[eé]moire|speicher\w*|\b(s|d)imm\w*|\bs?d?ram\b|barrettes?|\w*netwerk\w*|netzwerk\w*|r[eé]seau|network|\bethernet|\blan\b|\bwifi|\bred\b|\brede\b|\brete\b|" +
        @"\bcpu'?s?\b|processor\w*|prozessor\w*|procesador\w*|processador\w*|\w*kabels?\b|\bc[aâ]bles?|\bcavi\b|ventilat\w*|l[uü]fter|ventol[ae]|\bfans?\b|\bhdd|harde schij\w*|festplatte\w*|discos? duros?|" +
        @"pcmcia|lector(es)?\b|\w*netzteil\w*|voeding\w*|alimentat\w*|alimentation|\bfuentes?\b|laufwerk\w*|\bsata\b|\busb\b|hard disk|modems?\b|m[oó]dem|controller|paralel\w*|parallel\w*|defekt|" +
        @"phenom|fotograf\w*|\bpci-?e(xpress)?\b(?!.*\b(agp|isa)\b)(?<!\b(agp|isa)\b.*)|laptop|notebook|port[aá]til\w*|\bcd|\bdvd|floppy|dis[kc]ett\w*|disquet\w*|\bgames?\b|spiele|jeux|juegos|giochi|tastatur\w*|toetsenbord\w*|teclado\w*|\bhp\b|\bdell\b|server|masterizzat\w*|" +
        // Kaarten die geen computerkaarten zijn: "Lote 8 Tarjetas Telefónicas Alemanas" en "anciennes cartes postales ... PC Paris", 29 december 2026.
        @"\bposta(l|le|les|li)\b|\w*(postkarten|ansichts?ka[ar]\w*|telefoonka\w*|telefonka\w*|speelka\w*|spielka\w*|landka\w*|wenska\w*)|telef[oó]nic\w*|telefonich\w*|t[eé]l[eé]phonique\w*|" +
        @"t[eé]l[eé]cartes?|comerciales|pok[eé]mon|yu-?gi-?oh|panini|\btrading cards");

    private static readonly Regex OldStuff = R(
        @"\b(oude?|ouwe|vintage|r[eé]tro\w*|anciens?|anciennes?|vieux|vieilles?|alte[rsn]?|antigu?[oa]s?|vecchi[oae]?|viej[oa]s?|isa|agp|vlb|[234]86|pentium|ms-?dos|windows (3\.1|9[58]))\b|\b(jaren|ann[eé]es|anni|a[nñ]os|anos) ['‘’]?[89]0");

    /// <summary>
    /// Een hoop oude kaarten waarvan de titel niet zegt welke: "Lote componentes PC retro para
    /// revisar", op 27 december 2026 op Wallapop, voor € 0 en met één foto van een tiental kaarten. Wie
    /// zoiets verkoopt, weet vaak niet wat erin zit. Dat is geen koopje, wel het bekijken waard.
    /// </summary>
    /// <param name="oud">Staat al vast dat het oud is, dan hoeft de tekst dat niet meer te zeggen.</param>
    public static bool IsVagueLot(string title, string description = "", bool oud = false)
    {
        if (string.IsNullOrWhiteSpace(title) || Wanted.IsMatch(title) || NotCards.IsMatch(title) || Accessory.IsMatch(title)) return false;
        if (!Heaped.IsMatch(title) || !LooseCards.IsMatch(title) || IsComputerSet(title)) return false;

        // Oud moet het zeker zijn, in de titel of anders in de beschrijving; en de rest van de regels
        // van de jacht gelden ook (geen Core i5, geen boek).
        return (oud || OldStuff.IsMatch(title) || OldStuff.IsMatch(description)) && RetroPc.Judge(title, description) is not null;
    }

    // ---------- een set computers ----------

    private const string Computers = @"(pc'?s|pcs|\w*computers|laptops|desktops|rechner|ordinateurs|ordenadores|computadores|komputery|komputer[óo]w|laptopy|laptop[óo]w)";

    private static readonly Regex Several = R(
        @"\b([2-9]|[1-9]\d|twee|drie|vier|vijf|zes) ?x? ?(stuks )?((oude?|vintage|retro|alte|antieke|anciens|vieux) )*" + Computers + @"\b|" +
        @"\b(lot(je)?|partij(tje)?|set|verzameling|collectie|stapel|konvolut|sammlung|diverse|bundel|lotto|lote)\b.{0,25}\b" + Computers + @"\b");

    private static readonly Regex NotWhole = R(
        @"onderdelen|\bparts\b|teile\b|spellen|spelletjes|games|kabels|schermen|monitor\w*|toetsenbord\w*|muizen|tassen|opladers|laders|adapters|" +
        @"kaarten|geheugen|\d+ pcs\b|chargeurs|batter\w*|accu\w*|akkus?|alimentations|[eé]crans|claviers|souris|sacoches|netzteile|taschen|tastaturen|m[aä]use|chargers|cases|\b(ivm|allerlei|accessoires|toebehoren|((for|voor|pour) (de )?(pc'?s|computers)))\b|\bram\b|voeding\w*|boeken|software|programma\w*|kasten|schede|tarjetas|placas|piezas|pe[cç]as|pezzi|cavi|\bcables\b|teclados|tastiere");

    /// <summary>Gaat dit over meer dan één computer in één koop?</summary>
    public static bool IsComputerSet(string title) =>
        Several.IsMatch(title) && !NotWhole.IsMatch(Head(title)) && !Wanted.IsMatch(title) && !Broken.IsMatch(title);

    /// <summary>
    /// Zegt de beschrijving dat het lot toch niets is: stuk, of van gisteren? "Lot ordinateurs" stond
    /// op leboncoin voor € 20, en de titel zegt niet hoe oud ze zijn.
    /// </summary>
    public static bool DeniesSet(string title, string description) =>
        SaysBroken.IsMatch(description) || RetroPc.Judge(title, description) is null;
}
