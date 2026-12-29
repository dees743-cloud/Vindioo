using System.Runtime.InteropServices;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Laat het AI-model op deze pc de foto's van een vaag zoekertje lezen, voor de retro-pc-jacht.
///
/// <para><b>Het model leest, de vaste regels beslissen.</b> Gemeten op 27 december 2026: het las
/// "MODEL: CT4390" en "AWE64 Gold" foutloos van een kaart, maar noemde diezelfde kaart "van later"
/// en "niet zeldzaam", en een Voodoo 1 een netwerkkaart. Zijn mening telt dus niet mee, enkel wat
/// er letterlijk op de foto staat (<see cref="RetroValue.RecognisePhoto"/>).</para>
///
/// <para>Er gaat geen foto de deur uit: Ollama draait op je eigen grafische kaart.</para>
/// </summary>
public static class RetroPhoto
{
    /// <summary>Zoveel zoekertjes per beurt, elk één keer. Zo'n 2 seconden per foto.</summary>
    public const int ListingsPerTurn = 8;

    /// <summary>De kaart staat bijna altijd op een van de eerste foto's.</summary>
    public const int PhotosPerListing = 4;

    /// <summary>Enkel voor de controles: die horen de echte grafische kaart niet te gebruiken.</summary>
    internal static Func<Listing, Task<IReadOnlyList<string>?>>? VoorControles { get; set; }

    /// <summary>
    /// De namen op de foto's, of null als het nu niet lukt (Ollama staat uit, de site antwoordt
    /// niet). Dan komt het zoekertje de volgende beurt opnieuw aan bod.
    /// </summary>
    public static async Task<IReadOnlyList<string>?> ReadAsync(Listing listing, IReadOnlyList<SiteDefinition> sites,
                                                               CancellationToken ct = default)
    {
        if (VoorControles is { } nep) return await nep(listing);

        var details = await DetailFetcher.DetailsAsync(listing, sites, ct);
        var adressen = details.Fotos.Count > 0 ? details.Fotos : new[] { listing.LargeImage };

        var model = new PhotoAnalyzer();
        var namen = new List<string>();

        foreach (var adres in adressen.Where(a => a.Length > 0).Take(PhotosPerListing))
        {
            if (await FotoLader.BytesAsync(adres) is not { } bytes) continue;

            var gelezen = await model.LeesAsync(bytes, grondig: false, ct: ct);
            if (gelezen.Fout is not null)
            {
                Troubles.Set("foto-AI", $"De AI op je pc (Ollama) las de foto's niet: {gelezen.Fout}");
                return null;
            }
            Troubles.Set("foto-AI", null);

            namen.AddRange(gelezen.Gelezen);
            if (RetroValue.RecognisePhoto(namen) is not null) break;
        }

        return namen;
    }

    /// <summary>
    /// Draait er een spel of film op volledig scherm? Het model neemt zo'n 6 van de 8 GB van de
    /// grafische kaart in, en een zoekbeurt op de achtergrond mag een spel niet laten haperen.
    /// </summary>
    public static bool ScreenIsBusy() =>
        SHQueryUserNotificationState(out var stand) == 0 && stand is (Busy or FullScreenGame or Presentation);

    private const int Busy = 2, FullScreenGame = 3, Presentation = 4;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
