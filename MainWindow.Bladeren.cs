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
        var kunnen = _tabs.Where(t => !t.IsAll && t.Def is { } d && d.CanBrowse()).ToList();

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

        // Het sitebestand kan intussen andere volgordes hebben.
        VulBladerVolgordes();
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

        if (_bladerTab?.Def is not { } def)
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
    /// de volgorde die al aanstaat haalt opnieuw op, net als bij de site.
    /// </summary>
    private void BrowseOrder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ListingSort volgorde) return;

        if (_stoppen is not null)
        {
            VulBladerVolgordes();   // het knopje terug op wat er echt loopt
            StatusText.Text = "Er loopt nog een zoekopdracht. Wacht tot ze klaar is, of stop ze met de knop bovenaan.";
            return;
        }

        _bladerVolgorde = volgorde;
        AppSettings.Current.BrowseSort = (int)volgorde;
        AppSettings.Current.Save();

        if (_bladerTab is not null) _ = RunBrowseAsync(_bladerTab);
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

        // Er loopt al iets: één tegelijk, met één stopknop.
        if (_stoppen is not null)
        {
            ZetGekozenChip();
            StatusText.Text = "Er loopt nog een zoekopdracht. Wacht tot ze klaar is, of stop ze met de knop bovenaan.";
            return;
        }

        _ = RunBrowseAsync(tab);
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
        VulBladerVolgordes();
        _tabsView.Refresh();
        SetActiveTab(tab);

        // Wat de site echt doet: kent ze de gekozen volgorde niet, dan haar eerste.
        var volgorde = tab.Def?.BrowseOrderFor(_bladerVolgorde).Sort ?? ListingSort.Newest;

        _heeftGezocht = true;
        _zoektHandmatig = true;
        Spinner.Visibility = Visibility.Visible;
        StatusText.Text = $"Bladeren op {tab.Name}...";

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
                    delivered: ToonLading,
                    tussentijds: true,
                    siteKlaar: melding =>
                    {
                        if (melding.Fout is not null) tab.ErrorText = melding.Fout;
                    },
                    slotGenomen: true,
                    logNaam: "bladeren",
                    bladeren: true,
                    bladerVolgorde: volgorde,
                    ct: stop);

                StatusText.Text = outcome.NotRunReason is not null
                    ? $"Er is niet gebladerd: {outcome.NotRunReason}."
                    : outcome.SiteErrors.TryGetValue(tab.Name, out var fout)
                        ? $"Bladeren op {tab.Name} mislukte: {fout}"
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
