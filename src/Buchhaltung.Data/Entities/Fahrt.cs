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
    /// <summary>Einfache Strecke laut Routendienst, wenn die Fahrt per Standort (GPS) erfasst wurde; sonst null (von Hand).</summary>
    public decimal? KmBerechnet { get; set; }
    /// <summary>Kilometerstand (Tacho) bei Beginn, optional. Sind Beginn und Ende da, gelten die Kilometer aus der Differenz.</summary>
    public int? StandBeginn { get; set; }
    /// <summary>Kilometerstand (Tacho) am Ende, optional.</summary>
    public int? StandEnde { get; set; }
    /// <summary>Optional der Kunde, zu dem die Fahrt gehört.</summary>
    public int? KundeId { get; set; }
    /// <summary>Ausgabe „Kilometergeld …“, mit der die Fahrt gebucht wurde.</summary>
    public int? AusgabeId { get; set; }
    public bool Verworfen { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}

/// <summary>
/// Eine begonnene Fahrt per Standort (GPS), je Benutzer höchstens eine. Liegt in der Datenbank, damit sie Neuladen und Schließen der App
/// übersteht. Nach der Ankunft stehen Ziel und berechnete Strecke dabei, bis die Fahrt gespeichert (→ <see cref="Fahrt"/>) oder verworfen wird.
/// </summary>
public sealed class LaufendeFahrt
{
    public int Id { get; set; }
    public string Benutzer { get; set; } = "";
    public DateTime AbfahrtUtc { get; set; }
    public double StartBreite { get; set; }
    public double StartLaenge { get; set; }
    public double? StartGenauigkeit { get; set; }
    public string? StartAnschrift { get; set; }
    /// <summary>Kilometerstand bei Abfahrt (optional, Vorschlag: Endstand der letzten Fahrt).</summary>
    public int? StandBeginn { get; set; }
    /// <summary>Kilometerstand bei Ankunft (optional).</summary>
    public int? StandEnde { get; set; }
    public DateTime? AnkunftUtc { get; set; }
    public double? ZielBreite { get; set; }
    public double? ZielLaenge { get; set; }
    public double? ZielGenauigkeit { get; set; }
    public string? ZielAnschrift { get; set; }
    /// <summary>Einfache Strecke laut Routendienst (null = kein Dienst eingerichtet oder nicht erreichbar).</summary>
    public decimal? KmBerechnet { get; set; }
    /// <summary>„Schnellste“ oder „Kuerzeste“, wie gerechnet.</summary>
    public string? Route { get; set; }
    /// <summary>Hinweis der letzten Berechnung, z. B. „Routendienst nicht erreichbar“.</summary>
    public string? Hinweis { get; set; }

    public bool Angekommen => AnkunftUtc is not null;
}
