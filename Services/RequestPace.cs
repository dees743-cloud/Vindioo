using System.Collections.Concurrent;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Houdt een site met <see cref="SiteDefinition.PauseSeconds"/> op haar tempo: tussen twee verzoeken
/// zit minstens zoveel tijd, wie ze ook vraagt (een zoekopdracht, de jacht, een favoriet of de pagina
/// van een zoekertje). Voor elke andere site doet dit niets.
/// </summary>
public static class RequestPace
{
    // Per host het vroegste moment waarop er weer een verzoek mag vertrekken.
    private static readonly ConcurrentDictionary<string, DateTime> Next = new(StringComparer.OrdinalIgnoreCase);

    public static async Task WaitAsync(SiteDefinition site, string url, CancellationToken ct)
    {
        if (site.PauseSeconds <= 0) return;

        var pauze = TimeSpan.FromSeconds(Math.Min(site.PauseSeconds, 60));

        // Eerst een plaats in de rij nemen, dan pas wachten: zo komen ook twee verzoeken die tegelijk
        // vertrekken netjes na elkaar.
        var nu = DateTime.UtcNow;
        var volgende = Next.AddOrUpdate(new Uri(url).Host, _ => nu + pauze, (_, vrij) => (vrij > nu ? vrij : nu) + pauze);

        var wachten = volgende - pauze - nu;
        if (wachten > TimeSpan.Zero) await Task.Delay(wachten, ct);
    }
}
