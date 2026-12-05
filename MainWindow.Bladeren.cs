using System.Windows;
using System.Windows.Controls;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo;

/// <summary>
/// Bladeren: zonder zoekwoord kijken wat er nieuw is op een site, zoals je dat op de site zelf
/// doet door de pagina's te gaan. Een tabblad in de balk onderaan, naast Zoeken.
///
/// Onderdeel van <see cref="MainWindow"/>; de velden, de constructor en het opstarten staan in
/// MainWindow.xaml.cs.
///
/// <para><b>Waarom het zoekpaneel hergebruikt wordt.</b> De resultaten van bladeren zijn
/// dezelfde zoekertjes als die van zoeken: kaartjes of een lijst, paginaknoppen, filters per
/// site, favorieten, dubbelklikken voor alles van één zoekertje. Dat allemaal een tweede keer
/// bouwen zou twee plaatsen geven die uit elkaar groeien. Enkel de balk erboven ("Bladeren op")
/// is eigen, en de tabstrip toont dan enkel <i>Alles</i> en de site waarop je bladert.</para>
///
/// <para><b>Elk tabblad houdt zijn eigen resultaten.</b> Omdat het paneel gedeeld is, wordt wat
/// er stond bewaard wanneer je wisselt, en teruggezet wanneer je terugkomt
/// (<see cref="Stand"/>). Anders verloor je je zoekresultaten door even te bladeren.</para>
///
/// <para><b>Langs dezelfde zoeklus.</b> <see cref="SearchRunner.RunAsync"/> met
/// <c>bladeren: true</c>: hetzelfde slot als de planner, dezelfde stopknop, dezelfde filters per
/// site. Met een tijdelijke zoekopdracht zonder Id, dus er wordt niets bewaard en niets als
/// "nieuw" gemarkeerd - dat kan pas met een bewaarde bladeropdracht.</para>
/// </summary>
public partial class MainWindow
{
    /// <summary>Hoort het paneel nu bij Bladeren (en niet bij Zoeken)?</summary>
    private bool _bladeren;

    /// <summary>De site waarop gebladerd wordt; null zolang er geen kan.</summary>
    private SiteTab? _bladerTab;

    /// <summary>De keuzeknopjes in de balk, om de gekozen site aan te duiden zonder klik.</summary>
    private readonly List<RadioButton> _bladerChips = new();

    /// <summary>Wat er in het paneel stond, per tabblad. Zie <see cref="Stand"/>.</summary>
    private Stand? _zoekStand;
    private Stand? _bladerStand;

    /// <summary>
    /// Wat er in het gedeelde resultatenpaneel stond: de zoekertjes, en per site haar teller en
    /// haar fout. Genoeg om het paneel terug te zetten zoals het was.
    /// </summary>
    /// <para>De statusregel hoort erbij: zonder bleef "544 zoekertjes van AlleVeilingen" staan
    /// op het tabblad Zoeken, boven een leeg paneel (gezien op 3 december 2026, met het
    /// hoofdscherm buiten beeld opgebouwd).</para>
    private sealed record Stand(List<Listing> Resultaten, Dictionary<SiteTab, (int Aantal, string Fout)> Tabs,
                                int NieuwBovenaan, bool HeeftGezocht, bool EnkelNieuw, string Zoekterm,
                                string Status);

    private Stand NeemStand() => new(
        _results.ToList(),
        _tabs.ToDictionary(t => t, t => (t.ResultCount, t.ErrorText)),
        _nieuwBovenaan, _heeftGezocht, _enkelNieuw, _zoektermVanResultaten,
        StatusText.Text);

    private void ZetStand(Stand? stand)
    {
        _results.Clear();
        _zichtbaar.Clear();
        _pagina = 0;

        foreach (var tab in _tabs)
        {
            // Een tab die er toen niet was (Sites beheren intussen), begint leeg.
            var (aantal, fout) = stand is not null && stand.Tabs.TryGetValue(tab, out var w) ? w : (0, "");
            tab.ResultCount = aantal;
            tab.ErrorText = fout;
        }

        foreach (var listing in stand?.Resultaten ?? new List<Listing>()) _results.Add(listing);

        _nieuwBovenaan = stand?.NieuwBovenaan ?? 0;
        _heeftGezocht = stand?.HeeftGezocht ?? false;
        _enkelNieuw = stand?.EnkelNieuw ?? false;
        _zoektermVanResultaten = stand?.Zoekterm ?? "";
        StatusText.Text = stand?.Status ?? "Klaar.";

        _resultsView.Refresh();
        ToonPagina();
    }

