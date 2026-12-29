using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Vindioo.Models;

/// <summary>
/// Een regel die Vindioo uit een reden van jou haalde: "vhs in het Italiaans". Alles wat ingevuld is, moet kloppen.
/// Puur data; <see cref="Services.BargainLessons"/> past ze toe.
/// </summary>
/// <param name="Kind">De jacht waarvoor ze geldt.</param>
/// <param name="Sort">"vhs", "dvd", "cd", "lp" of "spel"; leeg is alles.</param>
/// <param name="Language">De taal ("it"), of leeg.</param>
/// <param name="Words">Woorden die er allemaal in moeten staan.</param>
/// <param name="Source">De naam van een site, of leeg.</param>
public sealed record LessonRule(HuntKind Kind, string Sort, string Language, IReadOnlyList<string> Words, string Source)
{
    /// <summary>Zegt de regel iets? Een lege regel zou alles tegenhouden.</summary>
    [JsonIgnore] public bool IsEmpty => Sort == "" && Language == "" && Words.Count == 0 && Source == "";

    /// <summary>Om dezelfde regel twee keer te herkennen: een record vergelijkt een lijst niet op inhoud.</summary>
    [JsonIgnore] public string Signature =>
        $"{Kind}|{Sort}|{Language}|{string.Join(",", Words.Select(w => w.ToLowerInvariant()).Order(StringComparer.Ordinal))}|{Source}";
}

/// <summary>Een bewaarde regel, met waar ze vandaan komt en of ze aanstaat.</summary>
public sealed class BargainLesson : ObservableObject
{
    public int Id { get; init; }
    public LessonRule Rule { get; init; } = new(HuntKind.Retro, "", "", Array.Empty<string>(), "");

    /// <summary>De regel in gewone woorden.</summary>
    public string Text { get; init; } = "";

    /// <summary>De reden waaruit ze gehaald is, in jouw woorden.</summary>
    public string Reason { get; init; } = "";

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    /// <summary>Bij een voorstel op één woord: het zoekertje waar het vandaan komt. Leeg zodra jij of een tweede afkeuring beslist.</summary>
    public string ProposedFor { get; init; } = "";

    /// <summary>Hoeveel koopjes ze al tegenhield.</summary>
    public int Withheld { get; init; }

    public string Detail => $"Uit je reden \"{Reason}\"" + (Withheld == 0 ? "" : $" · hield er {Withheld} tegen");
}
