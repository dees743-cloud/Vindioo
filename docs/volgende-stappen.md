# Volgende stappen

Onderdeel van de documentatie van Vindioo; de korte versie staat in
[CLAUDE.md](../CLAUDE.md).

## Volgende stappen

Wat er per site nog ontbreekt, staat bij "Nog open" in `SITES.md` van `vindioo-sites`.
Hieronder enkel wat aan de app zelf te doen valt.

1. **Facebook verliest soms een kwart van zijn kaarten tussen het scrollen en het lezen.**
   Het scrollen zelf is nagemeten en werkt (23 september 2026: 126 zoekertjes na 7 keer scrollen,
   98 resultaten in 18,0 s, zonder controlevraag). Wat er wegviel, is op 24 september uitgeplozen
   met de nieuwe logboekregel, en het bleek niet te liggen aan dubbels of aan kaarten zonder
   titel - daarvan zijn er maar 1 tot 3. Het scrollen telde 102 zoekertjes, en de motor kreeg er
   de ene beurt 102 te lezen en de andere maar 78; zie de linkmotor voor de cijfers. **De extra
   telling ligt er sinds 24 september**: het logboek zegt nu ook hoeveel zoekertjes er nog in de
   pagina staan vlak voor ze opgehaald wordt. Wat er nu nodig is, is een echte Facebook-beurt
   waarin het weer misgaat - dan wijst dat getal aan of de kaarten uit de pagina verdwenen of pas
   bij het uitlezen. De tabel in de linkmotor zegt wat welke uitkomst betekent.
2. Grote foto's op aanvraag. Bij sommige sites geeft de zoekpagina enkel kleine,
   bijgesneden foto's en staat de grote pas op de pagina van het zoekertje. Die
   ophalen kost een volledige browsersessie (5–10 s), dus niet tijdens het
   zoeken maar pas wanneer je erom vraagt.

   **Grotendeels gedaan**, via `LargeImageSelector` in het sitebestand - meestal is de grote
   foto hetzelfde adres met een andere maat erin, en dan kost het geen enkel extra verzoek.
   Geteld op 4 oktober 2026: **10 van de 15** sitebestanden hebben er een. Nog zonder:
   Vinted, Discogs, Tweakers V&A, Gamemania, en **Facebook** - daar staat de echte 960x720
   niet in de HTML van de zoekpagina, zie "Nog open" in `SITES.md`.
3. **AI-controle op een foto**, lokaal op de grafische kaart. Gevraagd op 24 september 2026:
   de AI moet zien wat de eigenaar zelf niet ziet - een doos vol dvd's waarvan de titels te klein
   zijn, of wat voor toestel er staat en welk typenummer erop staat. Vier stappen:

   - ~~De motor.~~ Gedaan op 24 september 2026: `PhotoAnalyzer` knipt, leest, ontdubbelt en
     vertelt. Zie "AI-controle op een foto" bij Wat je te zien krijgt.
   - ~~Rechtsklik op één foto.~~ Gedaan op 24 september 2026: *AI-controle op deze foto*, naast
     *Prijsindicatie*, met `PhotoInsightWindow`.
   - ~~Alle foto's van dat zoekertje.~~ Gedaan op 24 september 2026: `DetailImagesSelector` in het
     sitebestand, opgehaald door `DetailFetcher.FotosAsync`. Ingevuld op 25 september voor
     2dehands, Marktplaats en AlleVeilingen, op 26 september voor Facebook, Catawiki en eBay, en
     diezelfde dag voor Kleinanzeigen, AutoScout24, leboncoin en Discogs, en op 27 september
     voor Vinted - dus voor alle elf.
   - **Meerdere zoekertjes tegelijk**, met vooraf een schermpje dat zegt hoeveel foto's en
     hoelang. Vraagt dat de lijst en het raster meervoudige selectie aankunnen; nog na te kijken.

   **Google Lens via de brug** is apart besproken en bewust achteraan gezet: het is níet offline -
   je stuurt dan een foto naar Google - er is geen officiële weg naartoe, en een Google-pagina
   besturen breekt bij de eerste opmaakwijziging. Wat het wél goed kan is precies wat het lokale
   model niet kan: een typenummer opzoeken en gelijkaardige items vinden. Dus: de vier stappen
   hierboven eerst en helemaal lokaal, en Lens daarna als een aparte knop waarvan je weet dat er
   iets de deur uit gaat.
