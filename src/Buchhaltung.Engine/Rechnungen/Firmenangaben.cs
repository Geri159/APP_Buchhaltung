namespace Buchhaltung.Engine.Rechnungen;

/// <summary>Angaben des eigenen Unternehmens für Rechnungskopf und Fußzeile (aus den Einstellungen).</summary>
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
    string? Uid = null)
{
    public string Anschrift => string.Join(", ", new[] { Strasse, string.Join(" ", new[] { Plz, Ort }.Where(t => !string.IsNullOrWhiteSpace(t))) }
        .Where(t => !string.IsNullOrWhiteSpace(t)));
}
