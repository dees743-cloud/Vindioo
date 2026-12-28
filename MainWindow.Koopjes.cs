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

    /// <param name="keepPlace">Enkel wijzigen wat anders is, zodat de lijst niet naar boven springt.</param>
    private void LoadBargains(bool keepPlace = false)
    {
        var dagen = int.Parse((string)BargainPeriod.SelectedValue);
        var (van, tot) = dagen switch
        {
            0 => ((DateTime?)null, (DateTime?)null),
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
            "tegen" => periode.Where(r => r.WithheldBy is not null),
            _ => gemeld
        };

        if (keepPlace) Merge(tonen.ToList());
        else
        {
            _bargains.Clear();
            foreach (var record in tonen) _bargains.Add(record);
        }

        var tegen = periode.Count - gemeld.Count;
        BargainsCount.Text = $"{_bargains.Count} in de lijst" + (tegen > 0 && (string)BargainShow.SelectedValue != "tegen" ? $" · {tegen} tegengehouden" : "");
        BargainsEmpty.Visibility = _bargains.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BargainsEmpty.Text = periode.Count > 0 ? "Niets dat bij deze keuze past."
            : _saved.Any(s => s.IsHunt) ? "Geen koopjes in deze periode. Kies hierboven een langere."
            : "Nog geen koopjes. Start bij Zoekopdrachten de jacht 'Retro pc-koopjes' of 'Muziek en film'.";
    }

    private void Merge(List<BargainRecord> nieuw)
    {
        static bool Zelfde(BargainRecord a, BargainRecord b) =>
            a.Listing.Key == b.Listing.Key && a.FoundAt == b.FoundAt && a.Verdict == b.Verdict && a.SavedReason == b.SavedReason &&
            a.Reply == b.Reply && a.WithheldBy == b.WithheldBy;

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
        if (!_ready || TabBargains.IsChecked != true || _bargains.Any(r => r.IsReasonChanged)) return;
        LoadBargains(keepPlace: true);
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
