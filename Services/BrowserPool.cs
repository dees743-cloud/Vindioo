namespace Vindioo.Services;

/// <summary>
/// Eén Chrome voor een hele zoekopdracht in plaats van een per site.
///
/// Waarom: het starten van Chrome kost ruim een seconde, en met eBay, Facebook en
/// AlleVeilingen aangevinkt betaalde de app dat drie keer. Ze kunnen die browser
/// gerust delen — ze gaan toch na elkaar, want twee Playwright-sessies op hetzelfde
/// profiel botsen.
///
/// Waarom niet gewoon één browser die blijft staan: dan houdt een app die in het
/// systeemvak op zijn volgende beurt wacht, uren een Chrome open voor niets. Vandaar
/// een telling: wie hem nodig heeft neemt een <see cref="Lease"/>, en zodra de
/// laatste die teruggeeft gaat de browser dicht.
/// </summary>
public static class BrowserPool
{
    private static readonly object Slot = new();

    private static BrowserFetcher? _fetcher;
    private static int _leases;

    /// <summary>De Chrome die nu aan het afsluiten is, of een taak die al klaar is.</summary>
    internal static Task Closing { get; set; } = Task.CompletedTask;   // instelbaar voor de controles

    /// <summary>
    /// Meldt dat er een zoekopdracht loopt die de browser mag gebruiken. Geef het
    /// resultaat vrij (met <c>using</c>) zodra die zoekopdracht klaar is.
    /// </summary>
    public static IDisposable Lease()
    {
        lock (Slot) _leases++;
        return new Uitleen();
    }

    /// <summary>
    /// De gedeelde browser. Sluit hem NIET zelf af; dat gebeurt wanneer de laatste
    /// lener klaar is.
    /// </summary>
    public static BrowserFetcher Get()
    {
        lock (Slot) return _fetcher ??= new BrowserFetcher();
    }

    /// <summary>
    /// Wacht tot de vorige gedeelde Chrome dicht is, hoogstens <paramref name="max"/>.
    ///
    /// Afsluiten gebeurt op de achtergrond. Begon de planner meteen aan de volgende zoekopdracht,
    /// dan hield die Chrome de profielmap nog vast en mislukten Facebook, Gamemania en
    /// Kringwinkel met "Chrome staat al open met dit profiel". Zo stond het op 26 december 2026
    /// twee keer in het logboek, telkens binnen 50 ms na het einde van de vorige beurt.
    /// </summary>
    internal static async Task WaitForCloseAsync(TimeSpan max)
    {
        Task closing;
        lock (Slot) closing = Closing;

        if (closing.IsCompleted) return;

        // Duurt het langer, dan gaat de aanroeper verder en krijgt hij de gewone melding dat
        // het profiel bezet is.
        await Task.WhenAny(closing, Task.Delay(max));
    }

    private sealed class Uitleen : IDisposable
    {
        private bool _klaar;

        public void Dispose()
        {
            if (_klaar) return;
            _klaar = true;

            lock (Slot)
            {
                if (--_leases > 0) return;

                if (_fetcher is not { } sluiten) return;
                _fetcher = null;

                // Afsluiten mag op zijn gemak: deze zoekopdracht is klaar. Wie daarna een
                // nieuwe Chrome start, wacht hierop (WaitForCloseAsync). Binnen het slot
                // toegekend, zodat er geen moment is waarop de volgende dit niet ziet.
                var vorige = Closing;
                Closing = Task.Run(async () =>
                {
                    await vorige;
                    await SluitAsync(sluiten);
                });
            }
        }

        /// <summary>Een fout bij het afsluiten hoort de app niet te laten vallen.</summary>
        private static async Task SluitAsync(BrowserFetcher fetcher)
        {
            try
            {
                await fetcher.DisposeAsync();
            }
            catch (Exception ex)
            {
                Log.Write($"browser: afsluiten mislukt - {ex.Message}");
            }
        }
    }
}
