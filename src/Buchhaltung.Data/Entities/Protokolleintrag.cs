namespace Buchhaltung.Data.Entities;

/// <summary>Jede Änderung an Kunden, Rechnungen, Zahlungen, Arbeitszeit und Einstellungen. Wird nur angehängt, nie geändert.</summary>
public sealed class Protokolleintrag
{
    public long Id { get; set; }
    public DateTime ZeitUtc { get; set; }
    public string Von { get; set; } = "";
    /// <summary>z. B. „Rechnung“, „Zeiteintrag“, „Kunde“.</summary>
    public string Bereich { get; set; } = "";
    public string? Schluessel { get; set; }
    public string Aktion { get; set; } = "";
    public string? Text { get; set; }
}

/// <summary>Einstellungen als Schlüssel/Wert (Werte als Text bzw. JSON).</summary>
public sealed class Einstellung
{
    public string Schluessel { get; set; } = "";
    public string Wert { get; set; } = "";
}
