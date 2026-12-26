using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// De veldcontrole: meet per site welk aandeel van de zoekertjes een titel, prijs, foto en link
/// heeft, en waarschuwt wanneer dat plots daalt.
///
/// <para><b>Het probleem.</b> Verandert een site haar opmaak half, dan komen er nog evenveel
/// zoekertjes binnen, maar zonder prijs. Er is geen fout, de lijst is niet leeg, en dus zien
/// <see cref="SavedSearch.VerdachtLeeg"/> en <see cref="SiteRepair"/> niets. Op 26 december 2026
/// gaf leboncoin zo negen zoekertjes zonder één prijs. In de bewaarde resultaten van 3 december
/// bleek het toen al mis: 337 van de 337 zonder prijs, en bij Vinted 960 van de 960.</para>
///
/// <para><b>Ze vraagt zelf niets op.</b> <see cref="SearchRunner"/> geeft door wat er toch al
/// binnenkwam, ook langs de brug. Dat moet zo: de fout bij leboncoin was enkel te zien in de
/// aangemelde browser, en een aparte controle als gast had gezegd dat alles in orde was.</para>
///
/// <para><b>Wat ze niet ziet.</b> Een prijs die er staat maar fout is. Ze telt of een veld
/// ingevuld is, niet of het klopt.</para>
/// </summary>
public static class FieldCheck
{
    /// <summary>Met minder zoekertjes zegt een percentage niets, en wordt er niet gemeten.</summary>
    public const int MinCount = 5;

    /// <summary>Vanaf zoveel zoekertjes geldt de scherpere grens <see cref="LargeDrop"/>.</summary>
    public const int LargeCount = 20;

    /// <summary>
    /// Zoveel moet het aandeel zakken bij een kleine lijst: 0,5 is van 100% naar 50%. Bij negen
    /// zoekertjes schuift één zoekertje al 11 procentpunten op, dus een kleine schommeling mag
    /// hier niet meetellen.
    /// </summary>
    public const double SmallDrop = 0.5;

    /// <summary>Hetzelfde bij een lijst van twintig of meer, waar toeval minder weegt.</summary>
    public const double LargeDrop = 0.3;

    /// <summary>
    /// Is er nog geen "normaal" om mee te vergelijken, dan is een veld dat bij zoveel zoekertjes
    /// nergens staat toch verdacht. Zonder deze regel zou een site die al stuk is bij de eerste
    /// meting nooit een waarschuwing geven.
    /// </summary>
    public const int NeverSeenFrom = 10;

    /// <summary>Zoveel metingen per site worden bewaard en vergeleken.</summary>
    public const int KeepMeasurements = 20;

    /// <summary>Na zoveel verdachte metingen op rij komt er een melding, net als bij een site die mislukt.</summary>
    public const int ReportAfter = SavedSearch.MeldenNaMislukkingen;

    /// <summary>
    /// Meet één site, vergelijkt met haar vorige metingen en bewaart het resultaat. Geeft null
    /// terug wanneer er te weinig zoekertjes waren om iets te zeggen.
    ///
    /// <para>Een fout hier (een databank die bezet is) mag de zoekopdracht niet raken: de
    /// resultaten zijn er al, en dit is een extra.</para>
    /// </summary>
    /// <param name="untitled">Hoeveel kaarten wegvielen zonder titel; zie <see cref="FieldMeasurement.Untitled"/>.</param>
    public static FieldMeasurement? Record(HistoryStore history, SiteDefinition def,
                                           IReadOnlyCollection<Listing> listings, int untitled)
    {
        try
        {
            var measurement = Measure(def.Name, listings, untitled);
            if (measurement.Total(ListingField.Title) < MinCount) return null;

            var earlier = history.GetFieldMeasurements(def.Name);
            Judge(measurement, earlier, ExpectedFields(def));

            // Loopt de reeks waarover al een melding vertrok nog door, dan gaat dat merkje mee.
            // Zo verdwijnt het niet met de oude rij die opgeruimd wordt, en komt dezelfde melding
            // niet na twintig beurten opnieuw.
            measurement.Reported = measurement.Suspect.Count > 0 &&
                                   earlier.Count > 0 && earlier[0].Suspect.Count > 0 && earlier[0].Reported;

            history.AddFieldMeasurement(measurement, KeepMeasurements);

            Log.Write($"veldcontrole: {def.Name} {measurement.Count} zoekertjes - " +
                      string.Join(", ", Enum.GetValues<ListingField>().Select(f =>
                          $"{Label(f)} {measurement.With(f)}/{measurement.Total(f)}")) +
                      (measurement.Warning.Length > 0 ? $" - VERDACHT: {measurement.Warning}" : ""));

            return measurement;
        }
        catch (Exception ex)
        {
            Log.Write($"veldcontrole: {def.Name} kon niet gemeten worden - {ex.Message}");
            return null;
        }
    }

