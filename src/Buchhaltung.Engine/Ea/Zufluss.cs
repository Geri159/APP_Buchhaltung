namespace Buchhaltung.Engine.Ea;

/// <summary>Zufluss-/Abflussprinzip der Einnahmen-Ausgaben-Rechnung (§ 19 EStG).</summary>
public static class Zufluss
{
    /// <summary>Tage vor und nach dem Jahreswechsel, in denen die 15-Tage-Regel gilt.</summary>
    public const int KurzeZeit = 15;

    /// <summary>
    /// Jahr, in dem eine Zahlung zählt: grundsätzlich das Jahr des Zahlungsdatums. Regelmäßig wiederkehrende Zahlungen, die
    /// kurze Zeit (bis 15 Tage) vor oder nach dem Jahreswechsel fließen, zählen zum Jahr, zu dem sie wirtschaftlich gehören
    /// (§ 19 Abs. 1 und 2 EStG) [prüfen: welche DoubleOut-Abos als „regelmäßig wiederkehrend“ gelten, mit Steuerberatung klären].
    /// </summary>
    public static int Jahr(DateOnly bezahlt, bool regelmaessigWiederkehrend = false, int? wirtschaftlichesJahr = null)
    {
        if (!regelmaessigWiederkehrend || wirtschaftlichesJahr is null || wirtschaftlichesJahr == bezahlt.Year)
            return bezahlt.Year;

        var w = wirtschaftlichesJahr.Value;
        // Bezahlt Anfang des Folgejahres für das alte Jahr: 1.–15. Jänner.
        if (w == bezahlt.Year - 1 && bezahlt <= new DateOnly(bezahlt.Year, 1, KurzeZeit))
            return w;
        // Vorausbezahlt Ende des Jahres für das nächste Jahr: 17.–31. Dezember.
        if (w == bezahlt.Year + 1 && bezahlt >= new DateOnly(bezahlt.Year, 12, 31).AddDays(-(KurzeZeit - 1)))
            return w;
        return bezahlt.Year;
    }

    public static int? Jahr(Einnahme e) =>
        e.Bezahlt is { } b ? Jahr(b, e.RegelmaessigWiederkehrend, e.WirtschaftlichesJahr) : null;

    public static int Jahr(Ausgabe a) => Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr);
}
