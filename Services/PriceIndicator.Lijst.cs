using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>Een prijs die ooit voorbijkwam, om later mee te vergelijken.</summary>
/// <param name="Listing">De sleutel van het zoekertje: van elk zoekertje telt enkel de laatste prijs.</param>
/// <param name="Model">De sleutel van het toestel, zie <c>PriceIndicator.ReadModel</c>.</param>
/// <param name="Title">De titel en de prijs samen: zo valt hetzelfde zoekertje op een tweede site op.</param>
public sealed record SeenPrice(string Listing, string Model, string Words, string Seller, string Title, decimal Price);

/// <summary>
/// De prijsindicatie voor een hele lijst tegelijk: elk toestel in de resultaten vergeleken met de
/// andere van hetzelfde model. Zoek op "denon", en bij elke DCD-520AE staat wat er elders in die
/// lijst voor een DCD-520AE gevraagd wordt.
///
/// <para><b>Zonder één verzoek extra.</b> Een brede zoekopdracht brengt de vergelijking zelf al
/// binnen, en elke prijs die voorbijkomt blijft 90 dagen bewaard (<see cref="SeenPrice"/>). Wie
/// gisteren op "denon" zocht, heeft vandaag bij "cd speler" dus ook iets om mee te vergelijken.</para>
///
/// <para><b>Zeker of niets.</b> De naam komt uit de titel, zonder AI. Staan er twee modelnummers in,
/// dan weet de app niet waar de prijs bij hoort en zwijgt ze.</para>
/// </summary>
public static partial class PriceIndicator
{
    /// <summary>Een koopje kost hoogstens dit deel van wat de andere kosten.</summary>
    internal const decimal KoopjesDeel = 0.6m;

    /// <summary>
    /// Ligt het derde kwartiel meer dan zoveel keer boven het eerste, dan gaat het niet over
    /// hetzelfde ding, en komt er geen koopjeslabel.
    /// </summary>
    internal const decimal HoogsteSpreiding = 2.5m;

    /// <summary>
    /// En een koopje ligt ook duidelijk onder de goedkoopste andere (het eerste kwartiel). Een EOS 750D
    /// van € 199 ligt ver onder een mediaan van € 340, maar enkel omdat er met en zonder lens tussen
    /// staan: de goedkoopste andere kostte € 229.
    /// </summary>
    internal const decimal DeelVanLaagste = 0.75m;

    /// <summary>Onder dit verschil is het label de moeite niet: een tuner van € 30 in plaats van € 45.</summary>
    internal const decimal MinstensVoordeel = 20;

    /// <summary>Hoe een toestel in een titel heet. Dezelfde <paramref name="Key"/> is hetzelfde toestel.</summary>
    /// <param name="Words">De woorden van de titel die iets zeggen: daar zit het merk in.</param>
    /// <param name="Kind">Enkel bij een videokaart of een computer, zie <see cref="ReadComputer"/>.</param>
    /// <param name="Cpu">De processor van een computer, als de titel hem noemt.</param>
    internal sealed record ModelName(string Key, string Display, IReadOnlySet<string> Words, ComputerKind? Kind = null, string? Cpu = null);

    /// <summary>Wat de vergelijking over één zoekertje zegt.</summary>
    public sealed record ListVerdict(string CompareText, string BargainText);

    /// <summary>Letters die voor een getal staan zonder dat het een toestel aanduidt: "USB 30", "DDR4", "WIN 10".</summary>
    private static readonly HashSet<string> GeenToestel = new(StringComparer.OrdinalIgnoreCase)
    {
        "usb", "ddr", "win", "windows", "euro", "eur", "hdmi", "mp", "mpeg", "bj", "type", "model", "serie",
        "series", "versie", "deel", "vol", "volume", "db", "hz", "ip", "ref", "isbn", "ean", "din", "rj", "dolby", "bt",
        "ch", "tot", "vanaf", "per", "max", "min", "ps", "ios", "android", "mk", "mark", "wifi", "all"
    };