    /// <summary>
    /// De sites die kunnen bladeren, als knopjes in de balk. Opnieuw na Sites beheren, want dan
    /// worden de tabs herbouwd (<see cref="BuildSiteTabs"/>).
    /// </summary>
    private void VulBladerSites()
    {
        var kunnen = _tabs.Where(t => !t.IsAll && t.Def is { } d && (d.CanBrowse() || d.CanBrowseAuctions())).ToList();

        _bladerChips.Clear();
        BrowseSitesList.ItemsSource = kunnen;

        BrowseNone.Visibility = kunnen.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Na het herbouwen zijn het nieuwe tabs: dezelfde site terugvinden op haar Id. De
        // bewaarde standen wijzen nog naar de oude tabs, en die tellers zouden nergens meer
        // terechtkomen - dus die gaan weg.
        //
        // Geen site vooraf kiezen: wie Bladeren opent, kiest eerst zelf waar. Vroeger was dat
        // de eerste site die kon bladeren, en die begon dan meteen op te halen - ook als je
        // enkel even keek wat er onder het tabblad zat (gemeld op 5 december 2026).
        var id = _bladerTab?.Def?.Id;
        _bladerTab = kunnen.FirstOrDefault(t => t.Def!.Id == id);
        _zoekStand = null;
        _bladerStand = null;

        // Het sitebestand kan intussen andere volgordes hebben, of geen veilingen meer.
        _bladerVeiling = null;
        _veilingenStand = null;
        ZetBladerBalk();
    }

    // ---------- kavels of veilingen ----------

    /// <summary>Koos je bij "Toon" voor Veilingen (en niet voor Kavels)?</summary>
    private bool _bladerVeilingen;

    /// <summary>De veiling waarvan nu de kavels getoond worden; null in de lijst met veilingen.</summary>
    private Listing? _bladerVeiling;

    /// <summary>
    /// Wat er in de lijst met veilingen stond toen je er een opende. "Alle veilingen" zet die
    /// terug zonder opnieuw op te halen - vijftien pagina's voor een stap terug zou traag zijn.
    /// </summary>
    private Stand? _veilingenStand;

    /// <summary>Toont het paneel veilingen (of de kavels van één)? Enkel bij een site die het kan.</summary>
    private bool ToontVeilingen => _bladerVeilingen && _bladerTab?.Def?.CanBrowseAuctions() == true;

    /// <summary>
    /// De balk boven het paneel bij wat er gekozen is: "Toon" bij een site met veilingen, de
    /// volgordes enkel bij kavels (de lijst met veilingen staat altijd op sluitingstijd), en in
    /// een veiling de weg terug met haar naam.
    /// </summary>
    private void ZetBladerBalk()
    {
        var metVeilingen = _bladerTab?.Def?.CanBrowseAuctions() == true;

        BrowseShowBar.Visibility = metVeilingen ? Visibility.Visible : Visibility.Collapsed;
        BrowseShowLots.IsChecked = !ToontVeilingen;
        BrowseShowAuctions.IsChecked = ToontVeilingen;

        var inVeiling = ToontVeilingen && _bladerVeiling is not null;
        BrowseAuctionBar.Visibility = inVeiling ? Visibility.Visible : Visibility.Collapsed;
        BrowseAuctionTitle.Text = inVeiling ? $"{_bladerVeiling!.Title} · {_bladerVeiling.LotCountText}" : "";

        VulBladerVolgordes();

        // Welke filters er iets doen, hangt af van kavels, veilingen of één veiling.
        UpdateFilterAvailability();
    }

    private void BrowseShow_Click(object sender, RoutedEventArgs e)
    {
        _bladerVeilingen = ReferenceEquals(sender, BrowseShowAuctions);
        _bladerVeiling = null;
        _veilingenStand = null;

        if (_bladerTab is not null) BladerOpnieuw(_bladerTab);
        else ZetBladerBalk();
    }

    /// <summary>
    /// Dubbelklik op een veiling: haar kavels in hetzelfde paneel. De lijst wordt bewaard om er
    /// zonder ophalen naar terug te gaan - tenzij ze nog aan het laden was: dan is ze half, en
    /// haalt "Alle veilingen" ze opnieuw op.
    /// </summary>
    private void OpenVeiling(Listing veiling)
    {
        if (_bladerTab is null || !ToontVeilingen) return;

        _veilingenStand = _stoppen is null ? NeemStand() : null;
        _bladerVeiling = veiling;
        BladerOpnieuw(_bladerTab);
    }

