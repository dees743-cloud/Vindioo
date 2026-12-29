using Vindioo.Models;
using Vindioo.Sources;

namespace Vindioo.Services;

/// <summary>
/// De prijzen achter de jacht "Muziek en film" (<see cref="MediaHunt"/>): leert vóór elke beurt van één naam wat er
/// verkocht is, en meldt na de beurt wat ver daaronder te koop staat.
/// </summary>
public static class MediaWatch
{
    /// <summary>Zo lang gaan de verkopen van een naam mee. Eén naam per uur, dus de lijst is ruim op tijd rond.</summary>
    private static readonly TimeSpan Houdbaar = TimeSpan.FromDays(14);

    /// <summary>En zo lang telt één verkoop mee.</summary>
    private static readonly TimeSpan Onthouden = TimeSpan.FromDays(90);

    /// <summary>Elk koopje kost één pagina, want eerst wordt de beschrijving gelezen.</summary>
    public const int PagesPerTurn = 6;

    /// <summary>Zoveel loten krijgen er per beurt hun label, en enkel wat er net bijkwam.</summary>
    public const int LotsPerTurn = 2;

    /// <summary>Welke namen sinds de start van Vindioo niets gaven. Die komen achteraan, anders houdt er een de andere tegen.</summary>
    private static readonly HashSet<string> Mislukt = new();

