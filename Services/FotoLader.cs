using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;

namespace Vindioo.Services;

/// <summary>
/// Haalt de foto's op voor de kaarten en het venster van een zoekertje, met dezelfde client -
/// en dus dezelfde kopregels - als de pagina's (<see cref="HttpFactory"/>).
///
/// <para><b>Waarom niet gewoon een adres aan WPF geven.</b> WPF haalt een foto dan zelf op, en
/// stuurt daarbij geen <c>Accept-Encoding</c> mee. De beeldserver van AlleVeilingen geeft een
/// deel van zijn foto's enkel wanneer daar <c>br</c> in staat, zoals elke browser doet; anders
/// antwoordt hij met 404. Gemeten op 5 december 2026, de eerste 30 foto's bij "laagste prijs":
/// 3 kwamen binnen zonder <c>br</c>, 10 met. Ook de kavelfoto die "Planten, hagen &amp; bomen"
/// moest vervangen, gaf in WPF 404 en met deze client 200. Vindioo toonde dus minder foto's dan
/// de site zelf.</para>
///
/// <para><b>Wat er onthouden wordt.</b> De bytes per adres (een miniatuur is 5 tot 20 kB), niet
/// de uitgepakte foto: die is al gauw een halve megabyte, en het raster bouwt enkel wat in beeld
/// staat. Ook "geen foto" wordt onthouden, zodat heen en weer bladeren niet telkens opnieuw
/// vraagt; een verbindingsfout niet, want die kan de volgende keer wel lukken.</para>
/// </summary>
public static class FotoLader
{
    private static readonly HttpClient Http = HttpFactory.MaakClient(TimeSpan.FromSeconds(15));

    /// <summary>Acht tegelijk: genoeg voor een scherm vol kaarten, zonder een site te bestoken.</summary>
    private static readonly SemaphoreSlim Poort = new(8);

    private static readonly ConcurrentDictionary<string, Task<byte[]?>> Onthouden = new();

    /// <summary>Daarboven begint het geheugen opnieuw: zo'n 3000 miniaturen is hoogstens 60 MB.</summary>
    private const int Maximum = 3000;

    /// <summary>
    /// De foto op dit adres, verkleind tot <paramref name="breedte"/> beeldpunten breed (0: zoals
    /// hij is). Null als er geen foto is: geen webadres, een adres op je eigen netwerk, een
    /// foutcode van de server, of iets wat geen foto is.
    /// </summary>
    public static async Task<BitmapSource?> LaadAsync(string url, int breedte = 0, CancellationToken ct = default)
    {
        if (!MagOphalen(url)) return null;

        if (Onthouden.Count > Maximum) Onthouden.Clear();

        // Gedeeld tussen wie dezelfde foto vraagt; daarom zonder het token van één kaart.
        var bytes = await Onthouden.GetOrAdd(url, HaalAsync);
        if (bytes is null || ct.IsCancellationRequested) return null;

        return await PakAsync(bytes, breedte, ct);
    }

    /// <summary>
    /// Uitpakken op een andere draad. Is de kaart intussen aan een ander zoekertje bezig, dan null.
    ///
    /// <para>Het token gaat bewust <b>niet</b> naar Task.Run: wordt er geannuleerd terwijl het werk
    /// nog in de wachtrij staat, dan gooit die een TaskCanceledException, en die kwam als "Er ging
    /// iets mis in Vindioo" op het scherm (28 december 2026: 66 keer in één minuut).</para>
    /// </summary>
    internal static Task<BitmapSource?> PakAsync(byte[] bytes, int breedte, CancellationToken ct) =>
        Task.Run(() => ct.IsCancellationRequested ? null : Pak(bytes, breedte));

    /// <summary>De foto zoals hij van de site komt, niet onthouden. Null als het niet lukt.</summary>
    public static Task<byte[]?> BytesAsync(string url) => MagOphalen(url) ? HaalAsync(url) : Task.FromResult<byte[]?>(null);

    /// <summary>
    /// Enkel http(s), en niet op je eigen netwerk. Een foto mag op elke CDN staan, maar een
    /// "foto" op 10.0.0.5 is een verzoek aan iets bij jou thuis - het adres komt uit een pagina
    /// of een gedeeld sitebestand. Dezelfde regel als bij de AI-controle.
    /// </summary>
    private static bool MagOphalen(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
        !SiteUrlCheck.IsPriveAdres(uri.Host);

    private static async Task<byte[]?> HaalAsync(string url)
    {
        await Poort.WaitAsync();
        try
        {
            using var antwoord = await Http.GetAsync(url);

            // Een foutcode is een antwoord: onthouden, niet opnieuw vragen.
            if (!antwoord.IsSuccessStatusCode) return null;

            return await antwoord.Content.ReadAsByteArrayAsync();
        }
        catch (Exception)
        {
            // Geen verbinding of te traag: niet onthouden, de volgende keer opnieuw proberen.
            _ = Task.Run(() => Onthouden.TryRemove(url, out _));
            return null;
        }
        finally
        {
            Poort.Release();
        }
    }

    /// <summary>
    /// Uitpakken, verkleind, en bevroren zodat de schermdraad hem mag tonen. Iets wat geen foto
    /// is (een HTML-foutpagina met code 200) geeft null.
    /// </summary>
    internal static BitmapSource? Pak(byte[] bytes, int breedte)
    {
        try
        {
            // Enkel verkleinen, nooit vergroten: een miniatuur van 200 breed op 480 uitpakken
            // kost vier keer het geheugen en wordt er niet scherper van. De kop lezen volstaat.
            int echteBreedte;
            using (var kop = new MemoryStream(bytes))
                echteBreedte = BitmapFrame.Create(kop, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;

            var beeld = new BitmapImage();
            beeld.BeginInit();
            beeld.CacheOption = BitmapCacheOption.OnLoad;

            // Zonder het ingebouwde kleurprofiel. WPF leest dat via een verzoek dat op een tweede draad
            // uit dezelfde voorraad wacht: bij veel foto's tegelijk wachten ze allemaal op elkaar, en
            // blijven alle kaarten leeg (28 december 2026). De prijs: een foto met een breder kleurbereik
            // dan sRGB, zoals van een iPhone, kan iets valer ogen.
            beeld.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            beeld.StreamSource = new MemoryStream(bytes);
            if (breedte > 0 && echteBreedte > breedte) beeld.DecodePixelWidth = breedte;
            beeld.EndInit();
            beeld.Freeze();
            return beeld;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
