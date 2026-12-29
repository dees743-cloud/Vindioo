// Controles voor Vindioo.
//
// Draaien, vanuit de projectmap, terwijl Visual Studio gewoon open mag blijven:
//
//     dotnet run --project tests\Vindioo.Checks
//     dotnet run --project tests\Vindioo.Checks -- --snel      (zonder de trage controles)
//     dotnet run --project tests\Vindioo.Checks -- --deel 1/4  (enkel dat deel, om er vier naast elkaar te draaien)
//
// Waarom geen xUnit: dat pakket staat niet in de lokale NuGet-cache, en dit hier heeft
// niets nodig wat de app zelf niet al gebruikt. Elke controle drukt OK of FOUT af; de
// uitvoer eindigt met "ALLES OK" of het aantal fouten, en de exitcode is 0 of 1.
//
// Drie regels waar alles hier aan vastzit:
//
// 1. Nooit aan de echte gegevens komen. VINDIOO_DATA wijst naar een nieuwe, lege map,
//    en dat moet gebeuren voor iets anders AppPaths aanraakt: SiteStore en Log vragen
//    hun pad al bij het laden van hun klasse. Daarna wordt nagekeken dat het gelukt is.
// 2. Geen netwerk naar echte sites. Een site die iets moet teruggeven, is een lokale
//    proefsite op 127.0.0.1 (zie Proefsite.cs). Een echte site verandert van dag tot
//    dag, en dan zegt een rode controle niets over de code.
// 3. Geen Chrome en geen Playwright. Wat de brug doet, wordt nagebootst met verzoeken
//    zoals de extensie of een webpagina ze stuurt.

using System.IO;
using Vindioo.Checks;
using Vindioo.Services;

var data = Path.Combine(Path.GetTempPath(), "vindioo-checks", $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}");
Directory.CreateDirectory(data);
Environment.SetEnvironmentVariable("VINDIOO_DATA", data);
// En ook niet aan de grafische kaart: een proef zegt zelf wat er op de foto staat.
Vindioo.Services.RetroPhoto.VoorControles = _ => Task.FromResult<IReadOnlyList<string>?>(null);

if (!string.Equals(AppPaths.Folder, data, StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine($"STOP: de gegevensmap is {AppPaths.Folder} en niet {data}. Er is niets gecontroleerd.");
    return 2;
}

Check.Snel = args.Contains("--snel");
Console.WriteLine($"Gegevensmap: {data}");

// Met --deel 1/4 draait enkel dat vierde: vier vensters naast elkaar zijn samen veel sneller klaar. Elk deel heeft zijn eigen
// gegevensmap. De twee die poort 8731 nodig hebben, staan bewust in dezelfde stap.
var stappen = new Func<Task>[]
{
    PlannerChecks.RunAsync,
    PaginaChecks.RunAsync,
    StilFalenChecks.RunAsync,
    SitesChecks.RunAsync,
    PrijsChecks.RunAsync,
    VergelijkChecks.RunAsync,
    WisselkoersChecks.RunAsync,
    () => { PricewatchChecks.Run(); return Task.CompletedTask; },
    NieuwChecks.RunAsync,
    RetroPcChecks.RunAsync,
    MediaJachtChecks.RunAsync,
    KoopjesChecks.RunAsync,
    VerbeteringChecks.RunAsync,
    FotoChecks.RunAsync,
    FavorietChecks.RunAsync,
    () => { VeilingChecks.Run(); return Task.CompletedTask; },
    VeilingChecks.RunAsync,
    PrijswachtChecks.RunAsync,
    RechtsklikChecks.RunAsync,
    PrijslezerChecks.RunAsync,
    () => { HerstelChecks.Run(); return Task.CompletedTask; },
    VeldChecks.RunAsync,
    () => { RasterChecks.Run(); return Task.CompletedTask; },
    BladerChecks.RunAsync,
    () => { DocsChecks.Run(); return Task.CompletedTask; },
    () => { ImportChecks.Run(); return Task.CompletedTask; },
    () => { BrowserChecks.Run(); return Task.CompletedTask; },
    BrowserChecks.RunAsync,
    async () =>
    {
        await BrugChecks.RunAsync();
        // Bewust NA de brugcontroles: deze start de brug, en die blijft daarna luisteren tot het einde.
        // Stond ze ervoor, dan vond BrugChecks poort 8731 bezet: drie controles FOUT en de rest van de
        // groep stil overgeslagen. Dat zie je enkel met Vindioo dicht, dus op GitHub (28 december 2026).
        await ScriptJsonChecks.RunAsync();
    }
};

var deel = args.SkipWhile(a => a != "--deel").Skip(1).FirstOrDefault()?.Split('/').Select(int.Parse).ToArray() ?? new[] { 1, 1 };
for (var i = 0; i < stappen.Length; i++)
    if (i % deel[1] == deel[0] - 1) await stappen[i]();

return Check.Einde();
