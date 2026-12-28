# De jacht "Muziek en film"

Gebouwd op 28 december 2026. Vraag van de eigenaar: ook koopjes vinden bij platen, cd's, dvd's en vhs, en
zelf geen lijst invullen. Alles staat in `Services/MediaHunt.cs` (wat zoeken, wat is het waard) en
`Services/MediaWatch.cs` (prijzen leren, melden). De knop is `MediaHuntButton_Click`.

`SavedSearch.HuntKind` zegt welke jacht het is. Retro staat op nul, zodat een oude jacht blijft wat ze was.

## Hoe een beurt loopt

1. **Eén naam leren** (`MediaWatch.LearnAsync`, vóór het zoeken). Eén pagina met verkochte artikelen op eBay voor bv.
   "black sabbath lp". Eerst de namen die nog onbekend zijn, daarna de oudste; twee weken houdbaar. Bij een uur per
   beurt duurt een eerste ronde dus zoveel uren als er namen zijn (`MediaHunt.Names`).
2. **Zoeken** naar de namen waarvan de verkopen bekend zijn, en naar loten. Zonder prijs valt er niets te vergelijken.
3. **Schiften** (`IsWorthwhile`). Enkel wat hoogstens drie kwart van zijn verkoopprijs kost komt in de lijst, en loten.
4. **Melden** (`MediaWatch.CheckAsync`): hoogstens de helft van de verkoopprijs en minstens € 30 ertussen, dezelfde lat als bij de
   retro-jacht. Eerst wordt de beschrijving gelezen: een kras of een singletje valt dan nog af.

## Waarom per naam en niet breed

Een brede pagina ("vinyl lp", verkocht vanaf € 50) gaf ruim 130 000 resultaten, en onder de zestig gelezen
titels geen enkele twee keer. Daar leert Vindioo niets uit. "Black sabbath lp" gaf op één pagina 120 verkopen, met veel albums
die meermaals terugkomen. De namen in de lijst zijn wel gekozen en niet gemeten, behalve die twee.

Discogs is geen prijsbron: de voorwaarden verbieden het en zonder sleutel antwoordt de API met 401.

eBay zoekt zelf niet mee. Het weigert na een vijftiental pagina's kort na elkaar, en is hier nodig voor de prijzen.

## Wat is dezelfde titel

Een verkoop op eBay heeft veel meer woorden dan een zoekertje, dus gelijk zijn ze nooit. `Appraise` vraagt:

- alle woorden van het album staan in de verkoop, en dezelfde drager;
- de verkoop heeft hoogstens **één** onbekend woord meer (`ExtraWords`). Zonder die regel was het enige "koopje" van 1910
  zoekertjes fout: "HEAVEN & HELL THE DEVIL YOU KNOW ... BLACK SABBATH" is niet het album Heaven and Hell;
- een dure persing (`Precious`: Japan, eerste druk, gesigneerd) telt niet mee voor een gewone plaat, en een heruitgave
  enkel tegen heruitgaven. Nieuw staat apart van tweedehands.

Minstens drie verkopen, en onder de tien telt het laagste kwart (`RetroWatch.SoldValue`). "Beste voorstel geaccepteerd" toont
de vraagprijs en niet wat er echt betaald is, dus de waarde kan iets te hoog zijn.

## Gemeten

Zeven sites, "black sabbath lp" en "black sabbath", tegen 120 echte verkopen: 1910 zoekertjes, 97 met een waarde, 2 in de
lijst, **0 koopjes**. Bekende albums zijn dus zelden te goedkoop. Verwacht enkele treffers, geen stroom.

Loten: `IsVagueLot` laat van bijna 2900 zoekertjes er 72 door. Enkel platen van een zolder of uit een
erfenis, of een genre waar verzamelaars voor komen. Hoogstens twee per beurt, en enkel wat er net bijkwam.

De eerste echte beurt (28 december 2026) hield 145 van 4238 zoekertjes over, waarvan 143 loten. Daar zaten er 37 boven
€ 75 bij, die nooit een label kunnen krijgen, en 3 van wie zelf platen koopt. Die komen sindsdien niet meer in de lijst.
