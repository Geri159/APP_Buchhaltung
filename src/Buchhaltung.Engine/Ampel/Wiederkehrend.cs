using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Engine.Ampel;

/// <summary>
/// Erkennt wiederkehrende Ausgaben aus den bisherigen Zahlungen (gleicher Text und gleiche Kategorie, regelmäßiger Abstand),
/// damit die Hochrechnung bis 31.12. ohne eigene Pflege der Abos auskommt.
/// </summary>
public static class Wiederkehrend
{
    /// <summary>
    /// Mindestens zwei Zahlungen in den 13 Monaten bis zum <paramref name="stichtag"/>, deren mittlerer Abstand zu monatlich,
    /// vierteljährlich, halbjährlich oder jährlich passt, und die letzte Zahlung liegt nicht länger als ein Intervall (+ 15 Tage)
    /// zurück. Betrag = letzte Zahlung. Eine überfällige Zahlung wird für den Tag nach dem Stichtag erwartet.
    /// </summary>
    public static IReadOnlyList<WiederkehrendeAusgabe> Erkennen(IEnumerable<Ausgabe> ausgaben, DateOnly stichtag)
    {
        var ab = stichtag.AddMonths(-13);
        var ergebnis = new List<WiederkehrendeAusgabe>();
        var gruppen = ausgaben
            .Where(a => a.Betrag > 0 && a.Bezahlt > ab && a.Bezahlt <= stichtag)
            .GroupBy(a => (Text: a.Text.Trim().ToLowerInvariant(), a.Kategorie));
        foreach (var g in gruppen)
        {
            var zahlungen = g.OrderBy(a => a.Bezahlt).ToList();
            if (zahlungen.Count < 2) continue;
            var abstaende = zahlungen.Zip(zahlungen.Skip(1), (x, y) => y.Bezahlt.DayNumber - x.Bezahlt.DayNumber).Order().ToList();
            var mitte = abstaende[abstaende.Count / 2];
            int? intervall = mitte switch
            {
                >= 25 and <= 35 => 1,
                >= 80 and <= 100 => 3,
                >= 170 and <= 200 => 6,
                >= 350 and <= 380 => 12,
                _ => null,
            };
            if (intervall is not { } monate) continue;
            var letzte = zahlungen[^1];
            var naechste = letzte.Bezahlt.AddMonths(monate);
            if (naechste.AddDays(15) < stichtag) continue; // eingeschlafen
            if (naechste <= stichtag) naechste = stichtag.AddDays(1);
            ergebnis.Add(new WiederkehrendeAusgabe(letzte.Text, letzte.Betrag, naechste, monate));
        }
        return ergebnis.OrderBy(w => w.NaechsteZahlung).ThenBy(w => w.Text, StringComparer.CurrentCulture).ToList();
    }
}