4. De brug verder laten scrollen zodat sites met lazy loading meer
   resultaten geven
5. Het automatisch zoeken kan verder:
   - Een gemiste beurt wordt enkel dezelfde dag ingehaald (zie "3. De planner"). Stond de
     app drie dagen dicht, dan draait "dagelijks" één keer, niet drie - en dat is
     vermoedelijk ook wat je wil.
   - **De koopjestak.** Stap één is klaar (26 december 2026): het wekkertje en de eerste beurt als
     vertrekpunt, zie "3e" in [zoeken.md](zoeken.md). Stap twee ook: Vindioo kiest zelf de
     zoekwoorden voor retro-pc's, zie [jacht.md](jacht.md). Nog open: de prijsindicatie vanzelf laten lopen
     over nieuwe zoekertjes, met een melding ver onder de mediaan. Dat vraagt een voorselectie, want
     elke indicatie zoekt zelf op andere sites.
   - Per zoekopdracht toont de teller wat je nog niet bekeek. Een lijstje "dit kwam er
     sinds gisteren bij" over alle zoekopdrachten samen bestaat nog niet.
5b. **Favorieten opvolgen** (gevraagd op 17 september 2026, in drie stappen; alleen de tweede
   staat nog open):
   - ~~of een favoriet **nog te koop** is, en tegen welke prijs nu~~ (klaar op 30 september 2026,
     zie "Favorieten opvolgen" bij Wat je te zien krijgt). ~~Het onthouden tussen twee starts~~ en
     ~~vanzelf nakijken op een schema~~ zijn er sindsdien bijgekomen: de einddatum en de
     meldingsinstellingen staan in de databank (0.21.0), en `PriceAlert` kijkt vanzelf na op een
     ritme met de rem erop (0.22.0). Zie `docs/favorieten.md`;
   - **iets gelijkaardigs** vinden: dezelfde zoektocht als de prijsindicatie levert die al op;
   - **de prijsindicatie** (klaar, zie "Prijsindicatie"). Nog open daarin: verkochte prijzen van
     eBay als sterkere bron, en meer sites met het vinkje (Kleinanzeigen gaf een gewoon verzoek op
     17 september een 403, en moet eerst nagemeten worden).
6. Losse eindjes: `country` en `photosOnly` staan nog als ongebruikte kolommen
   in de SQLite-tabel van bewaarde zoekopdrachten (`photosOnly` zit nu in het JSON-blokje `config`).
   De ballon in het systeemvak toonde "zoekhulp" als afzender, de naam van het
   proces. Sinds de exe `Vindioo.exe` heet is dat vermoedelijk opgelost - nog na te
   kijken; anders vraagt het een AppUserModelID.
7. Uit de adviesronde van 15 september 2026, nog niet gedaan:
   - **Tekststijlen opruimen.** `TitleText`, `HeadingText`, `BodyText` en `CaptionText`
     staan in `App.xaml` maar worden bijna niet gebruikt; de XAML telt veertien
     lettergroottes, en `SettingsWindow` regelt tekstniveaus met `Opacity`. Veel, maar
     mechanisch werk.
   - **Playwright-vervolgpagina's naast elkaar**, zie "Wat er nog te halen valt".
   - Het veld `Enabled` ("Standaard aangevinkt") in het sitebestand doet niets en staat niet
     meer in *Sites beheren*. ("Max. resultaten" in het venster van een zoekopdracht botste
     daar ook mee; dat veld is weg sinds 22 september 2026, zie "Resultaten over pagina's".)
   - De koppelcode-controle, de rijstroken en de kortere wachttijden zijn met een build en
     een testprojectje nagekeken, maar nog niet gemeten tijdens een echte zoekopdracht.
