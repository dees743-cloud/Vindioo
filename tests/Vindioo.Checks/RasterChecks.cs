using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vindioo.Controls;

namespace Vindioo.Checks;

/// <summary>
/// Het raster (<see cref="VirtualizingWrapPanel"/>) bij de allereerste zoekbeurt: het staat al op
/// het scherm terwijl de lijst nog leeg is, en pas daarna komen de zoekertjes binnen.
///
/// Zonder venster en zonder het hoofdscherm: een lijst die gemeten wordt, volstaat. Er wordt
/// enkel bijgewerkt wat WPF zelf als verouderd aanmerkt (<c>UpdateLayout</c>), zoals in de app.
/// </summary>
public static class RasterChecks
{
    public static void Run()
    {
        Check.Groep("Raster: de eerste zoekbeurt in een lege lijst");

        // WPF eist een STA-draad; de controles draaien op een gewone.
        Exception? fout = null;
        var draad = new Thread(() =>
        {
            try { Controleer(); }
            catch (Exception ex) { fout = ex; }
        });
        draad.SetApartmentState(ApartmentState.STA);
        draad.Start();
        draad.Join();

        Check.Dat(fout is null, $"het raster bouwt op zonder uitzondering ({fout?.Message})");
    }

    private static void Controleer()
    {
        var kaart = new FrameworkElementFactory(typeof(Border));
        kaart.SetValue(FrameworkElement.WidthProperty, 100.0);
        kaart.SetValue(FrameworkElement.HeightProperty, 100.0);

        var items = new ObservableCollection<string>();
        var lijst = new ListBox
        {
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingWrapPanel))),
            ItemTemplate = new DataTemplate { VisualTree = kaart },
            ItemsSource = items
        };
        ScrollViewer.SetCanContentScroll(lijst, true);

        // Zonder venster eromheen krijgt een lijst haar sjabloon pas na deze twee.
        lijst.BeginInit();
        lijst.EndInit();

        // Zoals bij het opstarten: het raster staat er al, zonder zoekertjes.
        lijst.Measure(new Size(800, 600));
        lijst.Arrange(new Rect(0, 0, 800, 600));
        lijst.UpdateLayout();

        var raster = Zoek(lijst);
        Check.Dat(raster is not null, "het lege raster staat op het scherm");
        if (raster is null) return;

        int Kaarten() => VisualTreeHelper.GetChildrenCount(raster);

        for (var i = 0; i < 9; i++) items.Insert(i, $"Zoekertje {i}");
        lijst.UpdateLayout();
        Check.Dat(Kaarten() == 9,
            $"negen zoekertjes erbij: ze staan er meteen, zonder het venster te verslepen ({Kaarten()})");

        items.Clear();
        lijst.UpdateLayout();
        for (var i = 0; i < 5; i++) items.Insert(i, $"Tweede {i}");
        lijst.UpdateLayout();
        Check.Dat(Kaarten() == 5, $"en bij een volgende zoekbeurt ook ({Kaarten()})");
    }

    private static VirtualizingWrapPanel? Zoek(DependencyObject vanaf)
    {
        if (vanaf is VirtualizingWrapPanel raster) return raster;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(vanaf); i++)
            if (Zoek(VisualTreeHelper.GetChild(vanaf, i)) is { } gevonden) return gevonden;

        return null;
    }
}
