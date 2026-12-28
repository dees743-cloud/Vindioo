using System.Text.RegularExpressions;

namespace Vindioo.Services;

/// <summary>
/// Losse videokaarten, pc's en laptops uit elkaar houden, voor <see cref="CompareList"/>. "RTX 3050" in een
/// titel is soms wat er te koop staat, en veel vaker een onderdeel van een computer. Op 28 december 2026
/// stond een losse GTX 1060 van € 82 zo naast drie hele pc's, met "elders ± € 375".
///
/// <para><b>Drie soorten, elk met hun eigen vergelijking.</b> Zegt de titel niet zeker welke van de drie
/// het is, dan staat er niets op de kaart.</para>
///
/// <para><b>Een koopje vraagt bij een computer ook dezelfde processor.</b> Twee pc's met een RTX 4060
/// verschillen al snel het dubbele. De kaart toont dus wat pc's met die videokaart kosten, maar het groene
/// label komt er enkel tegenover pc's met dezelfde videokaart én dezelfde processor.</para>
/// </summary>
public static partial class PriceIndicator
{
    internal enum ComputerKind { Card, Pc, Laptop }

    /// <summary>
    /// De videokaart zelf, op een titel die al door <c>Normaal</c> ging: "rtx 3060 ti", "gtx1060", "rx 6700 xt",
    /// "rtx pro 1000", "rtx a2000". Bij "rx" enkel de nummers van AMD: een Yamaha RX-396 en een Lexus RX 300
    /// zijn iets anders.
    /// </summary>
    private static readonly Regex Videochip = M(
        @"(?<![\p{L}\d])(?<r>rtx|gtx|rx(?= ?(?:4[678]0|5[5-9]0|[5679]\d[05]0|90[67]0))|quadro)(?<p> ?(?:pro|[apt](?= ?\d)))? ?(?<d>\d{3,4})(?<s>(?: ?(?:ti|super|xtx|xt|gre|ada)|s(?![\p{L}\d])|(?<=[2456][05]00) pro)*)(?![\p{L}\d])");

    /// <summary>De titel noemt het ding zelf een videokaart.</summary>
    private static readonly Regex KaartWoord = M(
        @"\b(grafische kaart|grafisch kaart|videokaart|video ?card|grafikkarten?|graka|gpu|graphics? ?card|carte graphique|carte video|" +
        @"tarjeta (de )?(grafica|video)|(placa|scheda|scheda video|karta) (grafica|video|graficzna)|scheda video|placa video|karta graficzna)\b");

    /// <summary>"Grafische kaart voor gaming pc": die pc zit er niet bij.</summary>
    private static readonly Regex VoorPc = M(
        @"(?<=\w )(retro|vintage) (gaming )?pc\b|\bworkstation (edition|bulk)\b|\b(voor|fur|for|pour|para|per|do|geschikt voor)( \w+){0,2} (pc|pcs|computer|desktop|gaming|gamen|games|ordenador|komputera)\b( pc\b)?");

    private static readonly Regex LaptopWoord = M(
        @"\b(\w*laptop\w*|\w*notebook\w*|portatil\w*|portable|mobile workstation|(?<!tower )legion (pro |slim )?\d?|zbook|elitebook|probook|vivobook|zenbook|studiobook|" +
        @"thinkpad|ideapad|loq|macbook|zephyrus|katana|cyborg|stealth|(vector|raider|pulse|crosshair|sword|bravo|thin|creator) (a|gp|ge)?\d\w*|" +
        @"nitro (v|an|5|16|17)\w*|helios|triton|swift|yoga|dell pro max 1[4-8]|proart p1[3-6]|victus(?! \d\dl)|omen (max |transcend )?1[4567](?! ?l)|(asus )?tuf( gaming)?( dash)? [af]1[4-8]|" +
        @"strix (g|scar )?1[5-8]|g[567] k[a-z]\d?|aorus 1[5-7]\w*|gaming a1[5-8]\w*|a1[68]pro|blade 1[4-8]|alienware [mx]?1[4-8]|dell g1[56]|xps 1[3-7]|g5 15|precision [357][4567]\d\d)\b");

    private static readonly Regex PcWoord = M(
        @"\b(\w*pc|pcs|\w*computers?|komputer\w*|kompiter|computador\w*|ordenador|ordinateur|desktop|\w*workstation|tower|torre|sobremesa|rechner|setup|optiplex|thinkstation|celsius|aurora|legion (tower|t[57])\w*|(victus|omen) \d\dl)\b");