8. Uit de adviesronde van 16 september 2026 (zes adviseurs, zie `.claude\agents`). Gedaan:
   de planner die bleef hangen of nooit startte, het afsluiten van andermans Chrome,
   Enter die in de vorige bewaarde zoekopdracht schreef, de planner die het scherm
   overnam, Annuleren dat niet annuleerde, dubbelklikken dat elke link opende, een
   webpagina die de brugsites kon laten overslaan, stil falen (nul na veel, controlepagina's,
   verdwenen sites, meldingen die niet vertrokken, Engelse foutmeldingen), een hernoemde site,
   de brug in golven, pagina 1 meteen, gecomprimeerde antwoorden, IdPattern, de linkmotor,
   Discogs met een aanhalingsteken, de weergave (contrast, afknippen, smal venster,
   pictogrammen, knopstijlen) en het controleproject. Nog te doen:
   - **Enkel live na te gaan**: of Kleinanzeigen pagineert met `s-seite:{page}` in het pad, of
     Catawiki een datum heeft in `time@datetime`, en of de brug met extensie 1.7 werkt.
     (**eBay via de brug werkt**, nagemeten op 26 september 2026: "cd speler" gaf 15 resultaten,
     en een kavelpagina kwam binnen in 4,6 s. De 0 resultaten van september waren dus niet
     blijvend.)
   - **Tekststijlen** (punt 7) en het opruimen van ongebruikte sleutels in `App.xaml`.
   - **Snelheid**: zie "Wat er nog te halen valt".
   - **Toetsenbord**: het sitechipje en de tabs zijn niet met Tab te bereiken.
   - **Zonder extensie** wacht elke zoekopdracht met een brugsite 30 seconden; de melding zegt
     nu wel hoe je de extensie installeert.
   - ~~**GitHub**~~ (beslist op 17 september 2026, **gedaan op 27 september**): `Vindioo` en
     `vindioo-sites` staan als **privé**-repositories op `dees743-cloud`, met het afgeschermde
     noreply-adres als afzender. Nagekeken op de remote zelf, niet enkel lokaal: er staat geen
     `.claude/`, `.codex/`, `AGENTS.md` of `chatgpt_tips.md` op, en geen `bin`, `obj`, `.vs` of
     `.user`. Pushen gaat sindsdien na elke commit, zonder het apart te vragen.

     **Openbaar maken is een aparte beslissing**, en die is in twee stappen genomen. Op
     27 september 2026 luidde het antwoord nee, met drie dingen die eerst moesten gebeuren; op
     **29 september is `Vindioo` openbaar gezet** nadat die drie er waren:

     - een **README** als voordeur - wat het is, hoe je het bouwt, en meteen eerlijk dat de app
       zonder sites komt en waarom;
     - een **licentie** (MIT, zoals de eigenaar koos). Zonder licentie is een openbare
       repository "alle rechten voorbehouden": te lezen, maar niemand mag er iets mee;
     - **nagekeken wat er werkelijk openbaar wordt**, en dat is meer dan de huidige bestanden:
       bij een openbare repository is de **hele geschiedenis** mee te lezen. Nagemeten over alle
       50 commits: geen enkele API-sleutel, geen Telegram-token, geen e-mailadres, geen postcode
       en geen Facebook-regionummer. Het enige persoonlijke was de Windows-gebruikersnaam in vijf
       paden; die zijn algemeen gemaakt. Wat in de geschiedenis blijft staan, is de naam van de
       auteur bij elke commit - dat is bij elke openbare repository zo, en het e-mailadres is het
       afgeschermde noreply-adres.

     **`vindioo-sites` blijft privé, en dat is principieel.** Die bestanden en `SITES.md`
     beschrijven per site hoe je zijn robotbeveiliging omzeilt, met de namen erbij, en bij
     Tweakers staat er zwart op wit dat we een pad gebruiken dat hun `robots.txt` verbiedt:
     `sites/tweakers-va.json` zoekt op `/aanbod/zoeken`, en daar staat `Disallow: /aanbod/zoeken`
     tegenover (nagemeten 4 oktober 2026). Dat gaat enkel over de **tweedehandsmarkt**; de
     prijsindicatie laat hun zoekpagina juist met rust en werkt met hun eigen sitemap, zie
     `docs/prijs.md`. Dat hoort niet als handleiding op straat. Daar komt bij dat `sites/facebook.json` het nummer van
     de Marketplace-regio houdt, en dat is bij benadering een woonplaats.

     Dat de app zelf wél openbaar kan, komt door een keuze van ver daarvoor: **Vindioo kent geen
     enkele site bij naam.** Elke site is een bestand. Zonder die splitsing was deze beslissing
     niet te nemen geweest zonder de sites mee te geven.
