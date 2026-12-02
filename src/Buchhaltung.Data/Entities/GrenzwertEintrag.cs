using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Data.Entities;

/// <summary>
/// Eine Fassung eines Grenzwerts. Eine Fassung wird nie überschrieben oder gelöscht: Eine Änderung oder Bestätigung legt eine neue
/// Fassung an und trägt sie bei der alten in <see cref="ErsetztDurchId"/> ein. Gültig ist je Jahr und Art die Fassung ohne Nachfolger.
/// Die Kette der Fassungen ist damit zugleich das Protokoll.
/// </summary>
public sealed class GrenzwertEintrag
{
    public int Id { get; set; }
    public int Jahr { get; set; }
    public GrenzwertArt Art { get; set; }
    public decimal Wert { get; set; }
    /// <summary>false = Vorschlag aus Vorjahr oder Vorlage, in der App mit „[prüfen]“ markiert.</summary>
    public bool Bestaetigt { get; set; }
    /// <summary>Herkunft, z. B. „Vorlage“, „Vorjahr 2026“ oder ein Hinweis von Geri („SVS-Schreiben vom …“).</summary>
    public string? Quelle { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
    public int? ErsetztDurchId { get; set; }
}
