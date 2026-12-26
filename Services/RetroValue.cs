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

    /// <summary>De gewilde stukken, het waardevolste eerst: zo wordt ook de prijs eerst opgezocht.</summary>
    public static readonly IReadOnlyList<RetroProduct> Products = new RetroProduct[]
    {
        new("3dfx Voodoo 5", "voodoo 5 5500", R(@"\bvoodoo ?5\b"), Top: true),
        new("3dfx Voodoo 4", "voodoo 4 4500", R(@"\bvoodoo ?4\b"), Top: true),
        new("Sound Blaster AWE64 Gold", "awe64 gold", R(@"\bawe ?-?64 ?gold\b"), Top: true),
        new("3dfx Voodoo 2", "3dfx voodoo 2", R(@"\bvoodoo ?(2|ii)\b(?![.,]\d)|\bmonster 3d ?(2|ii)\b"), Top: true),
        new("3dfx Voodoo 3", "3dfx voodoo 3", R(@"\bvoodoo ?3\b"), Top: true),
        new("3dfx Voodoo 1", "3dfx voodoo", R(@"\bvoodoo ?(1|graphics)\b(?![.,]\d)|\bmonster 3d\b(?! ?(2|ii)\b)"), Top: true),
        new("3dfx Voodoo Banshee", "voodoo banshee", R(@"\b(voodoo|3dfx)\b.*\bbanshee\b"), Top: true),
        new("3dfx Voodoo Rush", "voodoo rush", R(@"\bvoodoo rush\b"), Top: true),
        new("Gravis Ultrasound", "gravis ultrasound", R(@"\bgravis ultra ?sound\b"), Top: true),
        new("Sound Blaster AWE64", "sound blaster awe64", R(@"\bawe ?-?64\b(?! ?gold)")),
        new("Sound Blaster AWE32", "sound blaster awe32", R(@"\bawe ?-?32\b")),
        new("Sound Blaster 1.x of 2.0", "sound blaster 2.0", R(@"\bsound ?blaster ?(1\.[05]|2\.0)\b|\bct-?13[25]0b?\b")),
        new("Sound Blaster Pro", "sound blaster pro isa", R(@"\bsound ?blaster ?pro\b(?!.*\b(gaming|extern\w*|usb|sb\d{4}|ae-?\d|h\d)\b)")),
        new("Sound Blaster 16", "sound blaster 16 isa", R(@"\bsound ?blaster ?-?16\b(?!.*\bpci\b)")),
        new("Sound Blaster Audigy 2 ZS", "audigy 2 zs", R(@"\baudigy ?2 ?zs\b(?!.*\b(extern\w*|hub|notebook|pcmcia)\b)")),
        new("GeForce 256", "geforce 256", R(@"\bgeforce ?256\b(?! ?mb)")),
        new("GeForce 3", "geforce 3 ti", R(@"\bgeforce ?3\b")),
        new("GeForce 4 Ti", "geforce 4 ti", R(@"\bgeforce ?4 ?ti\b")),
        new("Radeon 9800", "radeon 9800 agp", R(@"\bradeon ?9800")),
        new("486-moederbord", "486 mainboard", R(@"\b[i8]*486\w*\b.*\b(moederbord|motherboard|mainboard)\b|\b(moederbord|motherboard|mainboard)\b.*\b[i8]*486")),
        new("386-moederbord", "386 mainboard", R(@"\b[i8]*386\w*\b.*\b(moederbord|motherboard|mainboard)\b|\b(moederbord|motherboard|mainboard)\b.*\b[i8]*386"))
    };

    /// <summary>
    /// Wat bij zo'n stuk hoort maar het niet is. Gemeten: een koelerhouder voor een Voodoo 2
    /// staat voor € 5 te koop, en een handleiding van een AWE32 voor € 17,50.
    /// </summary>
    private static readonly Regex Part = R(
        @"l[uü]fter\w*|\w*halterung|\bkoeler|\bcooler\b|bridge|\w*blende\w*|upgrade|handleiding|gebruiksaanwijzing|handb[uü]\w+|" +
        @"anleitung|guide|manual|\bdrivers?\b|treiber\w*|software|dis[kq]ett\w*|original-?cd|\bcd\b|\b(lege|empty) (doos|box)\b|" +
        @"poster|sticker|laptop (moederbord|motherboard|mainboard)|t-?shirt|\bkein\b|\bklo+n\b|\bclone\b|replica");

    private static readonly Regex Broken = R(
        @"\b(defect|defekt|kapot|stuk|onderdelen|for parts|ersatzteil\w*|bastler|pour pi[eè]ces|hs)\b|werkt niet|funktioniert nicht|niet werkend");

    private static readonly Regex Wanted = R(@"\b(gezocht|gevraagd|zoek|suche|gesucht|recherche|cherche|wanted|tausch)\b");

    /// <summary>"Inclusief", "met": wat erna komt zit erbij, en zegt niet wat het is.</summary>
    private static readonly Regex Including = R(@"\b(incl|inkl|inclusief|met|mit|with|avec)\b|\+");

    /// <summary>Meer dan het stuk alleen: een hele pc, twee kaarten of een doos. Dan zegt de prijs niets over het stuk.</summary>
    private static readonly Regex More = R(
        @"\b\d ?x\b(?! ?(agp|speed))|\bx ?\d\b|\b(2|twee|zwei|drie|3) karten\b|\bsli\b.*\b(set|2x)\b|\b(set|lot|partij|konvolut|bundle|bundel|verzameling|sammlung)\b");

    /// <summary>
    /// Een hele pc noemt zichzelf vóór het stuk ("Retro PC met Voodoo 3"). Erachter is het
    /// versiering: "Voodoo 2 12MB PCI Retro PC".
    /// </summary>
    private static readonly Regex WholePc = R(@"\b(pc|computer|rechner|laptop|desktop|systeem)\b");

    /// <summary>Over welk gewild stuk gaat dit zoekertje, ook als het in een hele pc of een doos zit?</summary>
    public static RetroProduct? Recognise(string title)
    {
        if (string.IsNullOrWhiteSpace(title) || Wanted.IsMatch(title) || Broken.IsMatch(title)) return null;

        var kop = Including.Split(title)[0];
        if (Part.IsMatch(kop)) return null;

        return Products.FirstOrDefault(p => p.Pattern.IsMatch(title));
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

    // ---------- een set computers ----------

    private const string Computers = @"(pc'?s|pcs|\w*computers|laptops|desktops|rechner|ordinateurs)";

    private static readonly Regex Several = R(
        @"\b([2-9]|[1-9]\d|twee|drie|vier|vijf|zes) ?x? ?(stuks )?((oude?|vintage|retro|alte|antieke|anciens|vieux) )*" + Computers + @"\b|" +
        @"\b(lot(je)?|partij(tje)?|set|verzameling|collectie|stapel|konvolut|sammlung|diverse|bundel)\b.{0,25}\b" + Computers + @"\b");

    private static readonly Regex NotWhole = R(
        @"onderdelen|\bparts\b|teile\b|spellen|spelletjes|games|kabels|schermen|monitor\w*|toetsenbord\w*|muizen|tassen|opladers|laders|adapters|" +
        @"kaarten|geheugen|\bram\b|voeding\w*|boeken|software|programma\w*|kasten");

    /// <summary>Gaat dit over meer dan één computer in één koop?</summary>
    public static bool IsComputerSet(string title) =>
        Several.IsMatch(title) && !NotWhole.IsMatch(title) && !Wanted.IsMatch(title);
}
