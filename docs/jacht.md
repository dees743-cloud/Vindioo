# De retro-pc-jacht

Gebouwd op 26 december 2026. Vraag van de eigenaar: geen lijst zoekwoorden invullen, Vindioo moet
zelf weten wat hij moet zoeken - een lot computers, losse videokaarten, geluidskaarten - binnen
retro-pc's. Alles staat in `Services/RetroPc.cs`; de knop is `HuntButton_Click`.

## Twee helften

1. **Breed zoeken** (`Terms`). Een twintigtal zoekwoorden in de taal van de site (`.fr`, `.de`, anders
   Nederlands), ook vage, want wie een doos oude kaarten verkoopt, weet niet wat erin zit. Daarachter
   de naam van elk gewild stuk (`RetroValue.Products`): wat aan die lijst toegevoegd wordt, wordt
   vanzelf ook gezocht.
2. **Streng oordelen** (`Judge`). Vaste regels op titel en beschrijving, geen AI. De volgorde telt:
   eerst wat het zeker niet is, dan wat het zeker wel is, dan de vage titels.

Verraadt het adres de taal niet, dan zet `SearchLanguage` in het sitebestand ze vast: `"en"` bij
Etsy. "Isa card" staat niet bij de Engelse woorden: dat gaf op Etsy bijna enkel voetbalkaarten.

Een site met verkopers uit meer landen noemt er meer dan een: `"nl,it,es,pt"`. Vinted België toont ook
Italiaanse, Spaanse en Portugese zoekertjes (27 december 2026, gemeten aan de titels; het land zelf staat niet op
de pagina). Achttien woorden geprobeerd, met hoeveel `Judge` er bruikbaar vindt:

| Woord | Bruikbaar | Woord | Bruikbaar |
|---|---|---|---|
| schede video agp | 88 van 96 | placa grafica agp | 78 van 96 |
| schede isa | 79 van 96 | tarjeta grafica agp | 71 van 96 |
| scheda audio isa | 47 van 51 | tarjeta de sonido isa | 14 van 17 |
| scheda madre 486 | 22 van 27 | placa base 486 | 13 van 19 |
| placa de som isa | 12 van 15 | | |

Samen 15 gewilde stukken, waaronder een AWE64 van € 29. "Lotto computer" (8 van 96), "ordenador antiguo", "computador antigo" en
"placa base antigua" (elk een 22-tal) vielen af. Op eBay niet gemeten: dat gaf meteen een foutpagina.
Wel stonden er al Italiaanse titels tussen de AWE64's van een bewaarde pagina.

Wallapop (`"es,it,pt"`, 27 december 2026): 38 van de 48 woorden gaven samen 1678 zoekertjes, allemaal met prijs, foto
en link. "Tarjeta grafica agp" 95 van 100 bruikbaar, "placa de som isa" 91, "tarjeta de sonido isa" 87 van 99.

**Een nieuwe site doet vanzelf mee** (`AddNewSites`, 26 december 2026): bij de volgende beurt van
een bestaande jacht, en in haar instellingenvenster. Wat je zelf uitvinkte, blijft uit.

Nagemeten op 1303 echte titels van 2dehands en Marktplaats in hun computerrubriek: 241 blijven
over. De zoekwoorden "geluidskaart", "socket 7", "videokaarten" en "computer onderdelen" leverden
samen 495 zoekertjes en geen enkel dat een ander woord niet ook vond; die staan er dus niet in.

Op 27 december 2026 zo'n 75 andere woorden gemeten, telkens wat ze opleverden bovenop de bestaande.
Op Marktplaats: "matrox" 20 nieuwe, "tnt2" 15, "vintage pc" 13, "oude computeronderdelen" 13, "retro
hardware" 12. Op kleinanzeigen: "tnt2" 23, "486 mainboard" 21, "socket 7" 19, "matrox" 17, "vlb"
15, "mainboard slot 1" 15, "radeon 9800" 14. "simm" en "edo ram" gaven er op Marktplaats elk 23, maar
dat is los geheugen, en dat is zelden iets waard. "olivetti", "tulip", "crt monitor" en "zip drive": bijna niets.

