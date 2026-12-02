namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Farbschema und Logo der laufenden Verbindung. Die Einstellungsseite meldet Änderungen (auch die Vorschau eines Schemas),
/// der Rahmen (MainLayout) zeichnet sich dann neu.
/// </summary>
public sealed class Darstellung
{
    public string? Schema { get; private set; }
    /// <summary>Prüfsumme des Logos (für die Adresse, damit der Browser ein neues Logo sofort lädt), null = kein Logo.</summary>
    public string? Logo { get; private set; }
    public bool Geladen { get; private set; }

    public event Action? Geaendert;

    public void Laden(string schema, string? logo)
    {
        Schema = schema;
        Logo = logo;
        Geladen = true;
    }

    public void SchemaSetzen(string schema)
    {
        Schema = schema;
        Geaendert?.Invoke();
    }

    public void LogoSetzen(string? pruefsumme)
    {
        Logo = pruefsumme;
        Geaendert?.Invoke();
    }
}
