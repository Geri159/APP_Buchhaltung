namespace Buchhaltung.Engine.Ea;

/// <summary>
/// Eine Betriebseinnahme. Gezählt wird sie im Jahr des Zuflusses (Zahlungsdatum), nicht im Jahr der Rechnung.
/// Ein Storno oder eine Gutschrift mit Rückzahlung ist eine eigene Einnahme mit negativem Betrag und eigenem Zahlungsdatum.
/// </summary>
/// <param name="Beleg">Rechnungsnummer oder anderer Beleg, z. B. „2027-0010“.</param>
/// <param name="Rechnungsdatum">Datum der Rechnung (nur zur Anzeige und für die Hochrechnung).</param>
/// <param name="Faellig">Fälligkeit einer noch offenen Rechnung (für die Hochrechnung).</param>
/// <param name="Bezahlt">Zahlungsdatum; null = noch offen, zählt nicht als Einnahme.</param>
/// <param name="Betrag">Zugeflossener Betrag (Kleinunternehmer: ohne Umsatzsteuer, Netto = Brutto).</param>
/// <param name="RegelmaessigWiederkehrend">
/// Für die 15-Tage-Regel um den Jahreswechsel (§ 19 Abs. 1 EStG) [prüfen]: nur wenn die Einnahme regelmäßig wiederkehrt.
/// </param>
/// <param name="WirtschaftlichesJahr">Kalenderjahr, zu dem die Einnahme wirtschaftlich gehört (für die 15-Tage-Regel).</param>
public sealed record Einnahme(
    string Beleg,
    DateOnly Rechnungsdatum,
    DateOnly? Faellig,
    DateOnly? Bezahlt,
    decimal Betrag,
    bool RegelmaessigWiederkehrend = false,
    int? WirtschaftlichesJahr = null)
{
    public bool IstOffen => Bezahlt is null;
}

/// <summary>
/// Eine Betriebsausgabe. Gezählt wird sie im Jahr des Abflusses (Zahlungsdatum). Kleinunternehmer: Brutto = Ausgabe, kein Vorsteuerabzug.
/// Anschaffungen über der GWG-Grenze sind keine Ausgabe, sondern eine <see cref="Anlagen.Anlage"/>.
/// </summary>
public sealed record Ausgabe(
    string Text,
    string Kategorie,
    DateOnly Bezahlt,
    decimal Betrag,
    bool RegelmaessigWiederkehrend = false,
    int? WirtschaftlichesJahr = null);
