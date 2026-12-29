# Het tabblad Koopjes

Gebouwd op 28 december 2026. Vraag van de eigenaar: de koopjes uit de mails ook in Vindioo zien, "koopje" of "geen koopje"
aanduiden met een reden, en de lokale AI van die reden laten leren.

## Wat waar staat

| | |
|---|---|
| `MainWindow.Koopjes.cs`, `BargainsPanel` in `MainWindow.xaml` | het tabblad: periode, filter, oordeel, reden, "Geleerde regels" |
| `HistoryStore.Koopjes.cs` | de tabellen `bargainlog` (elk gemeld koopje) en `lessons` (de regels) |
| `BargainLessons.cs` | van reden naar regel, en de regels toepassen bij elke beurt |
| `ListingLanguage.cs` | in welke taal een film is |

`bargainlog` staat los van `bargains`. Die laatste houdt enkel het label bij dat er **nu** op een kaart staat, en raakt het kwijt zodra
iets geen koopje meer is. De eerste keer wordt het logboek gevuld met wat nog in de bewaarde resultaten staat: op de databank
van de eigenaar 147 van de 206. Van de andere 59 was enkel het label bewaard en geen titel.

## Wat vanzelf gaat en wat niet

- **"Geen koopje"** werkt meteen, ook zonder reden en zonder AI: dat zoekertje krijgt geen label en geen melding meer.
- **Met een reden** leest de AI ze en probeert er een regel van te maken die ook voor andere zoekertjes geldt.
- **"Koopje"** maakt geen regel. Het is wel een rem: een regel die zo'n stuk zou weghalen, gaat niet vanzelf aan.
- **Staat Ollama uit**, dan wacht de reden (`IsPending`). `RetryPendingAsync` probeert opnieuw als het tabblad opengaat en voor elke jacht.

Wat een regel tegenhoudt, staat onder "Tegengehouden". Duid je daar iets aan als koopje, dan gaat de regel uit.

## De AI kiest, de code beslist

Het model vult geen regel in. Het kiest uit een vaste lijst **wat het probleem is**, en **welk woord uit het zoekertje** daarbij hoort. De code maakt
daar een regel van, of geen:

| Probleem | Regel |
|---|---|
| taal | soort + taal ("vhs in het Italiaans"). De taal komt uit je reden of uit het zoekertje, nooit van het model |
| verkeerd voorwerp, niets waard, kapot | soort + woord ("retro-pc met 'manuel' in de tekst") |
| soort niet gewenst | het woord als het in je reden staat, anders de hele soort |
| verzending | de site |
| te duur, vertrouwen, anders | geen |

**Een regel gaat enkel vanzelf aan als ze smal is**: hoogstens een kwart van de bekende koopjes (`MaximumShare`), bij een woord 3 %
(`MaximumShareForWord`). Een hele soort of een hele site is altijd een voorstel dat je zelf aanzet.

**Een regel op één woord wacht op een tweede afkeuring** (29 december 2026). De eerste keer is ze een voorstel; keur je een ánder zoekertje af en
komt daar dezelfde regel uit, dan gaat ze aan (`ProposedFor`). Zette je ze zelf uit, dan blijft ze uit. Aanleiding: uit "grote partij
mainframe-onderdelen" werd de regel "grote", en die hield "Grote partij van 29 videokaarten" tegen. Woorden over grootte,
aantal, staat of ouderdom ("grote", "diverse", "variadas") staan nu ook niet meer in de keuzelijst (`TeAlgemeen`).

### Gemeten

Negentien redenen bij echte zoekertjes, qwen3.5:9b, ongeveer 1 s per reden. De allereerste keer laden duurde 19,6 s.

- **Eerste versie**, het model vult de regel zelf in: "lijkt me nep" werd een regel tegen alle cd's. Weggegooid.
- **Probleem en woord kiezen**: veel beter, maar het nam "de" als woord voor een defecte kaart. Dat hield 17 van de 148 tegen.
  Vandaar de lat van 3 %, en geen kleine woorden in de keuzelijst (`Words`).
- **Eerst laten vertalen**, dan kiezen: het vindt "manuel" bij "enkel de handleiding" en "HS" bij "defect".

Stand op 28 december, van de 19: tien regels (vier over taal, zes op een woord), drie voorstellen, zes keer "enkel voor dit zoekertje". Van die zes
zijn er drie terecht (te duur, nep, prijs per stuk); bij een opblaasband, een jetski en een GeForce 210 had een regel gekund. Eén regel was zwak:
postkaarten werden herkend aan "couple". Daarom staat elke regel in de lijst en kan ze uit.

**Wijzig de vraag (`Question`) niet zonder opnieuw te meten.** Elk woord erin verschoof andere gevallen.

## Taal bij films

Een zoekertje zegt bijna nooit in welke taal een film is. `ListingLanguage.Spoken` kijkt naar wat er letterlijk staat, dan naar de taal waarin
de verkoper schrijft, dan naar de taal van de site. De laatste twee enkel voor Italiaans, Frans, Duits en Spaans: daar worden films
nagesynchroniseerd. Bij platen en cd's telt enkel wat er staat, want Black Sabbath uit Milaan is geen Italiaanse plaat.

Dit telt ook mee in de prijs (`MediaHunt.SameLanguage`): een film ligt enkel naast verkopen in zijn eigen taal, en een vhs die niet
Engelstalig is krijgt de prijs uit de titellijst niet.

## Sinds je vorige bezoek, en alles op de kaart

Het tabblad draagt een groen getal: hoeveel er gemeld is en nog geen oordeel kreeg sinds je er laatst keek
(`AppSettings.BargainsViewedAt`, `CountBargainsSince`). Open je het tabblad en is er iets nieuws, dan staat de periode vanzelf op
"Sinds je vorige bezoek". Op de kaart zelf zitten "Openen op de site" en de ster. Een klik op de melding op je pc opent dit
tabblad (`Notifier.LastBalloonWasBargains`).

## Gekocht en verkocht

Bij een koopje vul je in wat je betaalde en waarvoor je het verkocht (`boughtPrice`, `soldPrice` en `soldAt` in `bargainlog`). De
kaart toont de winst, en rechtsboven staat het totaal van wat in de lijst staat. Bij de retro-jacht telt je eigen verkoop daarna mee
als verkoopprijs van dat stuk (`GetOwnSales`, `RetroWatch.Proceeds`). `LogBargain` komt niet aan die bedragen, dus ze blijven staan
als het zoekertje opnieuw gemeld wordt.

## Oordelen vanuit Telegram

Staan foto's bij Telegram aan, dan krijgen de eerste zes koopjes elk een eigen bericht met foto en de knoppen "Koopje" en "Geen
koopje"; de rest komt samen in een lijst. Een antwoord op zo'n bericht is je reden, en die gaat dezelfde weg als op het tabblad.

- **Vindioo vraagt het zelf aan Telegram** (`getUpdates`), bij elke tik van de planner en enkel als er de laatste 30 dagen een bericht
  met knoppen vertrok. Telegram houdt een druk op de knop hoogstens 24 uur vast: staat Vindioo langer uit, dan is hij verloren.
- **Enkel uit jouw eigen chat.** Een bot is voor iedereen te vinden; wat uit een andere chat komt, telt niet.
- **Eén Vindioo per bot.** Vragen een pc en een laptop allebei updates van dezelfde bot, dan krijgt maar één van de twee ze.
- Welk bericht bij welk zoekertje hoort, staat in de tabel `telegrammessages`.

De controles spelen dit na met een Telegram op 127.0.0.1 (`VerbeteringChecks`). Naar een echte bot is het nog niet geproefd.
