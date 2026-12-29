using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Stuurt een bericht wanneer een geplande zoekopdracht iets nieuws vindt.
///
/// Er zijn drie wegen, en ze sluiten elkaar niet uit:
///   - het systeemvak: een ballon naast de klok. Vraagt niets, maar je ziet hem
///     enkel als je aan de pc zit.
///   - Telegram: komt op je telefoon. Instellen kost één gesprek met @BotFather
///     en er gaat geen wachtwoord over de lijn, enkel een token dat je altijd
///     weer kan intrekken. Dit is de aangewezen weg als je het van ver wil zien.
///   - e-mail: werkt overal, maar vraagt een mailserver met gebruikersnaam en
///     wachtwoord (bij Gmail een app-wachtwoord).
///
/// De app zelf praat met niemand anders: er is geen centrale dienst, geen account.
/// Telegram en e-mail gaan rechtstreeks van deze pc naar de dienst die je zelf koos.
/// </summary>
public static class Notifier
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>
    /// Waar de ballon in het systeemvak getoond wordt. Het pictogram leeft in het
    /// venster, niet hier, dus dat hangt zichzelf op aan deze haak.
    /// </summary>
    public static Action<string, string>? ShowTrayBalloon { get; set; }

    /// <summary>Ging de laatste ballon over koopjes? Een klik erop opent dan dat tabblad.</summary>
    public static bool LastBalloonWasBargains { get; private set; }

    /// <summary>
    /// Meldt de nieuwe resultaten van één zoekopdracht via alle kanalen die
    /// aanstaan. Een kanaal dat mislukt houdt de rest niet tegen: de melding is
    /// een extra, geen voorwaarde om te blijven zoeken.
    /// </summary>
    /// <returns>Of de melding ergens aankwam; zie <see cref="Verstuur"/>.</returns>
    public static async Task<bool> NotifyNewAsync(SavedSearch search, IReadOnlyList<Listing> nieuwe)
    {
        if (nieuwe.Count == 0) return true;

        var settings = AppSettings.Current.Notify;

        var titel = nieuwe.Count == 1
            ? $"Vindioo: 1 nieuw resultaat voor '{search.Name}'"
            : $"Vindioo: {nieuwe.Count} nieuwe resultaten voor '{search.Name}'";

        return await Verstuur($"'{search.Name}': {nieuwe.Count} nieuw", settings,
            () => ShowTray(titel, KorteSamenvatting(nieuwe)),
            () => SendTelegramNewAsync(settings, titel, nieuwe),
            () => SendEmailAsync(settings, titel, MailTekst(search, nieuwe)));
    }

    /// <summary>
    /// Retro-pc-spullen die ver onder de marktprijs zitten, met erbij wat ze elders kosten. Zie
    /// <see cref="RetroWatch"/>.
    /// </summary>
    /// <param name="history">Om te onthouden welk Telegram-bericht bij welk zoekertje hoort (<see cref="TelegramVerdicts"/>).</param>
    public static async Task<bool> NotifyBargainsAsync(IReadOnlyList<Listing> koopjes,
        string enkel = "retro-koopje", string meervoud = "retro-koopjes", HistoryStore? history = null)
    {
        if (koopjes.Count == 0) return true;

        // Zoals in een bericht over nieuwe zoekertjes: meer wordt een stortvloed.
        const int Hoogstens = 15;

        var settings = AppSettings.Current.Notify;
        // De koopjes eerst, en eerlijk apart geteld: een lot is er geen.
        koopjes = ListingComparer.BargainsFirst(koopjes);
        var loten = koopjes.Count(l => l.IsLot);
        var echt = koopjes.Count - loten;
        var titel = "Vindioo: " + string.Join(" en ", new[]
        {
            echt == 0 ? "" : echt == 1 ? $"een {enkel}" : $"{echt} {meervoud}",
            loten == 0 ? "" : loten == 1 ? "een lot om te bekijken" : $"{loten} loten om te bekijken"
        }.Where(d => d.Length > 0));

        static string Prijs(Listing l) => l.Price is >= 3 ? $"€{l.Price:0.##}" : "geen prijs";
        var meer = koopjes.Count > Hoogstens ? $"en nog {koopjes.Count - Hoogstens}, met een label in Vindioo" : "";

        return await Verstuur($"{koopjes.Count} {meervoud}", settings,
            () => ShowTray(titel, string.Join(Environment.NewLine, koopjes.Take(3)
                .Select(l => $"{Kort(l.Title.Trim())} — {Prijs(l)} ({l.BargainText})")
                .Concat(koopjes.Count > 3 ? new[] { $"en nog {koopjes.Count - 3}..." } : Array.Empty<string>())), koopjes: true),
            () => SendTelegramBargainsAsync(settings, titel, koopjes.Take(Hoogstens).ToList(), Prijs, meer, history),
            () => SendEmailAsync(settings, titel, "<ul>" + string.Concat(koopjes.Take(Hoogstens)
                .Select(l => $"<li><a href=\"{Escape(l.Url)}\">{Escape(l.Title.Trim())}</a> — <b>{Escape(Prijs(l))}</b>, " +
                             $"{Escape(l.BargainText)} <span style=\"color:#888\">({Escape(l.Source)})</span></li>")) +
                $"</ul><p>{Escape(meer)}</p>"));
    }

    /// <summary>
    /// Stuurt via elk kanaal dat aanstaat, en telt wat lukte. Een kanaal dat mislukt, houdt
    /// de rest niet tegen. Tot september 2026 stond er daarna altijd "melding verstuurd" in
    /// het logboek, ook als elk kanaal faalde - een ingetrokken Telegram-token las dan als
    /// "er was niets nieuws". Geeft false als er kanalen aanstonden en geen enkel lukte.
    /// </summary>
    private static async Task<bool> Verstuur(string wat, NotifySettings settings,
                                             Func<Task> tray, Func<Task> telegram, Func<Task> email)
    {
        var geprobeerd = new List<string>();
        var gelukt = new List<string>();

        async Task Probeer(bool aan, string kanaal, Func<Task> stuur)
        {
            if (!aan) return;
            geprobeerd.Add(kanaal);

            try
            {
                await stuur();
                gelukt.Add(kanaal);
                Troubles.Set("melding " + kanaal, null);
            }
            catch (Exception ex)
            {
                Log.Write($"melding ({kanaal}) mislukte - {ex.Message}");

                // Op het scherm, want lukt een ander kanaal wel, dan merk je hier niets van.
                Troubles.Set("melding " + kanaal, $"De laatste melding via {kanaal} is niet vertrokken: {Kort(ex.Message, 120)}");
            }
        }

        await Probeer(settings.Tray, "systeemvak", tray);
        await Probeer(settings.Telegram, "Telegram", telegram);
        await Probeer(settings.Email, "e-mail", email);

        if (geprobeerd.Count == 0)
        {
            Log.Write($"melding voor {wat}: geen kanaal ingesteld");
            return true;
        }

        if (gelukt.Count == 0)
        {
            Log.Write($"melding NIET verstuurd voor {wat}: elk kanaal mislukte ({string.Join(", ", geprobeerd)})");
            return false;
        }

        Log.Write($"melding verstuurd voor {wat} via {string.Join(", ", gelukt)}" +
                  (gelukt.Count < geprobeerd.Count ? $" (mislukt: {string.Join(", ", geprobeerd.Except(gelukt))})" : ""));
        return true;
    }

    /// <summary>De ballon; zonder pictogram in het systeemvak (venster nog niet geladen) telt die als mislukt.</summary>
    private static Task ShowTray(string titel, string tekst, bool koopjes = false)
    {
        LastBalloonWasBargains = koopjes;
        if (ShowTrayBalloon is null) throw new InvalidOperationException("er is geen pictogram in het systeemvak");
        ShowTrayBalloon(titel, tekst);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Meldt dat een zoekopdracht op sommige sites niet meer lukt. Wordt enkel
    /// gestuurd na twee mislukte beurten op rij, en daarna niet opnieuw tot de site
    /// weer lukt (zie <see cref="SavedSearch.RecordRun"/>).
    ///
    /// Waarom dit er is: automatisch zoeken is er juist voor wanneer je niet kijkt.
    /// Faalde een site, dan stond dat enkel in het logboek, en een verlopen aanmelding
    /// leek dan wekenlang op "niets nieuws te koop". Stil falen is voor zo'n functie
    /// het ergste wat kan gebeuren.
    /// </summary>
    public static async Task<bool> NotifyProblemAsync(SavedSearch search, IReadOnlyList<string> sites)
    {
        if (sites.Count == 0) return true;

        var settings = AppSettings.Current.Notify;

        var titel = $"Vindioo: '{search.Name}' kon niet overal zoeken";
        var regels = sites
            .Select(site => $"{site}: {search.LastErrors.GetValueOrDefault(site, "mislukt")}")
            .ToList();

        const string slot = "Open Vindioo om het op te lossen.";

        return await Verstuur($"'{search.Name}': {string.Join(", ", sites)} mislukt twee keer op rij", settings,
            () => ShowTray(titel, string.Join(Environment.NewLine, regels.Append(slot))),
            () => SendTelegramAsync(settings, titel,
                string.Join("\n", regels.Select(r => "• " + Escape(r))) + "\n\n" + slot),
            () => SendEmailAsync(settings, titel,
                "<ul>" + string.Concat(regels.Select(r => $"<li>{Escape(r)}</li>")) + $"</ul><p>{slot}</p>"));
    }

    /// <summary>
    /// Meldt dat een site nog wel zoekertjes geeft, maar plots zonder prijs, titel, foto of link.
    /// Pas na twee metingen op rij, en daarna niet opnieuw tot de site weer goed is
    /// (<see cref="FieldCheck.ShouldReport"/>).
    /// </summary>
    public static async Task<bool> NotifyFieldsAsync(IReadOnlyList<string> sites,
                                                     IReadOnlyDictionary<string, string> warnings)
    {
        if (sites.Count == 0) return true;

        var settings = AppSettings.Current.Notify;

        var titel = $"Vindioo: bij {string.Join(" en ", sites)} ontbreken gegevens";
        var regels = sites.Select(site => $"{site}: {warnings.GetValueOrDefault(site, "")}").ToList();

        return await Verstuur($"veldcontrole {string.Join(", ", sites)}", settings,
            () => ShowTray(titel, string.Join(Environment.NewLine, regels)),
            () => SendTelegramAsync(settings, titel, string.Join("\n", regels.Select(r => "• " + Escape(r)))),
            () => SendEmailAsync(settings, titel,
                "<ul>" + string.Concat(regels.Select(r => $"<li>{Escape(r)}</li>")) + "</ul>"));
    }

    /// <summary>
    /// Meldt dat er nieuwe selectors gevonden zijn voor een site die bleef mislukken, en waar
    /// het voorstel klaarstaat.
    ///
    /// <para>De melding zegt met opzet twee getallen: wat de site bij de laatste echte beurten
    /// gaf (nul, anders was er niets te herstellen) en wat het voorstel op dezelfde pagina
    /// oplevert. Dat tweede getal is geteld met de echte motor, niet door de AI beweerd - zie
    /// <see cref="SiteAnalyzer"/>. Zonder die twee getallen is "ik heb iets gevonden" niets
    /// waard.</para>
    ///
    /// <para>En ze zegt wat je nu moet doen, want de app heeft niets overgenomen: dat is één
    /// handeling in <i>Sites beheren</i>.</para>
    /// </summary>
    public static async Task<bool> NotifyRepairAsync(string site, int gevonden, string bestand)
    {
        var settings = AppSettings.Current.Notify;

        var titel = $"Vindioo: voorstel om {site} te herstellen";

        var regels = new List<string>
        {
            $"{site} vond niets meer, en de app heeft de zoekpagina opnieuw laten analyseren.",
            $"Het voorstel geeft {gevonden} zoekertjes op dezelfde pagina — nageteld met de echte motor.",
            "",
            "Er is niets overgenomen. Open Vindioo, tandwiel, Sites importeren uit map:",
            bestand
        };

        return await Verstuur($"{site}: herstelvoorstel met {gevonden} zoekertjes", settings,
            () => ShowTray(titel, $"Voorstel geeft {gevonden} zoekertjes. Niets overgenomen; " +
                                  "importeer het via Sites beheren."),
            () => SendTelegramAsync(settings, titel,
                string.Join("\n", regels.Where(r => r.Length > 0).Select(Escape))),
            () => SendEmailAsync(settings, titel,
                string.Concat(regels.Select(r => r.Length == 0 ? "<br>" : $"<p>{Escape(r)}</p>"))));
    }

    /// <summary>
    /// Meldt dat een bewaarde veiling bijna afloopt. Welke drempels dat zijn en waarom er maar
    /// één melding per drempel vertrekt, staat in <see cref="AuctionWatch"/>.
    ///
    /// De tekst zegt de <b>echt</b> resterende tijd en niet de drempel die afging. Stond de app
    /// een nacht uit, dan gaat de drempel "1 uur" misschien pas af met nog twintig minuten te
    /// gaan, en dan is "nog 1 uur" gewoon onwaar.
    /// </summary>
    public static async Task<bool> NotifyAuctionAsync(Listing veiling, TimeSpan over, AlertChannels kanalen)
    {
        // Enkel de kanalen die déze favoriet mag gebruiken; de gegevens blijven centraal.
        var settings = AppSettings.Current.Notify.Alleen(kanalen);

        var hoelang = AuctionWatch.Hoelang(over);
        var titel = $"Vindioo: veiling loopt af over {hoelang}";

        var prijs = veiling.Price is { } p ? $" — nu €{p:0.##}" : "";
        var regel = veiling.Title + prijs;

        return await Verstuur($"'{Kort(veiling.Title)}' loopt af over {hoelang}", settings,
            () => ShowTray(titel, regel),
            () => SendTelegramAsync(settings, titel,
                $"<a href=\"{Escape(veiling.Url)}\">{Escape(veiling.Title)}</a>{Escape(prijs)}"),
            () => SendEmailAsync(settings, titel,
                $"<p><a href=\"{Escape(veiling.Url)}\">{Escape(veiling.Title)}</a>{Escape(prijs)}</p>" +
                $"<p>Loopt af over {Escape(hoelang)}.</p>"));
    }

    /// <summary>
    /// De prijs van een bewaarde favoriet is veranderd. Bij een veiling is dat een bod dat
    /// omhoog ging; bij een gewone advertentie meestal een vraagprijs die zakte - en dat laatste
    /// is net het bericht waarop je zat te wachten.
    /// </summary>
    public static async Task<bool> NotifyPriceChangeAsync(Listing favoriet, decimal? oud, decimal nu,
                                                          AlertChannels kanalen)
    {
        var settings = AppSettings.Current.Notify;
        var beperkt = settings.Alleen(kanalen);

        var richting = oud is { } vorige && nu > vorige ? "omhoog" : "omlaag";
        var titel = $"Vindioo: prijs {richting} — €{nu:0.##}";

        var van = oud is { } o ? $"€{o:0.##} → " : "";
        var regel = $"{favoriet.Title} — {van}€{nu:0.##}";

        return await Verstuur($"'{Kort(favoriet.Title)}' van €{oud:0.##} naar €{nu:0.##}", beperkt,
            () => ShowTray(titel, regel),
            () => SendTelegramAsync(beperkt, titel,
                $"<a href=\"{Escape(favoriet.Url)}\">{Escape(favoriet.Title)}</a> — {Escape(van)}€{nu:0.##}"),
            () => SendEmailAsync(beperkt, titel,
                $"<p><a href=\"{Escape(favoriet.Url)}\">{Escape(favoriet.Title)}</a></p>" +
                $"<p>{Escape(van)}<b>€{nu:0.##}</b></p>"));
    }

    private static string Kort(string tekst) => tekst.Length <= 60 ? tekst : tekst[..57] + "...";

    // ---------- opmaak van het bericht ----------

    /// <summary>De eerste titels, voor de ballon in het systeemvak.</summary>
    private static string KorteSamenvatting(IReadOnlyList<Listing> nieuwe)
    {
        var regels = nieuwe.Take(3).Select(l =>
            l.Price is { } p ? $"{l.Title} — €{p:0.##}" : l.Title);

        var tekst = string.Join(Environment.NewLine, regels);
        if (nieuwe.Count > 3) tekst += $"{Environment.NewLine}en nog {nieuwe.Count - 3}...";

        return tekst;
    }

    /// <summary>
    /// Telegram in HTML-modus. Enkel de titel wordt een link: de volledige URL
    /// erbij zetten maakt het bericht op een telefoon onleesbaar lang.
    ///
    /// Er komen hele zoekertjes in zolang ze binnen <paramref name="ruimte"/> passen, met
    /// eronder hoeveel er nog zijn. Telegram telt de zichtbare tekst, dus een lange link telt
    /// enkel met zijn titel (zie <see cref="TelegramBerichtMaximum"/>).
    /// </summary>
    /// <param name="ruimte">Wat er overblijft naast de titel van het bericht, in zichtbare tekens.</param>
    internal static string TelegramTekst(IReadOnlyList<Listing> nieuwe, int ruimte = TelegramBerichtMaximum)
    {
        const int Hoogstens = 15;

        // Plaats voor de slotregel "en nog 1234...", die er altijd bij moet kunnen.
        const int Slotregel = 30;

        var sb = new StringBuilder();
        var zichtbaar = 0;
        var getoond = 0;

        foreach (var l in nieuwe.Take(Hoogstens))
        {
            var prijs = l.Price is { } p ? $"€{p:0.##}" : (l.PriceLabel.Length > 0 ? l.PriceLabel : "prijs onbekend");
            var plaats = l.Location.Length > 0 ? $" · {Escape(Kort(l.Location, 100))}" : "";
            var titel = Escape(Kort(l.Title, TitelMaximum));

            var regel = l.Url.Length > 0
                ? $"• <a href=\"{Escape(l.Url)}\">{titel}</a> — <b>{Escape(prijs)}</b>{plaats}"
                : $"• {titel} — <b>{Escape(prijs)}</b>{plaats}";

            var lengte = ZichtbareLengte(regel) + 1;
            if (zichtbaar + lengte > ruimte - Slotregel) break;

            sb.Append(regel).Append('\n');
            zichtbaar += lengte;
            getoond++;
        }

        if (nieuwe.Count > getoond) sb.Append($"<i>en nog {nieuwe.Count - getoond}...</i>\n");

        return sb.ToString();
    }

    /// <summary>
    /// Zoveel zoekertjes staan er hoogstens in een e-mail. Vroeger stonden ze er allemaal in,
    /// en dat kon: een site gaf er hoogstens 500. Sinds 22 september 2026 halen 2dehands en
    /// Marktplaats er tot 2000 op, en de eerste beurt daarna vond bij "Cd speler" zo'n 1700
    /// die nog nooit gezien waren - een mail van een paar honderd kilobyte om door te scrollen.
    /// De rest staat in Vindioo, achter de teller van de zoekopdracht.
    /// </summary>
    internal const int MailMaximum = 50;

    internal static string MailTekst(SavedSearch search, IReadOnlyList<Listing> nieuwe)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"<p>Nieuwe resultaten voor <b>{Escape(search.Name)}</b>:</p><ul>");

        foreach (var l in nieuwe.Take(MailMaximum))
        {
            var prijs = l.Price is { } p ? $"€{p:0.##}" : (l.PriceLabel.Length > 0 ? l.PriceLabel : "prijs onbekend");
            var plaats = l.Location.Length > 0 ? $" &middot; {Escape(l.Location)}" : "";

            sb.AppendLine($"<li><a href=\"{Escape(l.Url)}\">{Escape(l.Title)}</a> — <b>{Escape(prijs)}</b>" +
                          $"{plaats} <span style=\"color:#888\">({Escape(l.Source)})</span></li>");
        }

        sb.AppendLine("</ul>");

        // Zeggen dat er meer is, en waar: anders lijkt de lijst volledig.
        if (nieuwe.Count > MailMaximum)
            sb.AppendLine($"<p><i>En nog {nieuwe.Count - MailMaximum} meer. Open Vindioo en klik bij " +
                          $"Zoekopdrachten op de teller van '{Escape(search.Name)}' om ze allemaal te zien.</i></p>");

        return sb.ToString();
    }

    /// <summary>
    /// Maakt tekst veilig voor HTML, zowel tussen tags als binnen een attribuut als
    /// <c>href="..."</c>. Het aanhalingsteken kwam er pas op 22 september 2026 bij: zonder
    /// sloot een <c>"</c> in een link het attribuut af, en Telegram weigert dan het héle
    /// bericht ("can't parse entities"), niet enkel die ene link. <c>&amp;quot;</c> is een van
    /// de vier namen die Telegram kent, naast <c>&amp;amp;</c>, <c>&amp;lt;</c> en <c>&amp;gt;</c>.
    /// De <c>&amp;</c> gaat eerst, anders wordt de <c>&amp;</c> van de andere nog eens vervangen.
    /// </summary>
    private static string Escape(string tekst) =>
        tekst.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    // ---------- Telegram ----------

    /// <summary>
    /// Zoveel zichtbare tekens mag een bericht op Telegram tellen; Telegram zelf staat 4096 toe.
    /// Het telt de tekst zoals je ze te zien krijgt, na het ontleden van de HTML: een link van
    /// vijfhonderd tekens telt enkel met zijn titel.
    ///
    /// Tot 22 september 2026 werd de HTML zelf op 4000 tekens afgeknipt. Met vijftien lange
    /// links - die van eBay zijn al gauw vijfhonderd tekens - kon die schaar midden in een
    /// <c>&lt;a href="...</c> vallen, en dan weigert Telegram het héle bericht ("can't parse
    /// entities"). Nu komen er enkel hele zoekertjes in, en knipt het vangnet enkel tussen regels.
    /// </summary>
    internal const int TelegramBerichtMaximum = 4000;

    /// <summary>Hetzelfde voor het bijschrift bij een foto; Telegram staat 1024 toe.</summary>
    internal const int TelegramBijschriftMaximum = 1000;

    /// <summary>Een titel langer dan dit wordt ingekort: geen site heeft er zo een, tenzij er iets misliep.</summary>
    private const int TitelMaximum = 200;

    /// <summary>
    /// Stuurt een gewoon tekstbericht via de bot. Elke regel van <paramref name="body"/> moet op
    /// zichzelf geldige HTML zijn: het vangnet (<see cref="PastOpTelegram"/>) knipt tussen regels.
    /// </summary>
    public static async Task SendTelegramAsync(NotifySettings settings, string titel, string body)
    {
        await TelegramAanroepAsync(settings, "sendMessage", new
        {
            chat_id = settings.TelegramChatId,
            text = TelegramBericht(titel, body),
            parse_mode = "HTML",
            disable_web_page_preview = true
        });
    }

    /// <summary>Het bericht zoals het naar Telegram gaat: de titel vet, en wat past van de rest.</summary>
    internal static string TelegramBericht(string titel, string body)
    {
        var tekst = titel.Length > 0 && body.Length > 0 ? $"<b>{Escape(titel)}</b>\n\n{body}"
                  : titel.Length > 0 ? $"<b>{Escape(titel)}</b>"
                  : body;

        return PastOpTelegram(tekst, TelegramBerichtMaximum);
    }

    /// <summary>
    /// Het vangnet: is de zichtbare tekst te lang, dan vallen er regels van onderen af, en komt
    /// er "(afgekapt)" onder. Er wordt nooit binnen een regel geknipt, want dan kan de schaar in
    /// een tag of een <c>&amp;amp;</c> vallen. Is zelfs de eerste regel te lang, dan gaat die als
    /// gewone tekst, zonder opmaak, ingekort.
    /// </summary>
    internal static string PastOpTelegram(string html, int maximum)
    {
        if (ZichtbareLengte(html) <= maximum) return html;

        const string Afgekapt = "\n<i>(afgekapt)</i>";
        var voorAfgekapt = ZichtbareLengte(Afgekapt);
        var regels = html.Split('\n').ToList();

        while (regels.Count > 1 && ZichtbareLengte(string.Join("\n", regels)) + voorAfgekapt > maximum)
            regels.RemoveAt(regels.Count - 1);

        var ingekort = string.Join("\n", regels).TrimEnd('\r', '\n');
        if (ZichtbareLengte(ingekort) + voorAfgekapt <= maximum) return ingekort + Afgekapt;

        return Escape(Kort(Zichtbaar(html), maximum));
    }

    /// <summary>De tekst zoals Telegram ze toont en telt: zonder tags, met de tekens voluit.</summary>
    internal static int ZichtbareLengte(string html) => Zichtbaar(html).Length;

    private static string Zichtbaar(string html) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", ""));

    /// <summary>
    /// Kort een gewone tekst in tot hoogstens <paramref name="maximum"/> tekens, met een
    /// beletselteken. Altijd vóór het ontsnappen naar HTML, nooit erna. Knipt niet tussen de
    /// twee helften van een emoji: een halve geeft een ongeldig teken.
    /// </summary>
    private static string Kort(string tekst, int maximum)
    {
        if (tekst.Length <= maximum) return tekst;
        if (maximum <= 1) return "…";

        var n = maximum - 1;
        if (char.IsHighSurrogate(tekst[n - 1])) n--;

        return tekst[..n].TrimEnd() + "…";
    }

    /// <summary>
    /// De melding zoals ze op een telefoon aankomt: eerst de kop, dan per
    /// zoekertje een foto met de titel, de prijs en de link eronder. Een foto
    /// zegt in één oogopslag of iets de moeite is; een regel tekst niet.
    ///
    /// Telegram haalt die foto zelf op bij de URL die wij doorgeven. Dat lukt
    /// niet altijd — sommige sites weigeren een verzoek zonder de juiste
    /// herkomst — dus wat niet lukt, belandt onderaan alsnog in een gewoon
    /// tekstbericht. Zo mis je nooit een resultaat door een weerbarstige foto.
    /// </summary>
    private static async Task SendTelegramNewAsync(NotifySettings settings, string titel,
                                                   IReadOnlyList<Listing> nieuwe)
    {
        // Meer dan dit wordt een stortvloed op je telefoon.
        const int MaxFotos = 6;

        if (!settings.TelegramPhotos)
        {
            // De titel staat er vet boven, met een witregel: die ruimte gaat eraf.
            await SendTelegramAsync(settings, titel, TelegramTekst(nieuwe, TelegramBerichtMaximum - titel.Length - 2));
            return;
        }

        await SendTelegramAsync(settings, titel, "");

        var rest = new List<Listing>();
        var verstuurd = 0;

        foreach (var listing in nieuwe)
        {
            if (verstuurd >= MaxFotos || listing.Thumbnail.Length == 0)
            {
                rest.Add(listing);
                continue;
            }

            try
            {
                await TelegramAanroepAsync(settings, "sendPhoto", new
                {
                    chat_id = settings.TelegramChatId,
                    photo = listing.LargeImage,
                    caption = Bijschrift(listing),
                    parse_mode = "HTML"
                });

                verstuurd++;
            }
            catch (Exception ex)
            {
                Log.Write($"melding (Telegram): foto van '{listing.Title}' ging niet mee - {ex.Message}");
                rest.Add(listing);
            }
        }

        if (rest.Count > 0) await SendTelegramAsync(settings, "", TelegramTekst(rest));
    }

    /// <summary>Zoveel koopjes krijgen een eigen bericht met foto en knoppen; de rest komt samen in een lijst.</summary>
    internal const int BargainPhotos = 6;

    /// <summary>
    /// Koopjes op je telefoon: elk met zijn foto en de knoppen "Koopje" en "Geen koopje". Net bij een lot beslist de foto. Weigert
    /// Telegram de foto, dan gaat hetzelfde bericht als tekst, met dezelfde knoppen. Staan foto's uit, dan blijft het één lijst.
    /// </summary>
    private static async Task SendTelegramBargainsAsync(NotifySettings settings, string titel, IReadOnlyList<Listing> koopjes,
        Func<Listing, string> prijs, string meer, HistoryStore? history)
    {
        string Regel(Listing l, int maximum = 100) =>
            $"<a href=\"{Escape(l.Url)}\">{Escape(Kort(l.Title.Trim(), maximum))}</a> — <b>{Escape(prijs(l))}</b>\n{Escape(l.BargainText)} · {Escape(l.Source)}";

        var los = settings.TelegramPhotos ? koopjes.Take(BargainPhotos).ToList() : new();
        var lijst = koopjes.Skip(los.Count).Select(l => "• " + Regel(l)).Append(Escape(meer)).Where(r => r.Length > 0).ToList();

        // De titel eerst: lukt die niet, dan is er niets vertrokken en komt alles de volgende beurt opnieuw.
        await SendTelegramAsync(settings, titel, los.Count == 0 ? string.Join("\n", lijst) : "");

        foreach (var listing in los)
        {
            var tekst = PastOpTelegram(Regel(listing, TitelMaximum), TelegramBijschriftMaximum);
            JsonElement? bericht = null;

            if (listing.LargeImage.Length > 0)
            {
                try
                {
                    bericht = await TelegramAanroepAsync(settings, "sendPhoto", new
                    {
                        chat_id = settings.TelegramChatId, photo = listing.LargeImage, caption = tekst, parse_mode = "HTML",
                        reply_markup = TelegramVerdicts.Buttons()
                    });
                }
                catch (Exception ex)
                {
                    Log.Write($"melding (Telegram): foto van '{listing.Title}' ging niet mee - {ex.Message}");
                }
            }

            try
            {
                bericht ??= await TelegramAanroepAsync(settings, "sendMessage", new
                {
                    chat_id = settings.TelegramChatId, text = tekst, parse_mode = "HTML", disable_web_page_preview = true,
                    reply_markup = TelegramVerdicts.Buttons()
                });
                if (bericht.Value.TryGetProperty("message_id", out var id)) history?.AddTelegramMessage(id.GetInt64(), listing.Key);
            }
            catch (Exception ex)
            {
                // Eén bericht dat niet lukt, mag niet alles opnieuw laten versturen: dan komt het bij de lijst.
                Log.Write($"melding (Telegram): '{listing.Title}' ging niet apart mee - {ex.Message}");
                lijst.Insert(0, "• " + Regel(listing));
            }
        }

        if (los.Count > 0 && lijst.Count > 0) await SendTelegramAsync(settings, "", string.Join("\n", lijst));
    }

    /// <summary>
    /// Het bijschrift onder een foto (zie <see cref="TelegramBijschriftMaximum"/>). Enkel de
    /// titel kan echt lang zijn, dus die wordt ingekort, als tekst en voor ze HTML wordt. Tot 22
    /// september 2026 werd de HTML op 1000 tekens afgeknipt, en met een lange link viel de schaar
    /// midden in het adres: Telegram weigerde de foto, en het zoekertje belandde bij de rest.
    /// </summary>
    internal static string Bijschrift(Listing listing)
    {
        var prijs = listing.Price is { } p ? $"€{p:0.##}"
                  : listing.PriceLabel.Length > 0 ? listing.PriceLabel
                  : "prijs onbekend";

        var onder = $"\n{Escape(prijs)}";

        if (listing.Location.Length > 0) onder += $" · {Escape(Kort(listing.Location, 100))}";

        onder += $" · {Escape(listing.Source)}";

        if (listing.Url.Length > 0)
            onder += $"\n<a href=\"{Escape(listing.Url)}\">bekijken</a>";

        var titel = Kort(listing.Title, Math.Min(TitelMaximum, TelegramBijschriftMaximum - ZichtbareLengte(onder)));

        return PastOpTelegram($"<b>{Escape(titel)}</b>{onder}", TelegramBijschriftMaximum);
    }

    /// <summary>Enkel voor de controles: een nagebootste Telegram op deze pc.</summary>
    internal static string TelegramAdres { get; set; } = "https://api.telegram.org";

    /// <summary>Eén aanroep naar de bot-API, met een leesbare fout als het misgaat. Geeft terug wat er in <c>result</c> staat.</summary>
    internal static async Task<JsonElement> TelegramAanroepAsync(NotifySettings settings, string methode, object payload,
                                                                 CancellationToken ct = default)
    {
        if (settings.TelegramToken.Length == 0 || settings.TelegramChatId.Length == 0)
            throw new InvalidOperationException("Telegram is niet volledig ingesteld.");

        var url = $"{TelegramAdres}/bot{settings.TelegramToken}/{methode}";

        using var response = await Http.PostAsJsonAsync(url, payload, ct);
        var fout = await response.Content.ReadAsStringAsync(ct);

        if (response.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(fout);
            return doc.RootElement.TryGetProperty("result", out var result) ? result.Clone() : default;
        }

        throw new InvalidOperationException($"Telegram gaf {(int)response.StatusCode}: {fout}");
    }

    /// <summary>
    /// Zoekt het chatnummer op van wie de bot als laatste aanschreef. Zo hoeft
    /// de gebruiker dat nummer niet zelf ergens op te zoeken: één bericht naar
    /// de bot sturen volstaat.
    /// </summary>
    public static async Task<string?> FindTelegramChatIdAsync(string token)
    {
        // De soorten erbij: Telegram onthoudt wat er de vorige keer gevraagd werd, en TelegramVerdicts vraagt minder.
        var url = $"{TelegramAdres}/bot{token}/getUpdates?allowed_updates=" +
                  Uri.EscapeDataString("[\"message\",\"channel_post\",\"edited_message\",\"callback_query\"]");

        using var response = await Http.GetAsync(url);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Telegram gaf {(int)response.StatusCode}: {json}");

        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("result", out var result)) return null;

        // Achterstevoren: het laatste bericht is het meest waarschijnlijke.
        for (var i = result.GetArrayLength() - 1; i >= 0; i--)
        {
            var update = result[i];

            foreach (var soort in new[] { "message", "channel_post", "edited_message" })
            {
                if (!update.TryGetProperty(soort, out var bericht)) continue;
                if (!bericht.TryGetProperty("chat", out var chat)) continue;
                if (!chat.TryGetProperty("id", out var id)) continue;

                return id.GetRawText();
            }
        }

        return null;
    }

    // ---------- e-mail ----------

    /// <summary>
    /// Verstuurt de melding via een mailserver, met MailKit.
    ///
    /// Niet met <c>System.Net.Mail.SmtpClient</c>, en daar is een reden voor die
    /// je anders lang zoekt: die klasse meldt zich bij sommige servers helemaal
    /// niet aan. In de praktijk gebeurde exact dat — de server biedt na STARTTLS
    /// enkel AUTH LOGIN en PLAIN aan, en .NET stuurt dan geen AUTH. De server
    /// antwoordt op MAIL FROM met "530 5.1.0 must authenticate first", wat eruit
    /// ziet als een fout wachtwoord terwijl er nooit een wachtwoord verstuurd is.
    /// Een écht fout wachtwoord geeft "535 authentication failed"; dat verschil
    /// is de manier om de twee uit elkaar te houden. Microsoft raadt die klasse
    /// zelf al jaren af.
    /// </summary>
    public static async Task SendEmailAsync(NotifySettings settings, string onderwerp, string html)
    {
        if (settings.SmtpHost.Length == 0 || settings.MailTo.Length == 0)
            throw new InvalidOperationException("De e-mailinstellingen zijn niet volledig.");

        // Afzender: wat er als gebruikersnaam staat, tenzij dat geen adres is.
        // Veel servers weigeren een afzender die niet bij het account hoort.
        var van = settings.SmtpUser.Contains('@') ? settings.SmtpUser : settings.MailTo;

        var bericht = new MimeMessage();
        bericht.From.Add(MailboxAddress.Parse(van));
        bericht.To.Add(MailboxAddress.Parse(settings.MailTo));
        bericht.Subject = onderwerp;
        bericht.Body = new BodyBuilder { HtmlBody = html }.ToMessageBody();

        // Poort 465 is versleuteld vanaf de eerste byte; 587 begint gewoon en
        // schakelt met STARTTLS over. Dat door elkaar halen geeft een verbinding
        // die blijft hangen, dus leiden we het af uit de poort.
        var beveiliging = !settings.SmtpSsl ? SecureSocketOptions.None
                        : settings.SmtpPort == 465 ? SecureSocketOptions.SslOnConnect
                        : SecureSocketOptions.StartTls;

        using var client = new SmtpClient();

        await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort, beveiliging);

        // Zonder gebruikersnaam nemen we aan dat de server open staat (een eigen
        // relay in huis); anders melden we ons aan.
        if (settings.SmtpUser.Length > 0)
        {
            // NOOIT een wachtwoord over een onversleutelde verbinding. Stond "SSL/TLS
            // gebruiken" uit, dan ging het leesbaar over de lijn - en op een netwerk dat je
            // niet zelf beheert is dat genoeg om je mailaccount kwijt te spelen. Gevonden in
            // een codeanalyse van 30 september 2026.
            //
            // De controle kijkt naar de VERBINDING (client.IsSecure) en niet naar het vinkje:
            // zo vangt ze ook het geval waarin STARTTLS niet doorging en de verbinding gewoon
            // open bleef. Beter geen melding dan een wachtwoord dat meeleest.
            if (!client.IsSecure)
            {
                await client.DisconnectAsync(true);

                throw new InvalidOperationException(
                    "De verbinding met de mailserver is niet versleuteld, en dan zou je wachtwoord " +
                    "leesbaar over de lijn gaan. Zet 'SSL/TLS gebruiken' aan bij Meldingen (poort 465 " +
                    "of 587), of laat de gebruikersnaam leeg als het een eigen relay zonder aanmelding is.");
            }

            await client.AuthenticateAsync(settings.SmtpUser, settings.SmtpPassword);
        }

        await client.SendAsync(bericht);
        await client.DisconnectAsync(true);
    }

    /// <summary>
    /// Stuurt een proefbericht via één kanaal en geeft terug wat er misging, of
    /// null wanneer het gelukt is. Gebruikt door de knop "Testen" bij de
    /// instellingen: wachten tot er 's nachts iets gevonden wordt om te weten of
    /// je token klopt, is geen manier van werken.
    /// </summary>
    public static async Task<string?> TestAsync(NotifySettings settings, string kanaal)
    {
        try
        {
            const string titel = "Vindioo: proefbericht";
            const string body = "Als je dit ziet, staan de meldingen goed.";

            switch (kanaal)
            {
                case "telegram":
                    await SendTelegramAsync(settings, titel, body);
                    break;

                case "email":
                    await SendEmailAsync(settings, titel, $"<p>{body}</p>");
                    break;

                case "tray":
                    ShowTrayBalloon?.Invoke(titel, body);
                    break;
            }

            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
