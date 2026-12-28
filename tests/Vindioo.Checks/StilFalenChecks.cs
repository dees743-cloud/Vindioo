using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using Vindioo.Models;
using Vindioo.Services;
using Vindioo.Sources;

namespace Vindioo.Checks;

/// <summary>
/// Stil falen: een site die stukgaat maar eruitziet als "niets gevonden", een verdwenen of
/// hernoemde site, een melding die nergens aankomt, en foutmeldingen die niemand begrijpt.
/// </summary>
public static class StilFalenChecks
{
    public static async Task RunAsync()
    {
        // ---------------------------------------------------------------------------
        Check.Groep("Foutmeldingen in gewone taal (FriendlyError)");
        {
            string D(Exception ex) => FriendlyError.Describe(ex);

            Check.Dat(D(new HttpRequestException("x", null, HttpStatusCode.Forbidden)).StartsWith("weigert de app"), "403");
            Check.Dat(D(new HttpRequestException("x", null, HttpStatusCode.TooManyRequests)).Contains("trager"), "429");
            Check.Dat(D(new HttpRequestException("x", null, HttpStatusCode.BadGateway)).Contains("probleem (502)"), "502");
            Check.Dat(D(new HttpRequestException("x", new SocketException())).Contains("niet bereikbaar"), "geen verbinding");
            Check.Dat(D(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"))
                .Contains("binnen de tijd"), "time-out van HttpClient");
            Check.Dat(D(new JsonException("'<' is an invalid start of a value.")).Contains("controlepagina"), "JSON die geen JSON is");
            Check.Dat(D(new TimeoutException("Timeout 45000ms exceeded.")).Contains("binnen de tijd"), "time-out van Playwright");

            const string brug = "Geen antwoord van de browserextensie. Staat Chrome open?";
            Check.Dat(D(new TimeoutException(brug)) == brug, "een Nederlandse melding van de brug blijft staan");
            Check.Dat(D(new InvalidOperationException("kent dit zoekwoord niet.")) == "kent dit zoekwoord niet.",
                "een eigen melding blijft staan");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Een site die ineens niets meer vindt (VerdachtLeeg)");
        {
            var s = new SavedSearch { Query = "marantz" };
            var sites = new[] { "A" };
            Dictionary<string, string> Fout(string m) => new() { ["A"] = m };

            s.RecordRun(sites, new Dictionary<string, string>(), new Dictionary<string, int> { ["A"] = 40 });
            Check.Dat(s.LastCounts.GetValueOrDefault("A") == 40, "een geslaagde beurt wordt het ijkpunt (40)");
            Check.Dat(s.VerdachtLeeg("A", 5) is null, "5 na 40: niet verdacht");

            var melding = s.VerdachtLeeg("A", 0);
            Check.Dat(melding?.StartsWith("vond niets, terwijl de vorige beurt er 40 gaf") == true, "0 na 40: verdacht");

            var r1 = s.RecordRun(sites, Fout(melding!), new Dictionary<string, int> { ["A"] = 0 });
            var r2 = s.RecordRun(sites, Fout(s.VerdachtLeeg("A", 0)!), new Dictionary<string, int> { ["A"] = 0 });
            Check.Dat(r1.Count == 0 && r2.SequenceEqual(sites), "twee verdachte beurten op rij: melding");
            Check.Dat(s.LastCounts["A"] == 40, "een verdachte beurt verzet het ijkpunt niet");

            s.RecordRun(sites, Fout(s.VerdachtLeeg("A", 0)!), new Dictionary<string, int> { ["A"] = 0 });
            Check.Dat(s.VerdachtLeeg("A", 0) is null, $"na {SavedSearch.LeegAanvaardNa} beurten wordt 0 aanvaard");

            s.RecordRun(sites, new Dictionary<string, string>(), new Dictionary<string, int> { ["A"] = 0 });
            Check.Dat(s.LastCounts["A"] == 0 && !s.HasErrors && s.VerdachtLeeg("A", 0) is null,
                "daarna is 0 het nieuwe normaal, zonder waarschuwing");

            var klein = new SavedSearch { LastCounts = { ["B"] = 3 } };
            Check.Dat(klein.VerdachtLeeg("B", 0) is null, $"0 na 3 (minder dan {SavedSearch.VerdachtVanaf}): niet verdacht");
        }

        using var site = new Proefsite();
        var store = new SiteStore();
        store.Load();
        store.Add(site.Site("Proefsite"));
        var history = new HistoryStore();
        var runner = new SearchRunner(store, history);

        SavedSearch Zoekopdracht(params string[] sites)
        {
            var s = new SavedSearch
            {
                Query = "cd",
                SiteSettings = sites.Select(n => new SiteSetting { Site = n, Enabled = true }).ToList(),
                Schedule = new SearchSchedule { Mode = ScheduleMode.Interval, NotifyOnNew = false }
            };
            s.Id = history.Add(s);
            return s;
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Planner: nul na veel, en een verdwenen site");
        {
            site.PerPagina.Clear();
            var z = Zoekopdracht("Proefsite");
            z.LastCounts["Proefsite"] = 40;

            var outcome = await runner.RunAsync(z);
            Check.Dat(outcome.SiteErrors.GetValueOrDefault("Proefsite")?.StartsWith("vond niets") == true,
                $"0 resultaten na 40 staat bij de fouten ('{outcome.SiteErrors.GetValueOrDefault("Proefsite")}')");
            Check.Dat(z.HasErrors && z.LastCounts["Proefsite"] == 40, "en in de zoekopdracht, met het ijkpunt ongemoeid");

            site.PerPagina[1] = 12;
            var weer = await runner.RunAsync(z);
            Check.Dat(weer.SiteErrors.Count == 0 && z.LastCounts["Proefsite"] == 12 && !z.HasErrors,
                "de site vindt weer iets: fout weg, nieuw ijkpunt 12");

            var met = Zoekopdracht("Proefsite", "Verdwenen");
            var o1 = await runner.RunAsync(met);
            Check.Dat(o1.SiteErrors.GetValueOrDefault("Verdwenen")?.Contains("bestaat niet meer") == true && o1.All.Count == 12,
                "een verdwenen site naast een gewone: fout voor die site, de rest zoekt gewoon");

            var alleen = Zoekopdracht("Verdwenen");
            var a1 = await runner.RunAsync(alleen);
            var a2 = await runner.RunAsync(alleen);
            Check.Dat(a1.NotRunReason?.Contains("bestaat niet meer: Verdwenen") == true, $"enkel een verdwenen site: '{a1.NotRunReason}'");
            Check.Dat(a2.JustBroken.SequenceEqual(new[] { "Verdwenen" }), "twee keer op rij: melding");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Zoekmotor: een controlepagina of een ander antwoord is een fout, geen \"niets\"");
        {
            async Task<(int Aantal, string? Fout)> Zoek(SiteDefinition def)
            {
                try { return ((await new GenericSource(def).SearchAsync("cd", 20)).Count, null); }
                catch (Exception ex) { return (0, ex.Message); }
            }

            site.PerPagina.Clear();
            site.VasteInhoud = "<html><head><title>Just a moment...</title></head><body>Checking your browser</body></html>";
            var controle = await Zoek(site.Site("Proefsite"));
            Check.Dat(controle.Fout?.StartsWith("toonde een controlepagina") == true, $"controlepagina: '{controle.Fout}'");

            site.VasteInhoud = "<html><body></body></html>";
            var bijnaLeeg = await Zoek(site.Site("Proefsite"));
            Check.Dat(bijnaLeeg.Fout?.StartsWith("gaf een bijna lege pagina") == true, $"bijna lege pagina: '{bijnaLeeg.Fout}'");

            site.VasteInhoud = null;
            var echtLeeg = await Zoek(site.Site("Proefsite"));
            Check.Dat(echtLeeg is { Aantal: 0, Fout: null }, "een gewone resultatenpagina zonder resultaten: gewoon niets gevonden");

            var json = site.Site("Proefsite");
            json.Kind = SiteKind.Json;
            json.ItemSelector = "data.items";
            json.TitleSelector = "title";

            site.VasteInhoud = """{"errors":[{"message":"PersistedQueryNotFound"}]}""";
            var apiFout = await Zoek(json);
            Check.Dat(apiFout.Fout?.Contains("de site zegt: PersistedQueryNotFound") == true, $"API-fout: '{apiFout.Fout}'");

            site.VasteInhoud = """{"data":{}}""";
            var apiLeeg = await Zoek(json);
            Check.Dat(apiLeeg is { Aantal: 0, Fout: null }, "API die een lege lijst weglaat: gewoon niets gevonden");

            site.VasteInhoud = """{"data":{"items":[{"title":"Plaat"}]}}""";
            var apiGoed = await Zoek(json);
            Check.Dat(apiGoed is { Aantal: 1, Fout: null }, "API met resultaten: werkt");

            site.VasteInhoud = null;
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Een site hernoemen neemt alles mee (RenameSource)");
        {
            var z = Zoekopdracht("Oud");
            z.LastErrors["Oud"] = "kapot";
            z.FailureStreaks["Oud"] = 1;
            z.LastCounts["Oud"] = 30;
            history.Update(z);

            history.MarkSeen(z.Id, new[] { "Oud:https://x/1", "Oud:https://x/2", "Anders:https://x/1" });
            history.AddFavorite(new Listing { Source = "Oud", ExternalId = "https://x/2", Title = "Plaat", Url = "https://x/2" });
            history.SaveOutcome(z.Id, new[] { new Listing { Source = "Oud", ExternalId = "https://x/1", Title = "Plaat" } });

            history.RenameSource("Oud", "Nieuw");

            var gezien = history.GetSeenKeys(z.Id);
            Check.Dat(gezien.SetEquals(new[] { "Nieuw:https://x/1", "Nieuw:https://x/2", "Anders:https://x/1" }),
                "al gezien: meegenomen, een andere site ongemoeid");
            Check.Dat(history.GetFavoriteKeys().Contains("Nieuw:https://x/2") &&
                      history.GetFavorites().Any(f => f.Source == "Nieuw"), "favorieten: sleutel en bron meegenomen");
            Check.Dat(history.GetOutcome(z.Id).All(l => l.Source == "Nieuw"), "bewaarde resultaten: meegenomen");

            var terug = history.GetAll().Single(x => x.Id == z.Id);
            Check.Dat(terug.SiteSettings.Single().Site == "Nieuw" && terug.LastErrors.ContainsKey("Nieuw") &&
                      terug.FailureStreaks.ContainsKey("Nieuw") && terug.LastCounts.GetValueOrDefault("Nieuw") == 30,
                "de zoekopdracht: site, fouten, reeks en ijkpunt meegenomen");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Meldingen: eerlijk zeggen of er iets vertrok");
        {
            var instellingen = AppSettings.Current.Notify;
            instellingen.Tray = true;
            instellingen.Telegram = false;
            instellingen.Email = false;

            var z = new SavedSearch { Query = "melding" };
            var nieuw = new[] { new Listing { Source = "Proefsite", Title = "Plaat", Url = "https://x/1" } };

            Notifier.ShowTrayBalloon = null;
            Check.Dat(!await Notifier.NotifyNewAsync(z, nieuw), "enkel het systeemvak, zonder pictogram: niet verstuurd");

            var getoond = 0;
            Notifier.ShowTrayBalloon = (_, _) => getoond++;
            Check.Dat(await Notifier.NotifyNewAsync(z, nieuw) && getoond == 1, "met pictogram: verstuurd");

            instellingen.Tray = false;
            Check.Dat(await Notifier.NotifyNewAsync(z, nieuw), "geen kanaal ingesteld: geen fout");

            Notifier.ShowTrayBalloon = null;
            instellingen.Tray = true;
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Meldingen: een link met een aanhalingsteken blijft heel");
        {
            // Een " sloot vroeger het href-attribuut af, en dan weigert Telegram het hele
            // bericht. Nagekeken zoals een lezer het doet: de HTML ontleden en de link
            // teruglezen. Met de oude Escape kwam er "https://x/zoek?q=" terug.
            const string url = "https://x/zoek?q=\"12 inch\"&p=2";
            var plaat = new Listing { Source = "Proefsite", Title = "12\" plaat <nieuw>", Url = url };
            var parser = new AngleSharp.Html.Parser.HtmlParser();

            foreach (var (naam, html) in new[]
            {
                ("e-mail", Notifier.MailTekst(new SavedSearch { Query = "plaat" }, new[] { plaat })),
                ("Telegram", Notifier.TelegramTekst(new[] { plaat })),
                ("bijschrift bij een foto", Notifier.Bijschrift(plaat))
            })
            {
                var a = parser.ParseDocument(html).QuerySelector("a");
                Check.Dat(a?.GetAttribute("href") == url && a.Attributes.Length == 1,
                    $"{naam}: de link komt ongeschonden terug, zonder losse stukken als attribuut");
            }

            var titel = parser.ParseDocument(Notifier.TelegramTekst(new[] { plaat })).QuerySelector("a")?.TextContent;
            Check.Dat(titel == plaat.Title, "Telegram: de titel met \" en < erin ook");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Telegram: een lang bericht wordt nooit midden in de HTML afgeknipt");
        {
            // Wat Telegram aanvaardt: enkel <b>, <i> en <a href="...">, elk gesloten, geen losse <,
            // en enkel de vier namen die Telegram kent. Anders weigert het het hele bericht.
            static bool Geldig(string html)
            {
                var tags = System.Text.RegularExpressions.Regex.Matches(html, "<[^>]*>").Select(m => m.Value).ToList();
                if (html.Count(c => c == '<') != tags.Count || html.Count(c => c == '>') != tags.Count) return false;
                if (tags.Any(t => !System.Text.RegularExpressions.Regex.IsMatch(t, "^(</?[bi]>|<a href=\"[^\"]*\">|</a>)$")))
                    return false;

                foreach (var naam in new[] { "b", "i", "a" })
                    if (tags.Count(t => t == $"<{naam}>" || t.StartsWith($"<{naam} ")) != tags.Count(t => t == $"</{naam}>"))
                        return false;

                return !System.Text.RegularExpressions.Regex.IsMatch(html, "&(?!amp;|lt;|gt;|quot;)");
            }

            var parser = new AngleSharp.Html.Parser.HtmlParser();

            // Vijftien zoekertjes met een link van duizend tekens, zoals een lange link van eBay.
            var lang ="https://www.ebay.be/itm/1?_skw=cd&hash=" + new string('x', 1000);
            var lijst = Enumerable.Range(1, 15).Select(i => new Listing
            {
                Source = "eBay", Title = $"Marantz CD6006 & afstandsbediening {i}", Price = 100 + i, Url = lang + i
            }).ToList();

            const string kop = "Vindioo: 15 nieuwe resultaten voor 'Cd speler'";
            var bericht = Notifier.TelegramBericht(kop, Notifier.TelegramTekst(lijst, Notifier.TelegramBerichtMaximum - kop.Length - 2));
            var links = parser.ParseDocument(bericht).QuerySelectorAll("a").Select(a => a.GetAttribute("href")).ToList();

            var oud = bericht.Length > 4000 ? bericht[..4000] + "\n<i>(afgekapt)</i>" : bericht;
            Check.Dat(!Geldig(oud), $"zo knipte het vroeger: op 4000 tekens HTML ({bericht.Length}), en dat weigert Telegram");

            Check.Dat(Geldig(bericht) && links.Count == 15 && links.Select((h, i) => h == lang + (i + 1)).All(x => x),
                $"nu: alle 15, elke link volledig ({Notifier.ZichtbareLengte(bericht)} zichtbare tekens)");
            Check.Dat(!bericht.Contains("en nog") && !bericht.Contains("afgekapt"), "... zonder 'en nog' of 'afgekapt'");

            // Titels van 400 tekens: ingekort, als tekst, voor ze HTML worden.
            var lange = lijst.Select(l => new Listing
            {
                Source = l.Source, Title = new string('é', 399) + "&", Price = l.Price, Url = l.Url
            }).ToList();
            var ingekort = Notifier.TelegramBericht(kop, Notifier.TelegramTekst(lange));
            var titels = parser.ParseDocument(ingekort).QuerySelectorAll("a").Select(a => a.TextContent).ToList();
            Check.Dat(Geldig(ingekort) && titels.Count > 0 && titels.All(t => t.Length <= 200 && t.EndsWith('…')),
                $"titels van 400 tekens: ingekort tot 200, met een beletselteken ({titels.Count} passen)");

            // Weinig ruimte: hele zoekertjes, en eerlijk hoeveel er nog zijn.
            var krap = Notifier.TelegramTekst(lijst, 500);
            var getoond = parser.ParseDocument(krap).QuerySelectorAll("a").Length;
            Check.Dat(Geldig(krap) && getoond is > 0 and < 15 && krap.Contains($"en nog {15 - getoond}...") &&
                      Notifier.ZichtbareLengte(krap) <= 500,
                $"ruimte voor 500 tekens: {getoond} hele zoekertjes en 'en nog {15 - getoond}...'");

            // Het vangnet: honderd regels die elk op zich geldig zijn.
            var regels = string.Join("\n", Enumerable.Range(1, 100).Select(i => $"• <b>regel {i}</b> " + new string('x', 80) + " &amp; meer"));
            var geknipt = Notifier.TelegramBericht("Proef", regels);
            Check.Dat(Geldig(geknipt) && geknipt.EndsWith("<i>(afgekapt)</i>") &&
                      Notifier.ZichtbareLengte(geknipt) <= Notifier.TelegramBerichtMaximum,
                $"het vangnet knipt tussen regels ({Notifier.ZichtbareLengte(geknipt)} zichtbare tekens)");

            var eenRegel = Notifier.TelegramBericht("", "<b>" + new string('a', 5000) + "</b>");
            Check.Dat(Geldig(eenRegel) && Notifier.ZichtbareLengte(eenRegel) <= Notifier.TelegramBerichtMaximum,
                "één regel die op zich al te lang is: als gewone tekst, ingekort");

            // Het bijschrift bij een foto: een titel van 2000 en een link van 1500 tekens.
            var foto = new Listing
            {
                Source = "eBay", Title = new string('t', 2000), Price = 5, Location = "Gent", Url = lang + new string('y', 500)
            };
            var bijschrift = Notifier.Bijschrift(foto);
            Check.Dat(Geldig(bijschrift) && Notifier.ZichtbareLengte(bijschrift) <= Notifier.TelegramBijschriftMaximum &&
                      parser.ParseDocument(bijschrift).QuerySelector("a")?.GetAttribute("href") == foto.Url,
                $"bijschrift: de titel ingekort, de link volledig ({Notifier.ZichtbareLengte(bijschrift)} zichtbare tekens)");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Instellingen: wachtwoord en token beschermd door Windows");
        {
            const string wachtwoord = "proef-wachtwoord-123";
            const string token = "1234567:AAproef-token";
            var pad = AppPaths.SettingsFile;
            string B64(string t) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(t));
            int Beschermd(string inhoud) => System.Text.RegularExpressions.Regex.Matches(inhoud, "\"dpapi:").Count;
            bool Leesbaar(string inhoud) =>
                inhoud.Contains(wachtwoord) || inhoud.Contains(B64(wachtwoord)) ||
                inhoud.Contains(token) || inhoud.Contains(B64(token));

            // Een ander vinkje mag intussen niet veranderen: dat bewijst dat de rest gewoon meegaat.
            AppSettings.Current.PageSize = 150;
            AppSettings.Current.Notify.SmtpPassword = wachtwoord;
            AppSettings.Current.Notify.TelegramToken = token;
            AppSettings.Current.Save();

            var inhoud = File.ReadAllText(pad);
            Check.Dat(!Leesbaar(inhoud), "in het bestand staat geen van beide leesbaar, ook niet als base64");
            Check.Dat(Beschermd(inhoud) == 2, "allebei beschermd door Windows (dpapi:)");
            Check.Dat(AppSettings.Current.Notify.SmtpPassword == wachtwoord && AppSettings.Current.Notify.TelegramToken == token,
                "in het geheugen blijven ze bruikbaar na het bewaren");

            AppSettings.Load();
            Check.Dat(AppSettings.Current.Notify.SmtpPassword == wachtwoord && AppSettings.Current.Notify.TelegramToken == token &&
                      AppSettings.Current.PageSize == 150,
                "weer ingelezen: dezelfde waarden, en de rest van de instellingen ook");

            // Een bestand van voor 22 september 2026: het wachtwoord als base64, het token leesbaar.
            void Zet(string wat, string waarde)
            {
                var boom = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(pad))!;
                boom["Notify"]![wat] = waarde;
                File.WriteAllText(pad, boom.ToJsonString());
            }

            Zet("SmtpPassword", "b64:" + B64(wachtwoord));
            Zet("TelegramToken", token);
            AppSettings.Load();
            inhoud = File.ReadAllText(pad);
            Check.Dat(AppSettings.Current.Notify.SmtpPassword == wachtwoord && AppSettings.Current.Notify.TelegramToken == token,
                "een oud bestand (b64: en leesbaar) wordt gewoon gelezen");
            Check.Dat(!Leesbaar(inhoud) && Beschermd(inhoud) == 2, "... en meteen herschreven, beschermd");

            // Een oudere Vindioo las de beschermde vorm als wachtwoord en pakte ze in als b64:.
            var beschermd = System.Text.Json.Nodes.JsonNode.Parse(inhoud)!["Notify"]!["SmtpPassword"]!.GetValue<string>();
            Zet("SmtpPassword", "b64:" + B64(beschermd));
            AppSettings.Load();
            Check.Dat(AppSettings.Current.Notify.SmtpPassword == wachtwoord && Beschermd(File.ReadAllText(pad)) == 2,
                "door een oudere Vindioo nog eens ingepakt: toch het juiste wachtwoord, en weer beschermd");

            // Beschermd voor een ander account of een andere pc: niet te openen. Hier nagebootst
            // met iets wat DPAPI niet herkent; Windows antwoordt daar op dezelfde manier op.
            var vreemd = "dpapi:" + B64("van een andere pc");
            Zet("SmtpPassword", vreemd);
            AppSettings.Load();
            Check.Dat(AppSettings.Current.Notify.SmtpPassword == "" && AppSettings.Current.Notify.TelegramToken == token,
                "niet te openen: het wachtwoord is leeg, het token werkt nog");

            AppSettings.Current.PageSize = 200;
            AppSettings.Current.Save();
            Check.Dat(File.ReadAllText(pad).Contains(vreemd), "een ander vinkje bewaren wist het onleesbare wachtwoord niet");

            AppSettings.Current.Notify.SmtpPassword = "nieuw-wachtwoord";
            AppSettings.Current.Save();
            inhoud = File.ReadAllText(pad);
            Check.Dat(!inhoud.Contains(vreemd) && Beschermd(inhoud) == 2 && !inhoud.Contains("nieuw-wachtwoord"),
                "een nieuw ingevuld wachtwoord vervangt het, beschermd");

            // Opruimen: de controles hierna verwachten geen kanalen met geheimen.
            AppSettings.Current.Notify.SmtpPassword = "";
            AppSettings.Current.Notify.TelegramToken = "";
            AppSettings.Current.PageSize = 100;
            AppSettings.Current.Save();
        }

        // ---------------------------------------------------------------------------
        Check.Groep("E-mail: nooit een wachtwoord over een onversleutelde verbinding");
        {
            using var mailserver = new NepMailserver();

            var instellingen = new NotifySettings
            {
                Email = true,
                SmtpHost = "127.0.0.1",
                SmtpPort = mailserver.Poort,
                SmtpSsl = false,                 // precies het geval dat misging
                SmtpUser = "jan.peeters@voorbeeld.be",
                SmtpPassword = "geheim-wachtwoord",
                MailTo = "jan.peeters@voorbeeld.be"
            };

            Exception? fout = null;
            try { await Notifier.SendEmailAsync(instellingen, "proef", "<p>proef</p>"); }
            catch (Exception ex) { fout = ex; }

            Check.Dat(fout is not null, $"zonder versleuteling wordt er niet verstuurd ({fout?.GetType().Name})");

            Check.Dat(fout?.Message.Contains("niet versleuteld") == true &&
                      fout.Message.Contains("SSL/TLS gebruiken"),
                "en de melding zegt wat je eraan doet");

            // Dit is de kern: de server heeft het wachtwoord nooit gezien.
            var gezien = mailserver.Gezien;

            Check.Dat(!gezien.Any(r => r.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)),
                $"de server kreeg geen AUTH te zien ({gezien.Count} regels: {string.Join(" | ", gezien)})");

            // LET OP bij het lezen hiervan: AUTH stuurt het wachtwoord als base64, en dat is
            // geen versleuteling maar wel een andere tekst. Zoeken naar de letterlijke tekst
            // zei bij de tegenproef doodleuk OK terwijl het wachtwoord gewoon meeging - dus
            // wordt er hier eerst ontcijferd. Een controle die te makkelijk slaagt, is erger
            // dan geen controle: ze geeft rust die er niet is.
            var ontcijferd = new List<string>();

            foreach (var stuk in gezien.SelectMany(r => r.Split(' ')))
            {
                try { ontcijferd.Add(Encoding.UTF8.GetString(Convert.FromBase64String(stuk))); }
                catch (FormatException) { /* gewoon tekst, geen base64 */ }
            }

            Check.Dat(!gezien.Concat(ontcijferd).Any(r => r.Contains("geheim-wachtwoord")),
                "en het wachtwoord staat in niets van wat er verstuurd is, ook niet als base64");

            // Zonder gebruikersnaam blijft een eigen relay zonder aanmelding gewoon werken:
            // dan valt er ook niets te lekken.
            instellingen.SmtpUser = "";
            instellingen.SmtpPassword = "";

            Exception? zonder = null;
            try { await Notifier.SendEmailAsync(instellingen, "proef", "<p>proef</p>"); }
            catch (Exception ex) { zonder = ex; }

            Check.Dat(zonder is null || !zonder.Message.Contains("niet versleuteld"),
                $"een relay zonder aanmelding wordt niet tegengehouden ({zonder?.Message[..Math.Min(40, zonder.Message.Length)]})");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("De API-sleutel staat beschermd in het bestand, niet in de omgeving");
        {
            var vorige = AppSettings.Current.ApiKey;
            var vorigeOmgeving = Environment.GetEnvironmentVariable(AppSettings.ApiKeyVariable);

            try
            {
                // Zo ziet een echte sleutel eruit; de waarde zelf doet er niet toe.
                const string sleutel = "sk-ant-api03-proefsleutel-NIET-ECHT";

                AppSettings.Current.ApiKey = sleutel;
                Environment.SetEnvironmentVariable(AppSettings.ApiKeyVariable, null);
                AppSettings.Current.Save();

                var ruw = File.ReadAllText(Path.Combine(AppPaths.Folder, "instellingen.json"));

                Check.Dat(!ruw.Contains(sleutel),
                    "de sleutel staat niet leesbaar in instellingen.json");

                Check.Dat(ruw.Contains("dpapi:"),
                    "hij staat er beschermd door Windows in");

                // En hij komt er ook weer uit.
                AppSettings.Current.ApiKey = "";
                AppSettings.Load();

                Check.Dat(AppSettings.Current.ApiKey == sleutel,
                    "en hij komt er ongeschonden weer uit");

                Check.Dat(AppSettings.ApiKeyInUse == sleutel,
                    "de analyse krijgt die sleutel");

                // De terugval blijft bestaan: wie hem zelf in de omgeving zet, werkt gewoon
                // verder - een wegwerpprojectje bijvoorbeeld.
                AppSettings.Current.ApiKey = "";
                Environment.SetEnvironmentVariable(AppSettings.ApiKeyVariable, "sk-ant-uit-de-omgeving");

                Check.Dat(AppSettings.ApiKeyInUse == "sk-ant-uit-de-omgeving",
                    "zonder bewaarde sleutel telt de omgevingsvariabele nog");

                // Maar de bewaarde wint, want die is de bedoeling.
                AppSettings.Current.ApiKey = sleutel;

                Check.Dat(AppSettings.ApiKeyInUse == sleutel,
                    "staat er een bewaarde, dan wint die");

                // En de verhuis: stond hij enkel in de omgeving, dan neemt Load hem over. Zo
                // hoeft niemand hem opnieuw op te zoeken na het bijwerken.
                AppSettings.Current.ApiKey = "";
                AppSettings.Current.Save();
                Environment.SetEnvironmentVariable(AppSettings.ApiKeyVariable, "sk-ant-verhuisd");
                AppSettings.Load();

                Check.Dat(AppSettings.Current.ApiKey == "sk-ant-verhuisd",
                    "een sleutel die enkel in de omgeving stond, verhuist naar het bestand");

                var na = File.ReadAllText(Path.Combine(AppPaths.Folder, "instellingen.json"));
                Check.Dat(!na.Contains("sk-ant-verhuisd"),
                    "en staat daar meteen beschermd in");
            }
            finally
            {
                AppSettings.Current.ApiKey = vorige;
                Environment.SetEnvironmentVariable(AppSettings.ApiKeyVariable, vorigeOmgeving);
                AppSettings.Current.Save();
            }
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Sites importeren: zeggen welke vervangen werden");
        {
            var map = Path.Combine(AppPaths.Folder, "import-proef");
            Directory.CreateDirectory(map);

            var opties = new JsonSerializerOptions { WriteIndented = true };

            // Een gewoon https-adres, want sinds 1 oktober 2026 weigert het importeren een
            // bestand dat naar een privé-adres wijst - en de proefsite draait op 127.0.0.1.
            // Deze controle gaat over "welke sites werden vervangen" en haalt niets op, dus
            // het adres doet er verder niet toe. Zie ImportChecks voor de regel zelf.
            SiteDefinition Gedeeld(string naam)
            {
                var def = site.Site(naam);
                def.BaseUrl = "https://www.voorbeeld.be";
                def.SearchUrlTemplate = "https://www.voorbeeld.be/q/{query}/";
                return def;
            }

            File.WriteAllText(Path.Combine(map, "proefsite.json"), JsonSerializer.Serialize(Gedeeld("Proefsite"), opties));
            File.WriteAllText(Path.Combine(map, "nieuwe.json"), JsonSerializer.Serialize(Gedeeld("Nieuwe site"), opties));
            File.WriteAllText(Path.Combine(map, "kapot.json"), "{ dit is geen json");

            var (aantal, mislukt, vervangen) = store.ImportFolder(map);

            // "mislukt" draagt nu ook de reden mee, zodat het scherm niet enkel een
            // bestandsnaam toont: "kapot.json (gaf iets anders terug dan ...)".
            Check.Dat(aantal == 2 && mislukt.Count == 1 && mislukt[0].StartsWith("kapot.json")
                      && vervangen.SequenceEqual(new[] { "Proefsite" }),
                $"2 geïmporteerd, Proefsite vervangen, kapot.json mislukt ({aantal}; {string.Join(",", vervangen)}; {string.Join(",", mislukt)})");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Alle sites exporteren: een reservekopie die weer in te lezen is");
        {
            var doel = Path.Combine(AppPaths.Folder, "export-proef");
            Directory.CreateDirectory(doel);

            // Ook een onleesbaar sitebestand hoort in de kopie: anders ben je het stil kwijt.
            var stuk = Path.Combine(SiteStore.Location, "export-stuk.json");
            File.WriteAllText(stuk, "{ dit is geen json");

            try
            {
                Dictionary<string, string> Inhoud(string map) => Directory.GetFiles(map, "*.json")
                    .ToDictionary(f => Path.GetFileName(f), f => File.ReadAllText(f));

                var origineel = Inhoud(SiteStore.Location);
                var (aantal, map) = store.ExportAll(doel);
                var kopie = Inhoud(map);

                Check.Dat(aantal > 1 && aantal == origineel.Count && kopie.Count == aantal
                          && origineel.All(o => kopie.TryGetValue(o.Key, out var k) && k == o.Value),
                    $"elk sitebestand staat er ongewijzigd in, ook een onleesbaar ({aantal})");

                // Twee keer op dezelfde dag: de eerste kopie moet blijven zoals ze was.
                var merk = Path.Combine(map, "export-stuk.json");
                File.WriteAllText(merk, "eerste kopie");
                var (_, tweede) = store.ExportAll(doel);

                Check.Dat(tweede != map && File.ReadAllText(merk) == "eerste kopie",
                    $"een tweede export overschrijft de eerste niet ({Path.GetFileName(tweede)})");

                // En terug: "Importeren uit map" vindt in de kopie dezelfde bestanden.
                Check.Dat(SiteStore.Bestanden(tweede).Select(Path.GetFileName).ToHashSet()
                              .SetEquals(origineel.Keys),
                    "importeren uit map vindt al die bestanden terug");
            }
            finally
            {
                File.Delete(stuk);
            }
        }

        // ---------------------------------------------------------------------------
        Check.Groep("De gegevensmap verhuist mee bij een hernoeming");
        {
            // De stilste fout die deze app kan maken: de app hernoemen, de gegevensmap niet
            // meenemen, en leeg opstarten. Geen foutmelding - gewoon geen sites, geen
            // zoekopdrachten, geen favorieten, terwijl alles nog op schijf staat.
            //
            // Dit is twee keer gebeurd in de geschiedenis van deze app (Zoekhulp -> Zentrix ->
            // Vindioo) en was tot 3 oktober 2026 NOOIT nagemeten: AppPaths las %APPDATA%
            // rechtstreeks, en de controles zetten VINDIOO_DATA, waardoor ze juist langs de
            // verhuizing heen liepen. Daarom neemt Kies() de wortel als invoer.
            string Wortel(params string[] mappen)
            {
                var wortel = Path.Combine(AppPaths.Folder, "verhuis", Guid.NewGuid().ToString("N")[..8]);

                foreach (var naam in mappen)
                {
                    Directory.CreateDirectory(Path.Combine(wortel, naam, "sites"));
                    File.WriteAllText(Path.Combine(wortel, naam, "sites", "x.json"), "{}");
                }

                return wortel;
            }

            // Alleen de map van de vorige naam: die verhuist.
            var vanZentrix = Wortel("Zentrix");
            var uit = AppPaths.Kies(vanZentrix, out var verslag);

            Check.Dat(uit == Path.Combine(vanZentrix, "Vindioo") && Directory.Exists(uit),
                $"een map van de vorige naam verhuist mee ({Path.GetFileName(uit)})");

            Check.Dat(File.Exists(Path.Combine(uit, "sites", "x.json")),
                "en alles wat erin stond, staat er nog");

            Check.Dat(!Directory.Exists(Path.Combine(vanZentrix, "Zentrix")),
                "de oude map blijft niet als lege dubbel achter");

            Check.Dat(verslag.Contains("verhuisd"), $"en het wordt gemeld ({verslag})");

            // Twee hernoemingen overgeslagen: de oudste map telt óók nog mee.
            var vanZoekhulp = Wortel("Zoekhulp");
            Check.Dat(AppPaths.Kies(vanZoekhulp, out _) == Path.Combine(vanZoekhulp, "Vindioo") &&
                      File.Exists(Path.Combine(vanZoekhulp, "Vindioo", "sites", "x.json")),
                "wie twee hernoemingen oversloeg, vindt zijn gegevens evengoed terug");

            // Staan ze er allebei, dan wint de NIEUWSTE. Een map "Zoekhulp" is dan een leeg
            // restant; die van Zentrix draagt de verse gegevens.
            var allebei = Wortel("Zentrix", "Zoekhulp");
            File.WriteAllText(Path.Combine(allebei, "Zentrix", "wie.txt"), "zentrix");
            File.WriteAllText(Path.Combine(allebei, "Zoekhulp", "wie.txt"), "zoekhulp");

            AppPaths.Kies(allebei, out _);

            Check.Dat(File.ReadAllText(Path.Combine(allebei, "Vindioo", "wie.txt")) == "zentrix",
                "staan er twee oude mappen, dan verhuist de nieuwste");

            Check.Dat(Directory.Exists(Path.Combine(allebei, "Zoekhulp")),
                "en de oudste blijft onaangeroerd staan in plaats van overschreven te worden");

            // Al verhuisd: niets doen. Zonder deze regel zou een achtergebleven oude map bij
            // een volgende start over de nieuwe heen gaan.
            var alKlaar = Wortel("Vindioo", "Zentrix");
            File.WriteAllText(Path.Combine(alKlaar, "Vindioo", "wie.txt"), "nieuw");
            File.WriteAllText(Path.Combine(alKlaar, "Zentrix", "wie.txt"), "oud");

            AppPaths.Kies(alKlaar, out var stil);

            Check.Dat(File.ReadAllText(Path.Combine(alKlaar, "Vindioo", "wie.txt")) == "nieuw",
                "een bestaande nieuwe map wordt NIET overschreven door een oude");

            Check.Dat(stil.Length == 0, $"en dan valt er niets te melden ('{stil}')");

            // Een verse installatie: gewoon aanmaken, zonder verhaal.
            var vers = Wortel();
            Check.Dat(AppPaths.Kies(vers, out var geenVerslag) == Path.Combine(vers, "Vindioo") &&
                      geenVerslag.Length == 0,
                "een nieuwe installatie krijgt gewoon een lege map");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("De postcode van de gebruiker hoort niet in het logboek");
        {
            // Stil in een andere betekenis: hier gaat er niets stuk, er lekt iets. De app
            // schrijft de volledige zoek-URL weg, verwijst bij een fout zélf naar het
            // logboek, en Vindioo is een openbare repo die issues uitnodigt. De eerste die
            // zijn logboek in een issue plakt, geeft bij benadering zijn woonplaats weg.
            //
            // Gemeten op 4 oktober 2026 in een echt logboek van 12 105 regels: negen regels
            // droegen een postcode of een Duitse zip.
            const string tweedehands =
                "https://www.2dehands.be/lrp/api/search?query=matras&postcode=9999&distanceMeters=25000&limit=30";

            var schoon = Log.Url(tweedehands);

            Check.Dat(!schoon.Contains("9999") && !schoon.Contains("25000"),
                $"de postcode en de straal gaan eruit ('{schoon}')");

            Check.Dat(schoon.Contains("postcode=") && schoon.Contains("distanceMeters="),
                "maar de NAMEN blijven staan - dat er een postcode in stond, is zelf nuttig");

            Check.Dat(schoon.Contains("query=matras") && schoon.Contains("limit=30"),
                "en de rest van de URL blijft ongemoeid, anders is hij niet meer na te spelen");

            var duits = Log.Url("https://www.kleinanzeigen.de/s-suche?keyword=matratze&zip=10115&zipr=50");

            Check.Dat(!duits.Contains("10115") && !duits.Contains("zipr=50"),
                $"ook de Duitse zip en zijn straal ('{duits}')");

            // GEEN algemene cijferregel: van de 22 URL's met een lang getal in hun pad waren
            // het er 22 een zoekertje-id. Die maskeren sloopt juist wat je nodig hebt om een
            // fout na te spelen.
            const string zoekertje = "https://benl.ebay.be/itm/128096739486";

            Check.Dat(Log.Url(zoekertje) == zoekertje,
                "een zoekertje-id blijft volledig staan");

            Check.Dat(Log.Url("https://www.catawiki.com/nl/l/104894297-teac-lenco-hifi-set")
                      == "https://www.catawiki.com/nl/l/104894297-teac-lenco-hifi-set",
                "en een kavelnummer in een link ook");

            // WEL als het getal uit het SJABLOON van de site komt. Het nummer hieronder is
            // met opzet onmogelijk (enkel negens): dit bestand staat in de openbare repo: dan is het een instelling
            // en geen zoekertje. Facebook draagt zijn regionummer in het pad, en dat benadert
            // een woonplaats - het is de reden dat vindioo-sites privé staat.
            const string sjabloon = "https://www.facebook.com/marketplace/999999999999999/search/?query={query}";
            var fb = Log.Url("https://www.facebook.com/marketplace/999999999999999/search/?query=matras", sjabloon);

            Check.Dat(!fb.Contains("999999999999999"),
                $"een regionummer uit het sjabloon gaat eruit ('{fb}')");

            Check.Dat(fb.Contains("query=matras"), "en de zoekterm blijft wel staan");

            Check.Dat(Log.Url(zoekertje, sjabloon) == zoekertje,
                "maar een zoekertje-id dat NIET in het sjabloon staat, blijft - ook mét sjabloon");

            Check.Dat(Log.Url("") == "" && Log.Url("geen url") == "geen url",
                "en een lege of rare waarde geeft gewoon zichzelf terug");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Stil falen: geen enkele logregel zet een volledig adres onvermomd weg");
        {
            // Log.Url hierboven werkt, maar een maskeerder helpt alleen op de plaatsen waar hij
            // ook echt staat. Op 18 oktober 2026 nageteld: van de 89 Log.Write-opdrachten met een
            // interpolatie die een adres kón zijn, waren er zes die er werkelijk een wegschreven
            // zonder masker - drie bij de rechtsklik-favoriet, één bij de site-analyse, één bij
            // Pricewatch en één bij het detailvenster. Een vergeten plaats is niet te zien aan de
            // code die draait, dus leest deze controle de broncode zelf.
            var wortel = Check.Projectmap();

            if (wortel is null)
            {
                Check.Overgeslagen("de projectmap is niet gevonden: de logregels zijn niet nagekeken");
            }
            else
            {
                var opdracht = new System.Text.RegularExpressions.Regex(
                    @"Log\.Write\(.*?\);", System.Text.RegularExpressions.RegexOptions.Singleline);

                var interpolatie = new System.Text.RegularExpressions.Regex(@"\{([^{}]+)\}");

                // Namen die een VOLLEDIG webadres dragen. Met opzet geen algemene regel op alles
                // wat naar een adres ruikt: {beland} en {gevraagd} in GenericSource en in de
                // analyse zijn een Host, en een hostnaam verraadt niets over wie je bent of waar
                // je woont. Wat Log.Url maskeert - een postcode, een straal, een regionummer -
                // zit in de rest van het adres.
                var adresnaam = new System.Text.RegularExpressions.Regex(
                    @"^(url|adres|kandidaat|link|href|volledig|" +
                    @"[A-Za-z_][A-Za-z0-9_]*\.(Url|Adres)|" +
                    @"[A-Za-z_][A-Za-z0-9_]*(Url|Adres))$");

                var bestanden = Directory
                    .EnumerateFiles(wortel, "*.cs", SearchOption.AllDirectories)
                    .Where(p => !p.Contains(@"\bin\") && !p.Contains(@"\obj\") && !p.Contains(@"\tests\"))
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var kaal = new List<string>();

                foreach (var pad in bestanden)
                {
                    var tekst = File.ReadAllText(pad);

                    foreach (System.Text.RegularExpressions.Match m in opdracht.Matches(tekst))
                        foreach (System.Text.RegularExpressions.Match u in interpolatie.Matches(m.Value))
                        {
                            // Wat al door Log.Url gaat, staat er als "Log.Url(url)" en valt dus
                            // vanzelf buiten deze namen: die hebben haakjes.
                            var uitdrukking = u.Groups[1].Value.Trim();
                            if (!adresnaam.IsMatch(uitdrukking)) continue;

                            var regel = tekst[..m.Index].Count(c => c == '\n') + 1;
                            kaal.Add($"{Path.GetFileName(pad)}:{regel} {{{uitdrukking}}}");
                        }
                }

                Check.Dat(bestanden.Count > 30, $"{bestanden.Count} bronbestanden nagekeken");

                Check.Dat(kaal.Count == 0, kaal.Count == 0
                    ? "elke Log.Write met een adres erin gaat door Log.Url"
                    : $"ONVERMOMD: {string.Join("; ", kaal)}");
            }
        }
    }
}

/// <summary>
/// Een mailserver die net genoeg SMTP spreekt om tot het aanmelden te komen, en die elke regel
/// onthoudt die binnenkomt. Hij biedt met opzet GEEN STARTTLS aan: dat is het geval waarin een
/// wachtwoord vroeger leesbaar over de lijn ging.
/// </summary>
public sealed class NepMailserver : IDisposable
{
    private readonly TcpListener _luisteraar;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _gezien = new();

    public int Poort { get; }

    public List<string> Gezien
    {
        get { lock (_gezien) return _gezien.ToList(); }
    }

    public NepMailserver()
    {
        _luisteraar = new TcpListener(IPAddress.Loopback, 0);
        _luisteraar.Start();
        Poort = ((IPEndPoint)_luisteraar.LocalEndpoint).Port;

        _ = Task.Run(LusAsync);
    }

    private async Task LusAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _luisteraar.AcceptTcpClientAsync(_stop.Token); }
            catch { return; }

            _ = Task.Run(() => BehandelAsync(client));
        }
    }

    private async Task BehandelAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var lezer = new StreamReader(stream, Encoding.ASCII);
                var schrijver = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };

                await schrijver.WriteLineAsync("220 nepserver ESMTP");

                while (!_stop.IsCancellationRequested)
                {
                    var regel = await lezer.ReadLineAsync(_stop.Token);
                    if (regel is null) return;

                    lock (_gezien) _gezien.Add(regel);

                    if (regel.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase) ||
                        regel.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                    {
                        // Wel AUTH aanbieden, géén STARTTLS: zo is de verleiding er maximaal.
                        await schrijver.WriteLineAsync("250-nepserver");
                        await schrijver.WriteLineAsync("250 AUTH LOGIN PLAIN");
                    }
                    else if (regel.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
                    {
                        await schrijver.WriteLineAsync("221 tot ziens");
                        return;
                    }
                    else
                    {
                        await schrijver.WriteLineAsync("250 ok");
                    }
                }
            }
            catch
            {
                // Verbinding weg: niets aan te doen.
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _luisteraar.Stop();
    }
}