Zonder rubriek is "486" vooral een autotype. Heeft een site een keuzefilter met "Computer..."
erin, dan zet `CreateSearch` dat aan. De app kent daarbij geen enkele site bij naam.

Een echte beurt op de zes sites die rechtstreeks antwoordden (26 december 2026): 18 seconden, zo'n
3080 zoekertjes opgehaald, 738 over. Op 2dehands, Marktplaats, Tweakers en kleinanzeigen klopt het
meeste. Op Delcampe is het grotendeels papier (reclames, boeken over Windows 98), en zet je die
site beter uit. De sites via de browser of de brug zijn nog niet op een echte beurt nagekeken.

Allegro Lokalnie (`"pl"`, 27 december 2026), bruikbaar per opgehaalde pagina: "karta dźwiękowa isa" 36 van de 37,
"karta graficzna agp" 60 van de 60, "karta isa" 57 van de 60, "płyta główna 486" 11 van de 13, "płyta główna
socket 7" 50 van de 60, "stare podzespoły komputerowe" 51 van de 60 en "retro komputer" 34 van de 60. Weggelaten:
"stary komputer" (6 van de 60) en "zestaw komputerów" (1 van de 60).

## Loten om zelf te bekijken

Gevraagd op 27 december 2026, met een voorbeeld van Wallapop: "Lote componentes PC retro para revisar",
€ 0, "escucho ofertas", één foto met een tiental kaarten. Wie zoiets verkoopt, weet niet wat hij heeft.
Tot dan kwam zo'n lot soms binnen, maar kreeg het nooit een label: er is geen stuk om mee te vergelijken.

`RetroValue.IsVagueLot` herkent ze aan de titel: een woord voor een hoop, een woord voor kaarten of
onderdelen, en iets dat zegt dat het oud is. Geheugen, processors, kabels, voedingen, netwerkkaarten en
"defekt" vallen af. Het label heet "LOT, zelf bekijken" (amber, `Listing.IsLot`) en is met opzet **geen koopje**: geen
winstbedrag, en het telt niet mee in het bolletje. In de lijst staan ze onder de koopjes.

Tot € 75 (`LotMaximum`) of zonder prijs, geen veilingen, vier per beurt (`LotsPerTurn`), want elk kost een
pagina. Leest het model op de foto's een gewilde naam, dan staat die erbij: "misschien met een ...".

Gemeten op zes sites: 83 loten, 73 tot € 75 of zonder prijs. Per zoekwoord, wat het toevoegde: "konvolut
grafikkarten" 15, "konvolut karten pc" 8, "konvolut pc teile" 5, "lote componentes pc retro" 8, "lote tarjetas pc" 7, "lotto schede pc" 7 (en 10
op Vinted), "lotto componenti pc" 4, "lote placas pc" 4. In het Nederlands is de oogst klein: "partij
videokaarten" 2, "lot pc onderdelen" en "partij pc onderdelen" elk 1. De Franse en Engelse woorden ("lot cartes
pc", "lot composants pc", "pc cards lot") zijn niet gemeten: leboncoin en eBay gaan via de brug.

## Topmodellen onder de gamekaarten

Gevraagd op 28 december 2026: kaarten die later retro kunnen worden. Nagekeken op resaleprices.com
(gemiddelde vraagprijs op eBay Amerika), Marktplaats en 2dehands. Vraagprijzen dus, want eBay gaf een foutpagina
bij de verkochte stukken.

| Kaart | Gemiddeld gevraagd | In de lijst |
|---|---|---|
| GeForce GTX 295 | $ 167 (3 zoekertjes) | ja |
| GeForce GTX 690 | $ 146 (13), op Marktplaats een bod van € 156 | ja |
| eerste GeForce GTX Titan | $ 96 (26) | ja |
| GeForce 8800 GTX | geen gemiddelde; op Marktplaats € 80 | ja |
| GeForce 8800 Ultra | geen gemiddelde; op eBay verkocht van $ 30 tot $ 400 | ja |
| GeForce GTX 480 | $ 58 (15) | nee |
| GeForce GTX 580 | $ 55 (19) | nee |

