using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Vindioo.Services;

/// <summary>
/// Haalt pagina's op met een echte Chrome die een eigen profielmap gebruikt.
/// Daardoor blijven cookies en logins bewaard tussen sessies, net als in
/// je gewone browser. Dat maakt de app herkenbaar als terugkerende bezoeker
/// in plaats van als vreemde robot.
/// </summary>
public class BrowserFetcher : IAsyncDisposable
{
    /// <summary>Map met het browserprofiel van de app, los van je eigen Chrome.</summary>
    public static string ProfilePath => AppPaths.BrowserProfile;

    private IPlaywright? _playwright;
    private IBrowserContext? _context;

    /// <summary>Zichtbaar draaien. Aan voor aanmelden, uit voor gewoon zoeken.</summary>
    public bool Visible { get; set; }

    /// <param name="waitSelector">
    /// Waar we op wachten: de selector van een zoekertje. Staat die op de pagina,
    /// dan is er niets meer af te wachten en kunnen we meteen uitlezen.
    /// </param>
    /// <param name="vervolgpagina">
    /// Pagina 2 of verder. Die heeft pagina 1 al achter zich, dus de selector werkt;
    /// staat er na drie seconden nog niets, dan is de pagina leeg en wachten we niet
    /// verder. Vroeger wachtte zo'n lege pagina acht seconden plus nog vier aan pauzes.
    /// </param>
    /// <param name="scrollTot">
    /// Voor een site zonder pagina's, die bijlaadt terwijl je naar beneden scrolt (Facebook):
    /// blijf scrollen tot er zoveel zoekertjes staan, of tot er niets meer bijkomt. 0 is één
    /// keer scrollen, zoals bij elke andere site. Zie <see cref="ScrolTotAsync"/>.
    /// </param>
    public async Task<string> GetHtmlAsync(string url, string? waitSelector = null,
                                           CancellationToken ct = default, bool vervolgpagina = false,
                                           int scrollTot = 0)
    {
        // Waar de seconden blijven. Een browserbron is met afstand de traagste weg,
        // en zonder deze tussenstanden is niet te zien of dat aan het starten van
        // Chrome ligt, aan de pagina, of aan ons eigen wachten.
        var klok = System.Diagnostics.Stopwatch.StartNew();
        var stap = new System.Text.StringBuilder();

        void Meet(string wat)
        {
            stap.Append($" {wat} {klok.ElapsedMilliseconds}ms");
            klok.Restart();
        }

        // Nooit eindeloos wachten op een profiel dat nog vastzit.
        var context = await GetContextAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
        Meet("chrome");

        var page = await context.NewPageAsync();
        Meet("tabblad");

        try
        {
            // De token gaat mee met WaitAsync: Playwright kent zelf geen CancellationToken,
            // dus zonder dit zat de stopknop tot 45 seconden te wachten op een trage pagina en
            // leek de app te hangen. Het tabblad gaat hoe dan ook dicht - zie de finally.
            await page.GotoAsync(url, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 45000
            }).WaitAsync(ct);
            Meet("laden");

            // Wachten tot het EERSTE zoekertje er staat, niet tot het netwerk stil
            // valt. Dat laatste kostte op eBay elke keer de volle acht seconden: met
            // advertenties en trackers wordt het daar nooit stil, dus liep die wachttijd
            // altijd in zijn limiet — 8 van de 12 seconden per pagina, voor niets. De
            // brug leerde diezelfde les al met het load-event.
            //
            // Zodra het zoekertje er staat is de pagina bruikbaar; komt het er niet,
            // dan vallen we terug op een korte adempauze in plaats van een lange.
            var gevonden = false;

            if (!string.IsNullOrWhiteSpace(waitSelector))
            {
                try
                {
                    await page.WaitForSelectorAsync(waitSelector,
                        new PageWaitForSelectorOptions { Timeout = vervolgpagina ? 3000 : 8000 })
                        .WaitAsync(ct);
                    gevonden = true;
                }
                catch (TimeoutException)
                {
                    // Geen zoekertjes te zien: misschien geen resultaten, misschien
                    // een blokkade. Hoe dan ook geen reden om langer te wachten.
                }
            }

            // Een lege vervolgpagina is gewoon het einde van de resultaten; daar valt
            // niets meer af te wachten. Enkel bij de eerste pagina nog even kijken of
            // het netwerk stil valt, want daar kan het ook een trage site zijn.
            if (!gevonden && !vervolgpagina)
            {
                try
                {
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle,
                        new PageWaitForLoadStateOptions { Timeout = 2500 }).WaitAsync(ct);
                }
                catch (TimeoutException)
                {
                    // Achtergrondverkeer dat blijft doorlopen: niet erg.
                }
            }