    /// <summary>
    /// De processor. "i7 13700k", "ryzen 7 7800x3d", "r7 5800h", "ultra 9 275hx", "xeon e5 2650v3", of een
    /// losse "9800x3d". Enkel mét nummer: "Core i7" is vijftien jaar aan processors.
    /// </summary>
    private static readonly Regex Processor = M(
        @"(?<![\p{L}\d])(?:(?<f>i[3579]|ryzen(?: ai)?(?: max)?(?: pro)?(?: ?[3579](?!\d))?(?: pro)?|r[3579]|amd [3579]|ultra [579]|threadripper(?: pro)?|u[579]|xeon(?: (?:e[357]|w\d?|gold|silver))?) ?(?<d>\d{3,5})(?<s>x3d|hx3d|(?!(?:gb|tb|go|to|mb|hz)(?![a-z]))[a-z]{0,2}|v\d)|(?<f>)(?<d>\d{4})(?<s>x3d|hx3d))(?![\p{L}\d])");

    /// <summary>De letters achter een laptopprocessor (13900HX, 5800H, 1240P), en die achter een voor een pc.</summary>
    private static readonly Regex Laptopletters = M(@"^(h|hx|hs|hk|hq|u|p|hx3d)$");
    private static readonly Regex Pcletters = M(@"^(k|kf|ks|f|x|xt|x3d|g|t)$");

    /// <summary>Er zit een computer rond: werkgeheugen, een schijf of Windows staan niet bij een losse kaart.</summary>
    private static readonly Regex Computerdelen = M(
        @"\b(ssd|hdd|nvme|\d*ram|arbeitsspeicher|windows ?\w*|win ?1[01]\w*|\d ?tb|\dto|i[3579]|ryzen|core|intel|xeon|threadripper|monitor|144hz|165hz|240hz|ddr[45]|watercooling|wasserkuhlung)\b");

    /// <summary>
    /// Wat er bij een losse kaart in de titel mag staan zonder dat het woord "videokaart" valt: het merk, de
    /// reeks en het geheugen. Eén onbekend woord en de titel zegt niet meer zeker wat het is ("Setup RTX 3060",
    /// "Caixa RTX 5080").
    /// </summary>
    private static readonly HashSet<string> Kaartwoorden = new(StringComparer.Ordinal)
    {
        "nvidia", "amd", "geforce", "radeon", "msi", "asus", "gigabyte", "zotac", "palit", "gainward", "evga", "kfa2", "galax", "pny", "inno3d", "sapphire",
        "powercolor", "xfx", "asrock", "manli", "colorful", "aorus", "rog", "strix", "tuf", "dual", "proart", "astral", "prime", "phoenix", "eagle", "windforce", "gaming",
        "trio", "ventus", "suprim", "soc", "vanguard", "inspire", "shadow", "gamingpro", "gamerock", "jetstream", "dual", "twin", "edge", "amp", "trinity", "holo", "ichill",
        "founders", "edition", "fe", "ftw3", "xc", "xc3", "nitro", "pulse", "pure", "red", "devil", "hellhound", "merc", "swft", "speedster", "aero", "vision", "master", "elite",
        "oc", "o8g", "o12g", "o16g", "2x", "3x", "1", "2", "3", "x", "z", "click", "super", "ti", "xt", "white", "black", "wit", "zwart", "nieuw", "new", "neu", "neuf", "nuevo", "neuwertig",
        "als", "wie", "comme", "goede", "staat", "top", "pro", "pcie", "gb", "go", "in", "met", "mit", "avec", "garantie", "rechnung", "ovp", "doos", "te", "koop", "blackwell", "armor", "frostbite", "gamepro", "vram", "max", "carte", "oem", "ecc", "gddr5", "gddr6", "gddr6x", "gddr7", "ddr6", "ddr7"
    };

    private static readonly Regex Geheugen = M(@"^\d{1,2}(gb?|go|gd)?$");
    private static readonly Regex Videogeheugen = M(@"\b(?<n>[2-9]|1[0-9]|2[04]|32|48) ?(gb|go|g|gt)\b(?! (ram|ssd|ddr[45]))");

