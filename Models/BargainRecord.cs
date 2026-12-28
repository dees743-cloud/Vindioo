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

    public string WhenLabel => FoundAt.Date == DateTime.Today ? $"vandaag {FoundAt:HH:mm}"
        : FoundAt.Date == DateTime.Today.AddDays(-1) ? $"gisteren {FoundAt:HH:mm}" : $"{FoundAt:dd/MM/yyyy HH:mm}";
}