9. ~~**De twee zoeklussen samenbrengen**~~ (uit de beoordeling door ChatGPT van 20 september 2026).
   **Gedaan op 23 september 2026**, in vier stappen met bij elke stap een proef: tussentijdse
   leveringen per site, zoeken zonder bewaarde zoekopdracht, voortgang en fouten per site, en dan
   de verhuizing zelf. `SearchRunner` is nu de enige die zoekt en het scherm toont enkel; zie
   "Het scherm zoekt niet meer zelf" bij Automatisch zoeken.

   Waarom het moest: `MainWindow.RunSearchAsync` en `SearchRunner.RunAsync` voerden allebei een
   volledige zoekopdracht uit, en elke regel moest dus twee keer geschreven worden. Dat kostte in
   september 2026 al twee keer werk ("nieuw tot je kijkt", de nieuwe rem) en gaf echte verschillen:
   de prijsgrens en de gewijzigde filters, allebei rechtgezet op 22 september (zie "Filters werken
   meteen op wat er al staat").

   **De inventaris** (22 september 2026, door Codex, daarna punt per punt nagekeken in de code)
   somde de verschillen op. Bedoeld zoals ze waren, en dus geen werk: los zoeken zonder bewaarde
   zoekopdracht, een onuitvoerbare beurt die toch een tijdstip krijgt, tussentijdse resultaten
   enkel op het scherm, het wachten op het bewaren, meldingen enkel van de planner, en *Recent*
   enkel bij zelf zoeken. Rechtgezet bij de verhuizing: een verdwenen site die het scherm stil
   liet vallen, "al gezien" bij een site die halverwege faalt, `LastViewed` dat op het einde
   opnieuw gelezen hoort te worden, en de volgorde van het bewaren. Annuleren kwam er op
   24 september bij, en daarmee is er van die lijst niets meer open; zie "Een zoekopdracht
   stoppen" bij Automatisch zoeken.

   Ook nuttig uit die ronde: **de afspeelknop van een zoekopdracht start de planner**
   (`_scheduler.RunAsync`), en niet `RunSearchAsync`. Dat laatste loopt bij het vergrootglas, bij
   Enter, bij het sluiten van een filterpopup, en bij het openen van een zoekopdracht zonder
   bewaarde resultaten.

## Bladeren, 3 december 2026

Erbij gekomen: het tabblad *Bladeren* - zonder zoekwoord de nieuwste zoekertjes van een site,
voorlopig enkel AlleVeilingen. Hoe het werkt staat in [scherm.md](scherm.md) (punt 5) en
[sites.md](sites.md) ("Bladeren"). Wat er nog open staat:

1. **Geen NIEUW-label.** Bladeren gebruikt een tijdelijke zoekopdracht zonder Id, en "nieuw"
   gaat over wat je bij díe zoekopdracht nog niet bekeek. Een **bewaarde bladeropdracht** - met
   een schema en meldingen, zoals een gewone zoekopdracht - lost dat op, en geeft meteen "wat
   kwam er sinds gisteren bij op AlleVeilingen" in een melding. `SearchRunner` kan het al
   (`bladeren: true`); wat ontbreekt is een plaats op schijf (het JSON-blokje `config`) en een
   manier om er een te maken.
2. **Meerdere sites tegelijk bladeren**, zoals de eigenaar voorstelde. De runner kan dat al -
   hij krijgt een lijst sites - maar de balk kiest er nu één.
3. **Andere sites.** Elke site bladert anders: per site meten welke volgorde "nieuwste eerst"
   geeft en of die vooraan of achteraan staat. Bij AutoScout24 is "bladeren" eerder een keuze
   van merk of soort; dat is zoeken zonder zoekterm (`AllowsEmptyQuery`), geen bladeren.
4. **De weg met de browser is niet nagemeten.** Het sitebestand van AlleVeilingen staat sinds
   3 december niet meer op `NeedsBrowser`: gemeten was het niet nodig (75 tot 414 ms per pagina
   zonder). Met de browser zijn het 10 verzoeken van zo'n 5 s en 270 kavels; zonder 20 en 570.
5. **De veilingen zelf tonen** - gebouwd op 5 december 2026 (*Toon: Veilingen*, zie
   [scherm.md](scherm.md) en `AuctionList` in [sites.md](sites.md)); de filters van de site
   werken er sinds diezelfde dag ook op (`UseSiteFilters`). Nog open: een veiling kan je niet
   bewaren of opvolgen, en de veilingen kennen geen eigen volgorde (de site kan op einddatum,
   startdatum en aantal kavels: `"o"` 1, 3, 7 en 8 in `fa`). Ook nog open: de prijsindicatie, de
   partijprijs en de AI-controle tonen hun foto nog via WPF (`new BitmapImage(new Uri(...))`) en
   missen dus dezelfde foto's als de kaarten vóór `FotoLader`. Wat er die dag gevraagd en gemeten werd: eerst de lijst met veilingen
   ("Magazijninventaris…, Vavato, 133 kavels, eindigt 7/12 15:00"), en na een klik hun kavels.
   Gemeten die dag: de startpagina van AlleVeilingen ís die lijst - 30 per pagina, 15 pagina's
   (de laatste 18), dus zo'n 440, al op sluitingstijd gesorteerd (van die dag 19:00 tot 4
   januari 2027). Een veilingkaart is een `article.card` met titel, plaats, "133 kavels" in
   `div[title='Aantal kavels']`, het einde in `div[title='Einddatum']` en het veilinghuis. De
   pagina van één veiling kwam binnen in 0,35 s, met 30 kavels per pagina in dezelfde kaartjes
   als de zoekpagina en paginaknoppen `?page=2`. Wat ontbreekt: een weergave voor een veiling
   (die is geen zoekertje) en een weg terug naar de lijst.

