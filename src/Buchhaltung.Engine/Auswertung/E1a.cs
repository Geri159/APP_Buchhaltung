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
    public const string Waren = "9100";
    public const string Afa = "9130";
    public const string Fahrt = "9160";
    public const string Svs = "9225";
    public const string Uebrige = "9230";

    public static readonly IReadOnlyDictionary<string, string> Bezeichnungen = new Dictionary<string, string>
    {
        [Einnahmen] = "Betriebseinnahmen",
        [Waren] = "Waren, Rohstoffe, Hilfsstoffe",
        [Afa] = "Absetzung für Abnutzung (AfA)",
        [Fahrt] = "Reise- und Fahrtspesen",
        [Svs] = "Eigene Pflichtversicherung (SVS)",
        [Uebrige] = "Übrige Betriebsausgaben",
    };

    /// <summary>Vorschlag: Wareneinkauf → 9100, Fahrt → 9160, SVS → 9225, alles andere → 9230 [prüfen].</summary>
    public static string KennzahlFuer(string kategorie) => E1aZuordnung.Vorschlag.KennzahlFuer(kategorie);

    /// <summary>
    /// Kennzahlen aus dem Jahresergebnis. <paramref name="restbuchwert"/> (ausgeschiedene Anlagen) zählt zu den übrigen
    /// Betriebsausgaben [prüfen]. Kennzahlen mit 0 fallen weg, Einnahmen stehen immer da.
    /// </summary>
    public static IReadOnlyList<E1aZeile> Werte(Jahresergebnis ergebnis, decimal afa, decimal restbuchwert, E1aZuordnung? zuordnung = null)
    {
        var z = zuordnung ?? E1aZuordnung.Vorschlag;
        var summen = new Dictionary<string, decimal> { [Einnahmen] = ergebnis.Einnahmen, [Afa] = afa };
        foreach (var (kategorie, betrag) in ergebnis.AusgabenJeKategorie)
        {
            var kz = z.KennzahlFuer(kategorie);
            summen[kz] = summen.GetValueOrDefault(kz) + betrag;
        }
        summen[z.Abgang] = summen.GetValueOrDefault(z.Abgang) + restbuchwert;
        return summen.Where(s => s.Key == Einnahmen || s.Value != 0)
            .OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => new E1aZeile(s.Key, z.Bezeichnung(s.Key), Geld.Runden(s.Value))).ToList();
    }
}

/// <summary>
/// Zuordnung Ausgabekategorie → E1a-Kennzahl, in den Auswertungen einstellbar (mit der Steuerberatung abstimmen). Betriebseinnahmen (9040)
/// und AfA (9130) sind fest. <see cref="Abgang"/> nimmt den Buchwert ausgeschiedener Anlagen auf.
/// </summary>
/// <param name="Kennzahlen">Kennzahl → Bezeichnung (ohne 9040 und 9130).</param>
/// <param name="Kategorien">Kategorie → Kennzahl; nicht genannte Kategorien gehen auf 9230.</param>
public sealed record E1aZuordnung(IReadOnlyDictionary<string, string> Kennzahlen, IReadOnlyDictionary<string, string> Kategorien, string Abgang = E1a.Uebrige)
{
    public static E1aZuordnung Vorschlag { get; } = new(
        new Dictionary<string, string>
        {
            [E1a.Waren] = E1a.Bezeichnungen[E1a.Waren],
            [E1a.Fahrt] = E1a.Bezeichnungen[E1a.Fahrt],
            [E1a.Svs] = E1a.Bezeichnungen[E1a.Svs],
            [E1a.Uebrige] = E1a.Bezeichnungen[E1a.Uebrige],
        },
        new Dictionary<string, string> { [Ausgabekategorien.Wareneinkauf] = E1a.Waren, ["Fahrt"] = E1a.Fahrt, ["SVS"] = E1a.Svs });

    public string KennzahlFuer(string kategorie) => Kategorien.TryGetValue(kategorie, out var kz) ? kz : E1a.Uebrige;

    public string Bezeichnung(string kennzahl) =>
        E1a.Bezeichnungen.TryGetValue(kennzahl, out var fest) && kennzahl is E1a.Einnahmen or E1a.Afa ? fest
        : Kennzahlen.TryGetValue(kennzahl, out var b) ? b
        : E1a.Bezeichnungen.GetValueOrDefault(kennzahl, "Kennzahl " + kennzahl);

    /// <summary>Gleich wie der Vorschlag?</summary>
    public bool IstVorschlag =>
        Abgang == Vorschlag.Abgang && Gleich(Kennzahlen, Vorschlag.Kennzahlen) && Gleich(Kategorien.Where(k => k.Value != E1a.Uebrige).ToDictionary(), Vorschlag.Kategorien);

    public IReadOnlyList<string> Fehler()
    {
        var f = new List<string>();
        foreach (var (kz, bez) in Kennzahlen)
        {
            if (kz.Length != 4 || !kz.All(char.IsAsciiDigit)) f.Add($"Kennzahl „{kz}“ muss vierstellig sein.");
            else if (kz is E1a.Einnahmen or E1a.Afa) f.Add($"Kennzahl {kz} ist fest (Betriebseinnahmen bzw. AfA).");
            if (string.IsNullOrWhiteSpace(bez)) f.Add($"Kennzahl {kz} braucht eine Bezeichnung.");
        }
        if (!Kennzahlen.ContainsKey(E1a.Uebrige)) f.Add("Kennzahl 9230 (übrige Betriebsausgaben) wird gebraucht, dorthin geht alles ohne Zuordnung.");
        foreach (var (kat, kz) in Kategorien.Where(k => !Kennzahlen.ContainsKey(k.Value)))
            f.Add($"„{kat}“ zeigt auf Kennzahl {kz}, die es in der Liste nicht gibt.");
        if (!Kennzahlen.ContainsKey(Abgang)) f.Add($"Der Buchwert ausgeschiedener Anlagen zeigt auf Kennzahl {Abgang}, die es in der Liste nicht gibt.");
        return f;
    }

    private static bool Gleich(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);
}
