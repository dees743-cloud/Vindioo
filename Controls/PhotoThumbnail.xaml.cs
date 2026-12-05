using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Controls;

/// <summary>
/// De miniatuur van een zoekertje. Staat apart omdat zowel de lijst- als de rasterweergave
/// hem gebruikt: de afronding en het bijsnijden wil je maar op één plaats onderhouden.
///
/// Tot 27 september 2026 hing hier een vergroting aan: een vergrootglas op de kaart, en
/// zweven toonde de grote foto ernaast in een popup. Sinds dubbelklikken het detailvenster
/// opent - met álle foto's van de advertentie, en een klik erop schermvullend - was dat een
/// tweede weg naar hetzelfde, en een knopje dat plaats innam op elke kaart.
///
/// <para><b>De foto komt van <see cref="FotoLader"/></b> en niet meer uit een binding op het
/// adres (5 december 2026): WPF haalde die zelf op zonder <c>Accept-Encoding</c>, en dan gaf de
/// beeldserver van AlleVeilingen voor een deel van de foto's 404. Lukt het niet, dan staat er
/// "Geen foto op de site" in plaats van een leeg vak.</para>
/// </summary>
public partial class PhotoThumbnail : UserControl
{
    public PhotoThumbnail()
    {
        InitializeComponent();

        // Een kaart wordt hergebruikt voor een ander zoekertje (het raster bouwt enkel wat in
        // beeld staat): dan de foto van dít zoekertje. Een vervangen foto (VervangFoto) komt via
        // PropertyChanged; met de zwakke koppeling houdt een zoekertje de kaart niet in leven.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is Listing oud) PropertyChangedEventManager.RemoveHandler(oud, FotoGewijzigd, nameof(Listing.Thumbnail));
            if (e.NewValue is Listing nieuw) PropertyChangedEventManager.AddHandler(nieuw, FotoGewijzigd, nameof(Listing.Thumbnail));
            Laad();
        };
    }

    /// <summary>
    /// Een foto die niet laadde, voor wie er iets aan kan doen. Het hoofdscherm zoekt dan bij
    /// een hele veiling een foto van een van haar kavels (<see cref="DetailFetcher.VeilingFotoAsync"/>).
    /// Statisch, want elke kaart heeft haar eigen miniatuur en er is maar één hoofdscherm.
    /// </summary>
    public static event Action<Listing>? FotoMislukt;

    /// <summary>Kan van een andere draad komen (een zoekertje dat aangevuld wordt): dan naar de schermdraad.</summary>
    private void FotoGewijzigd(object? sender, PropertyChangedEventArgs e)
    {
        if (CheckAccess()) Laad();
        else Dispatcher.InvokeAsync(Laad);
    }

    /// <summary>Het adres dat nu geladen wordt of staat; een later antwoord voor een ander adres valt weg.</summary>
    private string _adres = "";

    private CancellationTokenSource? _laden;

    /// <summary>
    /// De foto van het zoekertje ophalen en tonen. Tijdens het laden een leeg vak, zoals
    /// vroeger; lukt het niet, dan het merkteken en <see cref="FotoMislukt"/>.
    /// </summary>
    private async void Laad()
    {
        var listing = DataContext as Listing;
        var adres = listing?.Thumbnail ?? "";

        if (adres == _adres && Foto.Source is not null) return;

        _adres = adres;
        _laden?.Cancel();
        _laden = new CancellationTokenSource();
        var ct = _laden.Token;

        Foto.Source = null;
        ZetGeenFoto(false);

        if (listing is null) return;

        if (adres.Length == 0)
        {
            ZetGeenFoto(true);
            return;
        }

        // Twee keer de breedte van het vak: scherp op een scherm met 200% schaal.
        var beeld = await FotoLader.LaadAsync(adres, (int)(PhotoWidth * 2), ct);

        // Intussen een ander zoekertje of een andere foto: dit antwoord is te laat.
        if (ct.IsCancellationRequested || adres != _adres) return;

        if (beeld is null)
        {
            ZetGeenFoto(true);
            FotoMislukt?.Invoke(listing);
            return;
        }

        Foto.Source = beeld;
    }

    private void ZetGeenFoto(bool aan) => GeenFoto.Visibility = aan ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Breedte van het vaste vak waarin de foto bijgesneden wordt.</summary>
    public static readonly DependencyProperty PhotoWidthProperty =
        DependencyProperty.Register(nameof(PhotoWidth), typeof(double),
            typeof(PhotoThumbnail), new PropertyMetadata(260.0));

    public double PhotoWidth
    {
        get => (double)GetValue(PhotoWidthProperty);
        set => SetValue(PhotoWidthProperty, value);
    }

    /// <summary>Hoogte van datzelfde vak.</summary>
    public static readonly DependencyProperty PhotoHeightProperty =
        DependencyProperty.Register(nameof(PhotoHeight), typeof(double),
            typeof(PhotoThumbnail), new PropertyMetadata(220.0));

    public double PhotoHeight
    {
        get => (double)GetValue(PhotoHeightProperty);
        set => SetValue(PhotoHeightProperty, value);
    }
}
