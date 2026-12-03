namespace Buchhaltung.Engine.Ea;

/// <summary>Kategorien der Ausgaben (wie im Mockup). Für die Auswertung je Kategorie und das Paket für die Steuerberatung.</summary>
public static class Ausgabekategorien
{
    /// <summary>
    /// Waren zum Weiterverkaufen (Zubehör). Zählt im Jahr der Zahlung voll als Ausgabe (E1a 9100) und ist nie ein Anlagegut; die Stück
    /// gehen zusätzlich ins Lager [prüfen].
    /// </summary>
    public const string Wareneinkauf = "Wareneinkauf";

    public static readonly IReadOnlyList<string> Alle =
        ["Server/Hosting", "Internet/Telefon", "Strom/Energie", "Software", "Hardware", "Wareneinkauf", "Versicherung", "WKO/Grundumlage", "SVS", "Fahrt", "Büro", "Sonstiges"];

    /// <summary>
    /// SVS-Beiträge sind Betriebsausgaben, werden aber in der Auswertung eigens gezeigt [prüfen]. Alles andere ist frei wählbar;
    /// unbekannte Kategorien (z. B. aus älteren Daten) bleiben erhalten.
    /// </summary>
    public static bool Bekannt(string kategorie) => Alle.Contains(kategorie);
}

/// <summary>Prüfung einer neuen Ausgabe, bevor sie gebucht wird.</summary>
public static class Ausgabepruefung
{
    public static IReadOnlyList<string> Fehler(string text, string kategorie, DateOnly? rechnungsdatum, DateOnly bezahlt, decimal betrag, DateOnly heute)
    {
        var f = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) f.Add("Lieferant / Text fehlt.");
        if (string.IsNullOrWhiteSpace(kategorie)) f.Add("Kategorie fehlt.");
        if (betrag <= 0) f.Add("Der Betrag muss größer als 0 sein. Eine Korrektur geht über „Gegenbuchung“.");
        if (betrag != Geld.Runden(betrag)) f.Add("Der Betrag hat mehr als 2 Nachkommastellen.");
        if (bezahlt > heute) f.Add("Das Zahlungsdatum liegt in der Zukunft. Gezählt wird erst, was bezahlt ist.");
        if (rechnungsdatum is { } r && r > bezahlt.AddYears(1)) f.Add("Das Rechnungsdatum liegt mehr als ein Jahr nach der Zahlung.");
        return f;
    }
}
