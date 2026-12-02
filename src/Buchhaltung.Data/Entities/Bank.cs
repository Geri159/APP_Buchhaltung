namespace Buchhaltung.Data.Entities;

/// <summary>Ein eingelesener Kontoauszug. Die Originaldatei liegt als Beleg in der Belegablage.</summary>
public sealed class Kontoauszug
{
    public int Id { get; set; }
    public string Dateiname { get; set; } = "";
    public string Iban { get; set; } = "";
    public DateOnly? Von { get; set; }
    public DateOnly? Bis { get; set; }
    public decimal? Anfangssaldo { get; set; }
    public decimal? Endsaldo { get; set; }
    public bool? SaldoStimmt { get; set; }
    public int Buchungen { get; set; }
    public int Neu { get; set; }
    public int Doppelt { get; set; }
    public int? BelegId { get; set; }
    public DateTime EingelesenAmUtc { get; set; }
    public string EingelesenVon { get; set; } = "";
}

public enum Bankstand { Offen, Bestaetigt }

/// <summary>Wozu eine Bankbewegung gehört (nach der Bestätigung).</summary>
public enum Bankzuordnung { Keine, Rechnung, DoubleOut, Ausgabe, Privat, Ignoriert }

/// <summary>
/// Eine Bewegung am Geschäftskonto. Der <see cref="Schluessel"/> verhindert, dass dieselbe Buchung zweimal übernommen wird.
/// Die Bankdaten werden nie geändert; nur Stand und Zuordnung kommen dazu (jede Änderung im Protokoll).
/// </summary>
public sealed class Bankumsatz
{
    public int Id { get; set; }
    public string Schluessel { get; set; } = "";
    public int KontoauszugId { get; set; }
    public string Iban { get; set; } = "";
    public DateOnly Buchungsdatum { get; set; }
    public DateOnly? Valuta { get; set; }
    public decimal Betrag { get; set; }
    public string Waehrung { get; set; } = "EUR";
    public string? Gegenpartei { get; set; }
    public string? GegenIban { get; set; }
    public string Verwendungszweck { get; set; } = "";
    public string? Referenz { get; set; }
    public bool Storno { get; set; }
    public bool Gebucht { get; set; }
    public Bankstand Stand { get; set; }
    public Bankzuordnung Zuordnung { get; set; }
    /// <summary>Lesbarer Bezug, z. B. „RE-2027-0001“, „2027-0011, 2027-0012“, „Ausgabe 17“.</summary>
    public string? Bezug { get; set; }
    public int? AusgabeId { get; set; }
    /// <summary>Ob die Ausgabe beim Bestätigen neu angelegt wurde (Rückgängig = Gegenbuchung) oder schon da war (Rückgängig = Verknüpfung lösen).</summary>
    public bool AusgabeNeu { get; set; }
    public DateTime? BestaetigtAmUtc { get; set; }
    public string? BestaetigtVon { get; set; }
}

/// <summary>
/// Eine Rechnung aus DoubleOut (CSV-Export bzw. später Schnittstelle). Schlüssel ist die Nummer. Die Rechnungsdaten werden beim
/// nächsten Import nicht überschrieben; Abweichungen werden gemeldet. Zahlungen stehen in <see cref="DoubleOutZahlung"/>.
/// </summary>
public sealed class DoubleOutRechnungseintrag
{
    public int Id { get; set; }
    public string Nummer { get; set; } = "";
    public string Art { get; set; } = "";
    public DateOnly Datum { get; set; }
    public string Kunde { get; set; } = "";
    public int? KundeId { get; set; }
    public string Land { get; set; } = "";
    public string? Uid { get; set; }
    public string Leistung { get; set; } = "";
    public DateOnly LeistungVon { get; set; }
    public DateOnly LeistungBis { get; set; }
    public decimal Netto { get; set; }
    public decimal Umsatzsteuer { get; set; }
    public decimal Brutto { get; set; }
    public string Steuerfall { get; set; } = "";
    /// <summary>Stand laut DoubleOut („offen“, „bezahlt“, „storniert“ …).</summary>
    public string Stand { get; set; } = "";
    public DateTime ImportiertAmUtc { get; set; }
    public DateTime AktualisiertAmUtc { get; set; }
    /// <summary>Fälligkeit laut DoubleOut (nur über die Schnittstelle; sonst Rechnungsdatum + Zahlungsziel).</summary>
    public DateOnly? Faellig { get; set; }
    /// <summary>SHA-256 des eingefrorenen Inhalts in DoubleOut (nur über die Schnittstelle).</summary>
    public string? Pruefsumme { get; set; }
    /// <summary>Beleg (HTML aus DoubleOut) in der Belegablage.</summary>
    public int? BelegId { get; set; }
    /// <summary>Eingefrorener Inhalt (JSON, Byte für Byte wie in DoubleOut) in der Belegablage.</summary>
    public int? InhaltBelegId { get; set; }
}

/// <summary>Zahlung zu einer DoubleOut-Rechnung (aus dem Import oder aus dem Bankabgleich). Korrektur nur mit Gegenbetrag.</summary>
public sealed class DoubleOutZahlung
{
    public int Id { get; set; }
    public string Nummer { get; set; } = "";
    public DateOnly Datum { get; set; }
    public decimal Betrag { get; set; }
    /// <summary>„Import vertraege-2027.csv“ bzw. „Bank:&lt;Schlüssel&gt;“.</summary>
    public string Quelle { get; set; } = "";
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
    /// <summary>
    /// Id der Zahlung in DoubleOut (Schnittstelle), auch nachträglich bei einer Zahlung aus dem Bankabgleich, die DoubleOut schon kennt.
    /// „csv“ = per Schnittstelle ersetzte CSV-Zahlung bzw. deren Gegenbuchung, „abgewiesen“ = Rückmeldung von DoubleOut abgelehnt.
    /// </summary>
    public string? DoubleOutId { get; set; }
}

/// <summary>Ein Import des DoubleOut-Exports (für „Letzter Import“).</summary>
public sealed class DoubleOutImportlauf
{
    public int Id { get; set; }
    public string Dateiname { get; set; } = "";
    public DateTime ZeitUtc { get; set; }
    public string Von { get; set; } = "";
    public int Gelesen { get; set; }
    public int Neu { get; set; }
    public int ZahlungErgaenzt { get; set; }
    public int Unveraendert { get; set; }
    public int Abweichungen { get; set; }
    /// <summary>Fehler und Abweichungen als Text (eine Zeile je Meldung).</summary>
    public string? Meldungen { get; set; }
    /// <summary>Nur Schnittstelle: Stand von DoubleOut (nächstes Abholen fragt ab hier), null = Abholen fehlgeschlagen.</summary>
    public DateTime? StandUtc { get; set; }
}
