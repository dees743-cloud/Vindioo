using System.Text.Json;
using Vindioo.Models;
using Vindioo.Services;
using Vindioo.Sources;

namespace Vindioo.Checks;

/// <summary>JSON die in een gewone webpagina zit (<see cref="SiteDefinition.JsonScriptSelector"/>), zoals Subito, Willhaben en OLX.</summary>
internal static class ScriptJsonChecks
{
    // De velden in een andere volgorde per zoekertje, zoals Willhaben ze echt geeft.
    private const string Lijst =
        "{\"lijst\":{\"ads\":[" +
        "{\"titel\":\"kaart 1\",\"velden\":[{\"name\":\"PLAATS\",\"values\":[\"Wien\"]},{\"name\":\"PRICE\",\"values\":[\"49\"]}],\"foto\":\"https://f.test/1\"}," +
        "{\"titel\":\"kaart 2\",\"velden\":[{\"name\":\"PRICE\",\"values\":[\"4.99\"]},{\"name\":\"PLAATS\",\"values\":[\"Graz\"]}],\"foto\":\"\"}," +
        "{\"titel\":\"kaart \\\"3\\\"\",\"velden\":[{\"name\":\"PLAATS\",\"values\":[\"Linz\"]}]}]}}";

    private static string Pagina(string script) => "<html><body><p>kaartjes</p>" + script + new string('x', 70_000) + "</body></html>";

