namespace Buchhaltung.Engine.Rechnungen;

/// <summary>Art eines eigenen Belegs. Storno und Gutschrift beziehen sich immer auf eine ausgestellte Rechnung.</summary>
public enum Rechnungsart { Rechnung, Storno, Gutschrift }

/// <summary>Steuerfall der Rechnung. Vorerst nur Kleinunternehmer; weitere Fälle (z. B. Reverse Charge) kommen bei Bedarf dazu.</summary>
public enum Steuerfall { Kleinunternehmer }

/// <summary>Eine Zeile der Rechnung. Kleinunternehmer: Preise ohne Umsatzsteuer, Netto = Brutto.</summary>
/// <param name="Einheit">Frei, z. B. „Stunden“, „Stück“, „Pauschale“.</param>
/// <param name="ZeiteintragIds">Aus der Arbeitszeit übernommene Einträge; sie gelten mit dem Ausstellen als verrechnet.</param>
/// <param name="ArtikelId">Artikel aus dem Lager; beim Ausstellen wird die Menge abgebucht, ein Storno bucht sie zurück.</param>
public sealed record Rechnungsposition(string Text, decimal Menge, string Einheit, decimal Einzelpreis, IReadOnlyList<int>? ZeiteintragIds = null,
    int? ArtikelId = null)
{
    public decimal Summe => Geld.Runden(Menge * Einzelpreis);
}

/// <summary>Empfänger, wie er auf der Rechnung steht (beim Ausstellen eingefroren, spätere Änderungen am Kunden wirken nicht zurück).</summary>
public sealed record Rechnungsempfaenger(string Name, string? Strasse, string? Plz, string? Ort, string Land = "AT", string? Uid = null)
{
    public bool HatAnschrift => !string.IsNullOrWhiteSpace(Strasse) && !string.IsNullOrWhiteSpace(Plz) && !string.IsNullOrWhiteSpace(Ort);
}

/// <summary>Inhalt einer Rechnung, so wie er gedruckt und beim Ausstellen unveränderlich gespeichert wird.</summary>
public sealed record Rechnungsinhalt(
    Rechnungsart Art,
    string? Nummer,
    DateOnly Rechnungsdatum,
    DateOnly LeistungVon,
    DateOnly LeistungBis,
    int ZahlungszielTage,
    Rechnungsempfaenger Empfaenger,
    IReadOnlyList<Rechnungsposition> Positionen,
    string? Schlusstext = null,
    Steuerfall Steuerfall = Steuerfall.Kleinunternehmer,
    string? BezugNummer = null)
{
    public decimal Summe => Geld.Runden(Positionen.Sum(p => p.Summe));
    public DateOnly Faellig => Rechnungsdatum.AddDays(ZahlungszielTage);

    /// <summary>Nur Artikel aus dem Lager (dann steht „Lieferung“ statt „Leistung“ auf der Rechnung).</summary>
    public bool NurWaren => Positionen.Count > 0 && Positionen.All(p => p.ArtikelId is not null);

    public bool MitWaren => Positionen.Any(p => p.ArtikelId is not null);
}

/// <summary>Feste Texte auf der Rechnung je Steuerfall.</summary>
public static class Rechnungstexte
{
    /// <summary>Hinweis für Kleinunternehmer (§ 6 Abs. 1 Z 27 UStG) [prüfen].</summary>
    public const string Kleinunternehmer = "Umsatzsteuerfrei aufgrund der Kleinunternehmerregelung (§ 6 Abs. 1 Z 27 UStG).";

    public static string Hinweis(Steuerfall fall) => fall switch
    {
        _ => Kleinunternehmer,
    };

    /// <summary>
    /// Zeile mit Leistungszeitraum bzw. Lieferdatum. Bei Waren steht das Lieferdatum auf der Rechnung, gemischt beides in einem [prüfen].
    /// </summary>
    public static string Leistungszeile(Rechnungsinhalt r)
    {
        var wort = r.NurWaren ? "Lieferung" : r.MitWaren ? "Leistung/Lieferung" : "Leistung";
        return r.LeistungVon == r.LeistungBis ? $"{wort} {r.LeistungVon:dd.MM.yyyy}" : $"{wort} {r.LeistungVon:dd.MM.} – {r.LeistungBis:dd.MM.yyyy}";
    }

    public static string Titel(Rechnungsart art) => art switch
    {
        Rechnungsart.Storno => "Stornorechnung",
        Rechnungsart.Gutschrift => "Gutschrift",
        _ => "Rechnung",
    };
}
