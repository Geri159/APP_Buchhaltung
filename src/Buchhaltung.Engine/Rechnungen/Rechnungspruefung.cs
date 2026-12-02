namespace Buchhaltung.Engine.Rechnungen;

/// <summary>Prüft einen Entwurf vor dem Ausstellen. Liefert die Fehler als Text für die Oberfläche; leer = ausstellbar.</summary>
public static class Rechnungspruefung
{
    /// <summary>Bis zu diesem Betrag (brutto) reicht eine Kleinbetragsrechnung ohne Empfängeranschrift (§ 11 Abs. 6 UStG) [prüfen].</summary>
    public const decimal Kleinbetragsgrenze = 400m;

    public static IReadOnlyList<string> Pruefen(Rechnungsinhalt r)
    {
        var fehler = new List<string>();
        if (string.IsNullOrWhiteSpace(r.Empfaenger.Name)) fehler.Add("Kunde fehlt.");
        if (r.Positionen.Count == 0) fehler.Add("Mindestens eine Position ist nötig.");
        for (var i = 0; i < r.Positionen.Count; i++)
        {
            var p = r.Positionen[i];
            if (string.IsNullOrWhiteSpace(p.Text)) fehler.Add($"Position {i + 1}: Leistung fehlt.");
            // Storno und Gutschrift mindern die Rechnung: dort sind die Mengen negativ.
            if (r.Art == Rechnungsart.Rechnung ? p.Menge <= 0 : p.Menge >= 0)
                fehler.Add(r.Art == Rechnungsart.Rechnung ? $"Position {i + 1}: Menge muss größer als 0 sein." : $"Position {i + 1}: Menge muss negativ sein.");
            if (p.Einzelpreis < 0) fehler.Add($"Position {i + 1}: Preis darf nicht negativ sein.");
        }
        if (r.LeistungBis < r.LeistungVon) fehler.Add("Leistungszeitraum: Ende liegt vor dem Beginn.");
        if (r.ZahlungszielTage < 0) fehler.Add("Zahlungsziel darf nicht negativ sein.");
        if (r.Art == Rechnungsart.Rechnung && r.Summe <= 0) fehler.Add("Die Summe muss größer als 0 sein.");
        if (Math.Abs(r.Summe) > Kleinbetragsgrenze && !r.Empfaenger.HatAnschrift)
            fehler.Add($"Über {Kleinbetragsgrenze:0} € braucht die Rechnung die Anschrift des Kunden.");
        return fehler;
    }
}
