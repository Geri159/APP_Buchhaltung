namespace Buchhaltung.Engine.Rechnungen;

/// <summary>
/// Angaben des eigenen Unternehmens für Rechnungskopf, Fußzeile und Exporte (aus den Einstellungen, Seite Einstellungen).
/// Neue Felder nur hinten anhängen (gespeichert als JSON).
/// </summary>
public sealed record Firmenangaben(
    string Name = "",
    string? Beschreibung = null,
    string? Strasse = null,
    string? Plz = null,
    string? Ort = null,
    string? Email = null,
    string? Telefon = null,
    string? Iban = null,
    string? Bic = null,
    string? Uid = null,
    string? Inhaber = null,
    string? Rechtsform = null,
    string? Fachgruppe = null,
    DateOnly? Beginn = null,
    string Land = "AT",
    string? Webseite = null,
    string? Steuernummer = null)
{
    public string Anschrift => string.Join(", ", new[] { Strasse, string.Join(" ", new[] { Plz, Ort }.Where(t => !string.IsNullOrWhiteSpace(t))) }
        .Where(t => !string.IsNullOrWhiteSpace(t)));

    public static readonly IReadOnlyList<string> Rechtsformen = ["Einzelunternehmen", "e.U. (eingetragen)"];
    public static readonly IReadOnlyList<(string Code, string Name)> Laender = [("AT", "Österreich"), ("DE", "Deutschland")];
}
