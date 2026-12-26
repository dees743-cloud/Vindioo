# De retro-pc-jacht

Gebouwd op 26 december 2026. Vraag van de eigenaar: geen lijst zoekwoorden invullen, Vindioo moet
zelf weten wat hij moet zoeken - een lot computers, losse videokaarten, geluidskaarten - binnen
retro-pc's. Alles staat in `Services/RetroPc.cs`; de knop is `HuntButton_Click`.

## Twee helften

1. **Breed zoeken** (`Terms`). Vijftien tot zeventien zoekwoorden, in de taal van de site (`.fr`, `.de`, anders
   Nederlands). Ook vage, want wie een doos oude kaarten verkoopt, weet niet wat erin zit.
2. **Streng oordelen** (`Judge`). Vaste regels op titel en beschrijving, geen AI. De volgorde telt:
   eerst wat het zeker niet is, dan wat het zeker wel is, dan de vage titels.

Verraadt het adres de taal niet, dan zet `SearchLanguage` in het sitebestand ze vast: `"en"` bij
Etsy. "Isa card" staat niet bij de Engelse woorden: dat gaf op Etsy bijna enkel voetbalkaarten.

**Een nieuwe site doet vanzelf mee** (`AddNewSites`, 26 december 2026): bij de volgende beurt van
een bestaande jacht, en in haar instellingenvenster. Wat je zelf uitvinkte, blijft uit.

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
alle woorden elke beurt. Een site via Playwright, de brug of de linkmotor krijgt elke beurt
"awe64", "sound blaster" en "3dfx" (`EveryTurn`), en daarnaast twee andere (`TermsPerSlowTurn`), wat
het langst wacht eerst. Wat die andere woorden vonden, blijft staan tot hun woord opnieuw aan de
beurt was, hoogstens een dag (`RetroPc.Stays`). Tot 26 december 2026 verdween het na één beurt: na
drie beurten toonde de lijst van leboncoin enkel nog wat de laatste drie woorden vonden.

## Koopjes

Sinds 26 december 2026 meldt een jacht niet meer wat nieuw is, maar wat **goedkoop** is
(`RetroValue`, `RetroWatch`). Drie soorten:

- **Een gewild stuk aan hoogstens de helft** van de mediaan elders. De lijst (`Products`) komt van
  de eigenaar: 3dfx, de populaire Sound Blasters, en enkele kaarten en moederborden van toen.
- **Een topstuk zonder prijs** (3dfx, AWE64 Gold, Gravis), enkel als het er net bijkwam.
- **Een set computers** tot € 50 (`SetMaximum`). Daar bestaat geen marktprijs voor.

**Waarom niet gewoon de prijsindicatie.** "Voodoo 2" heeft geen modelnummer dat ze herkent, en
2dehands en Marktplaats hadden samen maar nul tot drie prijzen voor de meeste stukken. Met alle
rechtstreekse sites van de jacht erbij: Voodoo 2 zes prijzen (mediaan € 215), Voodoo 1 elf
(€ 125), AWE64 Gold vijf (€ 300). De mediaan zelf rekent `PriceIndicator.Reeks` uit.

**Verkeer.** De prijs van een stuk wordt één keer per week opgezocht, hoogstens vier stukken per
beurt, en enkel als er een te koop staat. Vraagprijzen blijven negentig dagen meetellen, zodat
de vergelijking voor zeldzame stukken groeit. Bij minder dan drie andere
prijzen telt een stuk pas onder 35 % van de laagste (`ShareOfLowest`), en een topstuk zonder enkele
prijs tot € 50 (`TopMaximum`).

**Als de titel het stuk niet noemt.** Aanleiding: een AWE64 van € 10 op leboncoin die enkel "Carte
Son Soundblaster" heette. Een site zoekt ook in de beschrijving, dus "awe64" als zoekwoord vindt
hem; daarna leest `RetroWatch` van zo'n vage titel (`RetroValue.IsVague`) tot € 60 de pagina, vier
per beurt en elke pagina één keer (tabel `readpages`). Bij Vinted is de titel vaak enkel het merk
("3DFx") en staat het model in de link; `RetroPc.FullTitle` plakt die woorden erbij. Of een
zoekertje al bezet is, weet Vindioo niet.

**Voor iets een koopje heet, leest `RetroWatch` de beschrijving** (`RetroValue.Denies`), één pagina
per koopje. Een "soundblaster awe64" van € 5 op Vinted was enkel de driver-cd.
Een set computers idem (`DeniesSet`): stuk of modern volgens de pagina, dan geen koopje.

