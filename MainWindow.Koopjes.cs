using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo;

/// <summary>
/// Het tabblad Koopjes: alles wat de koopjesjachten meldden, per periode, met "koopje" of "geen koopje" en een reden.
/// Wat er met die reden gebeurt, staat in <see cref="BargainLessons"/>.
/// </summary>
public partial class MainWindow
{
    private readonly ObservableCollection<BargainRecord> _bargains = new();

    /// <summary>Het tabblad gaat open: de lijst tonen, en redenen die nog op de AI wachten alsnog laten lezen.</summary>
    private async void OpenBargains()
    {
        // Kwam er iets bij sinds je hier laatst was, dan staat dat eerst in beeld.
        var vorige = AppSettings.Current.BargainsViewedAt;
        if (vorige is { } toen && _history.CountBargainsSince(toen) > 0)
        {
            _sinds = toen;
            BargainPeriod.SelectedValue = "-2";
        }
        BargainsViewed();

        LoadBargains();

        try
        {
            if (await BargainLessons.RetryPendingAsync(_history, _store.Sites.ToList()) > 0) RefreshBargains();
        }
        catch (Exception ex)
        {
            Log.Write($"koopjes: de wachtende redenen lezen mislukte - {ex.Message}");
        }
    }

    /// <summary>Vanaf wanneer "Sinds je vorige bezoek" telt. Blijft staan zolang er niets nieuws bijkomt.</summary>
    private DateTime _sinds = AppSettings.Current.BargainsViewedAt ?? DateTime.Today;

    /// <summary>Je kijkt er nu naar: het getal op het tabblad gaat weg, ook na een herstart.</summary>
    private void BargainsViewed()
    {
        AppSettings.Current.BargainsViewedAt = DateTime.Now;
        AppSettings.Current.Save();
        UpdateBargainsBadge();
    }

    /// <summary>Het getal op het tabblad: hoeveel er bijkwam sinds je er laatst keek.</summary>
    private void UpdateBargainsBadge()
    {
        // De allereerste keer is er geen vorig bezoek, en dan zou alles van de laatste dagen als nieuw tellen.
        var nieuw = AppSettings.Current.BargainsViewedAt is { } toen ? _history.CountBargainsSince(toen) : 0;
        BargainsBadge.Visibility = nieuw > 0 ? Visibility.Visible : Visibility.Collapsed;
        BargainsBadgeText.Text = nieuw > 99 ? "99+" : nieuw.ToString();
        BargainsBadge.ToolTip = nieuw == 1 ? "1 nieuw koopje" : $"{nieuw} nieuwe koopjes";
    }

    /// <summary>De melding op je pc over koopjes: een klik erop toont ze meteen.</summary>
    private void ShowBargainsTab()
    {
        if (TabBargains.IsChecked != true) TabBargains.IsChecked = true;
        else if (!_bargains.Any(r => r.IsReasonChanged)) OpenBargains();
    }

    /// <param name="keepPlace">Enkel wijzigen wat anders is, zodat de lijst niet naar boven springt.</param>
    private void LoadBargains(bool keepPlace = false)
    {
        var dagen = int.Parse((string)BargainPeriod.SelectedValue);
        var (van, tot) = dagen switch
        {
            0 => ((DateTime?)null, (DateTime?)null),
            -2 => (_sinds, null),
            -1 => (BargainDay.SelectedDate ?? DateTime.Today, (BargainDay.SelectedDate ?? DateTime.Today).AddDays(1)),
            _ => (DateTime.Today.AddDays(1 - dagen), null)
        };

        var periode = _history.GetBargainLog(van, tot);
        var gemeld = periode.Where(r => r.WithheldBy is null).ToList();
        var tonen = (string)BargainShow.SelectedValue switch
        {
            "open" => gemeld.Where(r => !r.IsJudged),
            "goed" => gemeld.Where(r => r.IsGood),
            "slecht" => gemeld.Where(r => r.IsBad),
            "gekocht" => gemeld.Where(r => r.BoughtPrice is not null || r.SoldPrice is not null),
            "tegen" => periode.Where(r => r.WithheldBy is not null),
            _ => gemeld
        };

        if (keepPlace) Merge(tonen.ToList());
        else
        {
            _bargains.Clear();
            foreach (var record in tonen) _bargains.Add(record);
        }

        foreach (var record in _bargains) record.Listing.IsFavorite = _favoriteKeys.Contains(record.Listing.Key);
        _tegengehouden = periode.Count - gemeld.Count;
        TelBargains();

        BargainsEmpty.Visibility = _bargains.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BargainsEmpty.Text = periode.Count > 0 ? "Niets dat bij deze keuze past."
            : _saved.Any(s => s.IsHunt) ? "Geen koopjes in deze periode. Kies hierboven een langere."
            : "Nog geen koopjes. Start bij Zoekopdrachten de jacht 'Retro pc-koopjes' of 'Muziek en film'.";
    }

