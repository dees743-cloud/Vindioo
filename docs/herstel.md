# Een site die zichzelf herstelt

Onderdeel van de documentatie van Vindioo; de korte versie staat in [CLAUDE.md](../CLAUDE.md).

Een site die haar opmaak wijzigt geeft **geen fout maar een lege lijst**. `SavedSearch.VerdachtLeeg`
ziet dat al ("nul, terwijl het vorige keer 240 waren") en na twee beurten komt er een melding — maar
daarna stond je er zelf voor: de zoekpagina openen, in Chrome de nieuwe klassenaam opzoeken, het
sitebestand aanpassen.

Dat is precies het werk dat `SiteAnalyzer` al kan. Alle onderdelen lagen er los:

- `SavedSearch.FailureStreaks` houdt per site bij hoeveel beurten op rij mislukten
- `SiteAnalyzer.AnalyzeAsync` kan een zoekpagina opnieuw analyseren
- `AnalysisCheck.Listings` is een **telling met de echte motor**, geen bewering van de AI

`SiteRepair` hangt ze aan elkaar: drie mislukte beurten op rij → de zoekpagina opnieuw laten
analyseren → geeft het voorstel echte zoekertjes, dan ligt het als sitebestand klaar met een
melding erbij (`Notifier.NotifyRepairAsync`).

## Het stelt voor, het doet niet

De app schrijft **nooit** zelf in `%APPDATA%\Vindioo\sites`. Dan verandert er stil wat de app doet,
en bij een slecht voorstel is het origineel weg. Het voorstel komt in `%APPDATA%\Vindioo\herstel`
(`AppPaths.RepairFolder`) te staan, als een sitebestand dat de app kan importeren, en jij neemt het
over met *Sites importeren uit map*.

Dat is met opzet de weg die er al was: zo komt er geen tweede manier bij om een site binnen te
krijgen, en die weg heeft zijn eigen controles op de URL en de hosts (zie [sites.md](sites.md)).

De identiteit blijft van het origineel: `Id`, `Name`, `UseBridge` en `NeedsBrowser` komen van de
bestaande site en niet uit de analyse. Bij het importeren moet dit de site **vervangen** en er geen
tweede naast zetten, en de analyse verzint een naam uit wat de pagina over zichzelf zegt — zelden
letterlijk dezelfde. Hoe de pagina binnenkomt blijft ook staan: dat is door de app vastgesteld,
maar de bestaande site heeft er maanden bewijs voor en een eenmalige analyse één meting.

## Drie remmen, en elk lost iets anders op

| Rem | Waarde | Wat het voorkomt |
|---|---|---|
| `AppSettings.RepairSites` | **standaard uit** | een analyse kost zo'n 50 cent en dit gaat af terwijl er niemand kijkt |
| `SiteRepair.HerstelNa` | 3 beurten | één lege beurt kan een controlepagina zijn, of een zoekterm die echt uitverkocht is |
| `SiteRepair.WachttijdUren` | 24 uur per site | een site die écht stuk is, zou anders elk uur een analyse uitlokken |

De schakelaar staat in het venster *Meldingen en achtergrond*, in een eigen blok "Een stukgelopen site zelf
herstellen" — niet tussen de schakelaars die niets kosten.

`HerstelNa` staat één hoger dan `SavedSearch.MeldenNaMislukkingen`, en dat is geen willekeur: je
krijgt eerst de melding dat er iets stuk is, en pas daarna gaat de app zelf kijken. Zo komen de twee
berichten niet in dezelfde minuut aan.

De wachttijd wordt weggeschreven **vóór** de poging en niet erna. Loopt de analyse vast of valt de
app uit, dan mag dezelfde site morgen opnieuw — maar niet over een halfuur.

## Nul is ook een uitkomst

Geeft ook de nieuwe analyse nul zoekertjes, dan komt er **geen** melding. Dan zit het niet in de
selectors maar in de pagina zelf: een controlepagina, een verlopen aanmelding, of de site ligt
eruit. Dat hoort de gebruiker niet als goed nieuws te krijgen.

Wat afvalt als kandidaat: een site zonder `SearchUrlTemplate` (niets te analyseren), de linkmotor
(die werkt met een heel ander soort beschrijving dan wat de analyse teruggeeft), en een site die
niet meer bestaat.

## Waarom het na `Completed` hangt

In `SearchScheduler.RunAsync`, na `Completed?.Invoke`. Een analyse duurt een minuut of meer, en de
resultaten van deze beurt horen niet zo lang op het scherm te wachten. De melding die eruit komt
gaat over de **volgende** beurt, niet over deze.

En in een eigen `try`: dezelfde regel als bij de veilingwaarschuwing en de prijswacht — wat extra
is, mag de planner niet stilleggen.

## Wat hiervan nog niet nagemeten is

Gebouwd en door de controles gehaald op 3 december 2026 (`HerstelChecks`: welke site in aanmerking
komt, en de remmen). Dat is de logica eromheen; het herstel zelf heeft nog **nooit echt gedraaid**.
Wat er nog moet gebeuren:

1. **Het herstel één keer uitlokken.** Met een proefmap via `VINDIOO_DATA` (nooit in de echte
   `sites`-map): een kopie van een site waarvan je zelf een selector stukmaakt, drie beurten laten
   mislukken, en nakijken of het voorstel importeerbaar is en de site echt **vervangt** in plaats
   van verdubbelt.
2. **Wat één poging kost.** De 50 cent komt van de gewone site-analyse in `AddSiteWindow`
   (zie [sites-toevoegen.md](sites-toevoegen.md)) en is hier niet apart gemeten.
