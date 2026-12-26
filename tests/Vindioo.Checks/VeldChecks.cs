using System.Text;
using Vindioo.Models;
using Vindioo.Services;
using Vindioo.Sources;

namespace Vindioo.Checks;

/// <summary>
/// De veldcontrole (<see cref="FieldCheck"/>): een site die nog evenveel zoekertjes geeft, maar
/// plots zonder prijs, titel, foto of link. Eerst de regels op zichzelf, dan de hele weg langs
/// <see cref="SearchRunner"/> met een proefsite die haar opmaak verandert.
/// </summary>
public static class VeldChecks
{
    public static async Task RunAsync()
    {
        var alle = Enum.GetValues<ListingField>();

        FieldMeasurement Meting(int aantal, int metPrijs) => new()
        {
            Site = "X", Count = aantal, Priced = metPrijs, WithPhoto = aantal, WithLink = aantal
        };

        FieldMeasurement Beoordeel(FieldMeasurement nu, params FieldMeasurement[] eerder)
        {
            FieldCheck.Judge(nu, eerder, alle);
            return nu;
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Veldcontrole: wanneer is een daling verdacht");
        {
            var goed = Meting(16, 16);

            var leboncoin = Beoordeel(Meting(9, 0), goed);
            Check.Dat(leboncoin.Suspect.SequenceEqual(new[] { ListingField.Price }),
                $"0 van 9 met een prijs, normaal alles: verdacht ('{leboncoin.Warning}')");

            Check.Dat(Beoordeel(Meting(9, 8), goed).Suspect.Count == 0, "8 van 9 is een gewone schommeling");
            Check.Dat(Beoordeel(Meting(10, 6), goed).Suspect.Count == 0, "bij 10 zoekertjes is 60% nog niet verdacht");
            Check.Dat(Beoordeel(Meting(100, 60), goed).Suspect.Count == 1, "bij 100 zoekertjes is 60% dat wel");
            Check.Dat(Beoordeel(Meting(4, 0), goed).Suspect.Count == 0, "met 4 zoekertjes zegt een percentage niets");

            // Tweakers Vraag & Aanbod op 3 december 2026: 7 van 11 met een prijs, de rest "N.o.t.k.".
            var tweakers = Meting(11, 7);
            Check.Dat(Beoordeel(Meting(11, 4), tweakers).Suspect.Count == 0,
                "een site waar altijd al prijzen ontbreken, wordt met zichzelf vergeleken");

            Check.Dat(Beoordeel(Meting(337, 0)).Suspect.Count == 1,
                "geen enkele prijs bij de allereerste meting: ook verdacht");
            Check.Dat(Beoordeel(Meting(11, 7)).Suspect.Count == 0, "een lage eerste meting is dat niet");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Veldcontrole: het normaal, en wat een site hoort te geven");
        {
            var stuk = Meting(50, 0);
            stuk.Suspect.Add(ListingField.Price);
            Check.Dat(FieldCheck.Normal(new[] { stuk, stuk, Meting(50, 50) }, ListingField.Price) == 1,
                "verdachte metingen verschuiven het normaal niet");
            Check.Dat(FieldCheck.Normal(new[] { Meting(7, 0) }, ListingField.Price) is null,
                "en 0% wordt nooit het normaal");

            var zonderFoto = new SiteDefinition { TitleSelector = "a", PriceSelector = "b", UrlSelector = "c" };
            Check.Dat(!FieldCheck.ExpectedFields(zonderFoto).Contains(ListingField.Photo),
                "zonder ImageSelector wordt er geen foto verwacht");
            Check.Dat(FieldCheck.ExpectedFields(new SiteDefinition { Engine = SiteEngine.LinkText }).Count == 4,
                "de linkmotor heeft geen selectors en hoort alle vier de velden te geven");

            var label = new Listing { Title = "a", Url = "u", PriceLabel = "Catégorie : Ordinateurs." };
            Check.Dat(FieldCheck.Measure("X", new[] { label }, 0).Priced == 0,
                "tekst in het prijsvak die geen bedrag is, telt niet als prijs");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Veldcontrole: de hele weg, met een site die haar opmaak verandert");
        {
            var velden = "tpfl";

            using var site = new Proefsite();
            site.Antwoord = _ => Pagina(12, velden);

            var def = site.Site("Veldsite");
            def.ImageSelector = "img@src";

            var store = new SiteStore();
            store.Load();
            store.Add(def);

            var history = new HistoryStore();
            var runner = new SearchRunner(store, history);

            var zoek = new SavedSearch
            {
                Query = "cd",
                SiteSettings = new List<SiteSetting> { new() { Site = "Veldsite", Enabled = true } }
            };
            zoek.Id = history.Add(zoek);

            async Task<SearchOutcome> Beurt(string metVelden)
            {
                velden = metVelden;
                return await runner.RunAsync(zoek);
            }

            var gezond = await Beurt("tpfl");
            Check.Dat(gezond.All.Count == 12 && gezond.FieldWarnings.Count == 0 && history.GetFieldWarnings().Count == 0,
                "alles staat erop: geen waarschuwing");

            var een = await Beurt("tfl");
            Check.Dat(een.All.Count == 12 && een.FieldWarnings.GetValueOrDefault("Veldsite")?.StartsWith("0 van de 12") == true,
                $"de prijs verdwijnt: 12 zoekertjes, en toch een waarschuwing ('{een.FieldWarnings.GetValueOrDefault("Veldsite")}')");
            Check.Dat(een.SiteErrors.Count == 0 && zoek.FailureStreaks.Count == 0,
                "maar de site telt niet als mislukt, dus SiteRepair gaat er niet van af");
            Check.Dat(een.FieldsToReport.Count == 0, "na één keer nog geen melding");
            Check.Dat(new HistoryStore().GetFieldWarnings().ContainsKey("veldsite"), "de waarschuwing overleeft een herstart");

            var twee = await Beurt("tfl");
            Check.Dat(twee.FieldsToReport.SequenceEqual(new[] { "Veldsite" }), "na twee keer op rij wel");

            var drie = await Beurt("tfl");
            Check.Dat(drie.FieldsToReport.Count == 1, "is ze niet verstuurd, dan blijft ze klaarstaan");

            history.MarkFieldsReported("Veldsite");
            var stil = true;
            for (var i = 0; i < FieldCheck.KeepMeasurements + 3; i++)
                stil &= (await Beurt("tfl")).FieldsToReport.Count == 0;

            Check.Dat(stil, $"eenmaal verstuurd blijft het stil, ook na {FieldCheck.KeepMeasurements + 3} beurten");

            var metingen = history.GetFieldMeasurements("Veldsite");
            Check.Dat(metingen.Count == FieldCheck.KeepMeasurements + 1 &&
                      FieldCheck.Normal(metingen, ListingField.Price) == 1,
                $"oude metingen worden opgeruimd, maar de laatste goede blijft ({metingen.Count})");

            var hersteld = await Beurt("tpfl");
            Check.Dat(hersteld.FieldWarnings.Count == 0 && history.GetFieldWarnings().Count == 0,
                "de prijs is er weer: de waarschuwing is weg");

            var foto = await Beurt("tpl");
            Check.Dat(foto.FieldWarnings.GetValueOrDefault("Veldsite")?.Contains("met foto") == true, "de foto verdwijnt: gezien");

            var link = await Beurt("tpf");
            Check.Dat(link.FieldWarnings.GetValueOrDefault("Veldsite")?.Contains("met link") == true, "de link verdwijnt: gezien");

            // Een kaart zonder titel geeft de motor niet terug: er komen er nul binnen.
            var titel = await Beurt("pfl");
            Check.Dat(titel.All.Count == 0 &&
                      titel.FieldWarnings.GetValueOrDefault("Veldsite")?.Contains("0 van de 12 zoekertjes met titel") == true,
                $"de titel verdwijnt: gezien, al geeft de site dan niets ('{titel.FieldWarnings.GetValueOrDefault("Veldsite")}')");

            var voor = history.GetFieldMeasurements("Veldsite")[0].Id;
            velden = "tfl";
            def.BrowseUrlTemplate = def.SearchUrlTemplate;
            var blader = await runner.RunAsync(new SavedSearch { SiteSettings = zoek.SiteSettings }, markSeen: false,
                bladeren: new BrowseRequest());
            Check.Dat(blader.All.Count == 12 && history.GetFieldMeasurements("Veldsite")[0].Id == voor,
                "bladeren wordt niet gemeten");
        }

        // ---------------------------------------------------------------------------
        Check.Groep("Veldcontrole: het teken op de tab");
        {
            var def = new SiteDefinition { Name = "Tabsite" };
            var tab = new SiteTab(def, SourceFactory.Create(def)) { FieldWarning = "geen prijzen" };
            Check.Dat(tab.HasWarning && !tab.HasError, "een waarschuwing toont het teken, zonder de site mislukt te noemen");

            tab.ErrorText = "gaf geen antwoord";
            Check.Dat(tab.WarningText.Contains("geen prijzen") && tab.WarningText.Contains("gaf geen antwoord"),
                "een fout en een waarschuwing staan er allebei");
        }
    }

    /// <summary>Een resultatenpagina met enkel de gevraagde velden: t(itel), p(rijs), f(oto), l(ink).</summary>
    private static string Pagina(int aantal, string velden)
    {
        var html = new StringBuilder("<html><body>");

        for (var i = 0; i < aantal; i++)
        {
            html.Append("<div class='item'>");
            html.Append(velden.Contains('l') ? $"<a class='t' href='/x/{i}'>" : "<a class='t'>");
            if (velden.Contains('t')) html.Append($"Zoekertje {i}");
            html.Append("</a>");

            // Zoals bij leboncoin: het vak blijft staan, met iets anders erin.
            html.Append(velden.Contains('p') ? $"<span class='p'>€ {i + 1}</span>" : "<span class='p'>Catégorie : Consoles.</span>");
            if (velden.Contains('f')) html.Append($"<img src='/f/{i}.jpg'>");
            html.Append("</div>");
        }

        // Opvulling, anders lijkt de pagina op een controlepagina; zie Proefsite.
        return html.Append("<footer>").Append('x', 70_000).Append("</footer></body></html>").ToString();
    }
}
