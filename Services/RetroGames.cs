using System.Text.RegularExpressions;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>Eén gewild spel in de grote kartonnen doos, met wat een winkel ervoor vraagt.</summary>
public sealed record RetroGame(string Name, decimal ShopPrice, Regex Pattern);

/// <summary>
/// Welke big box-spellen voor de pc gewild zijn. Bij een spel hangt alles van de titel af: de
/// meeste kosten € 20 tot € 40, en enkele het tienvoud. Vandaar een lijst.
///
/// <para>De prijzen komen van een winkel die de eigenaar aanwees (retrogameking.com, gelezen op
/// 26 december 2026): alles daar vanaf € 60, zonder de verzegelde, want die kosten een veelvoud
/// en zeggen niets over een open doos. Het zijn vaste getallen, dus opzoeken kost geen verkeer.
/// Van de meeste titels staan er elders maar nul tot twee te koop, te weinig voor een mediaan.</para>
/// </summary>
public static class RetroGames
{
    /// <summary>
    /// Het zoekwoord. Zonder rubriek (<see cref="SearchRunner"/>), want spellen staan niet bij de computers.
    /// </summary>
    public const string SearchTerm = "big box pc";

    private static Regex R(string patroon) =>
        new(patroon, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>De gewilde titels, de duurste eerst: van een lot telt de duurste.</summary>
    public static readonly IReadOnlyList<RetroGame> Games = new RetroGame[]
    {
        new("Wolfenstein 3D", 1495, R(@"\bwolfenstein ?3-?d\b")),
        new("Jazz Jackrabbit 2", 450, R(@"\bjazz jack ?rabbit ?(2|ii)\b")),
        new("StarCraft Retribution", 300, R(@"\bstarcraft\b.*\bretribution\b")),
        new("Alone in the Dark", 180, R(@"\balone in the dark\b(?!:? ?(3|4|iii|iv|the new)\b)(?!.*\btrilog)")),
        new("Leisure Suit Larry 2", 150, R(@"\bsuit larry ?(2|ii)\b")),
        new("Ultima Underworld", 150, R(@"\bultima underworld\b")),
        new("D/Generation", 135, R(@"\bd[/ ]generation\b")),
        new("The Dagger of Amon Ra", 130, R(@"\bdagger of amon ra\b")),
        new("Diablo", 110, R(@"\bdiablo\b(?!:? ?(2|3|4|ii|iii|iv)\b)(?!.*\b(hellfire|lord of destruction)\b)")),
        new("Lands of Lore 2", 100, R(@"\blands of lore\b.*\b(guardians|2|ii)\b")),
        new("Leisure Suit Larry's Greatest Hits", 100, R(@"\bsuit larry.*\bgreatest hits\b")),
        new("Strike Commander", 100, R(@"\bstrike commander\b(?!.*\bspeech\b)")),
        new("Discworld Noir", 90, R(@"\bdiscworld noir\b")),
        new("Heretic II", 90, R(@"\bheretic ?(2|ii)\b")),
        new("Nightmare Creatures", 90, R(@"\bnightmare creatures\b(?! ?(2|ii)\b)")),
        new("Dune 2000", 90, R(@"\bdune 2000\b")),
        new("Deathtrap Dungeon", 80, R(@"\bdeath ?trap dungeon\b")),
        new("Grim Fandango", 80, R(@"\bgrim fandango\b")),
        new("Ecco the Dolphin", 80, R(@"\becco the dolphin\b")),
        new("UFO: Enemy Unknown", 80, R(@"\b(ufo|x-?com)\b.*\benemy unknown\b")),
        new("Star Trek Klingon Academy", 70, R(@"\bklingon academy\b")),
        new("Tomb Raider The Last Revelation", 70, R(@"\bthe last revelation\b")),
        new("Fin Fin", 70, R(@"\bfin fin\b")),
        new("Phantasmagoria", 70, R(@"\bphantasmagoria\b(?!:? ?(2|ii)\b)")),
        new("SuperKarts", 70, R(@"\bsuper ?karts\b")),
        new("Pandemonium 2", 70, R(@"\bpandemonium ?(2|ii)\b")),
        new("Indiana Jones and the Infernal Machine", 70, R(@"\binfernal machine\b")),
        new("Gabriel Knight: Sins of the Fathers", 70, R(@"\bsins of the fathers?\b|\bgabriel knight ?(1|i)\b")),
        new("Slave Zero", 70, R(@"\bslave zero\b")),
        new("Nox", 70, R(@"(?<!\baqua )\bnox\b")),
        new("A-Train", 70, R(@"\ba-train\b")),
        new("Wing Commander II", 65, R(@"\bwing commander ?(2|ii)\b")),
        new("Wing Commander III", 60, R(@"\bwing commander ?(3|iii)\b")),
        new("The Settlers IV", 60, R(@"\b(settlers|siedler) ?(4|iv)\b")),
        new("SimCity 3000 World Edition", 60, R(@"\bsim ?city 3000 world\b")),
        new("Starsiege", 60, R(@"\bstarsiege\b(?!:? ?tribes)")),
        new("Falcon 4.0", 60, R(@"\bfalcon 4(\.0)?\b")),
        new("Red Alert", 60, R(@"\bred alert\b(?!:? ?(2|3|ii|iii)\b)(?!.*\b(counterstrike|aftermath|yuri\w*)\b)"))
    };

    /// <summary>"Big box" moet erbij staan: hetzelfde spel in een cd-doosje is een paar euro waard.</summary>
    private static readonly Regex BigBox = R(@"\bbig[- ]?box(en|es)?\b|\bgrote doos\b|\bgro(ß|ss)e box\b|\bgrande bo[iî]te\b");

    /// <summary>
    /// Een goedkope heruitgave, een lege doos of een los boekje, of een andere machine dan de pc.
    /// </summary>
    private static readonly Regex Other = R(
        @"\b(classics?|white label|replay|budget|best ?sellers?|sold ?out|power ?plus|gt select|platinum|remaster\w*|" +
        @"(lege|empty|leere) (big ?)?(box|doos)|(only|enkel|alleen|nur) (the |de |die )?(big ?)?(box|doos)|zonder (spel|cd|disks?)|no game|ohne (spiel|cd)|" +
        // een dvd is een heruitgave van jaren later: "Alone in the Dark Limited Edition Pc Dvd" is het spel uit 2008
        @"dvd(-?rom)?|" +
        @"handleiding|manual|poster|sticker|reproduc\w*|repro|replica|amiga|atari|commodore|c64|mac|playstation|ps[1-5]|xbox|" +
        @"gezocht|gevraagd|zoek|suche|gesucht|recherche|cherche|wanted)\b");

    /// <summary>Welk gewild big box-spel is dit? In een lot het duurste. Null als het er geen is.</summary>
    public static RetroGame? Recognise(string title, string description = "")
    {
        if (string.IsNullOrWhiteSpace(title) || Other.IsMatch(title)) return null;
        if (!BigBox.IsMatch(title) && !BigBox.IsMatch(description)) return null;

        return Games.FirstOrDefault(g => g.Pattern.IsMatch(title));
    }
}