    /// <summary>Telt de velden. Een prijs telt enkel als er een bedrag uit gelezen is.</summary>
    internal static FieldMeasurement Measure(string site, IReadOnlyCollection<Listing> listings, int untitled) => new()
    {
        Site = site,
        MeasuredAt = DateTime.Now,
        Count = listings.Count,
        Untitled = untitled,

        // Niet op PriceLabel tellen: bij leboncoin stond daar "Catégorie : Ordinateurs.". Dat
        // vakje was dus wél gevuld, alleen niet met een prijs.
        Priced = listings.Count(l => l.Price is not null),
        WithPhoto = listings.Count(l => l.ImageUrls.Count > 0),
        WithLink = listings.Count(l => l.Url.Length > 0)
    };

    /// <summary>
    /// Welke velden deze site hoort te geven. Staat er in het sitebestand geen selector voor een
    /// foto, dan is "geen foto's" geen fout. Dat is meteen de uitweg voor een site die een veld
    /// echt niet meer toont: maak de selector leeg, en de waarschuwing stopt.
    ///
    /// De linkmotor heeft geen selector per veld; die leest ze altijd alle vier.
    /// </summary>
    internal static IReadOnlyList<ListingField> ExpectedFields(SiteDefinition def)
    {
        if (def.Engine == SiteEngine.LinkText) return Enum.GetValues<ListingField>();

        var fields = new List<ListingField> { ListingField.Title };
        if (!string.IsNullOrWhiteSpace(def.PriceSelector)) fields.Add(ListingField.Price);
        if (!string.IsNullOrWhiteSpace(def.ImageSelector)) fields.Add(ListingField.Photo);
        if (!string.IsNullOrWhiteSpace(def.UrlSelector)) fields.Add(ListingField.Link);
        return fields;
    }

    /// <summary>
    /// Vult <see cref="FieldMeasurement.Suspect"/> en <see cref="FieldMeasurement.Warning"/> in,
    /// door elk veld naast het normaal van die site te leggen.
    /// </summary>
    internal static void Judge(FieldMeasurement now, IReadOnlyList<FieldMeasurement> earlier,
                               IReadOnlyList<ListingField> expected)
    {
        var parts = new List<string>();

        foreach (var field in expected)
        {
            var total = now.Total(field);
            if (total < MinCount || now.Share(field) is not { } share) continue;

            var normal = Normal(earlier, field);

            var suspect = normal is { } n
                ? n - share >= (total >= LargeCount ? LargeDrop : SmallDrop)
                : share == 0 && total >= NeverSeenFrom;

            if (!suspect) continue;

            now.Suspect.Add(field);
            parts.Add($"{now.With(field)} van de {total} zoekertjes met {Label(field)}" +
                      (normal is { } was ? $" (normaal {was * 100:0}%)" : ""));
        }

        if (parts.Count > 0)
            now.Warning = $"{string.Join(", ", parts)}. De site is misschien veranderd; " +
                          "probeer ze in Sites beheren met Testen.";
    }

    /// <summary>
    /// Wat voor dit veld normaal is: de middelste van de vorige goede metingen. De middelste en
    /// niet het gemiddelde, zodat één rare beurt het normaal niet verschuift.
    ///
    /// <para>Twee soorten metingen tellen niet mee. Een verdachte, want anders wordt "stuk" na
    /// een paar beurten het nieuwe normaal. En eentje van 0%, want dat kan ook een site zijn die
    /// al stuk was toen we begonnen te meten.</para>
    /// </summary>
    internal static double? Normal(IReadOnlyList<FieldMeasurement> earlier, ListingField field)
    {
        var shares = earlier
            .Where(m => m.Total(field) >= MinCount && !m.Suspect.Contains(field))
            .Select(m => m.Share(field)!.Value)
            .Where(s => s > 0)
            .Order()
            .ToList();

        return shares.Count == 0 ? null : shares[shares.Count / 2];
    }

    /// <summary>
    /// Moet er nu een melding komen? Ja als de laatste twee metingen verdacht waren en er over
    /// deze reeks nog niets verstuurd is. Daarna blijft het stil tot de site weer goed is.
    /// </summary>
    /// <param name="measurements">De metingen van één site, de nieuwste eerst.</param>
    internal static bool ShouldReport(IReadOnlyList<FieldMeasurement> measurements)
    {
        var streak = measurements.TakeWhile(m => m.Suspect.Count > 0).ToList();
        return streak.Count >= ReportAfter && !streak.Any(m => m.Reported);
    }

    /// <summary>Wat er in de statusregel bij komt, met een spatie ervoor; leeg als er niets is.</summary>
    internal static string StatusLine(IReadOnlyCollection<string> sites) => sites.Count == 0
        ? ""
        : $" Bij {string.Join(" en ", sites)} ontbreken gegevens; zie het waarschuwingsteken op de tab.";

    private static string Label(ListingField field) => field switch
    {
        ListingField.Title => "titel",
        ListingField.Price => "prijs",
        ListingField.Photo => "foto",
        _ => "link"
    };
}
