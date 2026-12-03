using System.IO;
using System.Text.Json;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Zoekt zelf nieuwe selectors voor een site die blijft mislukken, en legt het resultaat als
/// voorstel klaar. Neemt nooit iets over.
///
/// <para><b>Het probleem.</b> Een site die haar opmaak wijzigt geeft geen fout maar een lege
/// lijst. <see cref="SavedSearch.VerdachtLeeg"/> ziet dat ("nul, terwijl het vorige keer 240
/// waren") en na twee beurten komt er een melding - maar daarna sta je er zelf voor: de
/// zoekpagina openen, in Chrome de nieuwe klassenaam opzoeken, het sitebestand aanpassen. Dat
/// is precies het werk dat <see cref="SiteAnalyzer"/> al kan.</para>
///
/// <para><b>Waarom het geen onderdeel van de planner zelf is.</b> Drie remmen, en elk ervan
/// lost iets anders op:</para>
/// <list type="bullet">
///   <item><see cref="AppSettings.RepairSites"/> staat standaard uit. Een analyse kost geld, en
///   dit gaat af terwijl er niemand kijkt.</item>
///   <item><see cref="HerstelNa"/>: pas na drie mislukte beurten op rij. Eén lege beurt kan een
///   controlepagina zijn, of een zoekterm die echt uitverkocht is.</item>
///   <item><see cref="WachttijdUren"/>: hoogstens één poging per site per dag. Zonder deze rem
///   zou een site die écht stuk is elk uur een analyse uitlokken.</item>
/// </list>
///
/// <para><b>En waarom het voorstelt in plaats van doet.</b> Een sitebestand overschrijven
/// verandert stil wat de app doet, en bij een slecht voorstel is het origineel weg. De
/// goedkeuring is hier de hele waarde: de app zegt wat ze vond, met het getal eronder, en jij
/// importeert het met <i>Sites importeren uit map</i> - dezelfde weg die er al was, zodat er
/// geen tweede manier bijkomt om een site binnen te krijgen.</para>
///
/// <para><b>Wat het bewijst.</b> Niet dat de AI iets goeds zei, maar dat haar voorstel op de
/// echte pagina echte zoekertjes oplevert: <see cref="SiteAnalyzer"/> voert elk voorstel uit met
/// dezelfde motor die later zoekt en telt na. Een voorstel dat nul geeft, wordt niet gemeld.</para>
/// </summary>
public static class SiteRepair
{
    /// <summary>
    /// Na zoveel mislukte beurten op rij mag er naar herstel gezocht worden. Eén hoger dan
    /// <see cref="SavedSearch.MeldenNaMislukkingen"/>, met opzet: je krijgt eerst de melding dat
    /// er iets stuk is, en pas daarna gaat de app zelf kijken. Zo komen de twee berichten niet
    /// in dezelfde minuut aan.
    /// </summary>
    public const int HerstelNa = 3;

    /// <summary>Hoogstens één poging per site per dag.</summary>
    public const int WachttijdUren = 24;

