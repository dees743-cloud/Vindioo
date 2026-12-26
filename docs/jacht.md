# De retro-pc-jacht

Gebouwd op 26 december 2026. Vraag van de eigenaar: geen lijst zoekwoorden invullen, Vindioo moet
zelf weten wat hij moet zoeken - een lot computers, losse videokaarten, geluidskaarten - binnen
retro-pc's. Alles staat in `Services/RetroPc.cs`; de knop is `HuntButton_Click`.

## Twee helften

1. **Breed zoeken** (`Terms`). Dertien zoekwoorden, in de taal van de site (`.fr`, `.de`, anders
   Nederlands). Ook vage, want wie een doos oude kaarten verkoopt, weet niet wat erin zit.
2. **Streng oordelen** (`Judge`). Vaste regels op titel en beschrijving, geen AI. De volgorde telt:
   eerst wat het zeker niet is, dan wat het zeker wel is, dan de vage titels.

Nagemeten op 1303 echte titels van 2dehands en Marktplaats in hun computerrubriek: 241 blijven
over. De zoekwoorden "geluidskaart", "socket 7", "videokaarten" en "computer onderdelen" leverden
samen 495 zoekertjes en geen enkel dat een ander woord niet ook vond; die staan er dus niet in.

Zonder rubriek is "486" vooral een autotype. Heeft een site een keuzefilter met "Computer..."
erin, dan zet `CreateSearch` dat aan. De app kent daarbij geen enkele site bij naam.

Een echte beurt op de zes sites die rechtstreeks antwoordden (26 december 2026): 18 seconden, zo'n
3080 zoekertjes opgehaald, 738 over. Op 2dehands, Marktplaats, Tweakers en kleinanzeigen klopt het
meeste. Op Delcampe is het grotendeels papier (reclames, boeken over Windows 98), en zet je die
site beter uit. De sites via de browser of de brug zijn nog niet op een echte beurt nagekeken.

## Verkeer

Per zoekwoord hoogstens 100 zoekertjes (`PerTerm`). Een site die rechtstreeks antwoordt krijgt
alle woorden elke beurt; een site via Playwright, de brug of de linkmotor drie per beurt
(`TermsPerSlowTurn`), wat het langst wacht eerst.

## Meldingen

Het vertrekpunt geldt hier **per zoekwoord en per site** (`SavedSearch.HuntTermsDone`): de eerste
keer dat een woord lukt, brengt het zijn hele voorraad mee, en daar komt geen melding van. Voor
een site die roteert, staat de controle op "verdacht leeg" uit: 0 voor "3dfx" na 40 voor
"pentium" zegt niets.

## Grens

Een site die niet op datum sorteert, kan bij een breed woord een nieuw zoekertje voorbij de
eerste 100 zetten. Nieuwste eerst vragen hoort in het sitebestand.
