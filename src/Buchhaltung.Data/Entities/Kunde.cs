namespace Buchhaltung.Data.Entities;

/// <summary>Gemeinsamer Kundenstamm für Rechnungen und Arbeitszeit. Kunden werden nie gelöscht, nur auf inaktiv gesetzt.</summary>
public sealed class Kunde
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Strasse { get; set; }
    public string? Plz { get; set; }
    public string? Ort { get; set; }
    public string Land { get; set; } = "AT";
    public string? Uid { get; set; }
    public string? Email { get; set; }
    /// <summary>Stundensatz für die Arbeitszeit; null = keiner hinterlegt.</summary>
    public decimal? Stundensatz { get; set; }
    /// <summary>Kunde wurde aus einer DoubleOut-Rechnung übernommen (Name wie dort).</summary>
    public bool AusDoubleOut { get; set; }
    public bool Aktiv { get; set; } = true;
    public DateTime AngelegtAmUtc { get; set; }
}
