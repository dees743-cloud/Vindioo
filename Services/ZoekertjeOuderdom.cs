using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Leest uit de datumtekst van een zoekertje hoe oud het is. Sites schrijven dat zelden als een
/// echte datum: 2dehands zet er "Vandaag" bij, Vinted "3 maanden geleden", een Duitse site "vor 2
/// Monaten". <see cref="DateTime.TryParse(string, out DateTime)"/> maakt daar niets van, dus bleef
/// <see cref="Listing.Date"/> leeg en wist de koopjesbeoordeling niet hoe lang iets al stond.
///
/// <para>Herkend worden "vandaag/gisteren/eergisteren" en "N eenheid geleden" (ook "een jaar
/// geleden") in het Nederlands, Frans, Duits en Engels. Wat niet herkend wordt geeft null terug;
/// dan verandert er niets.</para>
/// </summary>
public static class ZoekertjeOuderdom
{
    /// <summary>Een getal of "een" met een woord erachter: "3 ans", "plus de 30 jours", "un an".
    /// Het woord erachter wordt enkel bekeken, niet opgebruikt: in "il y a un an" is "a" ook het
    /// Engelse "een", en dan moet "un" nog zelf aan de beurt kunnen komen.</summary>
    private static readonly Regex Hoeveelheid =
        new(@"(?<![\p{L}\d])(\d+|een|één|une?|ein(?:e[mnr]?)?|an?|one)\s*(?<!\p{L})(?=(\p{L}+))", RegexOptions.CultureInvariant);

    /// <summary>
    /// De datum uit een tekst, hoe de site ze ook schrijft: eerst als echte datum ("2020-11-28",
    /// "23.08.2022"), en anders als ouderdom ("een jaar geleden").
    /// </summary>
    public static DateTime? Datum(string? tekst, DateTime nu) =>
        string.IsNullOrWhiteSpace(tekst) ? null : DetailFetcher.LeesDatum(tekst.Trim()) ?? Lees(tekst, nu);

    /// <summary>
    /// Wanneer dit zoekertje geplaatst werd, voor zover de tekst dat zegt. Null als de tekst
    /// geen herkenbare ouderdom bevat.
    /// </summary>
    public static DateTime? Lees(string? tekst, DateTime nu)
    {
        if (string.IsNullOrWhiteSpace(tekst)) return null;
        var t = tekst.Trim().ToLowerInvariant();

        // Eergisteren eerst: "eergisteren" bevat "gisteren" en "avant-hier" bevat "hier".
        if (Woord(t, "eergisteren", "avant-hier", "vorgestern")) return nu.Date.AddDays(-2);
        if (Woord(t, "vandaag", "aujourd'hui", "aujourdhui", "heute", "today")) return nu.Date;
        if (Woord(t, "gisteren", "hier", "gestern", "yesterday")) return nu.Date.AddDays(-1);

        // De eerste hoeveelheid met een bekende eenheid: in "14 foto's, 3 ans" telt enkel het tweede.
        foreach (Match m in Hoeveelheid.Matches(t))
        {
            var n = 1;
            if (char.IsDigit(m.Groups[1].Value[0]) && !int.TryParse(m.Groups[1].Value, out n)) continue;
            if (n > 0 && Terug(m.Groups[2].Value, n, nu) is { } toen) return toen;
        }

        return null;
    }

    /// <summary>Het woord staat er als woord, niet als stuk van een ander woord ("hier" niet in "hierboven").</summary>
    private static bool Woord(string tekst, params string[] woorden) =>
        woorden.Any(w => Regex.IsMatch(tekst, $@"(?<![\p{{L}}]){Regex.Escape(w)}(?![\p{{L}}])",
                                       RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    /// <summary>
    /// Zoveel eenheden terug in de tijd, of null bij een woord dat geen eenheid is. Hele woorden, geen
    /// begin ervan: anders leest "3 annonces" als drie jaar. Boven de grens is het geen ouderdom meer,
    /// en zou de datum voor het jaar 1 uitkomen, waar DateTime op stukloopt.
    /// </summary>
    private static DateTime? Terug(string eenheid, int n, DateTime nu) => eenheid switch
    {
        _ when n > 10_000 => null,
        "jaar" or "jaren" or "jr" or "an" or "ans" or "année" or "années" or "jahr" or "jahre" or "jahren" or "year" or "years"
            => n > 100 ? null : nu.AddYears(-n),
        "maand" or "maanden" or "mois" or "monat" or "monate" or "monaten" or "month" or "months" => nu.AddMonths(-n),
        "week" or "weken" or "semaine" or "semaines" or "woche" or "wochen" or "weeks" => nu.AddDays(-7 * n),
        "dag" or "dagen" or "jour" or "jours" or "tag" or "tage" or "tagen" or "day" or "days" => nu.AddDays(-n),
        "uur" or "uren" or "heure" or "heures" or "stunde" or "stunden" or "hour" or "hours" => nu.AddHours(-n),
        "minuut" or "minuten" or "min" or "minute" or "minutes" or "mn" => nu.AddMinutes(-n),
        _ => null
    };
}
