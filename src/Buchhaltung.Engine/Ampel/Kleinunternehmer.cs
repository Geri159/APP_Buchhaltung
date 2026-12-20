using System.Globalization;

namespace Buchhaltung.Engine.Ampel;

/// <summary>Stufen der Kleinunternehmer-Ampel, aufsteigend nach Ernst.</summary>
public enum KuStufe
{
    /// <summary>Unter der Schwelle für Gelb.</summary>
    Gruen,
    /// <summary>Ab der Schwelle für Gelb.</summary>
    Gelb,
    /// <summary>Ab der Schwelle für Rot, aber noch unter der Grenze.</summary>
    Rot,
    /// <summary>Über der Grenze, aber höchstens bis zur Toleranz: Die Befreiung gilt bis Jahresende, im Folgejahr nicht mehr [prüfen].</summary>
    UeberGrenze,
    /// <summary>Über der Toleranz: Die Befreiung endet sofort, ab dem Umsatz, mit dem die Toleranz überschritten wird [prüfen].</summary>
    UeberToleranz,
}

/// <summary>Was eine neue Rechnung an der Kleinunternehmer-Ampel ändert.</summary>
/// <param name="Vorher">Hochgerechneter Umsatz ohne die Rechnung.</param>
/// <param name="Nachher">Mit der Rechnung.</param>
public sealed record KuRechnungspruefung(decimal Vorher, decimal Nachher, KuStufe StufeVorher, KuStufe StufeNachher, decimal Grenze, decimal Toleranz)
{
    /// <summary>Die Rechnung hebt die Ampel auf eine ernstere Stufe.</summary>
    public bool Verschlechtert => StufeNachher > StufeVorher;

    /// <summary>Hinweis anzeigen: Die Ampel ist mit der Rechnung mindestens gelb.</summary>
    public bool Hinweis => StufeNachher >= KuStufe.Gelb;
}

/// <summary>Grundlage für die Prüfung neuer Rechnungen (aus der Übersicht des Jahres).</summary>
/// <param name="Hochrechnung">Zugeflossener Umsatz + offene Rechnungen, fällig bis 31.12.</param>
public sealed record KuBasis(int Jahr, decimal Hochrechnung, decimal Grenze, decimal Toleranz, decimal GelbAb, decimal RotAb);

/// <summary>
/// Kleinunternehmergrenze mit Toleranz (UStG § 6 Abs. 1 Z 27 seit 2025, [prüfen]): Bis zur Grenze steuerfrei. Wird sie im Jahr höchstens bis zur
/// Toleranz überschritten, gilt die Befreiung noch bis 31.12., im Folgejahr nicht mehr. Über der Toleranz endet sie sofort. Grenze und Toleranz
/// kommen aus „Grenzwerte je Jahr“, nie aus dem Code.
/// </summary>
public static class Kleinunternehmer
{
    private static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static KuStufe Stufe(decimal umsatz, decimal grenze, decimal toleranz, decimal gelbAbProzent, decimal rotAbProzent)
    {
        if (umsatz > Math.Max(grenze, toleranz)) return KuStufe.UeberToleranz;
        if (umsatz > grenze) return KuStufe.UeberGrenze;
        return Ampel.Bewerte(umsatz, grenze, gelbAbProzent, rotAbProzent).Farbe switch
        {
            Ampelfarbe.Rot => KuStufe.Rot,
            Ampelfarbe.Gelb => KuStufe.Gelb,
            _ => KuStufe.Gruen,
        };
    }

    public static KuStufe Stufe(Ampelstand stand, decimal toleranz, decimal gelbAbProzent, decimal rotAbProzent) =>
        Stufe(stand.Wert, stand.Grenze, toleranz, gelbAbProzent, rotAbProzent);

    /// <summary>Prüft eine neue Rechnung über <paramref name="betrag"/> gegen die Hochrechnung des Jahres.</summary>
    public static KuRechnungspruefung Pruefen(KuBasis b, decimal betrag)
    {
        var nachher = Geld.Runden(b.Hochrechnung + Math.Max(0m, betrag));
        return new(b.Hochrechnung, nachher, Stufe(b.Hochrechnung, b.Grenze, b.Toleranz, b.GelbAb, b.RotAb),
            Stufe(nachher, b.Grenze, b.Toleranz, b.GelbAb, b.RotAb), b.Grenze, b.Toleranz);
    }

    /// <summary>Was die Stufe bedeutet, in einem Satz (ohne „[prüfen]“, das setzt die Oberfläche).</summary>
    public static string Bedeutung(KuStufe stufe, int jahr, decimal grenze, decimal toleranz) => stufe switch
    {
        KuStufe.UeberToleranz => $"Über {Betrag(toleranz)} € endet die Befreiung sofort: Ab dem Umsatz, mit dem die Toleranz überschritten wird, mit Umsatzsteuer abrechnen.",
        KuStufe.UeberGrenze => $"Über {Betrag(grenze)} €, aber höchstens {Betrag(toleranz)} €: Die Befreiung gilt bis 31.12.{jahr}, ab {jahr + 1} mit Umsatzsteuer.",
        KuStufe.Rot => $"Knapp unter der Grenze von {Betrag(grenze)} €. Jetzt mit der Steuerberatung klären, was beim Überschreiten passiert.",
        KuStufe.Gelb => $"Die Grenze von {Betrag(grenze)} € rückt näher.",
        _ => $"Deutlich unter der Grenze von {Betrag(grenze)} €.",
    };

    /// <summary>Kurzer Name der Stufe für Plaketten und Mail-Betreff.</summary>
    public static string Name(KuStufe stufe) => stufe switch
    {
        KuStufe.UeberToleranz => "über der Toleranz",
        KuStufe.UeberGrenze => "über der Grenze",
        KuStufe.Rot => "kritisch",
        KuStufe.Gelb => "Achtung",
        _ => "im Rahmen",
    };

    private static string Betrag(decimal b) => b.ToString("#,##0.00", De);
}