            Meet(gevonden ? "zoekertjes" : "netwerkstil");

            await TryDismissCookieBannerAsync(page);
            Meet("cookies");

            // Even scrollen: veel sites laden resultaten pas bij het naar beneden gaan.
            // Stonden de zoekertjes er al, dan wachten we tot er geen meer bijkomen in
            // plaats van een vaste halve seconde (die kostte gemeten 526 ms per pagina,
            // ook bij sites waar niets bijkwam). Een lege vervolgpagina slaat dit over.
            //
            // Hoeveel het scrollen er telde en na hoeveel rondes, of -1 wanneer er niet
            // gescrold is. Het komt hieronder in het logboek, samen met een tweede telling.
            var geteld = -1;
            var rondesGeteld = 0;

            if (gevonden && scrollTot > 0)
            {
                (geteld, rondesGeteld) = await ScrolTotAsync(page, waitSelector!, scrollTot, ct);
            }
            else if (gevonden)
            {
                await page.Mouse.WheelAsync(0, 2000);
                await WachtTotStabielAsync(page, waitSelector!);
            }
            else if (!vervolgpagina)
            {
                await page.Mouse.WheelAsync(0, 2000);
                await page.WaitForTimeoutAsync(1500);
            }
            Meet("scrollen");

            // Nog eens tellen, vlak voor we de pagina ophalen. Bij Facebook telde het scrollen
            // op 23 september 2026 102 zoekertjes en hield de motor er maar 78 over, en daags
            // erna 102 en 101 (zie de linkmotor). Zonder deze tweede telling is niet te zeggen
            // waar die kaarten bleven: uit de pagina verdwenen omdat de site opruimt wat je
            // voorbij gescrold bent, of pas bij het uitlezen. Daalt dit getal, dan is het het
            // eerste; blijft het gelijk terwijl de motor er minder overhoudt, het tweede.
            //
            // Enkel bij een site die scrolt, want daar speelt het: een telling kost een
            // heen-en-weer naar de browser, en de andere sites hebben er niets aan. Allebei
            // de getallen staan in dezelfde zin, zodat ze niet los van elkaar te lezen zijn.
            if (geteld >= 0)
            {
                var bijHetOphalen = await page.Locator(waitSelector!).CountAsync();
                stap.Append($" ({geteld} zoekertjes na {rondesGeteld} keer scrollen, " +
                            $"{bijHetOphalen} bij het ophalen)");
            }

            var html = await page.ContentAsync();
            Meet("uitlezen");

