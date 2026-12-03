using Vindioo.Models;
using Vindioo.Services;

namespace Vindioo.Checks;

/// <summary>
/// Controles op het herstelvoorstel voor een site die blijft mislukken (<see cref="SiteRepair"/>).
///
/// <para>Geen netwerk en geen API-sleutel: wat hier nagemeten wordt is de logica eromheen -
/// welke site in aanmerking komt, en of de remmen erop zitten. De analyse zelf (die echt geld
/// kost) blijft buiten de controles, net als de echte Ollama bij <see cref="FotoChecks"/>.</para>
/// </summary>
public static class HerstelChecks
{
    public static void Run()
    {
        Check.Groep("Herstel: welke site komt in aanmerking");

        var sites = new List<SiteDefinition>
        {
            new() { Id = "goed", Name = "GoedeSite", SearchUrlTemplate = "https://x.be/zoek?q={query}" },
            new() { Id = "zonderurl", Name = "ZonderUrl" },
            new() { Id = "link", Name = "LinkSite", SearchUrlTemplate = "https://y.be/?q={query}",
                    Engine = SiteEngine.LinkText }
        };

        var eenKeer = new SavedSearch { Query = "cd" };
        eenKeer.FailureStreaks["GoedeSite"] = 1;
        Check.Dat(SiteRepair.Kandidaat(eenKeer, sites) is null,
            "één mislukte beurt is niet genoeg voor herstel");

        var tweeKeer = new SavedSearch { Query = "cd" };
        tweeKeer.FailureStreaks["GoedeSite"] = SavedSearch.MeldenNaMislukkingen;
        Check.Dat(SiteRepair.Kandidaat(tweeKeer, sites) is null,
            "bij de melding over een stukke site wordt er nog niet hersteld");

        var drieKeer = new SavedSearch { Query = "cd" };
        drieKeer.FailureStreaks["GoedeSite"] = SiteRepair.HerstelNa;
        Check.Dat(SiteRepair.Kandidaat(drieKeer, sites)?.Def.Name == "GoedeSite",
            "na drie mislukte beurten komt de site in aanmerking");

        var zonderUrl = new SavedSearch { Query = "cd" };
        zonderUrl.FailureStreaks["ZonderUrl"] = 9;
        Check.Dat(SiteRepair.Kandidaat(zonderUrl, sites) is null,
            "een site zonder zoek-URL valt af: er is niets te analyseren");

        var linkmotor = new SavedSearch { Query = "cd" };
        linkmotor.FailureStreaks["LinkSite"] = 9;
        Check.Dat(SiteRepair.Kandidaat(linkmotor, sites) is null,
            "de linkmotor valt af: de analyse levert een ander soort beschrijving");

        var onbekend = new SavedSearch { Query = "cd" };
        onbekend.FailureStreaks["VerdwenenSite"] = 9;
        Check.Dat(SiteRepair.Kandidaat(onbekend, sites) is null,
            "een site die niet meer bestaat valt af");

        var tweeStuk = new SavedSearch { Query = "cd" };
        tweeStuk.FailureStreaks["GoedeSite"] = 4;
        tweeStuk.FailureStreaks["ZonderUrl"] = 12;
        Check.Dat(SiteRepair.Kandidaat(tweeStuk, sites)?.Def.Name == "GoedeSite",
            "de meest mislukte site die bruikbaar is, wordt gekozen");

        Check.Groep("Herstel: de rem");

        // Staat de schakelaar uit, dan vertrekt er niets - ook niet met een site die aan alle
        // voorwaarden voldoet. Dat is de rem die geld kost als ze het laat afweten.
        AppSettings.Current.RepairSites = false;
        Check.Dat(SiteRepair.TickAsync(drieKeer, sites).GetAwaiter().GetResult() is null,
            "met de schakelaar uit wordt er geen enkele analyse gestart");

        Check.Dat(SiteRepair.HerstelNa > SavedSearch.MeldenNaMislukkingen,
            "herstel komt na de melding, niet ervoor");
        Check.Dat(SiteRepair.WachttijdUren >= 24, "hoogstens één poging per site per dag");
    }
}
