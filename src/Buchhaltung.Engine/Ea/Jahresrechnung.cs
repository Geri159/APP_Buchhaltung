namespace Buchhaltung.Engine.Ea;

/// <summary>Ergebnis der Einnahmen-Ausgaben-Rechnung eines Jahres.</summary>
public sealed record Jahresergebnis(
    int Jahr,
    decimal Einnahmen,
    decimal Ausgaben,
    decimal Afa,
    IReadOnlyDictionary<string, decimal> AusgabenJeKategorie)
{
    public decimal Gewinn => Einnahmen - Ausgaben - Afa;
}

/// <summary>Einnahmen-Ausgaben-Rechnung eines Kalenderjahres.</summary>
public static class Jahresrechnung
{
    /// <summary>
    /// Summiert die Einnahmen und Ausgaben, die nach dem Zuflussprinzip ins <paramref name="jahr"/> fallen, und zieht die AfA ab.
    /// Offene Rechnungen zählen nicht. Mit <paramref name="bisEinschliesslich"/> nur bis zu einem Stichtag (laufendes Jahr).
    /// </summary>
    public static Jahresergebnis Berechne(
        int jahr,
        IEnumerable<Einnahme> einnahmen,
        IEnumerable<Ausgabe> ausgaben,
        decimal afa,
        DateOnly? bisEinschliesslich = null)
    {
        bool BisStichtag(DateOnly d) => bisEinschliesslich is null || d <= bisEinschliesslich;

        var ein = einnahmen
            .Where(e => e.Bezahlt is { } b && BisStichtag(b) && Zufluss.Jahr(e) == jahr)
            .Sum(e => e.Betrag);

        var aus = ausgaben.Where(a => BisStichtag(a.Bezahlt) && Zufluss.Jahr(a) == jahr).ToList();
        var jeKategorie = aus
            .GroupBy(a => a.Kategorie)
            .OrderBy(g => g.Key, StringComparer.CurrentCulture)
            .ToDictionary(g => g.Key, g => Geld.Runden(g.Sum(a => a.Betrag)));

        return new Jahresergebnis(jahr, Geld.Runden(ein), Geld.Runden(aus.Sum(a => a.Betrag)), Geld.Runden(afa), jeKategorie);
    }
}