            Log.Write($"browser:{stap}");
            return html;
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>
    /// Scrolt telkens tot het laatste zoekertje en wacht tot er nieuwe bijkomen, tot er
    /// <paramref name="doel"/> staan. Voor Facebook: dat heeft geen pagina's, maar laadt
    /// bij terwijl je naar beneden gaat. Met één keer scrollen bleven er 25 over.
    ///
    /// Drie dingen die daarbij horen:
    /// - **Het laatste zoekertje in beeld brengen**, en niet het muiswiel draaien. Het wiel
    ///   werkt op wat er onder de muis staat, en een pagina als Facebook heeft meer dan één
    ///   deel dat schuift. Het laatste zoekertje zit altijd in het deel met de resultaten.
    /// - **Stoppen zodra een ronde niets bracht.** Dan heeft Facebook niets meer binnen je
    ///   regio en straal, of weigert het verder te laden; blijven proberen kost enkel tijd.
    /// - **Hoogstens <see cref="MaxScrollRondes"/> rondes**, ook als er telkens een paar
    ///   bijkomen. Dit gebeurt met je eigen, aangemelde account, en eindeloos scrollen is
    ///   precies wat Facebook als een robot ziet.
    /// </summary>
    private static async Task<(int Aantal, int Rondes)> ScrolTotAsync(IPage page, string selector, int doel,
                                                                     CancellationToken ct)
    {
        var zoekertjes = page.Locator(selector);
        var aantal = await zoekertjes.CountAsync();
        var rondes = 0;

        while (aantal < doel && rondes < MaxScrollRondes && !ct.IsCancellationRequested)
        {
            rondes++;

            try
            {
                await zoekertjes.Last.ScrollIntoViewIfNeededAsync(new LocatorScrollIntoViewIfNeededOptions { Timeout = 3000 });
            }
            catch (Exception)
            {
                break;   // pagina weg of het zoekertje niet meer te vinden: uitlezen wat er is
            }

            var nieuw = await WachtOpMeerAsync(page, selector, aantal);
            if (nieuw <= aantal) break;   // niets bijgekomen: dit is alles

            aantal = nieuw;
        }

        return (aantal, rondes);
    }

    /// <summary>
    /// Zoveel keer scrollen, hoogstens. Facebook laadt zo'n 20 à 25 zoekertjes per keer, dus
    /// 300 zoekertjes vragen er een twaalftal; dit laat marge voor rondes die er minder brengen.
    /// </summary>
    private const int MaxScrollRondes = 20;

    /// <summary>
    /// Wacht na het scrollen tot er zoekertjes bijkomen en daarna niets meer (twee keer
    /// hetzelfde aantal, om de 150 ms). Komt er binnen 3 seconden niets bij, dan geeft het
    /// het oude aantal terug: dan is er niets meer te laden.
    /// </summary>
    private static async Task<int> WachtOpMeerAsync(IPage page, string selector, int vorige)
    {
        var tot = DateTime.Now.AddMilliseconds(3000);
        var laatste = vorige;
        var gelijk = 0;

        while (DateTime.Now < tot)
        {
            await page.WaitForTimeoutAsync(150);

            int aantal;
            try { aantal = await page.Locator(selector).CountAsync(); }
            catch { return laatste; }

            if (aantal > vorige && aantal == laatste)
            {
                if (++gelijk >= 2) return aantal;   // er kwam iets bij, en nu staat het stil
            }
            else
            {
                gelijk = 0;
                laatste = aantal;
            }
        }

        return laatste;
    }

    /// <summary>
    /// Wacht tot er na het scrollen geen zoekertjes meer bijkomen: telt elke 100 ms
    /// en stopt zodra het aantal twee keer gelijk bleef, met anderhalve seconde als
    /// maximum. Een site die alles meteen in de HTML zet, is zo na 200 ms klaar; een
    /// site die bijlaadt (Facebook) krijgt de tijd die ze nodig heeft.
    /// </summary>
    private static async Task WachtTotStabielAsync(IPage page, string selector)
    {
        var tot = DateTime.Now.AddMilliseconds(1500);
        var vorige = -1;
        var gelijk = 0;

        while (DateTime.Now < tot)
        {
            await page.WaitForTimeoutAsync(100);

            int aantal;
            try
            {
                aantal = await page.Locator(selector).CountAsync();
            }
            catch
            {
                return;   // onbruikbare selector of pagina weg: niet blijven proberen
            }

            if (aantal == vorige)
            {
                if (++gelijk >= 2) return;
            }
            else
            {
                gelijk = 0;
                vorige = aantal;
            }
        }
    }