    /// <summary>Veilingen waarvoor al een andere foto gezocht is: één keer per veiling, ook als het niets gaf.</summary>
    private readonly HashSet<string> _veilingFotoGezocht = new();

    /// <summary>
    /// De foto van een veiling laadde niet (<see cref="Controls.PhotoThumbnail.FotoMislukt"/>).
    /// Dan die van een van haar kavels, als er een is die wel laadt; anders blijft het
    /// merkteken "Geen foto op de site" staan. Enkel voor veilingen: bij een kavel is er
    /// geen andere foto om te nemen.
    /// </summary>
    private async void VeilingFotoMislukt(Listing veiling)
    {
        if (!veiling.IsAuctionGroup || !_veilingFotoGezocht.Add(veiling.Key)) return;

        var def = _store.Sites.FirstOrDefault(s => string.Equals(s.Name, veiling.Source, StringComparison.OrdinalIgnoreCase));
        if (def is null) return;

        try
        {
            var foto = await DetailFetcher.VeilingFotoAsync(veiling, def);

            if (foto is null)
            {
                Log.Write($"veilingfoto: '{veiling.Title}' heeft geen foto, ook niet bij haar kavels");
                return;
            }

            veiling.VervangFoto(foto);
            Log.Write($"veilingfoto: '{veiling.Title}' kreeg de foto van een van haar kavels");
        }
        catch (Exception ex)
        {
            // Vanuit een gebeurtenis (async void): een fout hier mag het scherm niet laten vallen.
            Log.Write($"veilingfoto: '{veiling.Title}' - {ex.Message}");
        }
    }

    /// <summary>Terug naar de lijst met veilingen. Loopt de lijst van de veiling nog, dan stopt die eerst.</summary>
    private async void BrowseBack_Click(object sender, RoutedEventArgs e)
    {
        if (_bladerTab is null) return;

        var vraag = ++_bladerVraag;
        _bladerVeiling = null;

        if (_veilingenStand is not { } stand)
        {
            BladerOpnieuw(_bladerTab);
            return;
        }

        if (!await StopBladerenAsync() || vraag != _bladerVraag) return;

        _veilingenStand = null;
        ZetStand(stand);
        ZetBladerBalk();
        UpdateEmptyHints();
    }

    // ---------- de volgorde ----------

    /// <summary>
    /// De volgorde die je bij Bladeren koos. De site past ze toe, niet de app: zie
    /// <see cref="BrowseOrder"/>. Bewaard in <see cref="AppSettings.BrowseSort"/>.
    /// </summary>
    private ListingSort _bladerVolgorde = ListingSort.Newest;

    /// <summary>
    /// De knopjes met de volgordes van de gekozen site, met de gekozen aangeduid. Kent de site
    /// de gekozen volgorde niet, dan staat haar eerste aan - dezelfde keuze als de motor maakt
    /// (<see cref="SiteDefinition.BrowseOrderFor"/>). Zonder gekozen site geen knopjes: welke
    /// er zijn, hangt van de site af.
    /// </summary>
    private void VulBladerVolgordes()
    {
        BrowseOrderList.Children.Clear();

        // Bij de veilingen kies je geen volgorde: de site zet ze op sluitingstijd.
        if (_bladerTab?.Def is not { } def || ToontVeilingen || !def.CanBrowse())
        {
            BrowseOrderBar.Visibility = Visibility.Collapsed;
            return;
        }

        var aan = def.BrowseOrderFor(_bladerVolgorde).Sort;

        foreach (var keuze in def.BrowseOrderChoices())
        {
            var knop = new RadioButton
            {
                Style = (Style)FindResource("NewOnlyChip"),
                GroupName = "Bladervolgorde",
                Content = VolgordeLabel(keuze.Sort),
                FontSize = 13.5,
                Margin = new Thickness(0, 0, 6, 0),
                Tag = keuze.Sort,
                IsChecked = keuze.Sort == aan,
                ToolTip = $"{_bladerTab.Name} sorteert zelf: zo krijg je {VolgordeZin(keuze.Sort)}, van de hele site."
            };

            knop.Click += BrowseOrder_Click;
            BrowseOrderList.Children.Add(knop);
        }

        BrowseOrderBar.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Een andere volgorde: opnieuw bladeren, want de site moet ze toepassen. Ook een klik op
    /// de volgorde die al aanstaat haalt opnieuw op, net als bij de site. Loopt er nog een
    /// lijst, dan stopt die eerst (<see cref="BladerOpnieuw"/>).
    /// </summary>
    private void BrowseOrder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ListingSort volgorde) return;