    private int _tegengehouden;

    /// <summary>De telling rechtsboven, met je echte winst op wat er in de lijst verkocht is.</summary>
    private void TelBargains()
    {
        var verkocht = _bargains.Where(r => r.Profit is not null).ToList();
        BargainsCount.Text = $"{_bargains.Count} in de lijst" +
                             (_tegengehouden > 0 && (string)BargainShow.SelectedValue != "tegen" ? $" · {_tegengehouden} tegengehouden" : "") +
                             (verkocht.Count == 0 ? "" : $"\nWinst € {verkocht.Sum(r => r.Profit)!.Value:0.##} op {verkocht.Count} verkocht");
    }

    private void Merge(List<BargainRecord> nieuw)
    {
        static bool Zelfde(BargainRecord a, BargainRecord b) =>
            a.Listing.Key == b.Listing.Key && a.FoundAt == b.FoundAt && a.Verdict == b.Verdict && a.SavedReason == b.SavedReason &&
            a.Reply == b.Reply && a.WithheldBy == b.WithheldBy && a.BoughtPrice == b.BoughtPrice && a.SoldPrice == b.SoldPrice;

        for (var i = _bargains.Count - 1; i >= 0; i--)
            if (!nieuw.Any(n => Zelfde(n, _bargains[i]))) _bargains.RemoveAt(i);

        // Wat overblijft, staat in dezelfde volgorde als de nieuwe lijst: enkel wat ertussen ontbreekt, komt erbij.
        for (var i = 0; i < nieuw.Count; i++)
            if (i >= _bargains.Count || !Zelfde(nieuw[i], _bargains[i])) _bargains.Insert(i, nieuw[i]);
    }

    /// <summary>
    /// Er kwam iets bij terwijl het tabblad misschien openstaat. Niet als je net een reden typt: dan zou je tekst verdwijnen.
    /// </summary>
    private void RefreshBargains()
    {
        if (!_ready) return;
        UpdateBargainsBadge();
        if (TabBargains.IsChecked != true || _bargains.Any(r => r.IsReasonChanged)) return;
        LoadBargains(keepPlace: true);

        // Enkel als je echt kijkt: in het systeemvak hoort het getal te blijven staan tot je het venster opent.
        if (VensterInBeeld && IsActive) BargainsViewed();
    }

    private void BargainFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;

        var eenDag = (string)BargainPeriod.SelectedValue == "-1";
        BargainDay.Visibility = eenDag ? Visibility.Visible : Visibility.Collapsed;

        // Dit zet SelectedDateChanged in gang, en dan komen we hier vanzelf terug.
        if (eenDag && BargainDay.SelectedDate is null)
        {
            BargainDay.SelectedDate = DateTime.Today;
            return;
        }

