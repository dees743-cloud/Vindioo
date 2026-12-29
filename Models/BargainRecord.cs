using CommunityToolkit.Mvvm.ComponentModel;

namespace Vindioo.Models;

/// <summary>Wat jij van een gemeld koopje vindt.</summary>
public enum BargainVerdict { None = 0, Good = 1, Bad = 2 }

/// <summary>
/// Eén gemeld koopje op het tabblad Koopjes: het zoekertje zoals het toen was, waarom Vindioo het meldde, en jouw oordeel.
/// Een kopie, net als bij een favoriet: de site kan het zoekertje intussen weggehaald hebben.
/// </summary>
public sealed class BargainRecord : ObservableObject
{
    public Listing Listing { get; init; } = new();
    public HuntKind Kind { get; init; }
    public DateTime FoundAt { get; init; }

    /// <summary>De tekst van de advertentiepagina, voor zover die gelezen is. Daarop werken de geleerde regels.</summary>
    public string Description { get; init; } = "";

    /// <summary>De regel die dit tegenhield, of null als het gewoon gemeld is.</summary>
    public int? WithheldBy { get; set; }

    private BargainVerdict _verdict;
    public BargainVerdict Verdict
    {
        get => _verdict;
        set
        {
            if (!SetProperty(ref _verdict, value)) return;
            OnPropertyChanged(nameof(IsGood));
            OnPropertyChanged(nameof(IsBad));
            OnPropertyChanged(nameof(IsJudged));
            OnPropertyChanged(nameof(ShowsTrade));
        }
    }

    public bool IsGood => _verdict == BargainVerdict.Good;
    public bool IsBad => _verdict == BargainVerdict.Bad;
    public bool IsJudged => _verdict != BargainVerdict.None;

    /// <summary>De reden zoals ze nu in het invulveld staat.</summary>
    private string _reason = "";
    public string Reason
    {
        get => _reason;
        set { if (SetProperty(ref _reason, value)) OnPropertyChanged(nameof(IsReasonChanged)); }
    }

    /// <summary>De reden zoals ze bewaard is.</summary>
    private string _savedReason = "";
    public string SavedReason
    {
        get => _savedReason;
        set { if (SetProperty(ref _savedReason, value)) OnPropertyChanged(nameof(IsReasonChanged)); }
    }

    /// <summary>Staat er iets in het veld dat nog niet bewaard is?</summary>
    public bool IsReasonChanged => _reason.Trim() != _savedReason;

    /// <summary>Wat Vindioo met je reden deed: een regel, of waarom niet.</summary>
    private string _reply = "";
    public string Reply
    {
        get => _reply;
        set => SetProperty(ref _reply, value);
    }

    /// <summary>Wacht de reden nog op de AI? Die stond dan uit.</summary>
    public bool IsPending { get; set; }

    // ---------- gekocht en verkocht ----------

    private decimal? _boughtPrice, _soldPrice;

    /// <summary>Wat je ervoor betaalde, met alles erbij. Null: niet gekocht.</summary>
    public decimal? BoughtPrice
    {
        get => _boughtPrice;
        set { if (SetProperty(ref _boughtPrice, value)) Verhandeld(); }
    }

    /// <summary>Wat je ervoor kreeg.</summary>
    public decimal? SoldPrice
    {
        get => _soldPrice;
        set { if (SetProperty(ref _soldPrice, value)) Verhandeld(); }
    }

    private static readonly System.Globalization.CultureInfo Belgisch = System.Globalization.CultureInfo.GetCultureInfo("nl-BE");
    public string BoughtText => _boughtPrice?.ToString("0.##", Belgisch) ?? "";
    public string SoldText => _soldPrice?.ToString("0.##", Belgisch) ?? "";

    /// <summary>
    /// Een bedrag zoals je het typt: "12,50", "12.50", "€ 1.250" of "1.250,00". Leeg is geen bedrag.
    /// </summary>
    /// <returns>False als er iets anders staat dan een bedrag.</returns>
    public static bool TryAmount(string text, out decimal? amount)
    {
        amount = null;
        var t = text.Replace("€", "").Replace(" ", "").Replace("\u00A0", "");
        if (t.Length == 0) return true;

        // Een punt met precies drie cijfers erachter scheidt duizendtallen.
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^[0-9]{1,3}(\.[0-9]{3})+(,[0-9]{1,2})?$")) t = t.Replace(".", "");
        if (!System.Text.RegularExpressions.Regex.IsMatch(t, @"^[0-9]{1,6}([.,][0-9]{1,2})?$")) return false;

        amount = decimal.Parse(t.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    private void Verhandeld()
    {
        OnPropertyChanged(nameof(BoughtText));
        OnPropertyChanged(nameof(SoldText));
        OnPropertyChanged(nameof(Profit));
        OnPropertyChanged(nameof(TradeText));
        OnPropertyChanged(nameof(ShowsTrade));
    }

    /// <summary>Je echte winst, zodra allebei gekend zijn.</summary>
    public decimal? Profit => _soldPrice - _boughtPrice;

    public string TradeText => Profit is { } p ? p >= 0 ? $"Winst € {p:0.##}" : $"Verlies € {-p:0.##}" : _boughtPrice is not null ? "Nog niet verkocht" : "";

    /// <summary>De velden horen bij wat jij een koopje vond, of al kocht.</summary>
    public bool ShowsTrade => IsGood || _boughtPrice is not null || _soldPrice is not null;

    public string WhenLabel => FoundAt.Date == DateTime.Today ? $"vandaag {FoundAt:HH:mm}"
        : FoundAt.Date == DateTime.Today.AddDays(-1) ? $"gisteren {FoundAt:HH:mm}" : $"{FoundAt:dd/MM/yyyy HH:mm}";
}
