namespace Vindioo.Services;

/// <summary>
/// Wat er op de achtergrond uitvalt zonder dat je het merkt: Telegram of e-mail die niet meer vertrekt terwijl de ballon
/// op je pc wel lukt, of Ollama die uit staat. Dat stond enkel in het logboek. Het hoofdvenster toont het onderaan.
/// </summary>
public static class Troubles
{
    private static readonly Dictionary<string, string> Open = new();

    /// <summary>Er kwam iets bij of er is iets opgelost. Kan van elke draad komen.</summary>
    public static event Action? Changed;

    /// <param name="what">Een vaste naam per onderdeel, zodat het later weer weg kan.</param>
    /// <param name="text">Wat er mis is, of null als het weer werkt.</param>
    public static void Set(string what, string? text)
    {
        lock (Open)
        {
            if (Open.GetValueOrDefault(what) == text) return;
            if (text is null) Open.Remove(what);
            else Open[what] = text;
        }
        Changed?.Invoke();
    }

    public static IReadOnlyList<string> Current
    {
        get { lock (Open) return Open.Values.ToList(); }
    }
}
