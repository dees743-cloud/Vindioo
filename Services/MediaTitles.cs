using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Eén album of film waarvan een bepaalde uitgave veel opbrengt.
/// </summary>
/// <param name="Words">De woorden die in de titel moeten staan, en meteen het zoekwoord.</param>
/// <param name="Sold">Wat die uitgave minstens opbracht op eBay, gezien op 28 december 2026: de onderkant, niet de uitschieter.</param>
/// <param name="Recognise">Waaraan je de dure uitgave herkent, voor op de kaart.</param>
/// <param name="Source">De lijst waar de titel uit komt.</param>
/// <param name="Year">Het jaar van de dure uitgave. Een later jaartal in de titel is een heruitgave.</param>
/// <param name="Proof">Wat bewijst dat het de dure uitgave is. Leeg bij wat maar in één uitgave bestaat.</param>
/// <param name="Not">Wat zegt dat het een andere uitgave is.</param>
public sealed record MediaTitle(string Words, PriceIndicator.Carrier Carrier, decimal Sold, string Recognise, string Source,
    int Year = 0, string Proof = "", string Not = "")
{
    /// <summary>
    /// Zo zoekt Vindioo op je sites. Zonder "lp", want veel verkopers schrijven enkel "vinyl" en een site wil alle woorden terugzien.
    /// "They live" zonder "vhs" geeft dan weer van alles, dus daar blijft de drager staan.
    /// </summary>
    public string SearchTerm => Carrier == PriceIndicator.Carrier.Vhs ? Name.Term : Words;

    /// <summary>Hiermee worden de verkopen geleerd, net als bij een gewone naam.</summary>
    public MediaName Name { get; } = new(Words, Carrier);

    /// <summary>Een heruitgave bestaat enkel bij wat een jaar heeft; bij de rest is elke uitgave de juiste.</summary>
    private bool HasReissues => Year > 0;

    private readonly Regex? _proof = Proof == "" ? null : R(Proof);
    private readonly Regex? _not = Not == "" ? null : R(Not);

    private static Regex R(string patroon) => new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Later = R(
        @"\b(re-?issue|re-?press(ed|ing)?|remaster\w*|heruitgave|herpersing|ristampa|r[ée]{1,2}dition|reedici[oó]n|neuauflage|nachpressung|180 ?gr?(am|ams|amm)?|audiophile|anniversary|bootleg|unofficial|non-official|inoffi[zc]i\w+|" +
        @"vmp|vinyl me please|back to black|picture ?disc|colou?red|gekleurd|farbig\w*|clear|transparent|blue|blauw|blau|green|groen|gr[üu]n|purple|paars|red vinyl|marbled|box ?set|webstore|limited|live|orange|oranje|yellow|geel|pink|roze|remixes)\b");

    /// <summary>"Originalpressung von 1993, kein Reissue": dat woord zegt hier net het omgekeerde.</summary>
    private static readonly Regex Denied = R(@"\b(kein\w*|geen|not|no|niet|nicht|non|pas|n'est pas)( an?| une?| de| een| eine?| una?)? (re-?\w+|heruitgave|herpersing|neuauflage|nachpressung|ristampa|bootleg)\b");

    private static readonly Regex First = R(
        @"\b(1st|first|1e|eerste|erste|original(e|es)?|origine[e]?le?|orig|og|prima|premier|1\.|primera)[ -]?(\w+ ){0,2}(press(ing|ung|age)?|persing|druk|stampa|release|uitgave|auflage|edici[oó]n)\b|\b(erstpressung|erstauflage|originalpressung)\b");

    /// <summary>Maar de helft, of enkel de hoes: "Homework (ACHTUNG! NUR LP 2)", "Riproduzione copertina disco".</summary>
    private static readonly Regex Incomplete = R(
        @"\b(nur|only|enkel|alleen|seulement|solo|solamente|just)( de| die| the)? (lp|cd|dvd|disc|disk|schijf|plaat|platte|cover|sleeve|hoes|h[üu]lle|pochette|\d)\b|" +
        @"\b(copertina|riproduzione|reproducti\w+|lege|empty|leere?|custom|incomplete?t?|onvolledig|unvollst[äa]ndig)\b|\b(cover|sleeve|hoes|h[üu]lle|pochette)$");

    private static readonly Regex Years = new(@"\b(19[5-9]\d|20[0-2]\d)\b", RegexOptions.Compiled);

    /// <summary>Gaat deze titel over dit album of deze film, en niet duidelijk over een andere uitgave ervan?</summary>
    internal bool Matches(string titel, PriceIndicator.Carrier? drager)
    {
        // Een cd-single heet in een zoekertje even vaak gewoon "cd".
        var zelfdeDrager = drager == Carrier || (Carrier == PriceIndicator.Carrier.CdSingle && drager == PriceIndicator.Carrier.Cd);
        if (!zelfdeDrager || PriceIndicator.IsGeenMedia(titel) || Incomplete.IsMatch(titel) || _not?.IsMatch(titel) == true) return false;
        // Een box heet zelf "collection", dus enkel bij platen en cd's telt een stapel als stapel.
        if (Carrier is PriceIndicator.Carrier.Lp or PriceIndicator.Carrier.Cd && !PriceIndicator.IsEenTitel(titel)) return false;
        return Name.Words.IsSubsetOf(PriceIndicator.MediaWords(titel)) && !IsLater(titel);
    }

    /// <summary>Zegt deze tekst dat het een heruitgave is?</summary>
    internal bool IsLater(string tekst) => HasReissues &&
        (Later.IsMatch(Denied.Replace(tekst, " ")) || Years.Matches(tekst).Any(m => int.Parse(m.Value) > Year + 1));

    /// <summary>Zegt deze tekst dat het de dure uitgave is: een eerste persing, of haar nummer?</summary>
    internal bool IsProven(string tekst) => !HasReissues ? _proof?.IsMatch(tekst) != false
        : !IsLater(tekst) && (First.IsMatch(tekst) || _proof?.IsMatch(tekst) == true);

    /// <summary>
    /// Staat het juiste jaar erbij? Dat is een aanwijzing en geen bewijs: "OK Computer, XL Recordings, 1997" ging voor
    /// € 22 weg en is een heruitgave, want XL geeft het album pas sinds 2016 uit.
    /// </summary>
    internal bool HasClue(string tekst) => IsProven(tekst) || (HasReissues && !IsLater(tekst) && tekst.Contains(Year.ToString()));
}