    /// <summary>
    /// Haalt een JSON-API op VANUIT de pagina van die site, met eigen kopregels.
    ///
    /// Waarom niet gewoon met HttpClient: Discogs zit achter Cloudflare, en die
    /// kijkt naar de vingerafdruk van de TLS-handdruk. Python komt erdoor, .NET
    /// niet - elk verzoek van de app kreeg "Just a moment..." terug, ongeacht welke
    /// kopregels we meestuurden. Waarom dan niet gewoon naar die URL navigeren: de
    /// API weigert elk verzoek zonder de kopregel `x-apollo-operation-name`, en die
    /// kan je bij een gewone navigatie niet meegeven.
    ///
    /// Vandaar deze omweg: de API gewoon als pagina openen in Chromium, maar met
    /// een route die de kopregels aan het verzoek toevoegt. Dan legt de browser de
    /// verbinding (Cloudflare is tevreden) en gaat de kopregel toch mee.
    /// </summary>
    public async Task<string> GetJsonAsync(string url, IDictionary<string, string>? headers,
                                           CancellationToken ct = default)
    {
        // De token gaat mee, net als in GetHtmlAsync hierboven. Zonder dit deed de stopknop
        // hier niets: gemeten op 18 oktober 2026 tegen een proefserver die dertig seconden
        // zweeg, met een token die na 3 s afbrak - het antwoord kwam na 32,2 s, en al die tijd
        // leek de app te hangen. Playwright kent zelf geen CancellationToken.
        var context = await GetContextAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
        var page = await context.NewPageAsync();

        try
        {
            // De kopregels bij het verzoek zetten in plaats van bij ons: zo blijft
            // het Chromium zelf die de verbinding legt, en dat is precies wat nodig
            // is. Een fetch vanuit de pagina werkt niet - die kreeg de wachtpagina
            // van Cloudflare terug.
            if (headers is { Count: > 0 })
            {
                await page.RouteAsync("**/*", async route =>
                {
                    var kop = new Dictionary<string, string>(route.Request.Headers);
                    foreach (var (naam, waarde) in headers) kop[naam] = waarde;

                    await route.ContinueAsync(new RouteContinueOptions { Headers = kop });
                });
            }

            var antwoord = await page.GotoAsync(url, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 45000
            }).WaitAsync(ct);

            // De ruwe body, niet de HTML eromheen: een browser toont JSON in een
            // <pre>, en die opmaak willen we hier juist niet.
            return antwoord is null ? "" : await antwoord.TextAsync();
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    /// <summary>
    /// Opent de browser zichtbaar op een adres en wacht tot jij het venster sluit.
    /// Gebruik dit om je één keer aan te melden bij een site.
    /// </summary>
    public async Task OpenForLoginAsync(string url, CancellationToken ct = default)
    {
        Visible = true;
        var context = await GetContextAsync();
        var page = await context.NewPageAsync();

        await page.GotoAsync(url, new PageGotoOptions { Timeout = 45000 });

        // Wachten tot de gebruiker klaar is en het venster sluit.
        var closed = new TaskCompletionSource();
        page.Close += (_, _) => closed.TrySetResult();
        await closed.Task;
    }

    /// <summary>
    /// Klikt de cookiemelding weg, want die ligt over de resultaten heen.
    ///
    /// Eerst wordt geprobeerd te WEIGEREN en pas daarna te aanvaarden. Dat is de
    /// beleefde volgorde — we zoeken hier alleen maar zoekertjes op — en veel sites
    /// zetten die knop er tegenwoordig gewoon bij. Waar hij ontbreekt moet er toch
    /// iets aangeklikt worden, anders blijft de melding over de pagina liggen.
    ///
    /// Beide reeksen gaan als één zoekopdracht naar de pagina in plaats van als
    /// zes losse: elke losse vraag is een heen-en-weer met de browser, en dat liep
    /// op tot drieënhalve seconde per pagina.
    /// </summary>
    private static async Task TryDismissCookieBannerAsync(IPage page)
    {
        const string weigeren = "^(Alles weigeren|Weigeren|Alleen noodzakelijke|Alleen essenti.le|"
                              + "Doorgaan zonder te accepteren|Tout refuser|Continuer sans accepter|"
                              + "Reject all|Only essential|Necessary only)$";

        const string aanvaarden = "^(Alles accepteren|Accepteren|Akkoord|Tout accepter|Accept all|OK)$";

        foreach (var patroon in new[] { weigeren, aanvaarden })
        {
            try
            {
                var knop = page.GetByRole(AriaRole.Button,
                    new PageGetByRoleOptions { NameRegex = new Regex(patroon, RegexOptions.IgnoreCase) });

                if (await knop.CountAsync() == 0) continue;

                await knop.First.ClickAsync(new LocatorClickOptions { Timeout = 1500 });
                await page.WaitForTimeoutAsync(400);
                return;
            }
            catch
            {
                // Geen banner, of hij laat zich niet aanklikken: doorgaan.
            }
        }
    }

    /// <summary>
    /// Eén tegelijk mag Chrome starten. De browser wordt gedeeld (<see cref="BrowserPool"/>),
    /// en sinds het detailvenster kan er een tweede aanroeper zijn terwijl er gezocht wordt.
    /// Zonder dit slot starten die er allebei een op dezelfde profielmap, en dat gaat mis:
    /// een profiel kan maar door één Chrome tegelijk geopend worden.
    ///
    /// Het slot staat enkel rond het *starten*. Tabbladen in een draaiende context mogen
    /// gerust naast elkaar.
    /// </summary>
    /// <remarks>
    /// <b>Statisch</b>, en dat is de hele zaak: er zijn aanroepers die hun eigen
    /// <c>BrowserFetcher</c> maken in plaats van die van <see cref="BrowserPool"/> te lenen -
    /// de aanmeldknop heeft een zichtbaar venster nodig en kan de gedeelde niet gebruiken. Met
    /// een veld per instantie beschermde dit slot enkel tegen zichzelf, en konden er alsnog
    /// twee Chrome's tegelijk op dezelfde profielmap starten. Gevonden in een codeanalyse van
    /// 30 september 2026.
    /// </remarks>
    private static readonly SemaphoreSlim StartSlot = new(1, 1);

    /// <summary>
    /// De profielmappen waar op dit ogenblik een Chrome van ons op draait.
    ///
    /// Het slot hierboven serialiseert alleen het <i>starten</i>; het belet niet dat er een
    /// tweede Chrome op dezelfde map komt zodra de eerste draait. En dat kan niet: een profiel
    /// hoort bij één Chrome. Gemeten op 18 oktober 2026 met twee fetchers op één profielmap:
    /// de tweede kreeg na 0,5 s een <c>TargetClosedException</c> met "Target page, context or
    /// browser has been closed" en een half scherm browserlogboek erachter - en net die tekst
    /// kwam in het venster terecht, want de aanmeldknoppen tonen <c>ex.Message</c>.
    ///
    /// Het gebeurt echt: de aanmeldknop in Sites beheren en in Site toevoegen maakt een eigen
    /// <c>BrowserFetcher</c> (hij heeft een zichtbaar venster nodig en kan de gedeelde van
    /// <see cref="BrowserPool"/> niet gebruiken), dus meld je je aan terwijl er gezocht wordt,
    /// dan botsen ze.
    /// </summary>
    private static readonly HashSet<string> ProfielenInGebruik = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// De zin die de gebruiker leest wanneer het profiel al bezet is. Hij noemt allebei de
    /// kanten, want het botst in allebei de richtingen: een aanmeldvenster dat tijdens een
    /// zoekopdracht opengaat, en een geplande beurt die begint terwijl jij aan het aanmelden
    /// bent. "Er loopt een zoekopdracht" zou in dat tweede geval gewoon niet kloppen.
    /// </summary>
    internal const string ProfielBezet =
        "Chrome staat al open met dit profiel: door een zoekopdracht die loopt, of door een " +
        "aanmeldvenster dat nog openstaat. Sluit dat venster of wacht tot de zoekopdracht " +
        "klaar is, en probeer opnieuw.";

    /// <summary>
    /// Neemt de profielmap, of geeft false als een andere fetcher ze al heeft. Apart, zodat de
    /// controles de regel kunnen nameten zonder een Chrome te starten.
    /// </summary>
    internal static bool NeemProfiel(string profiel)
    {
        lock (ProfielenInGebruik) return ProfielenInGebruik.Add(profiel);
    }

    internal static void GeefProfielTerug(string profiel)
    {
        lock (ProfielenInGebruik) ProfielenInGebruik.Remove(profiel);
    }

    /// <summary>Heeft dít exemplaar de profielmap genomen? Bepaalt wie ze teruggeeft.</summary>
    private bool _heeftProfiel;

    private async Task<IBrowserContext> GetContextAsync()
    {
        if (_context is not null) return _context;

        await StartSlot.WaitAsync();

        try
        {
            if (_context is not null) return _context;

            // Is de Chrome van de vorige zoekopdracht nog aan het afsluiten, dan daarop wachten.
            await BrowserPool.WaitForCloseAsync(TimeSpan.FromSeconds(15));

            if (!NeemProfiel(ProfilePath)) throw new InvalidOperationException(ProfielBezet);

            _heeftProfiel = true;

            try
            {
                return _context = await StartContextAsync();
            }
            catch
            {
                // Niet gelukt: de map hoort weer vrij te komen, anders blijft ze bezet tot de
                // app afsluit en is de aanmeldknop voorgoed stuk.
                _heeftProfiel = false;
                GeefProfielTerug(ProfilePath);
                throw;
            }
        }
        finally
        {
            StartSlot.Release();
        }
    }

    private async Task<IBrowserContext> StartContextAsync()
    {
        Directory.CreateDirectory(ProfilePath);
        _playwright = await Playwright.CreateAsync();

        // Mislukt het starten hieronder - meestal een profiel dat nog vastzit - dan bleef het
        // node-proces van Playwright draaien, en de volgende poging maakte er weer een. Na een
        // paar keer heb je zo een handvol zwevende processen.
        try
        {
            // LaunchPersistentContext gebruikt een echte profielmap op schijf,
            // waardoor cookies en logins bewaard blijven.
            SluitAchtergeblevenChrome();

            return await _playwright.Chromium.LaunchPersistentContextAsync(ProfilePath,
            new BrowserTypeLaunchPersistentContextOptions
            {
                Headless = !Visible,
                Channel = "chrome",   // de echte Chrome, niet de kale Chromium
                ViewportSize = new ViewportSize { Width = 1920, Height = 1080 },
                Locale = "nl-BE",
                TimezoneId = "Europe/Brussels",
                Args = new[] { "--disable-blink-features=AutomationControlled" }
            });
        }
        catch
        {
            _playwright.Dispose();
            _playwright = null;
            throw;
        }
    }

    /// <summary>
    /// Een vorige sessie van Vindioo kan een Chrome hebben laten staan die het profiel
    /// vasthoudt - bijvoorbeeld wanneer de app in Visual Studio gestopt werd terwijl ze
    /// aan het zoeken was. Die moet eerst dicht, anders raakt de nieuwe Chrome niet aan het
    /// profiel.
    ///
    /// Enkel díe, en daarvoor gelden twee voorwaarden: de opdrachtregel noemt ONZE
    /// profielmap, en het proces is ouder dan deze Vindioo. Tot september 2026 ging elk
    /// Chrome-proces zonder venster dicht dat jonger was dan een minuut. Dat trof de gewone
    /// Chrome van de gebruiker: een tabblad dat net openging, en de extensie van de brug
    /// wanneer Vindioo Chrome daarvoor net zelf gestart had - sinds de rijstroken gebeurt
    /// dat tegelijk. Een achtergebleven Chrome was bovendien zelden jonger dan een minuut.
    /// </summary>
    private static void SluitAchtergeblevenChrome()
    {
        var onzeStart = System.Diagnostics.Process.GetCurrentProcess().StartTime;

        foreach (var process in System.Diagnostics.Process.GetProcessesByName("chrome"))
        {
            using (process)
            {
                try
                {
                    // Gestart na deze Vindioo: van de gebruiker, of van onszelf. Dan de
                    // opdrachtregel niet eens lezen.
                    if (process.StartTime >= onzeStart) continue;

                    if (!IsAchtergebleven(process.StartTime, LeesOpdrachtregel(process.Id), onzeStart, ProfilePath))
                        continue;

                    Log.Write($"browser: achtergebleven Chrome van een vorige sessie afgesloten (proces {process.Id})");
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Geen toegang, of het proces is intussen al weg: overslaan.
                }
            }
        }
    }

    /// <summary>
    /// De beslissing zelf, los van Windows, zodat ze na te rekenen is: ouder dan deze
    /// Vindioo, en de opdrachtregel noemt ons profiel.
    /// </summary>
    internal static bool IsAchtergebleven(DateTime procesStart, string? opdrachtregel,
                                          DateTime onzeStart, string profiel) =>
        procesStart < onzeStart &&
        opdrachtregel is not null &&
        opdrachtregel.Contains(profiel, StringComparison.OrdinalIgnoreCase);

    // ---------- de opdrachtregel van een ander proces ----------
    //
    // .NET kan die niet zelf uitlezen. Windows geeft hem via NtQueryInformationProcess met
    // klasse 60 (ProcessCommandLineInformation, sinds Windows 8.1). Daarvoor volstaat het
    // beperkte leesrecht, en dat heb je op elk proces van je eigen account.

    private const int ProcessCommandLineInformation = 60;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int infoClass,
                                                        IntPtr buffer, int length, out int returnLength);

