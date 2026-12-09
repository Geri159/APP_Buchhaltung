using System.Text;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Arbeitszeit;
using Buchhaltung.Engine.Rechnungen;
using SkiaSharp;
using static Buchhaltung.Web.Dienste.PdfSatz;

namespace Buchhaltung.Web.Dienste;

/// <summary>Stundennachweis (PDF) und CSV-Export der Arbeitszeit.</summary>
public static class Stundennachweis
{
    public static byte[] Pdf(IReadOnlyList<Zeitzeile> zeilen, string kunde, DateOnly von, DateOnly bis, Briefkopf kopf)
    {
        var firma = kopf.Firma;
        var akzent = SKColor.Parse(Farbschemata.Fuer(kopf.Farbschema).Akzent);
        using var satz = new PdfSatz($"Stundennachweis {kunde}", firma.Name);
        if (kopf.Logo is not null) satz.Logo(kopf, akzent, new SKRect(Rand, 12 * Mm, Rand + 10 * Mm, 22 * Mm));
        satz.Schreiben(firma.Name, Rechts, 21 * Mm, 9, Grau, ausrichtung: SKTextAlign.Right);
        satz.Schreiben("Stundennachweis", Rand, 30 * Mm, 20, akzent, true);
        satz.Schreiben($"{kunde} · {von:dd.MM.yyyy} – {bis:dd.MM.yyyy}", Rand, 38 * Mm, 10.5f, Text);

        var y = 52 * Mm;
        // Bei „alle Kunden“ steht der Kunde in einer eigenen Spalte.
        var mitKunde = zeilen.Select(z => z.Posten.Kunde).Distinct().Count() > 1;
        float xZeit = Rand + 24 * Mm, xKunde = Rand + 46 * Mm, xTaet = mitKunde ? Rand + 84 * Mm : Rand + 50 * Mm, xStand = Rechts - 34 * Mm;
        void Kopf()
        {
            satz.Schreiben("DATUM", Rand, y, 7.5f, Grau, true);
            satz.Schreiben("ZEIT", xZeit, y, 7.5f, Grau, true);
            if (mitKunde) satz.Schreiben("KUNDE", xKunde, y, 7.5f, Grau, true);
            satz.Schreiben("TÄTIGKEIT", xTaet, y, 7.5f, Grau, true);
            satz.Schreiben("STAND", xStand, y, 7.5f, Grau, true);
            satz.Schreiben("STUNDEN", Rechts, y, 7.5f, Grau, true, SKTextAlign.Right);
            y += 2.5f * Mm;
            satz.Strich(Rand, y, Rechts, Linie);
            y += 5.5f * Mm;
        }
        Kopf();
        foreach (var z in zeilen.OrderBy(z => z.Posten.Datum).ThenBy(z => z.Von))
        {
            var text = Umbrechen(z.Posten.Taetigkeit, xStand - xTaet - 4 * Mm, 9.5f);
            if (y + text.Count * 4.4f * Mm > Unten - 15 * Mm) { RechnungPdf.Fusszeile(satz, firma); satz.NeueSeite(); y = 25 * Mm; Kopf(); }
            satz.Schreiben($"{z.Posten.Datum:dd.MM.yyyy}", Rand, y, 9.5f, Text);
            satz.Schreiben($"{z.Von:HH\\:mm}–{z.Bis:HH\\:mm}", xZeit, y, 9.5f, Text);
            if (mitKunde)
            {
                var kundeZeilen = Umbrechen(z.Posten.Kunde, xTaet - xKunde - 3 * Mm, 9.5f);
                for (var i = 0; i < kundeZeilen.Count; i++) satz.Schreiben(kundeZeilen[i], xKunde, y + i * 4.4f * Mm, 9.5f, Text);
                if (kundeZeilen.Count > text.Count) text.AddRange(Enumerable.Repeat("", kundeZeilen.Count - text.Count));
            }
            for (var i = 0; i < text.Count; i++) satz.Schreiben(text[i], xTaet, y + i * 4.4f * Mm, 9.5f, Text);
            // Im PDF nur „pauschal“ (die Rechnungsnummer steht unten bei der Summe, sonst reicht die Spalte nicht).
            satz.Schreiben(z.Posten.Stand == Zeitstand.Pauschal ? "pauschal" : Stand(z.Posten), xStand, y, 8.5f, Grau);
            satz.Schreiben(Stunden(z.Posten.Minuten ?? 0), Rechts, y, 9.5f, Text, ausrichtung: SKTextAlign.Right);
            y += text.Count * 4.4f * Mm + 1.8f * Mm;
        }
        satz.Strich(Rand, y - 2 * Mm, Rechts, Text, 1.2f);
        y += 3 * Mm;
        satz.Schreiben("Summe", Rand, y, 10.5f, Text, true);
        satz.Schreiben($"{Stunden(zeilen.Sum(z => z.Posten.Minuten ?? 0))} h", Rechts, y, 10.5f, Text, true, SKTextAlign.Right);
        // Pauschale Stunden (Festpreis) gesondert ausweisen, damit klar ist, dass sie nicht einzeln verrechnet werden.
        var pauschal = zeilen.Where(z => z.Posten.Stand == Zeitstand.Pauschal).Sum(z => z.Posten.Minuten ?? 0);
        if (pauschal > 0)
        {
            y += 5.5f * Mm;
            var nummern = zeilen.Select(z => z.Posten.PauschalRechnung).Where(n => n is not null).Distinct().ToList();
            var festpreis = nummern.Count > 0 ? $"im Festpreis {string.Join(", ", nummern)} enthalten" : "im Festpreis enthalten";
            satz.Schreiben($"davon pauschal ({festpreis}, nicht nach Stunden verrechnet)", Rand, y, 9.5f, Grau);
            satz.Schreiben($"{Stunden(pauschal)} h", Rechts, y, 9.5f, Grau, ausrichtung: SKTextAlign.Right);
        }
        RechnungPdf.Fusszeile(satz, firma);
        return satz.Fertig();
    }

    /// <summary>CSV mit Semikolon und de-AT-Zahlen (öffnet in Excel direkt richtig), UTF-8 mit BOM.</summary>
    public static byte[] Csv(IEnumerable<Zeitzeile> zeilen)
    {
        var sb = new StringBuilder("Datum;Von;Bis;Kunde;Tätigkeit;Stunden;Stand\r\n");
        foreach (var z in zeilen.OrderBy(z => z.Posten.Datum).ThenBy(z => z.Von))
            sb.Append($"{z.Posten.Datum:dd.MM.yyyy};{z.Von:HH\\:mm};{z.Bis:HH\\:mm};{Feld(z.Posten.Kunde)};{Feld(z.Posten.Taetigkeit)};" +
                      $"{Zeiterfassung.Stunden(z.Posten.Minuten ?? 0).ToString("0.00", De)};{Feld(Stand(z.Posten))}\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Stunden(int minuten) => Zeiterfassung.Stunden(minuten).ToString("0.00", De);

    public static string Stand(Zeitposten p) => p.Stand switch
    {
        Zeitstand.Laeuft => "läuft",
        Zeitstand.Intern => "intern",
        Zeitstand.Verrechnet => p.Verrechnet!,
        Zeitstand.Pauschal => p.PauschalRechnung is { } nr ? $"pauschal · {nr}" : "pauschal",
        _ => "offen",
    };

    private static string Feld(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
