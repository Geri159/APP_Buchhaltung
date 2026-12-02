namespace Buchhaltung.Data.Entities;

/// <summary>Bilder der Einstellungen (z. B. Firmenlogo) in der Datenbank, damit sie mit der Datenbank gesichert werden.</summary>
public sealed class Bild
{
    /// <summary>z. B. „Firma.Logo“.</summary>
    public string Schluessel { get; set; } = "";
    public byte[] Inhalt { get; set; } = [];
    /// <summary>MIME-Typ, z. B. „image/png“.</summary>
    public string Typ { get; set; } = "";
    public string Pruefsumme { get; set; } = "";
    public DateTime GeaendertAmUtc { get; set; }
}
