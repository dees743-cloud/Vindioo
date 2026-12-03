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
        BrowseOrder.Visibility = kunnen.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        // Na het herbouwen zijn het nieuwe tabs: dezelfde site terugvinden op haar Id. De
        // bewaarde standen wijzen nog naar de oude tabs, en die tellers zouden nergens meer
        // terechtkomen - dus die gaan weg.
        var id = _bladerTab?.Def?.Id;
        _bladerTab = kunnen.FirstOrDefault(t => t.Def!.Id == id) ?? kunnen.FirstOrDefault();
        _zoekStand = null;
        _bladerStand = null;
    }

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

        if (aan)
        {
            _zoekStand = NeemStand();
            _bladeren = true;
            ZetStand(_bladerStand);
        }
        else
        {
            _bladerStand = NeemStand();
            _bladeren = false;
            ZetStand(_zoekStand);
        }

        _chooser.IsVisible = !aan;
        _tabsView.Refresh();

        if (aan)
        {
            ZetGekozenChip();
            SetActiveTab(_bladerTab ?? _tabs.FirstOrDefault(t => t.IsAll));

            // Meteen de nieuwste tonen als er nog niets staat: daarvoor kwam je hier.
            if (_bladerTab is not null && _results.Count == 0 && _stoppen is null)
                _ = RunBrowseAsync(_bladerTab);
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
        _tabsView.Refresh();
        SetActiveTab(tab);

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
                    ct: stop);

                StatusText.Text = outcome.NotRunReason is not null
                    ? $"Er is niet gebladerd: {outcome.NotRunReason}."
                    : outcome.SiteErrors.TryGetValue(tab.Name, out var fout)
                        ? $"Bladeren op {tab.Name} mislukte: {fout}"
                        : $"{_results.Count} zoekertjes van {tab.Name}, de nieuwste eerst.";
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