        LoadBargains();
        if (_bargains.Count > 0) BargainsList.ScrollIntoView(_bargains[0]);
    }

    /// <summary>Koopje of geen koopje. Nog eens op hetzelfde klikken haalt het weer weg.</summary>
    private void Verdict_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { DataContext: BargainRecord record } knop) return;

        var gekozen = (string)knop.Tag == "Good" ? BargainVerdict.Good : BargainVerdict.Bad;
        var hield = record.WithheldBy is not null;
        BargainLessons.Judge(record, record.Verdict == gekozen ? BargainVerdict.None : gekozen, _history);

        // Een klik zet het rondje zelf, ook als het oordeel net weg moest.
        knop.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.UpdateTarget();

        // Het label op de kaart bij de zoekresultaten volgt.
        foreach (var listing in _results.Where(l => l.Key == record.Listing.Key))
            listing.BargainText = record.IsBad ? "" : record.Listing.BargainText;

        StatusText.Text = record.Verdict switch
        {
            BargainVerdict.Good => hield ? record.Reply : "Aangeduid als koopje.",
            BargainVerdict.Bad => "Aangeduid als geen koopje. Schrijf erbij waarom, dan leert Vindioo ervan.",
            _ => "Oordeel weggehaald."
        };

        // De kaart wordt hoger door het invulveld; onderaan het scherm viel dat buiten beeld.
        BargainsList.UpdateLayout();
        BargainsList.ScrollIntoView(record);
    }

    private void ReasonBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SaveReason_Click(sender, e);
    }

    /// <summary>Bewaart de reden, en laat de AI op deze pc ze lezen als het geen koopje was.</summary>
    private async void SaveReason_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not BargainRecord record || !record.IsReasonChanged) return;

        record.SavedReason = record.Reason.Trim();
        record.Reason = record.SavedReason;
        var leren = record.IsBad && record.SavedReason != "";
        // Wacht al voor de AI begint: stopt Vindioo ondertussen, dan leest ze de reden de volgende keer.
        record.IsPending = leren;
        record.Reply = leren ? "De AI op je pc leest je reden. De eerste keer kan dat een halve minuut duren." : record.SavedReason == "" ? "" : "Je reden is bewaard.";
        _history.SaveVerdict(record);
        if (!leren) return;

        try
        {
            await BargainLessons.LearnAsync(record, _history, _store.Sites.ToList());
            StatusText.Text = record.Reply;
            // Een nieuwe regel kan ook andere zoekertjes uit deze lijst halen.
            RefreshBargains();
        }
        catch (Exception ex)
        {
            Log.Write($"koopjes: van je reden leren mislukte - {ex.Message}");
            record.Reply = "Je reden is bewaard, maar er iets uit leren mislukte. Vindioo probeert het later opnieuw.";
        }
    }

    /// <summary>Het zoekertje meteen in je browser, zonder eerst het detailvenster.</summary>
    private void OpenBargain_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not BargainRecord { Listing: var listing }) return;

        // De link komt van de site: enkel een echt webadres gaat naar Windows. Zie AlsWebadres.
        if (AlsWebadres(listing.Url) is not { } adres)
        {
            StatusText.Text = "Deze link is geen webadres en wordt daarom niet geopend.";
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = adres.AbsoluteUri, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write($"koopjes: het zoekertje openen mislukte - {ex.Message}");
            StatusText.Text = "Je browser openen lukte niet.";
        }
    }

    private void Trade_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SaveTrade(sender);
    }

    private void Trade_LostFocus(object sender, RoutedEventArgs e) => SaveTrade(sender);

    /// <summary>Bewaart wat je betaalde of kreeg. Een leeg veld haalt het bedrag weer weg.</summary>
    private void SaveTrade(object sender)
    {
        if (sender is not TextBox { DataContext: BargainRecord record } veld) return;

        var gekocht = (string)veld.Tag == "Bought";
        var oud = gekocht ? record.BoughtPrice : record.SoldPrice;

        if (!BargainRecord.TryAmount(veld.Text, out var bedrag))
        {
            StatusText.Text = "Dat is geen bedrag. Typ bijvoorbeeld 12,50.";
            veld.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            return;
        }

        if (bedrag != oud)
        {
            if (gekocht) record.BoughtPrice = bedrag;
            else record.SoldPrice = bedrag;
            _history.SaveTrade(record);
            TelBargains();
            StatusText.Text = bedrag is null ? "Bedrag weggehaald." : gekocht ? "Aankoop bewaard." : "Verkoop bewaard. Vindioo rekent er voortaan mee.";
        }
        veld.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
    }

    private void BargainsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Dubbelklikken in het invulveld kiest een woord, en op een knop hoort er geen venster open te gaan.
        for (var d = e.OriginalSource as DependencyObject; d is Visual && d is not ListBoxItem; d = VisualTreeHelper.GetParent(d))
            if (d is TextBox or System.Windows.Controls.Primitives.ButtonBase) return;

        if (BargainsList.SelectedItem is BargainRecord record)
            new ListingDetailWindow(record.Listing, _store.Sites).Boven(this).Show();
    }

    // ---------- de geleerde regels ----------

    private void LessonsButton_Click(object sender, RoutedEventArgs e)
    {
        LoadLessons();
        LessonsPopup.IsOpen = true;
    }

    private void LoadLessons()
    {
        var regels = _history.GetLessons();
        LessonsList.ItemsSource = regels;
        LessonsEmpty.Visibility = regels.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Lesson_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: BargainLesson regel } vakje) return;

        BargainLessons.SetEnabled(regel.Id, vakje.IsChecked == true, _history, _store.Sites.ToList());
        LoadLessons();
        RefreshBargains();
    }

    private void DeleteLesson_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not BargainLesson regel) return;

        BargainLessons.Delete(regel.Id, _history);
        LoadLessons();
        RefreshBargains();
    }
}
