namespace Buchhaltung.Engine.Anlagen;

/// <summary>Geringwertige Wirtschaftsgüter (§ 13 EStG).</summary>
public static class Gwg
{
    /// <summary>
    /// Sofort als Ausgabe absetzbar, wenn die Anschaffungskosten die GWG-Grenze nicht übersteigen.
    /// Kleinunternehmer ohne Vorsteuerabzug: Anschaffungskosten = Bruttobetrag [prüfen].
    /// </summary>
    public static bool IstSofortAusgabe(decimal anschaffungskosten, decimal gwgGrenze) => anschaffungskosten <= gwgGrenze;
}

/// <summary>Lineare Absetzung für Abnutzung mit Halbjahresregel (§ 7 EStG).</summary>
public static class Afa
{
    /// <summary>Letzter Tag des ersten Halbjahres: Inbetriebnahme danach ergibt im ersten Jahr nur die halbe AfA.</summary>
    private static bool ImZweitenHalbjahr(DateOnly tag) => tag.Month > 6;

    /// <summary>
    /// AfA-Plan über die ganze Nutzungsdauer. Jahres-AfA = Anschaffungskosten / Nutzungsdauer. Inbetriebnahme nach dem 30.6.:
    /// im ersten Jahr die Hälfte, die andere Hälfte im Jahr nach dem Ende der Nutzungsdauer. Rundungsdifferenzen kommen ins
    /// letzte Jahr, damit die Summe genau die Anschaffungskosten ergibt.
    /// Ausscheiden: im Jahr des Ausscheidens halbe AfA, wenn es im ersten Halbjahr ausscheidet, sonst ganze; der verbleibende
    /// Buchwert geht in diesem Jahr als Restbuchwert ab [prüfen].
    /// </summary>
    public static IReadOnlyList<AfaJahr> Plan(Anlage anlage)
    {
        if (anlage.NutzungsdauerJahre < 1)
            throw new ArgumentOutOfRangeException(nameof(anlage), "Die Nutzungsdauer muss mindestens 1 Jahr sein.");
        if (anlage.Anschaffungskosten <= 0)
            throw new ArgumentOutOfRangeException(nameof(anlage), "Die Anschaffungskosten müssen größer als 0 sein.");
        if (anlage.AusgeschiedenAm is { } aus && aus < anlage.InBetriebAb)
            throw new ArgumentOutOfRangeException(nameof(anlage), "Das Ausscheiden liegt vor der Inbetriebnahme.");

        var jahresAfa = anlage.Anschaffungskosten / anlage.NutzungsdauerJahre; // ungerundet
        var halbStart = ImZweitenHalbjahr(anlage.InBetriebAb);
        var erstesJahr = anlage.InBetriebAb.Year;
        var letztesJahr = erstesJahr + anlage.NutzungsdauerJahre - (halbStart ? 0 : 1);

        var plan = new List<AfaJahr>();
        var buchwert = anlage.Anschaffungskosten;
        for (var jahr = erstesJahr; jahr <= letztesJahr && buchwert > 0; jahr++)
        {
            var halb = jahr == erstesJahr && halbStart;
            var afa = Geld.Runden(halb ? jahresAfa / 2 : jahresAfa);

            if (anlage.AusgeschiedenAm is { } ausgeschieden && ausgeschieden.Year == jahr)
            {
                var halbAus = !ImZweitenHalbjahr(ausgeschieden) && jahr != erstesJahr;
                if (halbAus) afa = Geld.Runden(jahresAfa / 2);
                afa = Math.Min(afa, buchwert);
                var rest = buchwert - afa;
                plan.Add(new AfaJahr(jahr, afa, 0m, halb || halbAus, rest));
                return plan;
            }

            if (jahr == letztesJahr || afa > buchwert) afa = buchwert;
            buchwert -= afa;
            plan.Add(new AfaJahr(jahr, afa, buchwert, halb || (jahr == letztesJahr && halbStart)));
        }
        return plan;
    }

    /// <summary>AfA aller Anlagen in einem Jahr.</summary>
    public static decimal ImJahr(IEnumerable<Anlage> anlagen, int jahr) =>
        anlagen.Sum(a => Plan(a).Where(z => z.Jahr == jahr).Sum(z => z.Afa));

    /// <summary>Restbuchwerte ausgeschiedener Anlagen, die in diesem Jahr als Ausgabe abgehen.</summary>
    public static decimal AbgangImJahr(IEnumerable<Anlage> anlagen, int jahr) =>
        anlagen.Sum(a => Plan(a).Where(z => z.Jahr == jahr).Sum(z => z.Restbuchwert));
}