    /// <summary>Een maat achter het getal: "EF 50mm" is een brandpunt, geen modelnummer.</summary>
    private static readonly Regex Maat = new(
        @"^(mm|cm|m|km|gb|tb|mb|kg|gr|g|hz|khz|mhz|ghz|w|kw|v|va|ah|mah|ml|cl|l|pk|cv|hp|mp|bit|fps|x|st|pcs|er|e|ste|de)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Woorden die een ander toestel maken van hetzelfde nummer. Een SL-1200 MK2 is geen SL-1200 MK7.
    /// </summary>
    private static readonly HashSet<string> Uitvoering = new(StringComparer.OrdinalIgnoreCase)
    {
        "mk1", "mk2", "mk3", "mk4", "mk5", "mk6", "mk7", "ii", "iii", "iv", "pro", "max", "plus", "mini", "ultra",
        "lite", "se", "fe", "oled", "signature", "limited", "special", "premium"
    };

    /// <summary>Zegt iets over de staat, de kleur of de verkoop, en niets over welk toestel het is.</summary>
    private static readonly HashSet<string> Bijzaak = new(StringComparer.OrdinalIgnoreCase)
    {
        "tweedehands", "2ehands", "2dehands", "occasion", "used", "gebruikt", "gebruikte", "refurbished", "origineel", "originele", "original",
        "nette", "net", "top", "topstaat", "nieuwstaat", "nieuwe", "neuf", "als", "zeer", "goed", "goede", "werkend", "werkende", "werkt", "model",
        "prima", "uitstekende", "uitstekend", "perfect", "zo", "sans", "garantie", "garanti", "warranty", "maand", "maanden", "inclusief", "incl", "inc",
        "doos", "boxed", "box", "compleet", "complete", "zwart", "zwarte", "wit", "witte", "zilver", "zilveren", "silver", "black", "white", "noir",
        "blanc", "grijs", "grey", "gray", "blauw", "blue", "rood", "red", "groen", "green", "goud", "gold", "champagne", "apple", "roze", "pink", "grafiet",
        "graphite", "midnight", "starlight", "middernacht", "sterrenlicht", "paars", "purple", "geel", "aangeboden", "verkoop", "vendre", "sale", "prijs",
        "leuk", "leuke", "zeldzaam", "zeldzame", "rare", "retro", "klassieke", "classic", "high", "end", "body", "dslr", "digitale", "digital",
        "spiegelreflexcamera", "telefoon", "smartphone", "gsm", "toestel", "apparaat", "console", "spelcomputer", "geintegreerde",
        "versterkers", "ampli", "amplificateur", "verstarker", "platenspeler", "draaitafel", "turntable", "cassettedeck", "luidspreker", "luidsprekers",
        "speakers", "speaker", "boxen", "surround", "av", "home", "cinema", "integrated", "compact", "disc", "disk", "fm", "am", "radio", "receivers", "soundbar"
    };

    /// <summary>
    /// Toebehoren dat ook ná het model staat: "Denon RC-1161 afstandsbediening", "iPhone 13 hoesje". Staat
    /// er "met" of "+" voor, dan hoort het erbij en gaat de prijs over het toestel (<see cref="Erbij"/>).
    /// </summary>
    private static readonly Regex ToebehorenOveral = new(
        @"afstandsbed\w*|afstandbed\w*|\bremote\b|t[eé]l[eé]commande|fernbedienung|handleiding\w*|gebruiksaanwijzing|\w*anleitung|\w*handbuch|prospekt|katalog|\bmanual\b|" +
        @"mode d.?emploi|service ?manual|brochure|folder\b|catalogus|loopwerk|laser ?unit|\bsnaar\b|\bsnaren\b|\briem(pje)?\b|\bbelt\b|" +
        @"\w*kabels?\b|\bcables?\b|hoes(je|jes|en)?\b|\w*hoesjes?\b|\bcover\b|\bcase\b|\bcoque\b|h[uü]lle|screen ?protector\w*|tempered|beschermglas|" +
        @"\w*beugel\b|\bmount\b|houder|\baccu'?s?\b|batterij\w*|\bbattery\b|batterie|akku|\w*oplader\b|\blader\b|\bcharger\b|chargeur|adapter|voeding|" +
        @"\w*cartridges?\b|\btoners?\b|\binkt\w*|\bnaald\b|\bstylus\b|\belement\b|stofkap|\bdeksel\b|\bknop(pen)?\b|naamplaatje|\blogo\b|behuizing|" +
        @"\bfrontje\b|\bskin\b|\bsticker\w*|\bgrip\b|\bstatief\b|\btas\b|cameratas|lege doos|empty box|\bdoosje\b|dummy|printplaat|\bpcb\b|moederbord|\bscherm\b|\blcd\b|" +
        @"zonnekap|lensdop|flitsschoen|dockingstation|\bdock\b|joy-?cons?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Wat er vlak voor toebehoren staat als het enkel meegeleverd wordt.</summary>
    private static readonly Regex Erbij = new(
        @"([+&,(/|]|\b(met|incl\w*|inclusief|en|and|und|et|with|avec|mit|w|plus|zonder|without|sans|ohne)\b)[^+&,(/|]{0,22}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Een bedrag dat geen koopprijs is. "Lease Allen &amp; Heath Avantis" stond op 28 december 2026 tussen de
    /// Denons voor € 144, en dat was per maand.
    /// </summary>
    private static readonly Regex GeenKoopprijs = new(
        @"\b(lease|leasen|leasing|huur|huren|verhuur|te huur|rent|rental|louer|location|per maand|p/?m|inruil actie|inkoop|wij kopen|ruilen|cadeaubon|abonnement)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Meer dan één ding voor die prijs: "AVR-1312 Receiver en Luidsprekersysteem" (€ 325, zonder boxen
    /// € 30 tot € 60), "SC6000 x2", "Switch met 5 games". Dan zegt de prijs niets over het toestel.
    /// </summary>
    private static readonly Regex MeerDanEen = new(
        @"\b\w{3,}sets?\b|speakersysteem|luidsprekersysteem|\b[2-9] ?x\b(?! ?\d)|(?<=\d )x ?[2-9]\b|\b[2-9] stuks\b|" +
        @"([+&,]|\b(met|en|und|mit|and|with|avec|et|incl\w*)\b)[^|]{0,24}\b(\w*boxen|\w*speakers?|\w*luidsprekers?|lautsprecher|enceintes?|haut-?parleurs|subwoofer|games?|spellen|spelletjes|spiele|jeux)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Al vergeven volgens de titel. De prijs telt mee, maar een koopje is het niet meer.</summary>
    private static readonly Regex Vergeven = new(@"\b(gereserveerd|verkocht|reserviert|verkauft|r[eé]serv[eé]e?|vendue?|sold|reserved)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Merkteken = new(@"\b(?:mark|mk)[\s\-.]*(?<n>[1-7]|i{1,3}|iv|vi{0,2}|v)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex LosseMaat = new(@"\b(?<d>\d+)\s+(?<m>gb|tb|mm|inch)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"12 maanden garantie" en "(model 2021)" zeggen niets over welk toestel het is.</summary>
    private static readonly Regex Termijn = new(
        @"\b\d+ ?(maanden|maand|mnd|mois|months?|jaar|jr|ans)\b|\bmodel (19|20)\d\d\b|\+ ?(12|24)\b(?! ?mm)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Een zoomlens: "EF 70-300mm". Het modelnummer zou "EF-70" worden, en dan staat een lens van
    /// € 200 naast een van € 2000.
    /// </summary>
    private static readonly Regex Bereik = new(@"^\s?[-–]\s?\d", RegexOptions.CultureInvariant);

    /// <summary>
    /// De beschrijving zegt dat er iets aan scheelt. Gemeten op 28 december 2026: van de zeven goedkoopste
    /// iPhones 13 waren er vijf stuk, en dat stond nergens in de titel.
    /// </summary>
    private static readonly Regex Kapot = new(
        @"(?<!\b(geen|niet|nooit|zonder|no|not|pas|aucun|kein|keine|nicht)\s(\w+\s)?)\b(defect(e|en)?|defekt\w*|d[eé]fectueu\w*|kapot\w*|kaputt\w*|stuk|beschadigd\w*|gebarsten|barst(en|je|jes)?|scheur\w*|cass[eé]e?|fissur\w*|" +
        @"dood|broken|cracked|faulty|damaged|spares|bastler\w*|besch[aä]digt\w*|beroerde|storing|probleem|problemen|hersteld worden|gerepareerd worden|" +
        @"onderdelen|r[eé]parateur|pour pi[eè]ces|hs|hors service|en panne|icloud|simlock|geblokkeerd)\b|" +
        @"(werkt|gaat|laadt|doet|start|leest|speelt) (het )?(niet|geen)|niet (meer )?werkend|ne (fonctionne|marche|lit) (pas|plus)|funktioniert nicht|geen (geluid|beeld|wifi)|moederbord|luie laser",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] Romeins = { "", "i", "ii", "iii", "iv", "v", "vi", "vii" };

    /// <summary>
    /// Zet de schrijfwijzen gelijk: "Mark III", "MKIII" en "mk 3" worden "mk3", "128 GB" wordt "128GB".
    /// De lengte van de titel verandert daardoor, dus alles hierna werkt op deze versie.
    /// </summary>
    private static string Gelijk(string titel)
    {
        var tekst = Regex.Replace(titel ?? "", @"\s+", " ").Trim();
        tekst = Merkteken.Replace(tekst, m =>
        {
            var n = m.Groups["n"].Value.ToLowerInvariant();
            return " mk" + (char.IsDigit(n[0]) ? n : Array.IndexOf(Romeins, n).ToString());
        });

        return LosseMaat.Replace(Termijn.Replace(tekst, " "), "${d}${m}");
    }

    /// <summary>
    /// De naam van het toestel in deze titel, of null als ze er niet zeker in staat.
    ///
    /// <para>Eerst een modelnummer ("DCD-520AE"). Staat er geen, dan de woorden zelf, op voorwaarde dat er
    /// een getal bij is: "iPhone 13 Pro 128GB", "Canon EF 50mm f/1.4". Dan moeten alle woorden die iets
    /// zeggen gelijk zijn. Zonder getal ("Denon versterker") is het een soort en geen toestel.</para>
    /// </summary>
    internal static ModelName? ReadModel(string title)
    {
        // "RTX 3050" is meestal een onderdeel van wat er te koop staat, niet het toestel zelf.
        if (NoemtVideochip(title)) return ReadComputer(title);

        var tekst = Gelijk(title);

        var woorden = Betekenis(tekst);
        var codes = new List<(Match Match, string Sleutel, string Naam)>();

        foreach (Match m in Modelcode.Matches(tekst))
        {
            if (!IsEchteCode(m)) continue;

            var letters = m.Groups["l"].Value;
            if (GeenToestel.Contains(letters.Split('-')[0]) || IsMaat(m) ||
                Bereik.IsMatch(tekst[(m.Index + m.Length)..])) continue;

            var achter = m.Groups["s"].Value;
            if (achter.Length == 0 && LosAchtervoegsel.Match(tekst[(m.Index + m.Length)..]) is { Success: true } los &&
                !GeenAchtervoegsel.Contains(los.Groups["s"].Value))
                achter = los.Groups["s"].Value;

            var sleutel = (letters.Replace("-", "") + m.Groups["d"].Value + achter).ToLowerInvariant();
            codes.Add((m, sleutel, $"{letters.ToUpperInvariant()}{(m.Groups["sep"].Length > 0 ? "-" : "")}{m.Groups["d"].Value}{achter.ToUpperInvariant()}"));
        }

        if (codes.Select(c => c.Sleutel).Distinct().Count() > 1) return null;

        if (codes.Count > 0)
        {
            var (match, sleutel, naam) = codes[0];

            // "SL-1200 MK2": enkel wat achter het nummer staat hoort bij de naam.
            var extra = Normaal(tekst[(match.Index + match.Length)..]).Split(' ')
                .Where(Uitvoering.Contains).Distinct().ToList();

            var code = Normaal(match.Value).Split(' ').ToHashSet();
            var pc = IsHelePc(title);
            return new ModelName((pc ? "pc:" : "") + string.Join("|", extra.Order().Prepend(sleutel)),
                                 (pc ? "Pc met " : "") + string.Join(" ", extra.Select(e => e.ToUpperInvariant()).Prepend(naam)),
                                 woorden.Where(w => !code.Contains(w) && w != sleutel && !Uitvoering.Contains(w) && !w.Any(char.IsDigit)).ToHashSet(),
                                 pc ? ComputerKind.Pc : null);
        }

        // Geen modelnummer. Een getal vooraan is een aantal ("2 boxen"), een lang getal een ISBN of een onderdeelnummer.
        if (woorden.Count is < 2 or > 7 || char.IsDigit(woorden[0][0]) ||
            !woorden.Any(w => w.Any(char.IsDigit)) || woorden.Any(w => w.Count(char.IsDigit) > 5) ||
            !woorden.Any(w => w.Length >= 3 && w.All(char.IsLetter)))
            return null;

        return new ModelName("=" + string.Join(" ", woorden.Order(StringComparer.Ordinal)),
                             string.Join(" ", woorden).Replace('º', '.'), woorden.ToHashSet());
    }

    /// <summary>
    /// "EF 50mm" en "300 W" zijn maten. "AVR-X1200W" is dat niet: één letter die aan een nummer met een
    /// streepje vasthangt, hoort bij het model.
    /// </summary>
    private static bool IsMaat(Match m)
    {
        var achter = m.Groups["s"].Value;
        return Maat.IsMatch(achter) && (achter.Length > 1 || m.Groups["sep"].Value.Any(char.IsWhiteSpace));
    }

    /// <summary>De woorden van een titel die iets zeggen over welk toestel het is, in hun volgorde.</summary>
    private static List<string> Betekenis(string titel) =>
        // "f/1.4" en "f/1.8" zijn verschillende lenzen: het decimaalteken mag niet zomaar wegvallen.
        Normaal(Regex.Replace(titel, @"(?<=\d)[.,](?=\d)", "º")).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => (w.Length >= 2 || char.IsDigit(w[0])) && !Opvulling.Contains(w) && !GeenModel.Contains(w) && !Bijzaak.Contains(w))
            .Distinct().ToList();

    /// <summary>
    /// Telt dit zoekertje mee, als vergelijking en als koopje? Dezelfde regels als de gewone
    /// prijsindicatie, en strenger voor toebehoren: daar kijk je zelf mee, hier komt er een label op.
    /// </summary>
    private static bool TeltMee(Listing listing, SiteDefinition? def)
    {
        var titel = listing.Title ?? "";

        // Onder € 3 is het "doe een bod", net als bij de retro-jacht.
        if (listing.IsAuctionGroup || !RetroValue.HasPrice(listing, def)) return false;
        if (Gezocht.IsMatch(titel) || Defect.IsMatch(titel) || SetWoord.IsMatch(titel) || GeenKoopprijs.IsMatch(titel)) return false;

        // Een "+" of "&" vóór het nummer: er hoort nog iets bij de prijs. "Bose set + Denon AVR-2106".
        if (Modelcode.Matches(titel).Where(IsEchteCode).Take(1).Any(m => titel[..m.Index].IndexOfAny(['+', '&']) >= 0)) return false;

        return !MeerDanEen.IsMatch(titel) && !IsToebehoren(titel);
    }

    /// <summary>Is wat er te koop staat zelf toebehoren, of zit het er enkel bij?</summary>
    internal static bool IsToebehoren(string titel) =>
        ToebehorenOveral.Matches(titel).Any(m => m.Index == 0 || !Erbij.IsMatch(titel[..m.Index])) ||
        // "voor" vóór het model: "Muurbeugel voor Denon Home 250".
        Modelcode.Matches(titel).Where(IsEchteCode).Take(1).Any(m => Toebehoren.IsMatch(titel[..m.Index]));

    /// <summary>
    /// Vergelijkt elk zoekertje met de andere van hetzelfde model. Geeft enkel terug waar iets over te
    /// zeggen valt, op de sleutel van het zoekertje.
    /// </summary>
    /// <param name="history">Voor de prijzen van vorige keren; de prijzen van nu komen erbij te staan.</param>
    public static Dictionary<string, ListVerdict> CompareList(IEnumerable<Listing> listings,
        IReadOnlyList<SiteDefinition> sites, HistoryStore? history = null)
    {
        var perSite = sites.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var gelezen = listings
            .Where(l => TeltMee(l, perSite.GetValueOrDefault(l.Source)))
            .Select(l => (Listing: l, Media: IsMedia(l)))
            .Select(x => (x.Listing, x.Media, Model: x.Media ? ReadMedia(x.Listing) : ReadModel(x.Listing.Title)))
            .Where(x => x.Model is not null)
            .Select(x => (x.Listing, x.Media, Model: x.Model!, Prijs: new SeenPrice(x.Listing.Key, x.Model!.Key,
                string.Join(" ", x.Model.Words), Verkoper(x.Listing), Normaal(x.Listing.Title) + "|" + x.Listing.Price,
                x.Listing.Price!.Value)))
            .ToList();

        // "Pink Floyd LP" noemt geen album, en elke andere plaat van Pink Floyd is er een vergelijking voor.
        var artiesten = OnlyArtist(gelezen.Where(x => x.Media).Select(x => x.Model));
        gelezen.RemoveAll(x => x.Media && artiesten.Contains(Woordsleutel(x.Model.Words)));

        // Wat vorige zoekopdrachten van dezelfde toestellen zagen. Staat een zoekertje er nu nog, dan telt zijn prijs van nu.
        var nu = gelezen.Select(x => x.Prijs.Listing).ToHashSet();
        var vroeger = (history?.GetSeenPrices(gelezen.Select(x => x.Prijs.Model).Distinct().ToList()) ?? new())
            .Where(p => !nu.Contains(p.Listing)).ToLookup(p => p.Model);

        history?.SaveSeenPrices(gelezen.Select(x => x.Prijs).ToList());

        var uit = new Dictionary<string, ListVerdict>();

        foreach (var groep in gelezen.GroupBy(x => x.Prijs.Model))
        {
            // Een verkoper telt één keer, met zijn middelste prijs. Een autosloper had op 28 december 2026
            // 34 keer "CD Speler van een Volvo V70" staan, voor € 49,95 tot € 124,95: zijn eigen
            // prijslijst is geen markt, en de goedkoopste zestien heetten een koopje.
            var prijzen = groep.Select(x => x.Prijs).Concat(vroeger[groep.Key]).DistinctBy(p => p.Title).ToList();
            var verkopers = PerVerkoper(prijzen);

            if (verkopers.Count < 2) continue;

            foreach (var (listing, media, model, prijs) in groep)
            {
                // Dezelfde titel en prijs op een andere site is hetzelfde zoekertje. En een nummer alleen
                // volstaat niet: ook een ander merk kan een "SC-100" maken, dus moet er nog een woord gelijk zijn.
                PriceRange? Andere(List<Aanbieder> bij) => Reeks(bij
                    .Where(v => v.Naam != prijs.Seller && !v.Titels.Contains(prijs.Title) && model.Words.Overlaps(v.Woorden))
                    .Select(v => new PriceComparable { Listing = new Listing { Price = v.Prijs } }).ToList());

                if (Andere(verkopers) is not { } reeks) continue;

                // Een computer is pas een koopje tegenover andere met dezelfde processor. Noemt de titel hem niet, dan is er geen.
                var streng = reeks;
                if (model.Kind is ComputerKind.Pc or ComputerKind.Laptop)
                {
                    var cpu = model.Words.FirstOrDefault(w => w.StartsWith(CpuMerk));
                    streng = cpu is null ? null : Andere(PerVerkoper(prijzen.Where(p => p.Words.Split(' ').Contains(cpu))));
                }

                uit[listing.Key] = Oordeel(listing, model, reeks, streng, media);
            }
        }

        return uit;
    }

    /// <summary>Eén verkoper, met zijn middelste prijs voor dit toestel.</summary>
    private sealed record Aanbieder(string Naam, decimal Prijs, HashSet<string> Titels, HashSet<string> Woorden);

    private static List<Aanbieder> PerVerkoper(IEnumerable<SeenPrice> prijzen) => prijzen
        .GroupBy(p => p.Seller)
        .Select(g => new Aanbieder(g.Key,
            Kwantiel(g.Select(p => p.Price).Order().ToList(), 0.5m),
            g.Select(p => p.Title).ToHashSet(),
            g.SelectMany(p => p.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet()))
        .ToList();

    /// <summary>Wie dit verkoopt. Zegt de site het niet, dan is elk zoekertje er een van iemand anders.</summary>
    private static string Verkoper(Listing listing) =>
        string.IsNullOrWhiteSpace(listing.Seller) ? listing.Key : listing.Seller.Trim().ToLowerInvariant();

    /// <summary>
    /// Vanaf één andere staat er wat die kost, zodat je zelf kan vergelijken. Een koopje heet het pas
    /// vanaf drie andere, zoals bij de marktwaarde.
    /// </summary>
    /// <param name="reeks">Wat er op de kaart staat.</param>
    /// <param name="streng">Waar een koopje tegen afgewogen wordt; bij een computer enkel die met dezelfde processor.</param>
    private static ListVerdict Oordeel(Listing listing, ModelName model, PriceRange reeks, PriceRange? streng, bool media)
    {
        var naam = model.Display;
        // Een plaat kost weinig en de verzending telt dus zwaar: is die bekend, dan hoort ze bij de prijs.
        var kost = listing.Price + (media ? listing.ShippingCost ?? 0 : 0);
        var koopje = streng is not null && streng.Count >= MinimumVoorMarktwaarde && !listing.IsReserved && !Vergeven.IsMatch(listing.Title) &&
                     listing.Price <= streng.Median * KoopjesDeel && listing.Price <= streng.Low * DeelVanLaagste &&
                     streng.Median - kost >= MinstensVoordeel && streng.High <= streng.Low * HoogsteSpreiding &&
                     !Kapot.IsMatch(listing.Description ?? "") && (!media || MagKoopje(listing, model));

        var vergelijking = reeks.Count < MinimumVoorMarktwaarde
            ? $"{naam}: {reeks.Count} andere, voor {reeks.Vork}"
            : $"{naam}: meestal {reeks.Vork} ({reeks.Count} andere)";

        // Met een vaste spatie, anders breekt de rasterkaart af tussen het euroteken en het bedrag.
        return new ListVerdict(vergelijking.Replace("€ ", "€\u00A0"), koopje ? $"{naam}{(model.Cpu is null ? "" : $" en {model.Cpu}")}: elders ± {PriceRange.Euro(streng!.Median)}" : "");
    }
}