**Wat bij een kaart hoort maar er geen is** (`RetroValue.IsAccessory`). Twee lijsten in de talen van
de sites. `Part` is het nooit zelf: houder, handleiding, reclame, onderzetter, lege doos. `Extra` kan
ook bij een kaart horen: koeler, kabel, driver-cd. Die telt als het verkochte wanneer ze vóór het
stuk staat, bij "voor"/"für"/"pour", of wanneer niets op de kaart zelf wijst (`Card`: het geheugen,
of het woord kaart). Wat na "met" of "+" komt, telt niet. Op 3102 echte titels haalde dat dertien valse
koopjes weg en geen enkele kaart. Een oude valse treffer verliest zijn label bij de volgende beurt.

**De foto lezen als titel en beschrijving zwijgen** (`RetroPhoto`, 27 december 2026). Het model op je
eigen pc (Ollama, zie [ai-foto.md](ai-foto.md)) leest de namen van hoogstens vier foto's, en de
gewone regels zoeken daar een gewild stuk in. Het model oordeelt niet zelf. Gemeten op 56 bekende
kaarten: "MODEL: CT4390" las het foutloos, maar elke keer noemde het de kaart "van later", en een
Voodoo 1 heette twee keer een netwerkkaart. Enkel een vage titel zonder typenummer komt in aanmerking
(`WorthPhoto`), acht per beurt en elk één keer; 2 seconden per foto, en zo'n 50 seconden per beurt
tot de achterstand weg is. Oogst op 3280 zoekertjes: 73 keken het waard, 34 daarvan met een prijs
tot € 60, en één koopje - een "Soundkarte Sound Blaster" van € 20 die een Audigy 2 ZS is. Staat
Ollama uit, dan wacht het zoekertje; bij een spel op volledig scherm slaat de beurt dit over.

**"Creative" als zoekwoord** kwam van de eigenaar. Los gaf het op kleinanzeigen nul bruikbare van de
25 en op Vinted twee van de 100: luidsprekers, stempels en naaimachines. "Creative ct" (hun
modelnummers) gaf er op kleinanzeigen 19 van de 25, "creative isa" op Vinted 24 van de 100.

**eBay geeft geen beschrijving**: het sitebestand heeft geen `DetailDescriptionSelector`, dus daar
beslist de titel alleen.

**Waar je ze ziet.** De koopjes staan altijd bovenaan, welke volgorde er ook gekozen is en ook met
"Enkel nieuwe" aan (`ListingComparer.BargainsFirst`), en de zoekopdracht krijgt een groen bolletje
met hun aantal. De eerste versie zette ze enkel vooraan in de lijst zelf; de gekozen volgorde
(laagste prijs) schoof ze daarna weer tussen 690 andere, en enkel de e-mail toonde ze.

**Wat niet meetelt**: een lopende veiling, € 1 of € 2, defect, onderdelen en handleidingen. Voor
de mediaan ook geen hele pc of een doos; als koopje wel, want een pc met een Voodoo 2 erin voor
minder dan de kaart alleen is er net een. Dit is dus niet de koopjesmarkering die er in
september uitging: die vergeleek binnen één lading en rekende biedingen mee.

**Big box-spellen** (`RetroGames`) hebben een eigen lijst, want daar hangt alles van de titel af.
De richtprijs is een vaste winkelprijs (retrogameking.com, 26 december 2026; de eigenaar wees die
aan): alles vanaf € 60, zonder de verzegelde. Een koopje kost hoogstens de helft daarvan. Van de
meeste titels stonden er elders nul tot twee te koop, te weinig voor een mediaan. "Big box" moet
in de titel of de beschrijving staan. Het zoekwoord loopt zonder de rubriek Computers. Enkel de
gewilde titels komen in de lijst; de andere spellen zouden de jacht overspoelen. De prijzen
verouderen: wie ze ververst, past ook de datum hierboven aan.

## Vertrekpunt

Het vertrekpunt geldt hier **per zoekwoord en per site** (`SavedSearch.HuntTermsDone`): de eerste
keer dat een woord lukt, brengt het zijn hele voorraad mee, en dat telt niet als "net bijgekomen". Voor
een site die roteert, staat de controle op "verdacht leeg" uit: 0 voor "3dfx" na 40 voor
"pentium" zegt niets.

## Grens

Een site die niet op datum sorteert, kan bij een breed woord een nieuw zoekertje voorbij de
eerste 100 zetten. Nieuwste eerst vragen hoort in het sitebestand.