    /// <summary>
    /// Zoekt van één naam op wat er verkocht is: de eerste die nog onbekend is, en anders de oudste. Eén
    /// pagina per beurt en niet meer, want eBay weigert na een reeks pagina's kort na elkaar.
    /// </summary>
    /// <returns>Waarom het niet lukte, of leeg.</returns>
    public static async Task<string> LearnAsync(HistoryStore history, IReadOnlyList<SiteDefinition> sites, CancellationToken ct = default)
    {
        if (sites.FirstOrDefault(s => s.SoldSearchUrlTemplate.Trim() != "") is not { } site) return "Geen enkele site toont verkoopprijzen (eBay ontbreekt).";

        var naam = MediaHunt.ToLearn.Select(n => (Naam: n, Wanneer: history.GetMarketPrices(n.SoldKey)?.CheckedAt))
            .Where(x => x.Wanneer is null || DateTime.Now - x.Wanneer > Houdbaar)
            .OrderBy(x => Mislukt.Contains(x.Naam.Term)).ThenBy(x => x.Wanneer ?? DateTime.MinValue)
            .Select(x => x.Naam).FirstOrDefault();
        if (naam is null) return "";

        if (site.UseBridge && !BridgeServer.Instance.ExtensionAlive)
            return $"{site.Name} was niet bereikbaar voor nieuwe verkoopprijzen: Chrome met de brug staat niet open.";

        List<Listing> binnen;
        await SearchRunner.Gate.WaitAsync(ct);
        try
        {
            binnen = await SourceFactory.Create(site.SoldSite()).SearchAsync(naam.Term, RetroPc.PerTerm, new SearchFilters(), null, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Write($"verkoopprijs: {site.Name} mislukte voor '{naam.Term}' - {ex.Message}");
            binnen = new();
        }
        finally
        {
            SearchRunner.Gate.Release();
        }

        if (binnen.Count == 0)
        {
            Mislukt.Add(naam.Term);
            return $"{site.Name} gaf geen verkoopprijzen voor '{naam.Term}'.";
        }

        // De staat staat bij eBay niet in de titel maar eronder.
        string Titel(Listing l) => IsNew.IsMatch(l.Description) && !PriceIndicator.IsNieuweMedia(l.Title) ? l.Title + " (sealed)" : l.Title;

        var lijst = binnen.Where(l => l.Price >= 1).Select(l => new MarketPrice(l.Key, l.Price!.Value, DateTime.Now, Titel(l)))
            .Where(p => MediaHunt.Counts(naam, p.Title))
            .Concat((history.GetMarketPrices(naam.SoldKey)?.Prices ?? new()).Where(p => DateTime.Now - p.SeenAt < Onthouden))
            .DistinctBy(p => p.Key).ToList();

        history.SaveMarketPrices(naam.SoldKey, lijst);
        Mislukt.Remove(naam.Term);
        Log.Write($"verkoopprijs {naam.Term}: {lijst.Count} verkopen bekend, {binnen.Count} op de pagina");
        return "";
    }

    private static readonly System.Text.RegularExpressions.Regex IsNew = new(@"\b(gloednieuw|brand new|nieuw)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Is dit een koopje? Dezelfde lat als bij de retro-jacht: hoogstens de helft van wat het opbrengt, en minstens
    /// <see cref="RetroWatch.MinimumGain"/> ertussen, met de verzending erbij als de site die toont.
    /// </summary>
    public static bool IsBargain(decimal cost, decimal value) => cost <= value * RetroWatch.Share && value - cost >= RetroWatch.MinimumGain;

    /// <summary>
    /// Kijkt de uitkomst na en meldt wat opvalt. Geeft terug of de melding vertrok; wat niet vertrok, komt de volgende beurt opnieuw.
    /// </summary>
    public static async Task<bool> CheckAsync(SearchOutcome outcome, HistoryStore history,
        IReadOnlyList<SiteDefinition> sites, bool notify, CancellationToken ct = default)
    {
        var jacht = new MediaHunt(history);
        var bekend = history.GetBargains();
        var gelezen = history.GetReadPages();
        var afgekeurd = history.GetRejectedBargains();
        var nieuw = outcome.ToReport.Select(l => l.Key).ToHashSet();
        SiteDefinition? Site(Listing l) => sites.FirstOrDefault(s => s.Name == l.Source);

        var kansen = new List<(Listing Listing, MediaHunt.Appraisal Waarde, decimal Kost)>();
        var loten = new List<Listing>();

        foreach (var listing in outcome.All)
        {
            // Jij zei "geen koopje", of een regel die daaruit kwam. Zie BargainLessons.
            if (afgekeurd.Contains(listing.Key))
            {
                listing.BargainText = "";
                if (bekend.ContainsKey(listing.Key)) history.RemoveBargain(listing.Key);
                continue;
            }

            var waarde = RetroValue.HasPrice(listing, Site(listing)) ? jacht.Appraise(listing, Site(listing)) : null;
            var kost = RetroWatch.Cost(listing);
            var lot = MediaHunt.IsVagueLot(listing.Title, listing.Description, attic: bekend.ContainsKey(listing.Key));

            if (bekend.TryGetValue(listing.Key, out var eerder))
            {
                // Met een marge, zodat een label niet van de ene beurt op de andere komt en gaat.
                var blijft = !listing.IsReserved && (eerder.StartsWith(Listing.LotLabel) ? lot
                    : waarde is null || kost <= waarde.Value * RetroWatch.Share * 1.5m);
                listing.BargainText = blijft ? eerder : "";
                if (!blijft) history.RemoveBargain(listing.Key);
                continue;
            }

            if (listing.IsReserved || gelezen.ContainsKey(listing.Key)) continue;
            if (waarde is not null && IsBargain(kost, waarde.Value)) kansen.Add((listing, waarde, kost));
            else if (lot && nieuw.Contains(listing.Key) && !RetroValue.IsAuction(listing, Site(listing)) &&
                     (listing.Price ?? 0) <= RetroWatch.LotMaximum) loten.Add(listing);
        }

        var gevonden = new List<Listing>();
        string Opmerking(Listing l) => Site(l)?.ShippingNote is { Length: > 0 } o ? $", {o}" : "";

        // Wat het meest opbrengt eerst; wat niet meer aan de beurt komt, staat er de volgende keer nog.
        foreach (var (listing, w, kost) in kansen.OrderByDescending(k => k.Waarde.Value - k.Kost).Take(PagesPerTurn))
        {
            var pagina = await DetailFetcher.DetailsAsync(listing, sites, ct);
            if (pagina.Bezet) continue;

            var tekst = pagina.Beschrijving is { Length: > 0 } b ? b : listing.Description;
            var drager = PriceIndicator.ReadCarrier(tekst, out var zeker);

            // De beschrijving kan zeggen dat een film in een andere taal is dan de verkopen waar hij naast lag.
            if (w.Name.Carrier is PriceIndicator.Carrier.Vhs or PriceIndicator.Carrier.Dvd &&
                !(jacht.Appraise(listing, Site(listing), tekst) is { } opnieuw && IsBargain(kost, opnieuw.Value)))
            {
                if (pagina.Fout is not null) continue;
                Log.Write($"mediakoopjes: '{listing.Title.Trim()}' toch niet - met de taal en de beschrijving erbij is het geen koopje");
                history.AddReadPage(listing.Key, "-");
                continue;
            }

            // Een titel uit de lijst: de beschrijving kan zeggen dat het de dure persing is, of net een heruitgave.
            var alles = $"{listing.Title} {tekst}";
            var bewezen = w.Known?.IsProven(alles) ?? true;
            var vaag = w.Known is null ? !w.Sure && !(zeker && drager == w.Name.Carrier)
                : w.Known.IsLater(tekst) || !w.Known.HasClue(alles);

            // Enkel "vinyl" in de titel: dan moet de beschrijving zeggen dat het een elpee is.
            if (PriceIndicator.IsVersleten(tekst) || vaag)
            {
                // Lukte het lezen niet, dan de volgende beurt opnieuw.
                if (pagina.Fout is not null) continue;
                Log.Write($"mediakoopjes: '{listing.Title.Trim()}' toch niet - de beschrijving zegt beschadigd, een heruitgave, of niet welke drager of persing");
                history.AddReadPage(listing.Key, "-");
                continue;
            }

            listing.BargainText = $"{w.Title}: verkocht voor ± {PriceRange.Euro(w.Value)}" +
                                  (kost > listing.Price ? $", met verzending ± {PriceRange.Euro(kost)}" : "") +
                                  // Kent Vindioo de verzendkost niet, dan staat dat erbij: bij een plaat is dat gauw € 7.
                                  $", winst {(listing.ShippingCost is null ? "vóór verzending " : "")}tot {PriceRange.Euro(w.Value - kost)}" +
                                  (w.Known is null ? "" : bewezen ? $". Herken: {w.Known.Recognise}" : $". Kijk eerst na of het de dure uitgave is: {w.Known.Recognise}") +
                                  Opmerking(listing);
            gevonden.Add(listing);
        }

        foreach (var listing in loten.OrderBy(l => l.Price ?? 0).Take(LotsPerTurn))
        {
            if ((await DetailFetcher.DetailsAsync(listing, sites, ct)).Bezet) continue;
            listing.BargainText = Listing.LotLabel + Opmerking(listing);
            gevonden.Add(listing);
        }

        gevonden = BargainLessons.Fresh(BargainLessons.Filter(gevonden, HuntKind.Media, history, sites), history);
        if (gevonden.Count == 0) return true;
        Log.Write($"mediakoopjes: {string.Join("; ", gevonden.Select(l => $"'{l.Title.Trim()}' €{l.Price:0.##} ({l.BargainText})"))}");

        if (notify && !await Notifier.NotifyBargainsAsync(gevonden, "koopje bij muziek en film", "koopjes bij muziek en film", history)) return false;

        BargainLessons.Remember(gevonden, HuntKind.Media, history);
        return true;
    }
}