    /// <summary>Van deze kaarten bestaan er twee met een ander geheugen en een andere prijs.</summary>
    private static readonly HashSet<string> TweeGeheugens = new(StringComparer.Ordinal)
    {
        "gtx1060", "rtx3050", "rtx3060", "rtx3080", "rtx4060ti", "rtx5060ti", "rx470", "rx480", "rx570", "rx580", "rx5500xt", "rx7600xt", "rx9060xt"
    };

    /// <summary>
    /// Onvolledig, stuk, een moederbord, een ruil of een vraag: de prijs gaat dan niet over iets dat werkt en
    /// compleet is. In de talen van de sites, want de gewone lijst kent er vier.
    /// </summary>
    private static readonly Regex NietVolledig = M(
        @"\b((sans|zonder|ohne|senza|sin|sem|bez|without|no) (\w+ )?(carte|kaart|grafikkarte|gpu|ram|ssd|scheda|tarjeta|placa|cpu|processor|hdd|disco)|falta|averiad\w|guast\w|rott[oa]|uszkodzon\w+|avariad\w|para piezas|per ricambi|en option|" +
        @"motherboard|mainboard|system ?board|moederbord|carte mere|placa base|placa mae|scheda madre|plyta glowna|barebone|retrofit|" +
        @"tausch\w*|scambio|cambio|troco|intercambio|echange|vraag|suche|cerco|busco|procuro|szukam)\b");

    /// <summary>Bij een losse kaart: enkel de doos, of een koeler ervoor. Bij een pc zegt "3 fans" niets.</summary>
    private static readonly Regex KaartToebehoren = M(
        @"\b(caixa|caja|scatola|boite|karton|leer\w*|alleen|enkel|only|nur|solo la caja|" +
        @"koelers?|cooler|kuhler|waterblock\w*|waterblok|wasserkuhler|backplate|ventilator\w*|lufter|fans?|riser|bracket|heatsink|dissipatore|egpu|dock\w*|mobile)\b");

    /// <summary>Er staat iets bij dat zelf geld kost: "PC RTX 4060 + monitor".</summary>
    private static readonly Regex MetScherm = M(@"\b(monitor\w*|bildschirm|pantalla|ecran|ekran|schermo|scherm|teclado|toetsenbord|tastatur|clavier|keyboard|muis|maus|raton)\b");

    /// <summary>Gaat deze titel over een videokaart of een computer met een videokaart?</summary>
    internal static bool NoemtVideochip(string title) =>
        Normaal(title ?? "") is var tekst && Videochip.Matches(tekst).Any(m => m.Groups["r"].Value != "rx" || !tekst.Contains("yamaha"));

    /// <summary>
    /// Een hele pc, genoemd naar een onderdeel: "Vintage pc met AWE64" van € 449 hoort niet naast de losse
    /// geluidskaart. Een laptop heeft wel een eigen modelnaam en blijft gewoon staan.
    /// </summary>
    private static bool IsHelePc(string title)
    {
        var tekst = VoorPc.Replace(Normaal(title), " ");
        return PcWoord.IsMatch(tekst) && !LaptopWoord.IsMatch(tekst) && !KaartWoord.IsMatch(tekst);
    }

    /// <summary>
    /// De videokaart, de soort en de processor uit een titel, of null als een van die eerste twee niet zeker is.
    /// </summary>
    internal static ModelName? ReadComputer(string title)
    {
        var tekst = Regex.Replace(Normaal(title), @"\s+", " ").Trim();
        var chips = Videochip.Matches(tekst);

        string Naam(Match m)
        {
            var voor = m.Groups["p"].Value.Trim();
            var achter = m.Groups["s"].Value;
            // "RTX 6000 Pro" is dezelfde als "RTX PRO 6000".
            if (achter.EndsWith(" pro")) (voor, achter) = ("pro", "");
            return m.Groups["r"].Value + voor + m.Groups["d"].Value + Regex.Replace(achter.Replace(" ", ""), "^s$", "super");
        }

        // "RTX 3060 / 3070 / 4060 op voorraad" is een winkel, geen toestel.
        if (chips.Select(Naam).Distinct().Count() != 1 || NietVolledig.IsMatch(tekst)) return null;

        var chip = Naam(chips[0]);
        var getoond = Toon(chip);

        if (KindOf(tekst) is not { } soort) return null;
        if (soort == ComputerKind.Pc && MetScherm.IsMatch(tekst)) return null;
        if (soort == ComputerKind.Card && KaartToebehoren.IsMatch(tekst)) return null;

        if (soort == ComputerKind.Card)
        {
            var geheugen = TweeGeheugens.Contains(chip) && Videogeheugen.Match(tekst) is { Success: true } g ? g.Groups["n"].Value + "GB" : "";
            return new ModelName($"kaart:{chip}{geheugen}", $"Losse {getoond}{(geheugen.Length > 0 ? " " + geheugen : "")}", new HashSet<string> { chip }, soort);
        }

        var cpu = ReadProcessor(tekst);
        var woorden = new HashSet<string> { chip };
        if (cpu is not null) woorden.Add(CpuMerk + cpu.Value.Key);

        var wat = soort == ComputerKind.Laptop ? "Laptop" : "Pc";
        return new ModelName($"{wat.ToLowerInvariant()}:{chip}", $"{wat} met {getoond}", woorden, soort, cpu?.Display);
    }

