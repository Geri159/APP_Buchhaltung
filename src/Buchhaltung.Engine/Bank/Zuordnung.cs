using System.Text.RegularExpressions;
using Buchhaltung.Bankimport;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Engine.Bank;

public enum Vorschlagsart
{
    /// <summary>Kein Vorschlag, Geri ordnet von Hand zu.</summary>
    Keiner,
    /// <summary>Eingang gehört zu einer offenen Rechnung.</summary>
    Rechnung,
    /// <summary>Ausgang ist eine Ausgabe der vorgeschlagenen Kategorie.</summary>
    Ausgabe,
}

/// <summary>Vorschlag für eine Bankbuchung. Geri bestätigt oder ändert ihn; nichts wird ohne Bestätigung gebucht.</summary>
/// <param name="Sicher">true = Nummer und Betrag passen genau; false = nur ein Hinweis.</param>
public sealed record Zuordnungsvorschlag(Vorschlagsart Art, IReadOnlyList<string> Rechnungen, string? Kategorie, bool Sicher, string Grund);

/// <summary>Schlägt vor, wozu eine Bankbuchung gehört.</summary>
public static partial class Zuordnung
{
    /// <summary>
    /// Rechnungsnummern wie „2027-0011“ (DoubleOut: Jahr-laufende Nummer) und „RE-2027-0001“ (eigene Rechnungen der Buchhaltung).
    /// Die Vorsilbe gehört zur Nummer, damit „RE-2027-0001“ nicht mit der DoubleOut-Rechnung „2027-0001“ verwechselt wird.
    /// </summary>
    [GeneratedRegex(@"\b(?:RE-)?(20\d{2})-(\d{4,})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Rechnungsnummer();

    /// <summary>Rechnungsnummern im Verwendungszweck und in der Referenz.</summary>
    public static IReadOnlyList<string> NummernIn(Bankbuchung b) =>
        Rechnungsnummer().Matches($"{b.Verwendungszweck} {b.Referenz}").Select(m => m.Value.ToUpperInvariant()).Distinct().ToList();

    /// <param name="offene">Offene Rechnungen (Einnahmen ohne Zahlungsdatum).</param>
    /// <param name="fruehereKategorien">Gegenpartei → zuletzt bestätigte Kategorie (lernt aus Geris Bestätigungen).</param>
    public static Zuordnungsvorschlag Vorschlagen(
        Bankbuchung b, IEnumerable<Einnahme> offene, IReadOnlyDictionary<string, string> fruehereKategorien)
    {
        if (b.IstEingang)
        {
            var offen = offene.Where(e => e.IstOffen).ToList();
            var genannt = NummernIn(b).Select(n => offen.FirstOrDefault(e => e.Beleg == n)).OfType<Einnahme>().ToList();
            if (genannt.Count > 0)
            {
                var summe = genannt.Sum(e => e.Betrag);
                var nummern = genannt.Select(e => e.Beleg).ToList();
                return summe == b.Betrag
                    ? new(Vorschlagsart.Rechnung, nummern, null, true, "Rechnungsnummer im Verwendungszweck, Betrag passt")
                    : new(Vorschlagsart.Rechnung, nummern, null, false,
                        $"Rechnungsnummer im Verwendungszweck, aber Betrag {b.Betrag:0.00} statt {summe:0.00}");
            }

            var gleicherBetrag = offen.Where(e => e.Betrag == b.Betrag).ToList();
            if (gleicherBetrag.Count == 1)
                return new(Vorschlagsart.Rechnung, [gleicherBetrag[0].Beleg], null, false, "einzige offene Rechnung mit diesem Betrag");
            return new(Vorschlagsart.Keiner, [], null, false,
                gleicherBetrag.Count > 1 ? "mehrere offene Rechnungen mit diesem Betrag" : "keine passende offene Rechnung");
        }

        if (b.Gegenpartei is { } partei && fruehereKategorien.TryGetValue(Normalisieren(partei), out var kategorie))
            return new(Vorschlagsart.Ausgabe, [], kategorie, false, "wie frühere Zahlungen an diesen Empfänger");
        return new(Vorschlagsart.Keiner, [], null, false, "Empfänger noch unbekannt");
    }

    /// <summary>Schreibweise für den Vergleich von Gegenparteien (Groß/klein und Leerzeichen egal).</summary>
    public static string Normalisieren(string partei) =>
        string.Join(" ", partei.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