De GTX 480 en 580 vallen af: een koopje moet € 30 winst laten (`MinimumGain`), en dat lukt bij € 55 bijna nooit. Ook
de vijf andere worden pas een koopje als de jacht zelf een prijs vond, met dezelfde regels als de rest.

Verwar ze niet: de Titan X, Xp, Black, Z en V zijn andere kaarten, en "Titan GTX" is een skijas van Spyder.
De Quadro-kaarten staan er met opzet niet in.

## Verkeer

Per zoekwoord hoogstens 100 zoekertjes (`PerTerm`). Elke site krijgt elke beurt "awe64", "sound
blaster" en "3dfx" (`EveryTurn`), en daarnaast de woorden die het langst wachten: tien op een site
die rechtstreeks antwoordt (`TermsPerTurn`), twee via Playwright, de brug of de linkmotor
(`TermsPerSlowTurn`), of op een site met een pauze (`PauseSeconds`). Tot 27 december 2026 kreeg een rechtstreekse site alles elke beurt, en gaf
Vinted telkens na het vijftiende woord een 429: "partij computers" en "lot computers" kwamen daar
nooit aan bod. eBay gaf na vijftien pagina's in twee minuten een foutpagina. Na een halfuur lukte één zoekwoord, en een minuut later weigerde het opnieuw. Een zoekwoord kostte er toen drie pagina's, omdat de reclamekaart vooraan meetelde; nu één.

Wat die andere woorden vonden, blijft staan tot hun woord opnieuw aan de
beurt was, hoogstens twee dagen (`RetroPc.Stays`). Tot 26 december 2026 verdween het na één beurt: na
drie beurten toonde de lijst van leboncoin enkel nog wat de laatste drie woorden vonden.

## Koopjes

Sinds 26 december 2026 meldt een jacht niet meer wat nieuw is, maar wat **goedkoop** is
(`RetroValue`, `RetroWatch`). Drie soorten:

- **Een gewild stuk aan hoogstens de helft** van wat het opbrengt. De lijst (`Products`) komt van
  de eigenaar: 3dfx, de populaire Sound Blasters, en enkele kaarten en moederborden van toen. Op 27
  december 2026 aangevuld met wat er op eBay duur verkocht was en Vindioo niet herkende (Roland, AdLib,
  Game Blaster, Vortex 2, Pro Audio Spectrum, Yamaha XG).
- **Een topstuk zonder prijs** (3dfx, AWE64 Gold, Gravis), enkel als het er net bijkwam.
- **Een set computers** tot € 50 (`SetMaximum`). Daar bestaat geen marktprijs voor.

**Waarom niet gewoon de prijsindicatie.** "Voodoo 2" heeft geen modelnummer dat ze herkent, en
2dehands en Marktplaats hadden samen maar nul tot drie prijzen voor de meeste stukken. Met alle
rechtstreekse sites van de jacht erbij: Voodoo 2 zes prijzen (mediaan € 215), Voodoo 1 elf
(€ 125), AWE64 Gold vijf (€ 300). De mediaan zelf rekent `PriceIndicator.Reeks` uit.

**Verkoopprijzen gaan voor.** Een vraagprijs is wat iemand hoopt. Heeft een site een
`SoldSearchUrlTemplate`, dan zoekt `LookupSoldAsync` op wat er echt verkocht is: één stuk per
beurt, elk om de twee weken, bewaard in `marketprices` onder "(verkocht)". De mediaan van 738
verkopen op eBay (december 2026): Voodoo 5 € 474, Gravis € 426, MT-32 € 249, AWE64 Gold € 238,
Voodoo 2 € 224, Voodoo 3 € 169, Vortex 2 € 169, Sound Canvas € 162, Banshee € 140, AWE32 € 113, AWE64
€ 62, Sound Blaster 16 € 50. Bij minder dan tien verkopen telt het laagste kwart (`SoldValue`), en er moet
minstens € 30 tussen kost en opbrengst zitten (`MinimumGain`), sinds 29 december 2026 ook als er enkel vraagprijzen zijn. Voor een AWE64 vroeg men elders € 90 tot 100: een "koopje" van € 45 is
er dus geen. Bij "beste voorstel geaccepteerd" toont eBay de vraagprijs, dus de echte ligt iets lager.

