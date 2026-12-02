using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Engine.Auswertung;

/// <summary>Eine Zeile der Werte für die Beilage E1a.</summary>
public sealed record E1aZeile(string Kennzahl, string Bezeichnung, decimal Betrag);

/// <summary>
/// Werte für die Beilage E1a (Einkommensteuer, Einnahmen-Ausgaben-Rechner). Die Zuordnung Kategorie → Kennzahl ist ein Vorschlag
/// und wird mit der Steuerberatung abgestimmt [prüfen].
/// </summary>
public static class E1a
{
    public const string Einnahmen = "9040";
    public const string Afa = "9130";
    public const string Fahrt = "9160";
    public const string Svs = "9225";
    public const string Uebrige = "9230";

    public static readonly IReadOnlyDictionary<string, string> Bezeichnungen = new Dictionary<string, string>
    {
        [Einnahmen] = "Betriebseinnahmen",
        [Afa] = "Absetzung für Abnutzung (AfA)",
        [Fahrt] = "Reise- und Fahrtspesen",
        [Svs] = "Eigene Pflichtversicherung (SVS)",
        [Uebrige] = "Übrige Betriebsausgaben",
    };

    /// <summary>Vorschlag: Fahrt → 9160, SVS → 9225, alles andere → 9230 [prüfen].</summary>
    public static string KennzahlFuer(string kategorie) => kategorie switch
    {
        "Fahrt" => Fahrt,
        "SVS" => Svs,
        _ => Uebrige,
    };

    /// <summary>
    /// Kennzahlen aus dem Jahresergebnis. <paramref name="restbuchwert"/> (ausgeschiedene Anlagen) zählt zu den übrigen
    /// Betriebsausgaben [prüfen]. Kennzahlen mit 0 fallen weg, Einnahmen stehen immer da.
    /// </summary>
    public static IReadOnlyList<E1aZeile> Werte(Jahresergebnis ergebnis, decimal afa, decimal restbuchwert)
    {
        var summen = new Dictionary<string, decimal> { [Einnahmen] = ergebnis.Einnahmen, [Afa] = afa };
        foreach (var (kategorie, betrag) in ergebnis.AusgabenJeKategorie)
        {
            var kz = KennzahlFuer(kategorie);
            summen[kz] = summen.GetValueOrDefault(kz) + betrag;
        }
        summen[Uebrige] = summen.GetValueOrDefault(Uebrige) + restbuchwert;
        return summen.Where(s => s.Key == Einnahmen || s.Value != 0)
            .OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => new E1aZeile(s.Key, Bezeichnungen[s.Key], Geld.Runden(s.Value))).ToList();
    }
}
