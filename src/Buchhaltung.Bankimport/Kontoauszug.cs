namespace Buchhaltung.Bankimport;

/// <summary>Ein eingelesener Kontoauszug (ein Konto, ein Zeitraum).</summary>
public sealed record Kontoauszug(
    string Iban,
    string Waehrung,
    DateOnly? Von,
    DateOnly? Bis,
    decimal? Anfangssaldo,
    decimal? Endsaldo,
    IReadOnlyList<Bankbuchung> Buchungen)
{
    /// <summary>
    /// true, wenn Anfangssaldo + Summe der gebuchten Umsätze = Endsaldo. Ohne Salden: null (nicht prüfbar).
    /// Eine Abweichung heißt meist: Auszug unvollständig exportiert.
    /// </summary>
    public bool? SaldoStimmt => Anfangssaldo is { } a && Endsaldo is { } e
        ? a + Buchungen.Where(b => b.Gebucht).Sum(b => b.Betrag) == e
        : null;
}

/// <summary>Eine Kontobewegung.</summary>
/// <param name="Schluessel">
/// Eindeutige Kennung für „schon eingelesen?“: Referenz der Bank, sonst eine SHA-256-Prüfsumme über Konto, Datum, Betrag,
/// Gegenpartei, Verwendungszweck und laufende Nummer am selben Tag. Gleiche Datei zweimal einlesen ergibt dieselben Schlüssel.
/// </param>
/// <param name="Betrag">Eingang positiv, Ausgang negativ.</param>
/// <param name="Referenz">Strukturierte Zahlungsreferenz oder End-to-End-Referenz, falls vorhanden.</param>
/// <param name="Storno">Rückbuchung durch die Bank.</param>
/// <param name="Gebucht">false = vorgemerkt (noch nicht endgültig gebucht).</param>
public sealed record Bankbuchung(
    string Schluessel,
    DateOnly Buchungsdatum,
    DateOnly? Valuta,
    decimal Betrag,
    string Waehrung,
    string? Gegenpartei,
    string? GegenIban,
    string Verwendungszweck,
    string? Referenz,
    bool Storno,
    bool Gebucht)
{
    public bool IstEingang => Betrag > 0;
}
