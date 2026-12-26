namespace Vindioo.Models;

/// <summary>De vier velden die elk zoekertje hoort te hebben, en die de veldcontrole telt.</summary>
public enum ListingField
{
    Title,
    Price,
    Photo,
    Link
}

/// <summary>
/// Eén meting van de veldcontrole: hoeveel zoekertjes van één site bij één beurt een titel, een
/// prijs, een foto en een link hadden. Zie <see cref="Services.FieldCheck"/> voor wat ermee gebeurt.
///
/// <para>Er staan aantallen in en geen percentages: "0 van 9" zegt iets anders dan "0 van 900",
/// en uit een percentage haal je dat verschil niet meer terug.</para>
/// </summary>
public class FieldMeasurement
{
    /// <summary>Het rijnummer in de databank; 0 zolang de meting niet bewaard is.</summary>
    public long Id { get; set; }

    public string Site { get; set; } = "";

    public DateTime MeasuredAt { get; set; }

    /// <summary>Hoeveel zoekertjes de site gaf.</summary>
    public int Count { get; set; }

    /// <summary>
    /// Hoeveel kaarten er wegvielen omdat er geen titel op te lezen was. Die zitten niet in
    /// <see cref="Count"/>: de motor geeft ze niet terug. Zonder dit getal zou het aandeel met
    /// een titel altijd 100% zijn, wat er ook stukging.
    /// </summary>
    public int Untitled { get; set; }

    public int Priced { get; set; }
    public int WithPhoto { get; set; }
    public int WithLink { get; set; }

    /// <summary>De velden die bij deze meting verdacht laag waren.</summary>
    public List<ListingField> Suspect { get; set; } = new();

    /// <summary>De waarschuwing in gewone taal, of leeg als alles in orde was.</summary>
    public string Warning { get; set; } = "";

    /// <summary>Is er over deze meting al een melding vertrokken?</summary>
    public bool Reported { get; set; }

    /// <summary>
    /// Van hoeveel kaarten dit veld gelezen kon worden. Bij de titel tellen de weggevallen
    /// kaarten mee, bij de rest niet: van een kaart die wegviel is de prijs niet bekend.
    /// </summary>
    public int Total(ListingField field) => field == ListingField.Title ? Count + Untitled : Count;

    /// <summary>Hoeveel kaarten dit veld hadden.</summary>
    public int With(ListingField field) => field switch
    {
        ListingField.Title => Count,
        ListingField.Price => Priced,
        ListingField.Photo => WithPhoto,
        _ => WithLink
    };

    /// <summary>Het aandeel met dit veld, van 0 tot 1. Null als er niets te tellen viel.</summary>
    public double? Share(ListingField field) =>
        Total(field) == 0 ? null : With(field) / (double)Total(field);
}