Gedaan op 5 december 2026: het tabblad haalt pas op als je een site kiest, en de **volgorde**
kies je in de balk (nieuwste, eindigt eerst, laagste en hoogste prijs) en past de site toe - zie
`BrowseOrders` in [sites.md](sites.md).

## Het herstel, 3 december 2026

Erbij gekomen: `SiteRepair`, dat zelf selectors zoekt voor een site die blijft mislukken en ze als
voorstel klaarlegt. Alles staat in [herstel.md](herstel.md), ook wat er nog nagemeten moet worden.

1. **Het herstel neemt niets over.** Dat is bewust (zie `herstel.md`), maar een knop *Overnemen* in
   de melding of in *Sites beheren* zou de laatste handeling wegnemen zonder de goedkeuring weg te
   nemen. Vraagt een venster dat het voorstel naast het bestaande zet, met de twee tellingen ernaast.

**Bewust niet: een AI-score tegen een vrije wens.** In dezelfde ronde werd ook een beoordeling
gebouwd: een veld "Wat je zoekt en waarom" bij de zoekopdracht, en een AI (`ListingJudge`) die elk
nieuw zoekertje daartegen een score en een reden gaf, met het beste bovenaan de melding. Op 3
december 2026 is dat weer weggehaald voor het ooit gecommit werd: de eigenaar vond het niet nuttig,
omdat je al zoekt via het zoekwoord en de wens daar enkel een reden aan toevoegt. Wie dit opnieuw
wil voorstellen, begint bij dat bezwaar. (Wat de eerste en enige echte poging opleverde: de API
weigerde het antwoordschema, omdat structured outputs geen `minimum`/`maximum` op een geheel getal
aanvaardt — goed om te weten voor elk ander schema.)

