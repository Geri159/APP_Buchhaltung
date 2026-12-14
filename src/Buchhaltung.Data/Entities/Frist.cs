namespace Buchhaltung.Data.Entities;

/// <summary>
/// Eine Frist im Fristenkalender (SVS-Beiträge, ESt-Vorauszahlungen, Erklärung oder eigene). Vorschläge kommen je Jahr aus der Vorlage
/// (<see cref="Art"/> = Schlüssel der Vorlage, „Eigene“ für selbst angelegte); Datum und Betrag sind änderbar (Protokoll). Nichts wird
/// gelöscht: nicht gebrauchte Fristen werden verworfen.
/// </summary>
public sealed class Frist
{
    public int Id { get; set; }
    public int Jahr { get; set; }
    public string Art { get; set; } = "";
    public string Bezeichnung { get; set; } = "";
    /// <summary>Tag laut Vorlage (vor dem Verschieben auf den nächsten Werktag); bei eigenen gleich <see cref="Faellig"/>.</summary>
    public DateOnly Stichtag { get; set; }
    public DateOnly Faellig { get; set; }
    public decimal? Betrag { get; set; }
    public string? Notiz { get; set; }
    public DateOnly? Erledigt { get; set; }
    public string? ErledigtVon { get; set; }
    /// <summary>Wann die Erinnerungs-Mail ging (je Frist nur einmal).</summary>
    public DateTime? ErinnertUtc { get; set; }
    /// <summary>Lag beim Anlegen schon in der Vergangenheit (z. B. Fristenkalender erst im Dezember eingeschaltet): gilt nicht als überfällig.</summary>
    public bool VorAnlage { get; set; }
    public bool Verworfen { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}
