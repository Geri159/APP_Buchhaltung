namespace Buchhaltung.Engine.Fahrten;

/// <summary>Eine Fahrt fürs Rechnen: Datum, Kilometer und ob sie schon mit Kilometergeld gebucht ist.</summary>
public sealed record Fahrtposten(DateOnly Datum, decimal Km, bool Gebucht);

/// <summary>
/// Kilometergeld eines Monats als Vorschlag: <see cref="Km"/> sind alle offenen Kilometer, <see cref="KmMitGeld"/> die, für die es im Jahr
/// noch Kilometergeld gibt (Höchstgrenze). <see cref="Buchbar"/> erst, wenn der Monat vorbei ist.
/// </summary>
public sealed record Monatsvorschlag(int Jahr, int Monat, int Fahrten, decimal Km, decimal KmMitGeld, decimal Satz, decimal Betrag, DateOnly Stichtag,
    bool Buchbar)
{
    public bool Gekappt => KmMitGeld < Km;
}

/// <summary>
/// Fahrtenbuch und Kilometergeld (eigener PKW für betriebliche Fahrten). Satz je Kilometer und Höchst-Kilometer kommen je Jahr aus den
/// Grenzwerten, nie aus dem Code. Gebucht wird je Monat als Eigenbeleg [prüfen: mit der Steuerberatung abstimmen].
/// </summary>
public static class Kilometergeld
{
    /// <summary>Mehr Kilometer an einem Eintrag gelten als Tippfehler.</summary>
    public const decimal HoechstKmJeFahrt = 2000m;

    public static IReadOnlyList<string> Fehler(DateOnly datum, string? von, string? nach, string? zweck, decimal km, DateOnly heute)
    {
        var f = new List<string>();
        if (string.IsNullOrWhiteSpace(von)) f.Add("Von fehlt.");
        if (string.IsNullOrWhiteSpace(nach)) f.Add("Nach fehlt.");
        if (string.IsNullOrWhiteSpace(zweck)) f.Add("Der Zweck der Fahrt fehlt (gehört ins Fahrtenbuch).");
        if (km <= 0) f.Add("Die Kilometer müssen größer als 0 sein.");
        else if (km > HoechstKmJeFahrt) f.Add($"Mehr als {HoechstKmJeFahrt:0} km an einem Eintrag? Bitte prüfen oder aufteilen.");
        if (km != Math.Round(km, 1)) f.Add("Kilometer bitte mit höchstens einer Nachkommastelle.");
        if (datum > heute) f.Add("Die Fahrt liegt in der Zukunft.");
        return f;
    }

    /// <summary>Kilometer insgesamt: bei „hin und zurück“ doppelt.</summary>
    public static decimal Gesamt(decimal kmEinfach, bool hinUndZurueck) => hinUndZurueck ? kmEinfach * 2 : kmEinfach;

    public static decimal Betrag(decimal km, decimal satz) => Geld.Runden(km * satz);

    /// <summary>Letzter Tag des Monats.</summary>
    public static DateOnly Monatsende(int jahr, int monat) => new DateOnly(jahr, monat, 1).AddMonths(1).AddDays(-1);

    /// <summary>
    /// Vorschläge je Monat für die offenen Fahrten. <paramref name="satz"/> und <paramref name="hoechstKm"/> je Jahr (fehlt ein Jahr, gibt es dort
    /// keinen Vorschlag). Bereits gebuchte Kilometer eines Jahres zählen zur Höchstgrenze; die Monate werden der Reihe nach angerechnet.
    /// </summary>
    public static IReadOnlyList<Monatsvorschlag> Vorschlaege(IEnumerable<Fahrtposten> fahrten, Func<int, (decimal Satz, decimal HoechstKm)?> werte,
        DateOnly heute)
    {
        var liste = fahrten.ToList();
        var ergebnis = new List<Monatsvorschlag>();
        foreach (var jahr in liste.Where(f => !f.Gebucht).Select(f => f.Datum.Year).Distinct().Order())
        {
            if (werte(jahr) is not { } w) continue;
            var verbraucht = liste.Where(f => f.Gebucht && f.Datum.Year == jahr).Sum(f => f.Km);
            foreach (var monat in liste.Where(f => !f.Gebucht && f.Datum.Year == jahr).GroupBy(f => f.Datum.Month).OrderBy(g => g.Key))
            {
                var km = monat.Sum(f => f.Km);
                var mitGeld = Math.Min(km, Math.Max(0, w.HoechstKm - verbraucht));
                verbraucht += km;
                var ende = Monatsende(jahr, monat.Key);
                ergebnis.Add(new Monatsvorschlag(jahr, monat.Key, monat.Count(), km, mitGeld, w.Satz, Betrag(mitGeld, w.Satz), ende, ende < heute));
            }
        }
        return ergebnis;
    }

    /// <summary>Text der Ausgabe, z. B. „Kilometergeld März 2026“.</summary>
    public static string Text(int jahr, int monat) => $"Kilometergeld {Monatsname(monat)} {jahr}";

    /// <summary>Berechnung für die Notiz, z. B. „412,0 km × 0,50 € = 206,00 €“ (mit Hinweis, wenn die Höchstgrenze greift).</summary>
    public static string Berechnung(Monatsvorschlag v)
    {
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-AT");
        var s = $"{v.KmMitGeld.ToString("#,##0.0", de)} km × {v.Satz.ToString("0.00", de)} € = {v.Betrag.ToString("#,##0.00", de)} €";
        return v.Gekappt ? s + $" (von {v.Km.ToString("#,##0.0", de)} km, Höchstgrenze im Jahr erreicht)" : s;
    }

    public static string Monatsname(int monat) =>
        new DateOnly(2000, monat, 1).ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("de-AT"));
}
