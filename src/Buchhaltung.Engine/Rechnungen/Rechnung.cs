namespace Buchhaltung.Engine.Rechnungen;

/// <summary>Art eines eigenen Belegs. Storno und Gutschrift beziehen sich immer auf eine ausgestellte Rechnung.</summary>
public enum Rechnungsart { Rechnung, Storno, Gutschrift }

/// <summary>Steuerfall der Rechnung. Vorerst nur Kleinunternehmer; weitere Fälle (z. B. Reverse Charge) kommen bei Bedarf dazu.</summary>
public enum Steuerfall { Kleinunternehmer }

/// <summary>Eine Zeile der Rechnung. Kleinunternehmer: Preise ohne Umsatzsteuer, Netto = Brutto.</summary>
/// <param name="Einheit">Frei, z. B. „Stunden“, „Stück“, „Pauschale“.</param>
/// <param name="ZeiteintragIds">Aus der Arbeitszeit übernommene Einträge; sie gelten mit dem Ausstellen als verrechnet.</param>
public sealed record Rechnungsposition(string Text, decimal Menge, string Einheit, decimal Einzelpreis, IReadOnlyList<int>? ZeiteintragIds = null)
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

    public static string Titel(Rechnungsart art) => art switch
    {
        Rechnungsart.Storno => "Stornorechnung",
        Rechnungsart.Gutschrift => "Gutschrift",
        _ => "Rechnung",
    };
}
