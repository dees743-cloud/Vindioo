namespace Vindioo.Models;

/// <summary>
/// Eén volgorde waarin je op een site kan bladeren, uit het sitebestand
/// (<see cref="SiteDefinition.BrowseOrders"/>). Bijvoorbeeld bij AlleVeilingen:
/// <code>
/// { "Sort": "EndingSoonest", "Value": "1" }
/// </code>
///
/// <para><b>Waarom de site sorteert en niet de app.</b> Bladeren haalt een stuk van de site op:
/// de eerste vijfhonderd in een bepaalde volgorde. De app kan daarna enkel díe vijfhonderd anders
/// schikken. "Wat het eerst afloopt" binnen de nieuwste kavels heeft weinig zin: de kavels die
/// vandaag sluiten, zitten daar niet tussen (gemeld op 5 december 2026). Dus vraagt de app de
/// volgorde aan de site, en krijgt ze de juiste vijfhonderd.</para>
/// </summary>
public class BrowseOrder
{
    /// <summary>
    /// Welke volgorde dit is, in de woorden van de app. Bepaalt het knopje op het scherm; de
    /// app kent er vier om te bladeren: Newest, EndingSoonest, PriceAscending en PriceDescending.
    /// </summary>
    public ListingSort Sort { get; set; } = ListingSort.Newest;

    /// <summary>
    /// Wat de site voor deze volgorde in haar URL verwacht. Het komt letterlijk op de plaats van
    /// <c>{sort}</c> in <see cref="SiteDefinition.BrowseUrlTemplate"/>, zonder versleuteling:
    /// het is een vaste waarde uit het sitebestand, geen tekst van de gebruiker. Bij
    /// AlleVeilingen het getal achter <c>"o"</c>.
    /// </summary>
    public string Value { get; set; } = "";

    /// <summary>
    /// Ligt het begin van deze volgorde achteraan? Dan leest de app het aantal pagina's met
    /// <see cref="SiteDefinition.BrowseLastPageSelector"/>, begint op de laatste en bladert
    /// terug. Bij AlleVeilingen enkel voor "nieuwste eerst": de site kent alleen de startdatum
    /// van oud naar nieuw.
    /// </summary>
    public bool FromBack { get; set; }
}