**De prijs tot bij je thuis** (`RetroWatch.Cost`): met de verzending als de site die toont
(`ShippingSelector`), en 21 % btw op het geheel als het van buiten de EU komt. Een AWE64 van
€ 14,43 uit Engeland kostte zo € 40, en was volgens de verkoper "Not Working". Eventuele andere
invoerkosten zitten er niet in. Wat "untested" is, krijgt "ongetest" op de kaart.

**Winst tot.** Staat er een verkoopprijs, dan zet de kaart erbij wat er hoogstens overblijft: de verkoopprijs min
de prijs tot bij je thuis. "Tot", want wat het verkopen zelf kost, verschilt per site en zit er niet in.

**Andere bronnen voor verkoopprijzen** (27 december 2026): AmiBay heeft een verkooparchief, maar met vrije tekst,
veel stukken per onderwerp en vaak "elders verkocht". Bruikbaar om zelf na te kijken, niet om automatisch te lezen.

**Al gereserveerd of verkocht** (27 december 2026). `ReservedSelector` leest het op de zoekpagina,
`DetailReservedSelector` op de pagina van het zoekertje; zo een zoekertje is geen koopje, en een gemeld
koopje verliest zijn label. Komt het weer vrij, dan telt het opnieuw. Aanleiding: twee nagekeken koopjes van
leboncoin, een AWE64 Gold van € 10 en een Voodoo 2 van € 90, hadden allebei al een koper ("Achat en cours").
Voor kleinanzeigen is er nog geen selector: op de 175 bewaarde kaarten stond er nergens "Reserviert".

**Ouder dan negen maanden telt niet** (`RetroWatch.Verjaart`, 274 dagen, 31 december 2026). Een site haalt een oud
zoekertje niet weg, dus een kaart die al lang verkocht is blijft staan met haar oude prijs. Aanleiding: op leboncoin een
Diamond 3Dfx van € 25 (van 15 mei 2023) en een Voodoo 2 van € 100 (van 28 november 2020). Leboncoin toont de datum niet in
de lijst, enkel op de pagina van het zoekertje; daarom kijkt `TeOud` nog eens zodra die pagina vlak voor het melden toch al
gelezen is, zonder extra verkeer. `ZoekertjeOuderdom` leest ook "een jaar geleden". Een veiling en een onbekende datum
blijven meetellen. Geldt enkel voor de retro-jacht, niet voor "Muziek en film". Een koopje dat al gemeld was, verliest zijn
label enkel als de lijst zelf een datum geeft.

**Een label kan ook weer weg**: kost een gemeld stuk meer dan drie kwart van wat het opbrengt, dan
is het geen koopje meer. Met die marge, anders komt en gaat het label van beurt tot beurt.

**Eén zoekertje, één melding** (`BargainLessons.Fresh`). Verliest iets zijn label en komt het terug, dan zonder tweede bericht, tenzij de
prijs minstens een tiende zakte. Een ALS100 en een hengel kwamen op 28 december 2026 twee keer: melden rekende met de prijzen van die beurt
erbij, nakijken enkel met de bewaarde. Nu gebruiken ze allebei dezelfde (`Hier`, `Reference`).

**Prijzen die niet te geloven zijn** (`Credible`): onder een vijfde van de mediaan telt een prijs niet mee, vanaf drie prijzen. Eén Voodoo 4 van
€ 5,59 tussen € 251, € 279 en € 700 maakte de waarde € 5,59; nu is dat € 251,64. Bij elke prijs staat voortaan de titel, zodat
een strengere regel ook oude prijzen kan weren (`Saved`).