    /// <summary>De volledige opdrachtregel van een proces, of null als dat niet lukt.</summary>
    internal static string? LeesOpdrachtregel(int processId)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero) return null;

        try
        {
            // Eerst vragen hoe groot het antwoord is; die vraag zelf mislukt altijd.
            NtQueryInformationProcess(handle, ProcessCommandLineInformation, IntPtr.Zero, 0, out var nodig);
            if (nodig <= 0) return null;

            var buffer = Marshal.AllocHGlobal(nodig);
            try
            {
                if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, nodig, out _) != 0)
                    return null;

                // Het antwoord is een UNICODE_STRING: de lengte in bytes, de maximumlengte, en
                // een wijzer naar de tekst, die zelf verderop in dezelfde buffer staat.
                var lengte = (ushort)Marshal.ReadInt16(buffer, 0);
                var tekst = Marshal.ReadIntPtr(buffer, IntPtr.Size);

                return Marshal.PtrToStringUni(tekst, lengte / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_context is not null) await _context.CloseAsync();
        }
        finally
        {
            // In een finally, om dezelfde reden: valt het sluiten van de context om, dan bleef
            // het node-proces van Playwright achter.
            _playwright?.Dispose();
            _playwright = null;
            _context = null;

            // En de profielmap vrijgeven, maar enkel als dit exemplaar ze genomen heeft: een
            // fetcher die nooit aan starten toekwam, mag de map van een ander niet loslaten.
            if (_heeftProfiel)
            {
                _heeftProfiel = false;
                GeefProfielTerug(ProfilePath);
            }

            GC.SuppressFinalize(this);
        }
    }
}