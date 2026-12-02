using System.Globalization;
using System.Text;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Engine.Import;

/// <summary>Eine Zeile der Rechnungsliste aus DoubleOut (/betrieb/vertraege/export.csv?jahr=JJJJ).</summary>
public sealed record DoubleOutRechnung(
    string Nummer,
    string Art,
    DateOnly Datum,
    string Kunde,
    string Land,
    string? Uid,
    string Leistung,
    DateOnly LeistungVon,
    DateOnly LeistungBis,
    decimal Netto,
    decimal Umsatzsteuer,
    decimal Brutto,
    string Steuerfall,
    decimal Bezahlt,
    DateOnly? BezahltAm,
    string Stand)
{
    public bool IstStorniert => Stand.Equals("storniert", StringComparison.OrdinalIgnoreCase);
    public bool IstStornobeleg => Art.Equals("Storno", StringComparison.OrdinalIgnoreCase);
    public decimal Offen => Brutto - Bezahlt;
}

/// <summary>Ergebnis eines Imports: gelesene Rechnungen und Fehler je Zeile (die anderen Zeilen werden trotzdem übernommen).</summary>
public sealed record DoubleOutImport(IReadOnlyList<DoubleOutRechnung> Rechnungen, IReadOnlyList<string> Fehler);

/// <summary>
/// Liest den CSV-Export der Rechnungen aus DoubleOut (Semikolon, UTF-8 mit BOM, Beträge „380,00“, Datum „dd.MM.yyyy“).
/// Die Spalten werden über die Überschrift gefunden, nicht über die Position.
/// </summary>
public static class DoubleOutExport
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    // de-AT trennt Tausender je nach System mit (geschütztem) Leerzeichen; im Export kann aber auch „1.380,00“ stehen.
    private static readonly NumberFormatInfo Betragsformat = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NegativeSign = "-" };

    private static readonly string[] Pflichtspalten =
    [
        "Nummer", "Art", "Datum", "Kunde", "Land", "UID Kunde", "Leistung", "Leistung von", "Leistung bis",
        "Netto", "Umsatzsteuer", "Brutto", "Steuerfall", "Bezahlt", "Bezahlt am", "Stand",
    ];

    public static DoubleOutImport Lesen(Stream datei)
    {
        using var leser = new StreamReader(datei, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Lesen(leser.ReadToEnd());
    }

    public static DoubleOutImport Lesen(string text)
    {
        var zeilen = Csv.Zeilen(text).ToList();
        if (zeilen.Count == 0) throw new FormatException("Die Datei ist leer.");

        var kopf = zeilen[0].Select(s => s.Trim()).ToList();
        var fehlend = Pflichtspalten.Where(p => !kopf.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
        if (fehlend.Count > 0)
            throw new FormatException($"Kein DoubleOut-Export: Spalte(n) {string.Join(", ", fehlend)} fehlen.");
        int Spalte(string name) => kopf.FindIndex(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
        var idx = Pflichtspalten.ToDictionary(p => p, Spalte);

        var rechnungen = new List<DoubleOutRechnung>();
        var fehler = new List<string>();
        for (var z = 1; z < zeilen.Count; z++)
        {
            var f = zeilen[z];
            string W(string name) => idx[name] < f.Length ? f[idx[name]].Trim() : "";
            try
            {
                var nummer = W("Nummer");
                if (nummer.Length == 0) throw new FormatException("Nummer fehlt.");
                rechnungen.Add(new DoubleOutRechnung(
                    nummer, W("Art"), Tag(W("Datum")), W("Kunde"), W("Land"), Leer(W("UID Kunde")), W("Leistung"),
                    Tag(W("Leistung von")), Tag(W("Leistung bis")), Zahl(W("Netto")), Zahl(W("Umsatzsteuer")), Zahl(W("Brutto")),
                    W("Steuerfall"), Zahl(W("Bezahlt")), W("Bezahlt am") is { Length: > 0 } b ? Tag(b) : null, W("Stand")));
            }
            catch (FormatException ex)
            {
                fehler.Add($"Zeile {z + 1}: {ex.Message}");
            }
        }

        var doppelt = rechnungen.GroupBy(r => r.Nummer).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        foreach (var d in doppelt) fehler.Add($"Rechnung {d} steht mehrfach in der Datei; nur die erste wird verwendet.");
        return new DoubleOutImport(rechnungen.DistinctBy(r => r.Nummer).ToList(), fehler);
    }

    /// <summary>
    /// Macht aus einer DoubleOut-Rechnung die Einnahmen der Buchhaltung: den bezahlten Teil mit Zahlungsdatum (Zufluss) und einen
    /// offenen Rest (für die Hochrechnung). Stornierte Rechnungen und Stornobelege ohne Zahlung ergeben keine offene Einnahme.
    /// Hinweis: Der Export enthält nur das Datum der letzten Zahlung; bei Teilzahlungen über einen Jahreswechsel wird alles diesem
    /// Datum zugeordnet. Genau wird es mit der Schnittstelle oder dem Bankabgleich.
    /// </summary>
    public static IEnumerable<Einnahme> AlsEinnahmen(DoubleOutRechnung r, int zahlungszielTage = 14)
    {
        if (r.Bezahlt != 0 && r.BezahltAm is { } am)
            yield return new Einnahme(r.Nummer, r.Datum, null, am, r.Bezahlt);

        if (r.Offen != 0 && !r.IstStorniert && !r.IstStornobeleg)
            yield return new Einnahme(r.Nummer, r.Datum, r.Datum.AddDays(zahlungszielTage), null, r.Offen);
    }

    private static DateOnly Tag(string s) =>
        DateOnly.TryParseExact(s, "dd.MM.yyyy", De, DateTimeStyles.None, out var d) ? d : throw new FormatException($"Ungültiges Datum „{s}“.");

    private static decimal Zahl(string s) =>
        decimal.TryParse(s.Replace("€", "").Replace("\u00A0", "").Replace("\u202F", "").Trim(), NumberStyles.Number, Betragsformat, out var d) ? d : throw new FormatException($"Ungültiger Betrag „{s}“.");

    private static string? Leer(string s) => s.Length == 0 ? null : s;
}