## Codeanalyse van 30 september 2026

Een collega liet de openbare code (commit `729f603`, versie 0.10.0) nalezen door een AI. Het
oordeel was mild over de code zelf; de grootste winst zat in **CLAUDE.md**, dat 281 kB groot was
en bij elke sessie volledig wordt ingeladen. Dat is opgelost (zie onderaan `CLAUDE.md`).

Wat er verder uit kwam, en wat ermee gebeurd is:

| | Punt | Stand |
|---|---|---|
| **Hoog** | de extensie haalt elke URL op die de app doorgeeft, met jouw cookies | **klaar** - twee sloten, zie `docs/brug.md` en `docs/sites.md` |
| Middel-laag | de `Id` uit een sitebestand ging ongefilterd in een bestandspad | **klaar**, zie `docs/sites.md` |
| Bug 1 | het zoekslot werd pas na het bewaren vrijgegeven, zonder eigen `finally` | **klaar** - anders wacht élke zoekopdracht daarna voor altijd |
| Bug 2 | een harde spatie in een prijs gaf `null`; de linkmotor maakte van "12.50" 1250 | **klaar** - één `PriceParser` voor beide motoren |
| Bug 3 | stoppen tijdens een brugsite telde als een fout van die site | **klaar** - een annulering is geen time-out meer |
| Bug 4 | twee Chrome's konden tegelijk op hetzelfde profiel starten | **klaar op 18 oktober 2026**, in twee keer. Het startslot werd statisch en de site-analyse leent uit `BrowserPool` - maar dat slot serialiseert enkel het *starten*, niet het naast elkaar openstaan, en de aanmeldknop maakt nog altijd een eigen fetcher. Pas met een bezette-profielmap is het dicht; zie `docs/prestaties.md` |
| Bug 5 | een Playwright-proces bleef achter bij een mislukte start | **klaar** - `try`/`finally` bij het starten én bij het afsluiten |
| Bug 6 | de brug zag de Chrome van Playwright voor die van de gebruiker aan | **klaar** - processen met ons eigen profiel tellen niet mee |
| Bug 7 | de afteltimer zat een uur fout rond de overgang naar de wintertijd | **klaar** - gerekend op de echte tijdlijn, zie hieronder |
| Bug 8 | de stopknop wachtte een trage pagina tot 45 s af | **klaar op 18 oktober 2026**, in twee keer. `GetHtmlAsync` kreeg de token mee, `GetJsonAsync` werd overgeslagen: daar duurde een afgebroken verzoek nog 32,2 s. Zie `docs/zoeken.md` |
| Middel | een ander programma kan poort 8731 eerst bezetten en zich als de app voordoen | **klaar** - app en extensie tekenen met HMAC, zie `docs/brug.md` |
| Middel | de koppelcode staat in de URL; elke `chrome-extension://`-herkomst wordt aanvaard | **klaar** - de code gaat helemaal niet meer mee, de Host-kopregel wordt nagekeken, en de CORS-kopregels komen enkel bij een verzoek dat zich bewees. Géén vast extensie-ID: zie `docs/brug.md` voor waarom dat hier niet werkt |
| Middel | een pagina die geanalyseerd wordt kan via verborgen tekst `baseUrl` elders laten wijzen | **klaar** - dezelfde host én hetzelfde schema, zie `docs/sites-toevoegen.md` punt 10. Blijft open: een `::replace` in een fotoselector kan nog een andere host inschuiven (kleinere schade: geen cookies) |
| Middel | de Anthropic-sleutel staat leesbaar in de omgevingsvariabelen van Windows | **klaar** - met DPAPI in `instellingen.json`, zie `docs/sites-toevoegen.md` |
| Laag | e-mail kan zich aanmelden zonder TLS | **klaar** - er gaat nooit een wachtwoord over een open lijn, zie `docs/zoeken.md` |
| Laag | de extensie vraagt toegang tot alle sites | **klaar** - toestemming per site, en de app geeft door welke sites ze nodig heeft; zie `docs/brug.md` |
| Onderhoud | geen CI: de controles draaien enkel als iemand eraan denkt | **klaar** - `.github/workflows/controles.yml`, zie `docs/fouten-opsporen.md` |
| Onderhoud | `MainWindow.xaml.cs` (2804 regels) en `SiteAnalyzer.cs` (2261) opsplitsen | **klaar** - zie hieronder |
| Onderhoud | dezelfde User-Agent staat vijf keer in de code | **klaar** - `Services/HttpFactory.cs` |
| Onderhoud | `public async void StartOpAchtergrond()` is geen event-handler | **klaar** - `StartOpAchtergrondAsync`, en App kijkt de taak na |

