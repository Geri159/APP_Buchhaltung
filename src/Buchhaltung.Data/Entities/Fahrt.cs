namespace Buchhaltung.Data.Entities;

/// <summary>
/// Eine betriebliche Fahrt im Fahrtenbuch (eigener PKW). Offene Fahrten dürfen geändert oder verworfen werden (Protokoll). Mit dem
/// Kilometergeld eines Monats gebuchte Fahrten (<see cref="AusgabeId"/>) bleiben, wie sie sind.
/// </summary>
public sealed class Fahrt
{
    public int Id { get; set; }
    public DateOnly Datum { get; set; }
    public string Von { get; set; } = "";
    public string Nach { get; set; } = "";
    public string Zweck { get; set; } = "";
    /// <summary>Kilometer insgesamt (bei „hin und zurück“ schon verdoppelt).</summary>
    public decimal Km { get; set; }
    public bool HinUndZurueck { get; set; }
    /// <summary>Optional der Kunde, zu dem die Fahrt gehört.</summary>
    public int? KundeId { get; set; }
    /// <summary>Ausgabe „Kilometergeld …“, mit der die Fahrt gebucht wurde.</summary>
    public int? AusgabeId { get; set; }
    public bool Verworfen { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}