    /// <summary>
    /// Het woord waarmee er getest wordt als de zoekopdracht er zelf geen bruikbaar heeft. Een
    /// gewoon woord dat op elke tweedehandssite iets geeft; zie <c>docs/sites-toevoegen.md</c>.
    /// </summary>
    private const string Terugvalwoord = "cd";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>
    /// Kijkt na een beurt of er een site is die herstel verdient, en behandelt er hoogstens
    /// één. Eén per beurt en niet allemaal: twee analyses na elkaar kost een euro en duurt
    /// minuten, en de volgende beurt komt er toch weer een.
    /// </summary>
    /// <returns>De naam van de site waarvoor een voorstel klaarstaat, of null.</returns>
    public static async Task<string?> TickAsync(SavedSearch search, IReadOnlyList<SiteDefinition> sites,
                                                CancellationToken ct = default)
    {
        if (!AppSettings.Current.RepairSites) return null;
        if (AppSettings.ApiKeyInUse.Length == 0) return null;

        var kandidaat = Kandidaat(search, sites);
        if (kandidaat is null) return null;

        var (def, mislukkingen) = kandidaat.Value;

        if (!MagNuKijken(def.Name)) return null;

        // Vóór de poging wegschrijven, niet erna. Loopt de analyse vast of valt de app uit, dan
        // mag dezelfde site morgen opnieuw - maar niet over een halfuur.
        NoteerPoging(def.Name);

        Log.Write($"herstel: {def.Name} mislukte {mislukkingen} beurten op rij; de zoekpagina wordt " +
                  "opnieuw geanalyseerd");

        try
        {
            var woord = string.IsNullOrWhiteSpace(search.Query) ? Terugvalwoord : search.Query.Trim();

            var analyse = await new SiteAnalyzer().AnalyzeAsync(def.SearchUrlTemplate, woord,
                forceBridge: def.UseBridge, status: null, ct: ct);

            if (analyse.Check.Listings == 0)
            {
                // Dit is een uitkomst en geen mislukking: het zit dan niet in de selectors maar
                // in de pagina zelf - een controlepagina, een verlopen aanmelding, of de site
                // ligt eruit. Dat hoort de gebruiker niet als "goed nieuws" te krijgen.
                Log.Write($"herstel: {def.Name} - ook de nieuwe analyse gaf nul zoekertjes; " +
                          "geen voorstel. Vermoedelijk niet de selectors maar de pagina zelf.");
                return null;
            }

            var bestand = Bewaar(def, analyse.Definition);

            Log.Write($"herstel: {def.Name} - voorstel met {analyse.Check.Listings} zoekertjes " +
                      $"in {bestand}");

            await Notifier.NotifyRepairAsync(def.Name, analyse.Check.Listings, bestand);

            return def.Name;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Net als bij de veilingwaarschuwing en de prijswacht: dit is een extra. Het mag de
            // planner niet stilleggen.
            Log.Write($"herstel: {def.Name} mislukte - {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// De site die herstel verdient: genoeg mislukkingen op rij, en een zoek-URL om opnieuw te
    /// analyseren. De meest mislukte eerst.
    ///
    /// <para>Een site zonder <see cref="SiteDefinition.SearchUrlTemplate"/> valt af: zonder
    /// zoekpagina is er niets te analyseren. Dat geldt ook voor de linkmotor, die met een heel
    /// ander soort beschrijving werkt dan wat de analyse teruggeeft.</para>
    /// </summary>
    internal static (SiteDefinition Def, int Mislukkingen)? Kandidaat(SavedSearch search,
                                                                     IReadOnlyList<SiteDefinition> sites)
    {
        foreach (var paar in search.FailureStreaks.OrderByDescending(p => p.Value))
        {
            if (paar.Value < HerstelNa) break;

            var def = sites.FirstOrDefault(s =>
                string.Equals(s.Name, paar.Key, StringComparison.OrdinalIgnoreCase));

            if (def is null) continue;
            if (def.Engine != SiteEngine.Generic) continue;
            if (def.SearchUrlTemplate.Length == 0) continue;

            return (def, paar.Value);
        }

        return null;
    }

    // ---------- de wachttijd ----------

    /// <summary>Wanneer er per site laatst gekeken is. Eén klein bestand in de herstelmap.</summary>
    private static string PogingenBestand => Path.Combine(AppPaths.RepairFolder, "laatste-pogingen.json");

    private static Dictionary<string, DateTime> LeesPogingen()
    {
        try
        {
            if (!File.Exists(PogingenBestand)) return new(StringComparer.OrdinalIgnoreCase);

            return JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(PogingenBestand))
                   ?? new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            // Onleesbaar betekent hier "nog nooit gekeken", en dat is de veilige kant op: dan
            // mag er één poging gebeuren in plaats van nooit meer.
            Log.Write($"herstel: de pogingen zijn onleesbaar - {ex.Message}");
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Is de wachttijd voor deze site voorbij?</summary>
    private static bool MagNuKijken(string site)
    {
        if (!LeesPogingen().TryGetValue(site, out var laatst)) return true;

        return DateTime.Now - laatst >= TimeSpan.FromHours(WachttijdUren);
    }

    private static void NoteerPoging(string site)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.RepairFolder);

            var pogingen = LeesPogingen();
            pogingen[site] = DateTime.Now;

            File.WriteAllText(PogingenBestand, JsonSerializer.Serialize(pogingen, Options));
        }
        catch (Exception ex)
        {
            // Lukt dit niet, dan valt enkel de wachttijd weg. Dat mag de poging zelf niet
            // tegenhouden, maar het hoort wel in het logboek: zonder rem kost dit geld.
            Log.Write($"herstel: de poging voor {site} kon niet bewaard worden - {ex.Message}");
        }
    }

    // ---------- het voorstel ----------

    /// <summary>
    /// Schrijft het voorstel weg als een sitebestand dat de app kan importeren.
    ///
    /// <para><b>De identiteit blijft van het origineel.</b> <see cref="SiteDefinition.Id"/> en
    /// <see cref="SiteDefinition.Name"/> komen van de bestaande site en niet uit de analyse: bij
    /// het importeren moet dit de site vervángen en er geen tweede naast zetten. De analyse
    /// verzint een naam op basis van wat de pagina over zichzelf zegt, en dat is zelden
    /// letterlijk dezelfde.</para>
    ///
    /// <para>Wat eveneens van het origineel blijft: hoe de pagina binnenkomt. Dat is door de app
    /// vastgesteld en niet door de AI bedacht (zie <see cref="SiteAnalyzer"/>), maar de
    /// bestaande site heeft er maanden bewijs voor en een eenmalige analyse één meting.</para>
    /// </summary>
    /// <returns>Het volledige pad van het voorstel.</returns>
    private static string Bewaar(SiteDefinition origineel, SiteDefinition voorstel)
    {
        Directory.CreateDirectory(AppPaths.RepairFolder);

        voorstel.Id = origineel.Id;
        voorstel.Name = origineel.Name;
        voorstel.UseBridge = origineel.UseBridge;
        voorstel.NeedsBrowser = origineel.NeedsBrowser;

        var naam = string.Concat(origineel.Name.Select(c =>
            char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-'));

        var pad = Path.Combine(AppPaths.RepairFolder, $"{naam}.json");

        new SiteStore().Export(voorstel, pad);

        return pad;
    }
}