        _bladerVolgorde = volgorde;
        AppSettings.Current.BrowseSort = (int)volgorde;
        AppSettings.Current.Save();

        if (_bladerTab is not null) BladerOpnieuw(_bladerTab);
    }

    // ---------- opnieuw beginnen ----------

    /// <summary>De bladerbeurt die nu loopt, om ze te kunnen stoppen als je iets anders kiest.</summary>
    private Task? _bladerTaak;

    /// <summary>
    /// Telt elke vraag om te bladeren. Klik je snel na elkaar op drie volgordes, dan wachten de
    /// eerste twee mee op de beurt die stopt - en daarna begint enkel de laatste.
    /// </summary>
    private int _bladerVraag;

    /// <summary>
    /// Telt elke bladerbeurt die begint. Wat een gestopte beurt nog laat binnenkomen, valt weg:
    /// anders kwamen er kavels van de vorige volgorde tussen die van de nieuwe.
    /// </summary>
    private int _bladerBeurt;

    /// <summary>
    /// Bladeren met wat er nu gekozen is: site, volgorde, filters. Loopt er nog een bladerbeurt,
    /// dan wordt die eerst gestopt, en begint de nieuwe zodra ze echt stil ligt - je hoeft niet
    /// meer zelf te stoppen of te wachten (gevraagd op 5 december 2026: "klikken op een andere
    /// volgorde stopt automatisch de huidige lijst").
    ///
    /// <para>Enkel een bladerbeurt wordt zo onderbroken. Loopt er iets anders op het scherm,
    /// dan blijft dat lopen en zegt de statusregel waarom er niets gebeurt.</para>
    /// </summary>
    private async void BladerOpnieuw(SiteTab tab)
    {
        var vraag = ++_bladerVraag;

        if (!await StopBladerenAsync()) return;

        // Intussen nog eens geklikt: dan begint die klik, niet deze.
        if (vraag != _bladerVraag || _stoppen is not null) return;

        _bladerTaak = RunBrowseAsync(tab);
        await Stil(_bladerTaak);
    }

    /// <summary>
    /// Stopt een lopende bladerbeurt en wacht tot ze echt stil ligt. False als er iets anders
    /// dan bladeren loopt: dat wordt niet onderbroken, en de statusregel zegt waarom er niets
    /// gebeurt.
    /// </summary>
    private async Task<bool> StopBladerenAsync()
    {
        if (_stoppen is null) return true;

        if (_bladerTaak is not { IsCompleted: false } lopend)
        {
            ZetGekozenChip();
            ZetBladerBalk();
            StatusText.Text = "Er loopt nog een zoekopdracht. Wacht tot ze klaar is, of stop ze met de knop bovenaan.";
            return false;
        }

        StatusText.Text = "De vorige lijst stoppen...";
        _stoppen.Cancel();

        await Stil(lopend);
        return true;
    }

    /// <summary>
    /// Wacht op een bladerbeurt zonder dat een fout erin de app laat vallen: dit loopt vanuit
    /// een klik (async void), en daar heeft niemand meer de fout vast. Het stoppen zelf vangt
    /// RunBrowseAsync al op; wat hier nog binnenkomt, gaat naar het logboek.
    /// </summary>
    private static async Task Stil(Task taak)
    {
        try
        {
            await taak;
        }
        catch (Exception ex)
        {
            Log.Write("bladeren: onverwachte fout - " + ex.Message);
        }
    }

    private static string VolgordeLabel(ListingSort volgorde) => volgorde switch
    {
        ListingSort.Newest => "Nieuwste eerst",
        ListingSort.EndingSoonest => "Eindigt eerst",
        ListingSort.PriceAscending => "Laagste prijs",
        ListingSort.PriceDescending => "Hoogste prijs",
        _ => "Zoals de site ze geeft"
    };

    /// <summary>Hoe de volgorde in een zin klinkt, voor de statusregel en de uitleg bij een knopje.</summary>
    private static string VolgordeZin(ListingSort volgorde) => volgorde switch
    {
        ListingSort.Newest => "de nieuwste eerst",
        ListingSort.EndingSoonest => "wat het eerst afloopt bovenaan",
        ListingSort.PriceAscending => "de laagste prijs eerst",
        ListingSort.PriceDescending => "de hoogste prijs eerst",
        _ => "de volgorde van de site"
    };

    /// <summary>
    /// Van Zoeken naar Bladeren of terug. Bewaart wat er in het paneel stond en zet terug wat bij
    /// het andere tabblad hoort; daarna toont de tabstrip enkel wat erbij hoort.
    /// </summary>
    /// <returns>
    /// Of het paneel nu bij het gevraagde tabblad hoort. Niet als er nog iets loopt: dan zouden
    /// de laatste resultaten in de stand van het andere tabblad belanden. Het tabblad springt dan
    /// terug, en de statusregel zegt waarom.
    /// </returns>
    private bool BladerModus(bool aan)
    {
        if (_bladeren == aan) return true;

        if (_stoppen is not null)
        {
            StatusText.Text = "Er loopt nog een zoekopdracht. Wacht tot ze klaar is, of stop ze met de knop bovenaan.";
            (aan ? TabSearch : TabBrowse).IsChecked = true;
            return false;
        }

        // Een beurt van de planner die meeloopt op het scherm, hoort bij Zoeken. Haar resultaten
        // gaan niet verloren: ze worden bewaard, en dubbelklikken bij Zoekopdrachten toont ze.
        _plannerOpScherm = null;

        // De volgorde wisselt mee vóór het terugzetten: bij Bladeren die van de site, bij Zoeken
        // die uit het menu Volgorde (WeergaveVolgorde). Dat menu is bij Bladeren weg; de
        // volgorde kies je daar in de balk erboven.
        if (aan)
        {
            _zoekStand = NeemStand();
            _bladeren = true;
            PasSorteringToe();
            ZetStand(_bladerStand);
        }
        else
        {
            _bladerStand = NeemStand();
            _bladeren = false;
            PasSorteringToe();
            ZetStand(_zoekStand);
        }

        SortButton.Visibility = aan ? Visibility.Collapsed : Visibility.Visible;
        _chooser.IsVisible = !aan;
        _tabsView.Refresh();

        if (aan)
        {
            // Er wordt niets vanzelf opgehaald: het paneel toont wat er de vorige keer stond,
            // of vraagt een site te kiezen. Pas een klik op een site bladert.
            ZetGekozenChip();
            SetActiveTab(_bladerTab ?? _tabs.FirstOrDefault(t => t.IsAll));
        }
        else
        {
            // Bij Zoeken staat enkel wat meezoekt in de strip; de bladersite misschien niet.
            if (_active is { IsAll: false, IsEnabled: false })
                SetActiveTab(_tabs.FirstOrDefault(t => t.IsAll));
        }

        UpdateChooserLabel();
        UpdateTabFrame();
        UpdateEmptyHints();

        // Bij Zoeken gelden de filterknoppen weer gewoon; bij Bladeren hangt het af van wat er staat.
        UpdateFilterAvailability();
        return true;
    }

    private void BrowseChip_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton knop) return;

        if (!_bladerChips.Contains(knop)) _bladerChips.Add(knop);
        knop.IsChecked = ReferenceEquals(knop.DataContext, _bladerTab);
    }

    /// <summary>Duidt de site aan waarop gebladerd wordt, ook als er niet op geklikt werd.</summary>
    private void ZetGekozenChip()
    {
        foreach (var knop in _bladerChips) knop.IsChecked = ReferenceEquals(knop.DataContext, _bladerTab);
    }

    private void BrowseSite_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SiteTab tab) return;

        // Een andere site: een veiling van de vorige hoort daar niet bij.
        if (!ReferenceEquals(tab, _bladerTab))
        {
            _bladerVeiling = null;
            _veilingenStand = null;
        }

        // Loopt er al een lijst, dan stopt die eerst; zie BladerOpnieuw.
        BladerOpnieuw(tab);
    }

    /// <summary>
    /// Bladeren op één site: de nieuwste eerst, in het paneel eronder. Dezelfde opbouw als
    /// <see cref="RunSearchAsync"/> - slot, stopknop, tonen - maar zonder zoekterm, zonder
    /// <i>Recent</i> en zonder bewaarde zoekopdracht.
    /// </summary>
    private async Task RunBrowseAsync(SiteTab tab)
    {
        if (_stoppen is not null) return;

        _bladerTab = tab;
        ZetGekozenChip();
        _tabsView.Refresh();
        SetActiveTab(tab);

        // Wat de site echt doet: kent ze de gekozen volgorde niet, dan haar eerste.
        var volgorde = tab.Def?.BrowseOrderFor(_bladerVolgorde).Sort ?? ListingSort.Newest;

        // Wat een vorige, gestopte beurt nog aflevert, hoort niet in deze lijst.
        var beurt = ++_bladerBeurt;

        // Kavels, de veilingen, of de kavels van één veiling.
        var veiling = ToontVeilingen ? _bladerVeiling : null;
        var vraag = new BrowseRequest
        {
            Sort = volgorde,
            Auctions = ToontVeilingen && veiling is null,
            AuctionUrl = veiling?.Url ?? ""
        };
        ZetBladerBalk();

        _heeftGezocht = true;
        _zoektHandmatig = true;
        Spinner.Visibility = Visibility.Visible;
        StatusText.Text = vraag.Auctions ? $"De veilingen van {tab.Name} ophalen..."
                        : veiling is not null ? $"De kavels van '{Kort(veiling.Title)}' ophalen..."
                        : $"Bladeren op {tab.Name}...";

        _stoppen = new CancellationTokenSource();
        var stop = _stoppen.Token;
        SearchButton.Tag = "stop";

        if (SearchRunner.Gate.CurrentCount == 0)
            StatusText.Text = "Wachten tot de zoekopdracht op de achtergrond klaar is...";

        try
        {
            await SearchRunner.Gate.WaitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Gestopt; er was nog niets opgehaald.";
            ZoekenGedaan();
            return;
        }

        try
        {
            _enkelNieuw = false;
            _results.Clear();
            _zichtbaar.Clear();
            _pagina = 0;
            _nieuwBovenaan = 0;

            foreach (var t in _tabs)
            {
                t.ResultCount = 0;
                t.ErrorText = "";
            }

            // Geen zoekwoord, dus "Enkel in de titel" heeft niets om op te zeven.
            _zoektermVanResultaten = "";

            // De site met haar eigen filters (provincie, veilinghuis, prijs), ook als ze bij
            // Zoeken niet aangevinkt staat.
            var setting = SiteSetting.FromTab(tab);
            setting.Enabled = true;

            var opdracht = new SavedSearch { Query = "", SiteSettings = new List<SiteSetting> { setting } };

            try
            {
                var outcome = await _runner.RunAsync(
                    opdracht,
                    markSeen: false,
                    status: new DirecteMelder(tekst => StatusText.Text = tekst),
                    delivered: lading =>
                    {
                        if (beurt != _bladerBeurt) return;

                        // Op de pagina van een veiling staat bij de kavels geen plaats: die
                        // hoort bij de veiling. Dan die van de veiling, zoals op haar kaart.
                        if (veiling is not null)
                            foreach (var kavel in lading.Where(k => string.IsNullOrWhiteSpace(k.Location)))
                                kavel.Location = veiling.Location;

                        ToonLading(lading);
                    },
                    tussentijds: true,
                    siteKlaar: melding =>
                    {
                        if (beurt == _bladerBeurt && melding.Fout is not null) tab.ErrorText = melding.Fout;
                    },
                    slotGenomen: true,
                    logNaam: "bladeren",
                    bladeren: vraag,
                    ct: stop);

                StatusText.Text = outcome.NotRunReason is not null
                    ? $"Er is niet gebladerd: {outcome.NotRunReason}."
                    : outcome.SiteErrors.TryGetValue(tab.Name, out var fout)
                        ? $"Bladeren op {tab.Name} mislukte: {fout}"
                        : vraag.Auctions
                            ? $"{_results.Count} veilingen van {tab.Name}, wat het eerst sluit bovenaan. Dubbelklik op een veiling voor haar kavels."
                            : veiling is not null
                                ? $"{_results.Count} kavels van '{Kort(veiling.Title)}'."
                                : $"{_results.Count} zoekertjes van {tab.Name}, {VolgordeZin(volgorde)}.";
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                Log.Write($"bladeren: {tab.Name} gestopt door de gebruiker");

                StatusText.Text = _results.Count == 0
                    ? "Gestopt; er was nog niets binnen."
                    : $"Gestopt. {_results.Count} van {tab.Name}.";
            }
        }
        finally
        {
            // Het slot moet altijd terug: zonder wacht elke volgende zoekopdracht voor altijd.
            SearchRunner.Gate.Release();

            ZoekenGedaan();
            _resultsView.Refresh();
            ToonPagina();
            UpdateEmptyHints();
        }
    }
}
