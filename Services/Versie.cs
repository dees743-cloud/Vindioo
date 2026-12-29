using System.Reflection;

namespace Vindioo.Services;

/// <summary>
/// Welke versie van Vindioo er draait.
///
/// Het nummer staat op één plaats - <c>&lt;Version&gt;</c> in het csproj - en wordt hier uit de
/// assembly gelezen. Zo kan het niet uit de pas lopen met wat er op het bestand staat.
///
/// Waarom het zichtbaar moet zijn: er staan twee exe's op deze pc, een uit Visual Studio
/// (<c>bin\Debug\...</c>) en een gepubliceerde (bij mij <c>C:\Vindioo</c>), en die delen
/// dezelfde gegevensmap. Aan het scherm was tot 27 september 2026 niet te zien welke van de
/// twee je voor je had, en na het publiceren van een wijziging is dat precies wat je wil weten.
/// </summary>
public static class Versie
{
    /// <summary>"0.9.0", uit het csproj.</summary>
    public static string Nummer { get; } = Lees();

    /// <summary>
    /// "Vindioo 0.9.0 · b6d44b1 · 29/12/2026 09:51", voor in het menu en het logboek. Het kenmerk is de commit en de datum wanneer
    /// deze exe gebouwd is: op 29 december 2026 stonden er twee verschillende versies op de pc die allebei 0.24.0 heetten.
    /// </summary>
    public static string Volledig { get; } = "Vindioo " + string.Join(" · ", new[] { Nummer, Kenmerk(), Gebouwd() }.Where(d => d.Length > 0));

    /// <summary>De map waaruit deze Vindioo gestart is.</summary>
    public static string Map => AppContext.BaseDirectory.TrimEnd('\\');

    private static string Kenmerk()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var deel = info.Split('+');
        return deel.Length < 2 ? "" : deel[1].Length > 7 ? deel[1][..7] : deel[1];
    }

    private static string Gebouwd()
    {
        try
        {
            var dll = System.IO.Path.Combine(AppContext.BaseDirectory, "Vindioo.dll");
            return System.IO.File.Exists(dll) ? System.IO.File.GetLastWriteTime(dll).ToString("dd/MM/yyyy HH:mm") : "";
        }
        catch (System.IO.IOException)
        {
            return "";
        }
    }

    private static string Lees()
    {
        var assembly = Assembly.GetExecutingAssembly();

        // InformationalVersion is wat <Version> oplevert; die kan een achtervoegsel dragen
        // dat de bouwomgeving erbij zet ("0.9.0+a1b2c3"), en dat hoort niet op het scherm.
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
            return info.Split('+')[0];

        // Terugval: het gewone versienummer, zonder de revisie die altijd 0 is.
        var v = assembly.GetName().Version;
        return v is null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}";
    }
}