    /// <summary>Waarmee de processor tussen de woorden van een toestel staat, ook in de bewaarde prijzen.</summary>
    private const string CpuMerk = "cpu:";

    /// <summary>"rtx3060ti" wordt "RTX 3060 Ti", "rtxpro1000" wordt "RTX PRO 1000".</summary>
    private static string Toon(string chip)
    {
        var tekst = Regex.Replace(chip, @"^(rtx|gtx|rx|quadro)(pro)?", m => m.Groups[1].Value + " " + (m.Groups[2].Success ? "pro " : "")).ToUpperInvariant();
        return Regex.Replace(tekst, @"(?<=\d\d.*)(TI|SUPER|XTX|XT|GRE|ADA)", m => " " + (m.Value.StartsWith('X') || m.Value == "GRE" ? m.Value : m.Value[0] + m.Value[1..].ToLowerInvariant()));
    }

    /// <summary>De processor, of null als er geen nummer staat of als er twee verschillende staan.</summary>
    internal static (string Key, string Display, string Suffix)? ReadProcessor(string tekst)
    {
        var alle = Processor.Matches(tekst).Select(m =>
        {
            var familie = m.Groups["f"].Value;
            var soort = familie.StartsWith("i") || familie.StartsWith("ultra") || familie.StartsWith("u") || familie.StartsWith("xeon") ? Regex.Replace(familie.Replace(" ", ""), "^u(?=\\d)", "ultra") : "";
            var achter = m.Groups["s"].Value;
            var toon = familie.StartsWith("i") ? $"{familie}-{m.Groups["d"].Value}{achter.ToUpperInvariant()}"
                : (soort.Length > 0 ? char.ToUpperInvariant(soort[0]) + Regex.Replace(soort[1..], @"(?<=ultra|ltra)(?=\d)", " ") + " " : "Ryzen ") + m.Groups["d"].Value + achter.ToUpperInvariant();
            // Een Ryzen heet nu eens "ryzen 7 5800x" en dan "5800x": het nummer volstaat.
            return (Key: soort + m.Groups["d"].Value + achter, Display: toon, Suffix: achter);
        }).DistinctBy(p => p.Key).ToList();

        return alle.Count == 1 ? alle[0] : null;
    }

    /// <summary>
    /// Losse kaart, pc of laptop. Een laptop wint van een pc ("pc portable"), en een pc van een kaart ("Gaming
    /// pc met grafische kaart RTX 3060"). Anders beslissen de letters van de processor, en anders niets.
    /// </summary>
    internal static ComputerKind? KindOf(string tekst)
    {
        var kaal = VoorPc.Replace(tekst, " ");
        var cpu = ReadProcessor(kaal);

        if (LaptopWoord.IsMatch(kaal)) return ComputerKind.Laptop;
        if (PcWoord.IsMatch(kaal)) return cpu is { } c && Laptopletters.IsMatch(c.Suffix) ? null : ComputerKind.Pc;

        if (cpu is { } p)
            return Laptopletters.IsMatch(p.Suffix) ? ComputerKind.Laptop : Pcletters.IsMatch(p.Suffix) ? ComputerKind.Pc : null;

        if (Computerdelen.IsMatch(Regex.Replace(kaal, @"\bddr[567]\b", " "))) return null;
        if (KaartWoord.IsMatch(kaal)) return ComputerKind.Card;

        var rest = Videochip.Replace(kaal, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rest.All(w => Kaartwoorden.Contains(w) || Geheugen.IsMatch(w)) ? ComputerKind.Card : null;
    }
}
