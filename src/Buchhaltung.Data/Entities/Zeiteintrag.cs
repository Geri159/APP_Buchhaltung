namespace Buchhaltung.Data.Entities;

/// <summary>
/// Erfasste Arbeitszeit. Läuft die Stoppuhr, ist <see cref="EndeUtc"/> leer. Verrechnete Einträge (eigene Rechnung oder
/// DoubleOut-Rechnung) werden nicht mehr geändert; offene dürfen geändert oder verworfen werden, jede Änderung steht im Protokoll.
/// </summary>
public sealed class Zeiteintrag
{
    public int Id { get; set; }
    /// <summary>null = intern, nicht verrechenbar.</summary>
    public int? KundeId { get; set; }
    public string Taetigkeit { get; set; } = "";
    /// <summary>Tag in österreichischer Zeit (für Listen und Auswertungen).</summary>
    public DateOnly Datum { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime? EndeUtc { get; set; }
    /// <summary>Auf den Abrechnungstakt gerundete Dauer.</summary>
    public int? Minuten { get; set; }
    public int? RechnungId { get; set; }
    /// <summary>Nummer einer DoubleOut-Rechnung, der die Stunden zugeordnet wurden.</summary>
    public string? DoubleOutRechnung { get; set; }
    public bool Verworfen { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
}
