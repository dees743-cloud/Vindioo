# De jacht "Muziek en film"

Gebouwd op 28 december 2026. Vraag van de eigenaar: ook koopjes vinden bij platen, cd's, dvd's en vhs, en
zelf geen lijst invullen. Alles staat in `Services/MediaHunt.cs` (wat zoeken, wat is het waard) en
`Services/MediaWatch.cs` (prijzen leren, melden). De knop is `MediaHuntButton_Click`.

`SavedSearch.HuntKind` zegt welke jacht het is. Retro staat op nul, zodat een oude jacht blijft wat ze was.

## Hoe een beurt loopt

1. **Eén naam leren** (`MediaWatch.LearnAsync`, vóór het zoeken). Eén pagina met verkochte artikelen op eBay voor bv.
   "black sabbath lp". Eerst de namen die nog onbekend zijn, daarna de oudste; twee weken houdbaar. Bij een uur per
   beurt duurt een eerste ronde dus zoveel uren als er namen en titels zijn (`MediaHunt.ToLearn`, om en om).
2. **Zoeken** naar de titels uit de lijsten, naar de namen waarvan de verkopen bekend zijn, en naar loten. Een naam zonder prijs
   valt niet te vergelijken; een titel heeft er al een in de tabel.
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

## Titels uit de lijsten met waardevolle stukken

Vraag van de eigenaar op 28 december 2026: er bestaan online lijsten met wat veel opbrengt, gebruik die als leidraad. Ze staan in
`Services/MediaTitles.cs`, dertig stuks, elk met zijn bron, zijn prijs en waaraan je de dure uitgave herkent.

**Een lijst alleen volstaat niet.** Elke titel is naast echt verkochte artikelen op eBay gelegd (acht pagina's, met één
zoekopdracht voor tien tot twintig titels: `("titel een","titel twee")`). Wat niet klopte, bleef eruit:

| Lijst | Echt verkocht |
|---|---|
| Krieg der Sterne op vhs, € 175 tot 750 | € 5 tot 49 |
| The Entity op vhs, € 500 | € 7 tot 23 |
| Hellraiser Deader op dvd, $ 250 | € 8 tot 17 |
| Italiaanse progrock (Zarathustra, Ys, Palepoli) | bijna altijd een heruitgave van € 20 tot 50 |
| Now 4 op cd | € 169 voor de echte, € 30 tot 58 voor de heruitgave uit 2019 |

Disney-video's staan er bewust niet in: die hoge bedragen zijn vraagprijzen.

**Bij platen maakt de persing alles uit.** George Michael, Older: € 417 tot 467 voor de persing uit 1996, € 33 tot 55 voor een
heruitgave. Daarom, voor elke titel met een jaar:

- een later jaartal, "reissue", gekleurd vinyl of nieuw: weg (`IsLater`). "Kein Reissue" telt dan weer niet (`Denied`);
- bewijs is "eerste persing" of het nummer op de hoes (`IsProven`). Enkel het jaar is een aanwijzing (`HasClue`): dan zegt het
  label "Kijk eerst na", want verkopers zetten vaak het jaar van het album bij een heruitgave;
- zegt niemand iets, dan komt het enkel in de lijst tot € 15 (`UnprovenMaximum`), en zonder melding;
- geleerd wordt enkel uit verkopen van bewezen eerste persingen. Tot er drie zijn, telt de prijs uit de tabel.

De prijzen voor vhs komen van Engelstalige banden. Een Duitse Frankenhooker ging voor € 5 weg. Een band in een andere taal krijgt die prijs
dus niet, zie [koopjes.md](koopjes.md).

**Proef op 28 december 2026**, zeven sites, 3690 zoekertjes: de eerste versie gaf 24 "koopjes", waarvan de meeste fout (heruitgaven, een
nagemaakte hoes, een halve plaat). Met de regels hierboven blijven er 5, en na het lezen van de beschrijving 3. Vinted hield na veertien
zoekwoorden op.
