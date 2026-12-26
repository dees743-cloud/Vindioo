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

# De veldcontrole: wel zoekertjes, maar geen prijs

`FieldCheck`, erbij op 26 december 2026. Alles hierboven let op sites die **niets** geven. Een site
die haar opmaak half wijzigt, geeft nog evenveel zoekertjes, maar zonder prijs. Leboncoin deed dat:
negen resultaten, geen fout, geen enkele prijs.

De controle telt per site en per beurt hoeveel zoekertjes een titel, prijs, foto en link hebben, en
vergelijkt met wat voor die site normaal is.

**Ze doet geen enkel verzoek.** `SearchRunner` (zoek op `ControleerVelden`) geeft door wat er toch
al binnenkwam, ook langs de brug. De fout bij leboncoin was enkel te zien in de aangemelde browser;
een aparte controle als gast had niets gemerkt.

| Regel | Waarde | Waarom |
|---|---|---|
| `MinCount` | 5 zoekertjes | met minder zegt een percentage niets, en wordt er niet gemeten |
| `SmallDrop` | 50 punten lager, bij minder dan 20 zoekertjes | bij negen zoekertjes is één zoekertje al 11 punten |
| `LargeDrop` | 30 punten lager, vanaf 20 zoekertjes | dan weegt toeval minder |
| `NeverSeenFrom` | 0% bij minstens 10, zonder vorige meting | een site die al stuk was, heeft geen goed normaal |
| `ReportAfter` | 2 metingen op rij | dezelfde regel als bij een site die mislukt |

**Het normaal** is de middelste van de vorige goede metingen van die site, over alle zoekopdrachten
heen. Verdachte metingen en 0% tellen niet mee, anders wordt "stuk" vanzelf het nieuwe normaal. Een
site die een veld echt niet meer toont, krijg je stil door die selector in het sitebestand leeg te
maken: zonder selector wordt het veld niet verwacht.

**Wat je ziet:** het waarschuwingsteken op de tab van de site, een zin in de statusregel en, bij een
geplande zoekopdracht met meldingen aan, één melding. Daarna blijft het stil tot de site weer goed
is. De metingen staan in de tabel `fieldchecks`, de laatste twintig per site plus de laatste goede.

**Het telt niet als mislukking.** `SearchOutcome.FieldWarnings` staat los van `SiteErrors`, dus
`SiteRepair` gaat er niet van af. Dat is met opzet: een analyse kost geld.

**Een kaart zonder titel** geeft de motor niet terug, dus aan de resultaten zelf is een kapotte
titelselector niet te zien. Daarom zeggen de motoren welke kaarten ze weglieten (`IUntitledReporter`).

Een uitzondering is de linkmotor: toont Facebook een kaart zelf enkel met prijs en plaats
(`LinkTextSource.IsTitelloos`), dan telt die niet mee, tenzij geen enkele kaart een titel heeft. Bij
"486" waren het er 44 van de 102, vooral auto's en huizen, en dat gaf een valse waarschuwing.

**Wat ze niet ziet:** een prijs die er staat maar fout is, een daling die over veel beurten heel
langzaam gaat, en bladeren (dat is een ander soort lijst en wordt niet gemeten).

**Nagemeten** op de bewaarde resultaten van 3 december 2026, dertien sites: precies twee kregen een
waarschuwing, leboncoin (0 van 337 met een prijs) en Vinted (0 van 960). Die twee waren dus toen al
stuk. Tweakers Vraag & Aanbod gaf 7 van 11 met een prijs ("N.o.t.k." is geen bedrag) en kreeg er
terecht geen. Nog niet nagemeten: een echte beurt door de brug.
