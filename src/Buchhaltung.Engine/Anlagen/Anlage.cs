namespace Buchhaltung.Engine.Anlagen;

/// <summary>
/// Ein Wirtschaftsgut im Anlagenverzeichnis (Anschaffungskosten über der GWG-Grenze).
/// </summary>
/// <param name="Nummer">Laufende Nummer, z. B. „A-002“.</param>
/// <param name="InBetriebAb">Datum der Inbetriebnahme; entscheidet über die Halbjahresregel.</param>
/// <param name="Anschaffungskosten">
/// Kleinunternehmer: inklusive Umsatzsteuer, weil kein Vorsteuerabzug möglich ist.
/// </param>
/// <param name="NutzungsdauerJahre">Betriebsgewöhnliche Nutzungsdauer in ganzen Jahren.</param>
/// <param name="AusgeschiedenAm">Verkauf, Entnahme oder Defekt; null = noch im Betrieb.</param>
public sealed record Anlage(
    string Nummer,
    string Bezeichnung,
    DateOnly InBetriebAb,
    decimal Anschaffungskosten,
    int NutzungsdauerJahre,
    DateOnly? AusgeschiedenAm = null);

/// <summary>Eine Zeile des AfA-Plans.</summary>
/// <param name="Halbjahr">true, wenn in diesem Jahr nur die halbe Jahres-AfA angesetzt ist.</param>
/// <param name="Restbuchwert">Beim Ausscheiden: Buchwert, der in diesem Jahr als Ausgabe abgeht; sonst 0.</param>
public sealed record AfaJahr(int Jahr, decimal Afa, decimal BuchwertEnde, bool Halbjahr, decimal Restbuchwert = 0m);