**Verkeer.** De prijs van een stuk wordt één keer per week opgezocht, hoogstens vier stukken per
beurt, en enkel als er een te koop staat. Vraagprijzen blijven negentig dagen meetellen, zodat
de vergelijking voor zeldzame stukken groeit. Bij minder dan drie andere
prijzen telt een stuk pas onder 35 % van de laagste (`ShareOfLowest`), en een topstuk zonder enkele
prijs tot € 50 (`TopMaximum`).

**Als de titel het stuk niet noemt.** Aanleiding: een AWE64 van € 10 op leboncoin die enkel "Carte
Son Soundblaster" heette. Een site zoekt ook in de beschrijving, dus "awe64" als zoekwoord vindt
hem; daarna leest `RetroWatch` van zo'n vage titel (`RetroValue.IsVague`) tot € 60 de pagina, vier
per beurt en elke pagina één keer (tabel `readpages`). Bij Vinted is de titel vaak enkel het merk
("3DFx") en staat het model in de link; `RetroPc.FullTitle` plakt die woorden erbij.

**Een ander model in de titel is niet vaag** (`NamesOtherModel`, `Fits`, 29 december 2026). Een ATI Rage, een Radeon 7200 en een Sound Blaster
Live heetten Voodoo 2 of Sound Blaster 16 omdat de verkoper die kaart in zijn tekst noemde. Een PCI-kaart wordt uit de beschrijving ook geen AWE64.
Een ESS- of ALS-kaart die "Sound Blaster Pro" in de titel zet, is er geen (`IsLookalike`). En bij "Wave Blaster" moet iets van
geluid of Creative staan: zes van de zeven meldingen waren jetski's, een zwemband, een hengel.

Nagemeten op de 98 gemelde stukken en spellen met een prijs om mee te vergelijken tot 28 december 2026: 44 vallen nu af.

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

**eBay**: de beschrijving zit in een iframe op een andere host en is niet te lezen. De staat en de
opmerking van de verkoper staan wel op de pagina, en dat volstaat voor "werkt niet". Het adres van
een zoekertje draagt er per zoekopdracht andere kenmerken; daarom telt enkel het nummer als identiteit
(`GenericSource.SchoonAdres`). Voordien stond dezelfde kaart er tot drie keer, en werd ze elke beurt
opnieuw gemeld: 423 zoekertjes waren er 370.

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
keer dat een woord lukt, brengt het zijn hele voorraad mee, en dat telt niet als "net bijgekomen". Bij
een jacht staat de controle op "verdacht leeg" uit: 0 voor "3dfx" na 40 voor
"pentium" zegt niets.

## Grens

Een site die niet op datum sorteert, kan bij een breed woord een nieuw zoekertje voorbij de
eerste 100 zetten. Nieuwste eerst vragen hoort in het sitebestand.

## Startprijzen, woorden die iets opleverden, en rust

- **Startprijzen.** Er wordt één stuk per beurt opgezocht bij de verkopen, dus de meeste stukken hadden nog geen verkoopprijs. Tot er
  drie zijn, geldt de mediaan van de 738 eBay-verkopen hierboven (`RetroValue.StartValue`, twaalf stukken). Echte verkopen winnen
  altijd, en die van jezelf tellen mee.
- **"Winst vóór verzending tot"** staat er zodra de verzendkost niet gekend is. Vroeger stond er dan "winst tot", alsof verzending
  gratis was. Er wordt geen bedrag verzonnen.
- **Een zoekwoord dat al een koopje opleverde** (en dat jij niet afkeurde) krijgt één plaats per beurt, op voorwaarde dat het niet in
  de laatste drie beurten zat. Er komt geen verzoek bij: het neemt de plaats van een ander woord in. Loten tellen niet mee, want die
  geeft elk breed woord.
- **Een kwartier tussen twee jachten** (`SearchScheduler.BetweenHunts`). Vlak na elkaar kregen dezelfde sites een half uur lang vragen,
  en toen weigerde Vinted (28 december 2026). Zelf starten mag altijd.
- **Kaarten die geen computerkaarten zijn**: telefoonkaarten, prentkaarten en visitekaartjes werden gemeld als lot oude kaarten. Van de
  44 gemelde loten waren er zo drie, en een vierde was een lot cd-branders.