/// <summary>
/// De titels uit de lijsten met waardevolle platen, cd's, dvd's en videobanden (gevraagd op 28 december 2026).
///
/// <para>Een lijst alleen volstaat niet: "Krieg der Sterne" zou € 750 waard zijn en ging voor € 5 tot 49 weg. Hier
/// staat daarom enkel wat op eBay minstens twee keer echt verkocht is, of één keer met een tweede verkoop in een lijst. Zie docs/mediajacht.md.</para>
/// </summary>
public static class MediaTitles
{
    private const PriceIndicator.Carrier Lp = PriceIndicator.Carrier.Lp, Cd = PriceIndicator.Carrier.Cd, CdSingle = PriceIndicator.Carrier.CdSingle,
        Dvd = PriceIndicator.Carrier.Dvd, Vhs = PriceIndicator.Carrier.Vhs;

    private const string Money = "loveMONEY", Kraut = "Long Live Vinyl", Vinyles = "Vinyles.com", Buzz = "FinanceBuzz", Stone = "Rolling Stone Italia",
        Horror = "Bloody Disgusting";

    public static readonly IReadOnlyList<MediaTitle> All = new MediaTitle[]
    {
        // Platen uit de jaren dat iedereen cd's kocht: er zijn er weinig geperst.
        new("george michael older", Lp, 415, "persing uit 1996, Virgin V 2802", Money, 1996, @"\bv ?2802\b"),
        new("oasis definitely maybe", Lp, 240, "persing uit 1994, Creation CRE LP 169, Damont in de uitloopgroef", Money, 1994, @"\bcre ?lp ?169\b|\bdamont\b"),
        new("oasis morning glory", Lp, 210, "persing uit 1995, Creation CRE LP 189", Money, 1995, @"\bcre ?lp ?189\b|\bdamont\b"),
        new("radiohead ok computer", Lp, 230, "persing uit 1997, Parlophone NODATA 02, niet OKNOTOK", Vinyles, 1997, @"\bnodata ?0?2\b", @"\boknotok\b|\bxl\b"),
        new("nirvana unplugged new york", Lp, 155, "persing uit 1994, wit vinyl, GEF 24727", Money, 1994, @"\b(white|wit|wei(ss|ß)(es)?) vinyl\b"),
        new("jamiroquai emergency planet earth", Lp, 100, "persing uit 1993, Sony Soho Square", Money, 1993, @"\borenda\b|\b474069\b"),
        new("daft punk homework", Lp, 110, "persing uit 1997, Virgin V 2821", Vinyles, 1997, @"\bv ?2821\b", @"\bparlophone\b|\balive\b"),
        new("my bloody valentine loveless", Lp, 150, "persing uit 1991, Creation CRELP 060", Vinyles, 1991, @"\bcre ?lp ?0?60\b", @"\bbefore loveless\b"),
        new("chris cornell songbook", Lp, 250, "persing uit 2011", Money, 2011),
        new("doom operation doomsday", Lp, 125, "persing uit 2001 of vroeger, Sub Verse", Vinyles, 2001, @"\bsub ?verse\b|\bfondle\b"),
        new("bob marley catch fire zippo", Lp, 140, "hoes die opengaat als een aansteker, Island 1973", Vinyles, 1973, @"\bilps ?9241\b"),

        // Duitse en Nederlandse platen uit de jaren zeventig.
        new("golowin krishna", Lp, 135, "persing uit 1973, Die Kosmischen Kuriere", Kraut, 1973, @"\bkosmische\w*|\bkuriere\b"),
        new("organisation tone float", Lp, 235, "persing uit 1970, RCA SF 8111", Kraut, 1970, @"\bsf ?8111\b"),
        new("guru guru ufo", Lp, 140, "persing uit 1970, Ohr 56005", Kraut, 1970, @"\b56[ .]?005\b|\bohr\b", @"\bzyx\b"),
        new("agitation free 2nd", Lp, 110, "persing uit 1973 op Vertigo", Kraut, 1973, @"\bvertigo\b"),
        new("amon duul yeti", Lp, 84, "dubbelalbum uit 1970 op Liberty", Kraut, 1970, @"\bliberty\b"),
        new("q65 afghanistan", Lp, 310, "persing uit 1970, Negram", "RareProgPsych", 1970, @"\bnegram\b"),

        new("sacre scuole", Cd, 575, "3 MC's al Cubo, Funk-U-Low 1999", Stone),
        new("michael jackson smile", CdSingle, 2000, "cd-single uit 1997, Oostenrijk, 665130 2", "MusicMagpie", 1997, @"\b665130\b|\baustria\b"),
        new("nirvana pennyroyal tea", CdSingle, 700, "cd-single uit 1994, GED 21907", Buzz, 1994, @"\b21907\b"),

        new("evangelion platinum", Dvd, 90, "de volledige reeks, ADV, niet één deel", Money, 0, @"\b(complet\w*|komplett\w*|compleet|box ?(set)?|schuber|int[eé]gra\w+|26)\b", @"\b0[1-7]\b|\b[1-7] ?[-–] ?[2-7]\b|\bvol(ume)?s?\b|\bint[ée]grale\b|\bplatinum:? [1-7]\b"),
        new("dexter blood slide", Dvd, 165, "de box met de bloedstaaltjes", "GIGA"),
        new("ak 100 kurosawa", Dvd, 320, "box met 25 films, Criterion", Money),
        new("chronological donald", Dvd, 110, "deel 3 of 4; deel 1 en 2 brengen weinig op", Money, Not: @"^(?!.*\b(vol(ume|\.)?|v\.?|deel|part) ?(3|4|three|four|iii|iv)\b)"),
        new("real ghostbusters collection", Dvd, 210, "Complete Collection in metalen dozen, niet 'Animated Series'", Money, Not: @"\banimated\b"),
        new("unsolved mysteries ultimate", Dvd, 230, "Ultimate Collection", Money),

        new("killer klowns", Vhs, 170, "Engelstalige band uit 1988 of 1989, Media", Horror, 0, @"\bmedia (home|ent)\w*|\b(ntsc|usa?|english|engels\w*)\b", @"\b(spirit|gift|protector|4k)\b"),
        new("frankenhooker", Vhs, 185, "Engelstalige band uit 1990, Shapiro Glickenhaus", Horror, 0, @"\b(shapiro|ntsc|usa?|english|engels\w*|talking box)\b", @"\b(lunchmeat|magnet|reprint)\b"),
        new("chopping mall", Vhs, 110, "Engelstalige band van Lightning Video", Money, 0, @"\b(lightning|ntsc|usa?|english|engels\w*)\b", @"\bbeta(max)?\b"),
        new("they live", Vhs, 60, "Engelstalige band, John Carpenter, MCA", Money, 0, @"\b(mca|ntsc|usa?|uk|english|engels\w*)\b", @"\b(custom|concert|tour)\b")
    };
}