### Twee dingen die bij het nameten bovenkwamen

**Niet elke controle die je schrijft, bewijst de fout.** Bij bug 3 staat er nu ook een
`ct.ThrowIfCancellationRequested()` voor het wegschrijven, maar met de tegenproef (die regel
tijdelijk uit) slaagden de controles gewoon: er staat al eerder zo'n regel in de lus, dus dat
tweede vangnet gaat in de proef nooit af. Het blijft staan als vangnet, maar het is **niet**
aangetoond. De helft die wél stuk was, is het wel: met de oude `BridgeServer` gaf stoppen een
`TimeoutException`, en dus "gaf geen antwoord binnen de tijd" op de tab van die site.

**Een regel die van buiten komt, raakt ook je eigen proeven.** De nieuwe URL-controle bij het
importeren weigerde meteen een bestaande controle die sitebestanden importeerde die naar de
lokale proefsite (`http://127.0.0.1`) wezen. Terecht - haar proefgegevens wijzen nu naar een
gewone https-site. Let erop bij het schrijven van nieuwe controles: **importeren** is streng,
`Add` (een site die je zelf toevoegt) niet.

### Het opsplitsen van de twee grote bestanden

Gedaan op 1 oktober 2026, en met opzet **zuiver verschoven**: er is geen regel logica gewijzigd.
De snijlijnen kwamen niet van mij maar stonden er al - allebei de bestanden hadden nette
sectiemarkeringen, en die zijn de grenzen geworden.

| | was | nu |
|---|---|---|
| `SiteAnalyzer.cs` | 2256 regels | 298, plus `.Fetch` 467, `.Filters` 402, `.Advertentie` 385, `.Meten` 334, `.Paginering` 266, `.Prompts` 256 |
| `MainWindow.xaml.cs` | 2824 regels | 614, plus `.Zoeken` 787, `.Tabs` 418, `.Zoekopdrachten` 349, `.Tabbladen` 261, `.Menu` 239, `.Filters` 216 |
| `RunSearchAsync` | ~275 regels | **202**, met `ZoekenVoorbereiden` en `ZoekenAfrondenAsync` ernaast |

Dat het zuiver was, is **nageteld** en niet aangenomen: een script telde elke regel van het
origineel en van de nieuwe bestanden, en het enige verschil was de documentatiekop die elk nieuw
bestand erbij kreeg. Doe dat ook bij een volgende splitsing - een bouw die slaagt bewijst niet dat
er niets wegviel, enkel dat wat er staat compileert.

**Het middenstuk van `RunSearchAsync` is met rust gelaten.** Daar haken het slot, de annulering en
de `finally` in elkaar, en dat uit elkaar trekken is precies waar een stil verschil in sluipt -
zie de les over `SemaphoreFullException` in `docs/zoeken.md`. Het voorbereiden (de drie uitgangen
met hun eigen melding) en het afronden (het bewaren en het slot) staan er nu naast.

