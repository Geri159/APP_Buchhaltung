namespace Buchhaltung.Engine.Auswertung;

/// <summary>Eine Variante des Vergleichs. <see cref="Ausgaben"/> = alles, was vom Gewinn abgeht.</summary>
public sealed record Pauschalvariante(string Name, decimal Ausgaben, decimal Gewinn, bool Guenstigste, string? Hinweis = null);

/// <summary>
/// Vergleich der tatsächlichen Ausgaben mit der Basispauschalierung und der Kleinunternehmerpauschalierung (§ 17 EStG) [prüfen].
/// Nur eine Vergleichsrechnung, keine Steuerberatung. Sätze kommen aus „Grenzwerte je Jahr“.
/// Bei beiden Pauschalierungen gehen die SVS-Beiträge zusätzlich ab, die übrigen Ausgaben und die AfA nicht.
/// </summary>
public static class Pauschalierung
{
    public static IReadOnlyList<Pauschalvariante> Vergleich(
        decimal einnahmen, decimal ausgabenUndAfa, decimal svs, decimal basisProzent, decimal kleinunternehmerProzent,
        decimal kleinunternehmerGrenze)
    {
        var basis = Geld.Runden(einnahmen * basisProzent / 100m) + svs;
        var ku = Geld.Runden(einnahmen * kleinunternehmerProzent / 100m) + svs;
        var kuMoeglich = einnahmen <= kleinunternehmerGrenze;
        var roh = new List<(string Name, decimal Ausgaben, bool Moeglich, string? Hinweis)>
        {
            ("Tatsächliche Ausgaben + AfA", ausgabenUndAfa, true, null),
            ($"Basispauschalierung {basisProzent:0.##} % + SVS", basis, true, null),
            ($"Kleinunternehmerpauschalierung {kleinunternehmerProzent:0.##} % (Dienstleistung) + SVS", ku, kuMoeglich,
                kuMoeglich ? null : "Umsatz über der Kleinunternehmergrenze"),
        };
        var beste = roh.Where(r => r.Moeglich).Max(r => r.Ausgaben);
        var guenstigsteGesetzt = false;
        return roh.Select(r =>
        {
            var g = r.Moeglich && r.Ausgaben == beste && !guenstigsteGesetzt;
            guenstigsteGesetzt |= g;
            return new Pauschalvariante(r.Name, Geld.Runden(r.Ausgaben), Geld.Runden(einnahmen - r.Ausgaben), g, r.Hinweis);
        }).ToList();
    }
}
