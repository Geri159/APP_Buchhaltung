using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Fahrten;
using Buchhaltung.Engine.Rechnungen;
using SkiaSharp;
using static Buchhaltung.Web.Dienste.PdfSatz;

namespace Buchhaltung.Web.Dienste;

/// <summary>Eigenbeleg Kilometergeld: Fahrtenbuch eines Monats mit Berechnung (kommt als Beleg zur Ausgabe).</summary>
public static class FahrtenbuchPdf
{
    public static byte[] Pdf(IReadOnlyList<Fahrtzeile> fahrten, Monatsvorschlag v, Briefkopf kopf)
    {
        var firma = kopf.Firma;
        var akzent = SKColor.Parse(Farbschemata.Fuer(kopf.Farbschema).Akzent);
        var titel = Kilometergeld.Text(v.Jahr, v.Monat);
        using var satz = new PdfSatz($"Eigenbeleg {titel}", firma.Name);
        if (kopf.Logo is not null) satz.Logo(kopf, akzent, new SKRect(Rand, 12 * Mm, Rand + 10 * Mm, 22 * Mm));
        satz.Schreiben(firma.Name, Rechts, 21 * Mm, 9, Grau, ausrichtung: SKTextAlign.Right);
        satz.Schreiben("Eigenbeleg Kilometergeld", Rand, 30 * Mm, 20, akzent, true);
        satz.Schreiben($"Fahrtenbuch {Kilometergeld.Monatsname(v.Monat)} {v.Jahr} · eigener PKW, betriebliche Fahrten", Rand, 38 * Mm, 10.5f, Text);

        var y = 52 * Mm;
        float xVon = Rand + 22 * Mm, xZweck = Rand + 86 * Mm;
        void Kopf()
        {
            satz.Schreiben("DATUM", Rand, y, 7.5f, Grau, true);
            satz.Schreiben("STRECKE", xVon, y, 7.5f, Grau, true);
            satz.Schreiben("ZWECK / KUNDE", xZweck, y, 7.5f, Grau, true);
            satz.Schreiben("KM", Rechts, y, 7.5f, Grau, true, SKTextAlign.Right);
            y += 2.5f * Mm;
            satz.Strich(Rand, y, Rechts, Linie);
            y += 5.5f * Mm;
        }
        Kopf();
        foreach (var z in fahrten.OrderBy(z => z.Fahrt.Datum).ThenBy(z => z.Fahrt.Id))
        {
            var f = z.Fahrt;
            var strecke = Umbrechen($"{f.Von} → {f.Nach}{(f.HinUndZurueck ? " und zurück" : "")}", xZweck - xVon - 3 * Mm, 9.5f);
            if (f.StandBeginn is int sb)
                strecke.Add($"Kilometerstand {Kilometerstand.Zahl(sb)}" + (f.StandEnde is int se ? $" – {Kilometerstand.Zahl(se)}" : ""));
            var zweck = Umbrechen(f.Zweck + (z.Kunde is null ? "" : $" · {z.Kunde}"), Rechts - 18 * Mm - xZweck, 9.5f);
            var zeilen = Math.Max(strecke.Count, zweck.Count);
            if (y + zeilen * 4.4f * Mm > Unten - 30 * Mm) { RechnungPdf.Fusszeile(satz, firma); satz.NeueSeite(); y = 25 * Mm; Kopf(); }
            satz.Schreiben($"{f.Datum:dd.MM.yyyy}", Rand, y, 9.5f, Text);
            for (var i = 0; i < strecke.Count; i++) satz.Schreiben(strecke[i], xVon, y + i * 4.4f * Mm, 9.5f, Text);
            for (var i = 0; i < zweck.Count; i++) satz.Schreiben(zweck[i], xZweck, y + i * 4.4f * Mm, 9.5f, Text);
            satz.Schreiben(f.Km.ToString("#,##0.0", De), Rechts, y, 9.5f, Text, ausrichtung: SKTextAlign.Right);
            y += zeilen * 4.4f * Mm + 1.8f * Mm;
        }
        satz.Strich(Rand, y - 2 * Mm, Rechts, Text, 1.2f);
        y += 3 * Mm;
        satz.Schreiben($"Summe ({v.Fahrten} {(v.Fahrten == 1 ? "Fahrt" : "Fahrten")})", Rand, y, 10.5f, Text, true);
        satz.Schreiben($"{v.Km.ToString("#,##0.0", De)} km", Rechts, y, 10.5f, Text, true, SKTextAlign.Right);
        y += 7 * Mm;
        satz.Schreiben("Kilometergeld", Rand, y, 10.5f, Text);
        satz.Schreiben(Kilometergeld.Berechnung(v), Rechts, y, 10.5f, Text, ausrichtung: SKTextAlign.Right);
        y += 6 * Mm;
        satz.Schreiben($"Ausbezahlt aus privaten Mitteln, gebucht zum {v.Stichtag:dd.MM.yyyy}.", Rand, y, 9, Grau);
        y += 14 * Mm;
        satz.Strich(Rand, y, Rand + 70 * Mm, Linie);
        satz.Schreiben("Datum, Unterschrift", Rand, y + 4 * Mm, 8, Grau);
        RechnungPdf.Fusszeile(satz, firma);
        return satz.Fertig();
    }

    public static string Dateiname(Monatsvorschlag v) => $"Kilometergeld {v.Jahr}-{v.Monat:00}.pdf";
}
