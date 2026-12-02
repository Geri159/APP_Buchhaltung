using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Engine.Ampel;

/// <summary>Eine Ausgabe, die regelmäßig wiederkommt (Server, Versicherung, SVS-Unfallversicherung …).</summary>
/// <param name="NaechsteZahlung">Nächster Zahlungstermin nach dem Stichtag.</param>
/// <param name="IntervallMonate">1 = monatlich, 3 = vierteljährlich, 12 = jährlich.</param>
public sealed record WiederkehrendeAusgabe(string Text, decimal Betrag, DateOnly NaechsteZahlung, int IntervallMonate);

/// <summary>Hochrechnung bis 31.12. mit ihren Bestandteilen (für die Anzeige „so setzt sich das zusammen“).</summary>
public sealed record Hochrechnungsergebnis(decimal Bisher, decimal OffeneEinnahmen, decimal WiederkehrendeAusgaben)
{
    public decimal Jahresende => Bisher + OffeneEinnahmen - WiederkehrendeAusgaben;
}

/// <summary>
/// Hochrechnung bis Jahresende. Bewusst nicht linear (Wert / Tage × 365): Die DoubleOut-Abos werden gebündelt zum
/// Vertragsjahr am 1.6. verrechnet, eine lineare Hochrechnung läge im Frühjahr viel zu niedrig und im Sommer viel zu hoch.
/// Stattdessen: Ist-Wert + offene Rechnungen, die bis 31.12. fällig sind, − wiederkehrende Ausgaben bis 31.12.
/// </summary>
public static class Hochrechnung
{
    /// <summary>Offene Rechnungen, die spätestens am 31.12. des Stichtagsjahres fällig sind (ohne Fälligkeit: Rechnungsdatum).</summary>
    public static decimal OffeneBisJahresende(DateOnly stichtag, IEnumerable<Einnahme> einnahmen)
    {
        var ende = new DateOnly(stichtag.Year, 12, 31);
        return Geld.Runden(einnahmen.Where(e => e.IstOffen && (e.Faellig ?? e.Rechnungsdatum) <= ende).Sum(e => e.Betrag));
    }

    /// <summary>Zahlungen der wiederkehrenden Ausgaben nach dem Stichtag bis einschließlich 31.12.</summary>
    public static decimal WiederkehrendBisJahresende(DateOnly stichtag, IEnumerable<WiederkehrendeAusgabe> ausgaben)
    {
        var ende = new DateOnly(stichtag.Year, 12, 31);
        var summe = 0m;
        foreach (var a in ausgaben)
        {
            if (a.IntervallMonate < 1)
                throw new ArgumentOutOfRangeException(nameof(ausgaben), $"„{a.Text}“: Das Intervall muss mindestens 1 Monat sein.");
            for (var termin = a.NaechsteZahlung; termin <= ende; termin = termin.AddMonths(a.IntervallMonate))
                if (termin > stichtag) summe += a.Betrag;
        }
        return Geld.Runden(summe);
    }

    /// <summary>Gewinn bis 31.12. für die SVS-Ampel.</summary>
    public static Hochrechnungsergebnis Gewinn(
        DateOnly stichtag, decimal gewinnBisher, IEnumerable<Einnahme> einnahmen, IEnumerable<WiederkehrendeAusgabe> wiederkehrend) =>
        new(Geld.Runden(gewinnBisher), OffeneBisJahresende(stichtag, einnahmen), WiederkehrendBisJahresende(stichtag, wiederkehrend));

    /// <summary>
    /// Umsatz bis 31.12. für die Kleinunternehmer-Ampel: zugeflossene Einnahmen + offene Rechnungen bis 31.12.
    /// [prüfen] ob für die Grenze die vereinnahmten oder die vereinbarten Entgelte zählen.
    /// </summary>
    public static Hochrechnungsergebnis Umsatz(DateOnly stichtag, decimal umsatzBisher, IEnumerable<Einnahme> einnahmen) =>
        new(Geld.Runden(umsatzBisher), OffeneBisJahresende(stichtag, einnahmen), 0m);
}
