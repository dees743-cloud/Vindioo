using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// In welke taal is een film gesproken? Een Italiaanse vhs is iets anders waard dan een Engelstalige (opmerking van
/// de eigenaar, 28 december 2026), en een zoekertje zegt dat bijna nooit met zoveel woorden.
///
/// <para>In deze volgorde: wat er letterlijk staat ("in italiano"), de taal waarin de verkoper schrijft, en de taal
/// van de site. Die laatste twee enkel voor Italiaans, Frans, Duits en Spaans: daar worden films
/// nagesynchroniseerd. Een Nederlandse of Portugese verkoper heeft meestal een Engelstalige band met ondertitels.</para>
///
/// <para>Voor een plaat of een cd zegt de taal van de verkoper niets: Black Sabbath uit Milaan is geen Italiaanse
/// plaat. Gebruik daar enkel <see cref="Stated"/>. Bij twijfel altijd null.</para>
/// </summary>
public static class ListingLanguage
{
    private static Regex R(string patroon) => new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Hoe elke taal heet, op de kaart en in een regel: "in het Italiaans".</summary>
    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["it"] = "Italiaans", ["fr"] = "Frans", ["de"] = "Duits", ["es"] = "Spaans", ["pt"] = "Portugees",
        ["pl"] = "Pools", ["nl"] = "Nederlands", ["en"] = "Engels", ["ja"] = "Japans"
    };

    private static readonly (string Taal, Regex Woord)[] Letterlijk =
    {
        ("it", R(@"\b(italian[oaie]?|ita|italiaans\w*|italienisch\w*|italiens?|italiennes?)\b")),
        ("fr", R(@"\b(fran[cç]ais\w*|french|frans(e|talig\w*)?|franz[oö]sisch\w*|frances[ei]|franc[eé]s|vf)\b")),
        ("de", R(@"\b(deutsch\w*|german|duits\w*|allemande?s?|tedesc\w+|alem[aá]n|alem[aã]o)\b")),
        ("es", R(@"\b(espa[nñ]ol\w*|spanish|spaans\w*|spanisch\w*|spagnol\w*|castellano|espagnole?s?|espanhol)\b")),
        ("pt", R(@"\b(portugu[eê]s\w*|portuguese|portugees\w*|portugiesisch\w*|portoghese|portugais\w*)\b")),
        ("pl", R(@"\b(polsk\w*|polish|pools\w*|polnisch\w*|lektor)\b")),
        ("nl", R(@"\b(nederlands\w*|dutch|vlaams\w*|niederl[aä]ndisch\w*|n[eé]erlandais\w*|olandese)\b")),
        ("en", R(@"\b(english|engels\w*|englisch\w*|inglese|ingl[eéê]s|anglais\w*|ntsc)\b")),
        ("ja", R(@"\b(japan\w*|jap[oó]n\w*|giapponese|japonais\w*)\b"))
    };

    /// <summary>"Sottotitoli in italiano" gaat over de ondertitels, en zegt niet wat er gesproken wordt.</summary>
    private static readonly Regex Ondertitels = R(
        @"\b(onder(titel\w*|titeld)|subtitl\w*|subs?|sottotitol\w*|untertitel\w*|sous[ -]?titr\w*|subt[ií]tul\w*|legendas?|napisy)\b[^.,;\n]{0,30}|" +
        @"\b\w+ (ondertitel\w*|subtitles?|subs|untertitel\w*)\b");

    /// <summary>De taal die er letterlijk staat, of null als er geen of meer dan een staat.</summary>
    public static string? Stated(string text)
    {
        var tekst = Ondertitels.Replace(text ?? "", " ");
        var talen = Letterlijk.Where(l => l.Woord.IsMatch(tekst)).Select(l => l.Taal).ToList();
        return talen.Count == 1 ? talen[0] : null;
    }

    /// <summary>Kleine woorden waaraan je ziet in welke taal iemand schrijft. Een woord dat in twee talen bestaat, telt voor allebei.</summary>
    private static readonly Dictionary<string, HashSet<string>> Schrijftaal = new()
    {
        ["it"] = W("il lo la gli le di del della dei delle e ed in con per non sono come nuovo nuova usato usata vendo vendita lotto cassette videocassette videocassetta cartoni animati anche singole condizioni ottime ottimo buone buono stato custodia originale spedizione prezzo tutto tutti film dal da anni"),
        ["fr"] = W("le la les des du de et est en avec pour pas sont une un vends vente lot cassettes cassette vidéo dessins animés bon état très boîtier envoi prix tout tous film anciens années ans sur plus"),
        ["de"] = W("der die das und ist mit für nicht sind ein eine von zu verkaufe verkauf konvolut kassetten videokassetten sammlung zustand sehr gut guter versand preis alle filme aus großes auf bei privat keine nur"),
        ["es"] = W("el los las del y con para no son una un vendo venta lote cintas cinta películas película dibujos animados buen estado muy envío precio todo todos caja años de la en"),
        ["pt"] = W("o os as do da dos das e com para não são uma um vendo venda lote cassetes filmes filme desenhos animados bom estado muito envio preço todos caixa anos de"),
        ["pl"] = W("i w z na nie jest są do za sprzedam zestaw kasety kaseta filmy film stan bardzo dobry wysyłka cena wszystkie lat"),
        ["nl"] = W("de het een en van met voor niet zijn is te koop partij doos banden videobanden videoband tekenfilms goede staat zeer verzenden prijs alle films uit jaren op bij lot"),
        ["en"] = W("the and of with for not are is a an sale lot tapes tape movies movie cartoons good condition very shipping price all from years on")
    };

    /// <summary>Een woord dat in elk zoekertje kan staan, zoals "de", "avec" of "vendo".</summary>
    internal static bool IsSmallWord(string word) => Schrijftaal.Values.Any(t => t.Contains(word));

    private static HashSet<string> W(string woorden) => new(woorden.Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// De taal waarin iemand schrijft. Er zijn minstens twee herkende woorden nodig, en duidelijk meer dan voor elke andere taal.
    /// </summary>
    internal static string? Written(string text)
    {
        var woorden = Regex.Matches(text ?? "", @"\p{L}+").Select(m => m.Value).ToList();
        var punten = Schrijftaal.Select(t => (Taal: t.Key, Aantal: woorden.Count(t.Value.Contains)))
            .OrderByDescending(p => p.Aantal).ToList();
        return punten[0].Aantal >= 2 && punten[0].Aantal >= punten[1].Aantal * 1.4 ? punten[0].Taal : null;
    }

    /// <summary>In deze landen spreekt een film de taal van de verkoper.</summary>
    private static readonly HashSet<string> Dubbed = new() { "it", "fr", "de", "es" };

    /// <summary>
    /// In welke taal deze film waarschijnlijk gesproken is, of null als er niets op wijst.
    /// </summary>
    /// <param name="text">Titel en beschrijving samen.</param>
    /// <param name="site">De site, voor als de tekst te kort is. Een site met verkopers uit meer landen zegt niets.</param>
    public static string? Spoken(string text, SiteDefinition? site = null)
    {
        var letterlijk = Letterlijk.Count(l => l.Woord.IsMatch(Ondertitels.Replace(text ?? "", " ")));
        if (letterlijk == 1) return Stated(text!);
        // "Italiano e inglese": twee talen op één schijf.
        if (letterlijk > 1) return null;

        if (Written(text ?? "") is { } taal) return Dubbed.Contains(taal) ? taal : null;
        return site is not null && RetroPc.Languages(site) is { Count: 1 } enige && Dubbed.Contains(enige[0]) ? enige[0] : null;
    }
}