Nagemeten met het hoofdscherm buiten beeld, want de controles raken `MainWindow` niet: het venster
bouwt nog op, de knop *Nakijken* bij de favorieten werkt nog, en allebei de uitgangen van het
uitgenomen voorbereiden komen er goed uit - "Kies eerst welke sites meezoeken..." zonder
aangevinkte site, en "2dehands heeft een zoekterm nodig." bij een lege zoekterm.

## Tweede leesronde, 17-18 oktober 2026

Dezelfde collega liet de code opnieuw nalezen, nu op commit `069f0eb` (versie 0.23.0). Acht
punten over beveiliging (SEC-1 tot SEC-8) en een handvol kleinere. Wat ermee gebeurd is staat per
onderwerp in de documentatie; hier enkel de stand en wat er bij het nameten anders bleek.

| Punt | Stand |
|---|---|
| SEC-1 | **klaar** - de importcontrole kijkt naar de gebouwde URL, en de hosts staan nu in de vraag voor je op Importeren duwt; zie `docs/sites.md` |
| SEC-2 | **klaar** - na een doorverwijzing loopt het eindadres opnieuw door de hostcontrole, en het moet dezelfde host houden; zie `docs/brug.md` |
| SEC-3 | **klaar** - elk patroon uit een sitebestand krijgt een tijdslimiet (`SitePattern`); zie `docs/sites.md` |
| SEC-4 | **klaar** - samen met SEC-1 |
| SEC-5 | **klaar** - wat de app najaagt moet op de site zelf staan. Een **foto** mag wél op een vreemde host (elke site gebruikt een CDN); wat niet mag is een ander adres op je eigen netwerk |
| SEC-6 | **klaar** - elke socketfout bij het starten van de brug betekent "de brug werkt niet", niet "de app kan niet starten"; zie `docs/brug.md` |
| SEC-7 | **klaar** - zes logregels schreven een volledig adres weg zonder `Log.Url`, niet drie. Een controle leest nu de broncode zelf; zie `docs/fouten-opsporen.md` |
| SEC-8 | **klaar** - een punt op het eind van een hostnaam en een IPv4-adres in een IPv6-jasje kwamen langs de prive-controle |
| B8, B4 | **klaar** - zie bug 8 en bug 4 hierboven: allebei waren ze in de vorige ronde al "klaar" verklaard |

**Drie keer bleek het rapport niet te kloppen**, en dat is het vermelden waard omdat het de
werkwijze bevestigt: eerst meten, dan aanpassen.

- "Een fragment moet met `?` of `&` beginnen" zou AlleVeilingen slopen: zijn fragmenten zitten in
  een JSON-blok en beginnen met een aanhalingsteken. De controle kijkt nu naar de **gebouwde**
  URL in plaats van naar de vorm van het fragment.
- "Hetzelfde veilige-adressenfilter" voor SEC-5 (https en geen prive-adres) liet vier controles
  omvallen: de proefsite draait op `http://127.0.0.1`. De regel werd "dezelfde host als de site",
  wat bovendien scherper is.
- "Nagemeten op 24 september stond er meer dan honderd keer in CLAUDE.md": één keer. Een vorm van
  "gemeten" stond er 119 keer in. De strekking klopte, het getal hoorde bij iets anders.

**En twee keer bleek het rapport te voorzichtig.** SEC-7 noemde drie logregels; het waren er zes.
SEC-8 noemde "de app en de extensie"; in de extensie was alleen de punt-op-een-naam open, want
Chrome's eigen URL-ontleder knipt de punt bij een IP al weg.

**Wat "klaar" hier betekent.** Bug 4 en bug 8 stonden vorige ronde al op klaar en waren het niet:
allebei was de helft gedaan die zichtbaar was. Een rij in deze tabel zegt dus "dit is aangepakt en
nagemeten", niet "hier valt nooit meer iets te halen".