    public static async Task RunAsync()
    {
        Check.Groep("JSON in een webpagina (JsonScriptSelector)");

        using var site = new Proefsite();
        var gevraagd = new List<string>();
        var inhoud = Pagina($"<script id='__NEXT_DATA__' type='application/json'>{Lijst}</script>");
        site.Antwoord = adres => { lock (gevraagd) gevraagd.Add(adres); return inhoud; };

        var def = site.Site("Scriptsite");
        (def.Kind, def.JsonScriptSelector, def.ItemSelector, def.TitleSelector) = (SiteKind.Json, "script#__NEXT_DATA__", "lijst.ads", "titel");
        (def.PriceSelector, def.LocationSelector) = ("velden.[name=PRICE].values", "velden.[name=PLAATS].values");
        (def.ImageSelector, def.UrlSelector, def.PageTemplate) = ("foto::append(?rule=klein)", "titel", "");

        async Task<List<Listing>> Zoek() => await SourceFactory.Create(def).SearchAsync("x", 100, null, null, default);

        void Klopt(List<Listing> l, string waar)
        {
            Check.Dat(l.Count == 3 && l[0].Price == 49 && l[1].Price == 4.99m && l[2].Price is null,
                $"{waar}: drie zoekertjes, elk met zijn eigen prijs ({string.Join(", ", l.Select(x => x.Price))})");
            Check.Dat(l.Select(x => x.Location).SequenceEqual(new[] { "Wien", "Graz", "Linz" }), $"{waar}: [name=...] kiest op naam en niet op plaats");
        }

        var gewoon = await Zoek();
        Klopt(gewoon, "__NEXT_DATA__");
        Check.Dat(gewoon[0].ImageUrls.SequenceEqual(new[] { "https://f.test/1?rule=klein" }) && gewoon[1].ImageUrls.Count == 0,
            "::append plakt iets achter een adres, en niets achter een lege waarde");
        Check.Dat((await GenericSource.ReadFieldsAsync("<script id='f'>\"https://f.test/1?rule=auto\",\"https://f.test/2?rule=auto\"</script>",
                "script#f::match(\"(https://f\\.test/[^\"]+)\\?rule=auto\")::append(?rule=jpeg)"))
                .SequenceEqual(new[] { "https://f.test/1?rule=jpeg", "https://f.test/2?rule=jpeg" }),
            "::append werkt ook achter ::match, op elke foto");
        Check.Dat(GenericSource.CountItems(def, inhoud) == 3, "en het natellen van een site leest hetzelfde blok");
        Check.Dat(site.Koppen.All(k => k.Contains("text/html")), "er wordt om een webpagina gevraagd, niet om JSON");

        // OLX: JSON als tekst in een script, met ander spul eromheen.
        inhoud = Pagina($"<script id='cfg'>\n window.__A__ = \"{{}}\";\n window.__STATE__ = {JsonSerializer.Serialize(Lijst)};\n window.__B__ = 1;\n</script>");
        def.JsonScriptSelector = "script#cfg::match(__STATE__\\s*=\\s*(\"[^\\n]*\");)";
        var olx = await Zoek();
        Klopt(olx, "JSON als tekst in een script");
        Check.Dat(olx[2].Title == "kaart \"3\"", $"aanhalingstekens in een titel overleven het ({olx[2].Title})");
        Check.Dat(def.WaitSelector() == "script#cfg", $"een browser wacht op het script zelf ({def.WaitSelector()})");

        inhoud = Pagina("");
        var fout = "";
        try { await Zoek(); } catch (InvalidOperationException ex) { fout = ex.Message; }
        Check.Dat(fout.Contains("site veranderd"), $"zonder het blok een fout, nooit 'niets gevonden' ('{fout}')");

        // Langs de brug komt een webpagina, ook al is de site JSON.
        var brug = BridgeServer.Instance;
        brug.Start();
        if (brug.PortBusy)
            Console.WriteLine("     (overgeslagen: poort 8731 is bezet)");
        else
        {
            using var extensie = new NepExtensie(brug.Token);
            inhoud = Pagina($"<script id='__NEXT_DATA__' type='application/json'>{Lijst}</script>");
            (def.JsonScriptSelector, def.UseBridge) = ("script#__NEXT_DATA__", true);
            var viaBrug = await SourceFactory.Create(def).SearchAsync("x", 100, null, new Progress<List<Listing>>(), default);
            Klopt(viaBrug, "via de brug");
            Check.Dat(extensie.Opdrachten.All(o => !o.Stream), "en zonder tussentijdse versies: een half script is geen JSON");
        }

        Check.Groep("Een eigen filter midden in de zoek-URL ({filter:sleutel})");

        var olxSite = new SiteDefinition
        {
            Name = "Padsite", BaseUrl = "https://pad.test", SearchUrlTemplate = "https://pad.test/{filter:cat}/q-{query}/?s=1",
            PageTemplate = "&page={page}", Filters = new() { ["priceMin"] = "&van={value}" },
            CustomFilters = { new() { Key = "cat", Fragment = "{value}", EmptyFragment = "alles", Options = { new() { Label = "Alles", Value = "alles" }, new() { Label = "Computers", Value = "elektro/pc" } } } }
        };
        var keuze = new SearchFilters { PriceMin = 10 };
        keuze.Custom["cat"] = "elektro/pc";
        var url = SearchUrlBuilder.Build(olxSite, "sound blaster", keuze, 2);
        Check.Dat(url == "https://pad.test/elektro/pc/q-sound%20blaster/?s=1&van=10&page=2", $"rubriek in het pad, prijs erachter, en geen van beide dubbel ({url})");
        url = SearchUrlBuilder.Build(olxSite, "x", null);
        Check.Dat(url == "https://pad.test/alles/q-x/?s=1", $"niets gekozen: het EmptyFragment ({url})");
        Check.Dat(SiteUrlCheck.IsVeilig(olxSite, out var reden), $"en zo'n bestand mag geïmporteerd worden ('{reden}')");

        olxSite.SearchUrlTemplate = "https://pad.test{filter:cat}/q-{query}/";
        olxSite.CustomFilters[0].EmptyFragment = "@127.0.0.1:8731";
        Check.Dat(!SiteUrlCheck.IsVeilig(olxSite, out _), "een bestand dat 'niets gekozen' naar deze pc laat wijzen, wordt geweigerd");
        (olxSite.CustomFilters[0].EmptyFragment, olxSite.SearchUrlTemplate) = ("pad.test", "https://{filter:cat}/q-{query}/");
        olxSite.CustomFilters[0].Options[0].Value = "pad.test";
        olxSite.CustomFilters[0].Options[1].Value = "127.0.0.1";
        Check.Dat(!SiteUrlCheck.IsVeilig(olxSite, out _), "en een latere keuze die dat doet ook");
    }
}
