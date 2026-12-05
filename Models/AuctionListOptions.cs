namespace Vindioo.Models;

/// <summary>
/// De lijst met <b>veilingen</b> van een site, uit het sitebestand
/// (<see cref="SiteDefinition.AuctionList"/>). Een veiling is een groep kavels van één
/// veilinghuis, met één einde: "Magazijninventaris, machines… - Vavato - 133 kavels - eindigt
/// 7/12 15:00". Bij Bladeren → Veilingen staan ze als kaarten; dubbelklikken toont haar kavels.
///
/// <para><b>Waarom een eigen blok.</b> De kaart van een veiling lijkt op die van een kavel, maar
/// draagt andere dingen: geen prijs, wel een aantal kavels en een einde dat er meteen op staat.
/// De kavels van één veiling staan dan weer op haar eigen pagina, met dezelfde kaartjes als de
/// zoekpagina - daarvoor dienen de gewone selectors van de site.</para>
///
/// <para>Gemeten bij AlleVeilingen op 5 december 2026: de startpagina ís de lijst, 30 veilingen
/// per pagina en 15 pagina's, al op sluitingstijd gesorteerd. De pagina van één veiling kwam
/// binnen in 0,35 s, met 30 kavels per pagina en <c>?page=2</c> voor de volgende.</para>
/// </summary>
public class AuctionListOptions
{
    /// <summary>
    /// De lijst met veilingen, met {page} voor het paginanummer - en {filters} als de filters
    /// van de site er ook gelden (<see cref="UseSiteFilters"/>).
    /// </summary>
    public string UrlTemplate { get; set; } = "";

    /// <summary>
    /// Hoe dat adres gebouwd wordt, zoals <see cref="SiteDefinition.UrlStyle"/>. Bij
    /// AlleVeilingen <c>Base64Json</c>: de lijst met veilingen neemt haar filters in de
    /// parameter <c>fa</c>, met hetzelfde JSON-blok als <c>fi</c> bij de kavels, enkel met
    /// <c>"Type":1</c> in plaats van 2.
    /// </summary>
    public SiteUrlStyle UrlStyle { get; set; } = SiteUrlStyle.Standard;

    /// <summary>
    /// Gelden de filters van de site (provincie, veilinghuis…) ook voor de lijst met veilingen?
    /// Gemeten bij AlleVeilingen op 5 december 2026: met <c>"a":["6"]</c> gaf de lijst enkel
    /// Vavato (3 pagina's), met <c>"r":["BEWV"]</c> 4 pagina's West-Vlaanderen. Zonder dit
    /// vinkje bleven het 438 veilingen van alle huizen, wat je ook aanvinkte.
    /// </summary>
    public bool UseSiteFilters { get; set; }

    /// <summary>Eén veiling in die lijst.</summary>
    public string ItemSelector { get; set; } = "";

    public string TitleSelector { get; set; } = "";

    /// <summary>De link naar de pagina van de veiling, met haar kavels.</summary>
    public string UrlSelector { get; set; } = "";

    public string ImageSelector { get; set; } = "";
    public string LocationSelector { get; set; } = "";
    public string DescriptionSelector { get; set; } = "";

    /// <summary>Het veilinghuis.</summary>
    public string SellerSelector { get; set; } = "";

    /// <summary>Wanneer de veiling sluit, als datum ("05/12/2026 19:00").</summary>
    public string EndDateSelector { get; set; } = "";

    /// <summary>Hoeveel kavels erin zitten; het eerste getal telt ("133 kavels").</summary>
    public string LotCountSelector { get; set; } = "";

    /// <summary>Het nummer van de veiling uit haar link, zoals <see cref="SiteDefinition.IdPattern"/>.</summary>
    public string IdPattern { get; set; } = "";

    /// <summary>
    /// Wat er vanaf pagina 2 achter het adres van een veiling komt, met {page}: bij AlleVeilingen
    /// <c>?page={page}</c>. Pagina 1 is het adres zelf, zoals de link het geeft.
    /// </summary>
    public string LotsPageTemplate { get; set; } = "";
}
