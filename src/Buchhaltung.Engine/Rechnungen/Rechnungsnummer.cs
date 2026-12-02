using System.Globalization;
using System.Text.RegularExpressions;

namespace Buchhaltung.Engine.Rechnungen;

/// <summary>
/// Eigener fortlaufender Nummernkreis der Buchhaltung: „RE-Jahr-Nummer“, z. B. RE-2027-0001 (Geri 2.12.2026). DoubleOut behält seinen
/// Kreis „2027-0001“. Zwei Kreise sind zulässig, solange jede Nummer nur einmal vorkommt [prüfen]. Storno und Gutschrift laufen im
/// selben Kreis, damit es keine Lücken gibt. Je Jahr beginnt der Kreis bei 1.
/// </summary>
public static partial class Rechnungsnummer
{
    public const string Vorsilbe = "RE";

    public static string Bilden(int jahr, int laufend) => $"{Vorsilbe}-{jahr}-{laufend:0000}";

    /// <summary>Nächste freie Nummer im Jahr; Nummern anderer Jahre oder Kreise werden ignoriert.</summary>
    public static string Naechste(int jahr, IEnumerable<string?> vorhandene)
    {
        var hoechste = vorhandene.Select(Lesen).Where(n => n is { } x && x.Jahr == jahr).Select(n => n!.Value.Laufend).DefaultIfEmpty(0).Max();
        return Bilden(jahr, hoechste + 1);
    }

    public static (int Jahr, int Laufend)? Lesen(string? nummer)
    {
        if (nummer is null) return null;
        var m = Muster().Match(nummer);
        return m.Success
            ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    [GeneratedRegex(@"^RE-(\d{4})-(\d{4,})$")]
    private static partial Regex Muster();
}
