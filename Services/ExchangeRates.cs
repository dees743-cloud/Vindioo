using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Xml.Linq;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Rekent prijzen van een site buiten de eurozone om naar euro
/// (<see cref="SiteDefinition.Currency"/>). Alles in Vindioo rekent in euro: de prijsfilter, de
/// prijsindicatie en de koopjes. Zonder dit stond een kaart van 900 zloty er als € 900.
///
/// <para>De koers komt van de Europese Centrale Bank: gratis, zonder sleutel, en één klein bestand
/// voor alle munten. Ze verandert één keer per werkdag, dus een halve dag bewaren volstaat. Lukt het
/// ophalen niet, dan geldt de laatst bewaarde koers. Is er nog nooit een geweest, dan mislukt de site met
/// een duidelijke zin: een verkeerd bedrag is erger dan geen.</para>
/// </summary>
public static class ExchangeRates
{
    private const string Url = "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml";

    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(12);

    /// <summary>Na een mislukte poging even niet opnieuw: anders wacht elk zoekwoord op dezelfde fout.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    /// <summary>Zoveel mag een omgerekende prijs schommelen voor hij als veranderd telt. Zie <see cref="Steady"/>.</summary>
    private const decimal Wobble = 0.03m;

    private sealed record Saved(DateTime FetchedAt, Dictionary<string, decimal> Rates);

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HttpClient Http = HttpFactory.MaakGewoneClient(TimeSpan.FromSeconds(10));
    private static volatile Saved? _saved;
    private static DateTime _lastTry;

    /// <summary>De controles mogen het net niet op: zij geven hier zelf een antwoord.</summary>
    internal static Func<Task<string>>? VoorControles;

    private static string FilePath => Path.Combine(AppPaths.Folder, "wisselkoersen.json");

    /// <summary>Staan de prijzen van deze site in een andere munt dan de euro?</summary>
    public static bool Applies(SiteDefinition site) => Code(site).Length > 0;

    private static string Code(SiteDefinition site)
    {
        var munt = (site.Currency ?? "").Trim().ToUpperInvariant();
        return munt == "EUR" ? "" : munt;
    }

    /// <summary>
    /// Zorgt dat de koers van deze site klaarstaat. Doet niets voor een site in euro. Aanroepen voor
    /// het lezen van de prijzen; het omrekenen zelf gaat dan zonder wachten.
    /// </summary>
    public static async Task EnsureAsync(SiteDefinition site, CancellationToken ct = default)
    {
        var munt = Code(site);
        if (munt.Length == 0) return;

        await Gate.WaitAsync(ct);
        try
        {
            _saved ??= Load();

            var nu = DateTime.UtcNow;
            if ((_saved is null || nu - _saved.FetchedAt > KeepFor) && nu - _lastTry > RetryAfter)
            {
                _lastTry = nu;
                try
                {
                    var xml = await (VoorControles?.Invoke() ?? Http.GetStringAsync(Url, ct));
                    _saved = new Saved(nu, Read(xml));
                    Save(_saved);
                    Log.Write($"wisselkoersen opgehaald bij de ECB ({_saved.Rates.Count} munten)");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    _lastTry = default;
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Write($"wisselkoersen ophalen mislukte - {ex.Message}" +
                              (_saved is { } oud ? $"; die van {oud.FetchedAt.ToLocalTime():d MMMM} blijven gelden" : ""));
                }
            }
        }
        finally
        {
            Gate.Release();
        }

        if (_saved is null)
            throw new InvalidOperationException(
                $"toont prijzen in {munt}, en de wisselkoers kon niet opgehaald worden. Probeer het straks opnieuw.");

        if (!_saved.Rates.ContainsKey(munt))
            throw new InvalidOperationException(
                $"toont prijzen in '{munt}', en die munt staat niet in de lijst van de Europese Centrale Bank.");
    }

    /// <summary>
    /// Een bedrag van deze site in euro. Vanaf € 10 zonder centen: die zouden een precisie tonen die
    /// een omgerekende prijs niet heeft. Null zolang er geen koers is.
    /// </summary>
    public static decimal? ToEuro(SiteDefinition site, decimal? amount)
    {
        var munt = Code(site);
        if (munt.Length == 0 || amount is null) return amount;
        if (_saved is null || !_saved.Rates.TryGetValue(munt, out var koers)) return null;

        var euro = amount.Value / koers;
        return Math.Round(euro, euro >= 10 ? 0 : 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>De filters voor de zoek-URL: jij vult euro in, de site verwacht haar eigen munt.</summary>
    public static SearchFilters? ForSite(SiteDefinition site, SearchFilters? filters)
    {
        var munt = Code(site);
        if (munt.Length == 0 || filters is null || (filters.PriceMin is null && filters.PriceMax is null)) return filters;
        if (_saved is null || !_saved.Rates.TryGetValue(munt, out var koers)) return filters;

        var uit = new SearchFilters
        {
            PriceMin = filters.PriceMin is { } min ? Math.Floor(min * koers) : null,
            PriceMax = filters.PriceMax is { } max ? Math.Ceiling(max * koers) : null,
            Postcode = filters.Postcode,
            RadiusKm = filters.RadiusKm
        };
        foreach (var (sleutel, waarde) in filters.Custom) uit.Custom[sleutel] = waarde;
        return uit;
    }

    /// <summary>
    /// De prijs van een favoriet, zonder het geschommel van de koers. De verkoper veranderde niets, maar
    /// 900 zloty is vandaag € 203 en morgen € 204: zonder dit kreeg je daar bericht van. Ligt de nieuwe
    /// prijs binnen 3% van een die we al kenden, dan blijft die staan.
    /// </summary>
    public static decimal? Steady(SiteDefinition site, decimal? now, params decimal?[] known)
    {
        if (!Applies(site) || now is null) return now;
        return known.FirstOrDefault(k => k is > 0 && Math.Abs(now.Value - k.Value) <= k.Value * Wobble) ?? now;
    }

    /// <summary>Leest het bestand van de ECB: hoeveel van elke munt er in één euro gaan.</summary>
    internal static Dictionary<string, decimal> Read(string xml)
    {
        var uit = XDocument.Parse(xml).Descendants()
            .Where(e => e.Attribute("currency") is not null && e.Attribute("rate") is not null)
            .Select(e => (Munt: e.Attribute("currency")!.Value,
                          Koers: decimal.TryParse(e.Attribute("rate")!.Value, NumberStyles.Number,
                                                  CultureInfo.InvariantCulture, out var k) ? k : 0))
            .Where(r => r.Koers > 0)
            .ToDictionary(r => r.Munt, r => r.Koers, StringComparer.OrdinalIgnoreCase);

        return uit.Count > 0 ? uit : throw new InvalidDataException("er staat geen enkele koers in het antwoord");
    }

    private static Saved? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var uit = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
            return uit?.Rates is { Count: > 0 } ? uit : null;
        }
        catch (Exception ex)
        {
            Log.Write($"wisselkoersen.json niet te lezen - {ex.Message}");
            return null;
        }
    }

    private static void Save(Saved saved)
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(saved));
        }
        catch (Exception ex)
        {
            Log.Write($"wisselkoersen.json niet te bewaren - {ex.Message}");
        }
    }

    /// <summary>Alles vergeten, ook het bestand. Enkel voor de controles.</summary>
    internal static void Reset(bool keepFile = false)
    {
        _saved = null;
        _lastTry = default;
        if (!keepFile && File.Exists(FilePath)) File.Delete(FilePath);
    }
}
