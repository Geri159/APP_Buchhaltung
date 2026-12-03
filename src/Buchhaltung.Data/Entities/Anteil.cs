using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Data.Entities;

/// <summary>
/// Vorlage für einen wiederkehrenden Anteil privater Kosten (Strom, Internet, Server …). Die Vorlage selbst ist keine Buchung und darf
/// geändert werden (jede Änderung im Protokoll); gebuchte Anteile bleiben davon unberührt. Rechnen in <see cref="Anteile"/>.
/// </summary>
public sealed class Anteilsvorlage
{
    public int Id { get; set; }
    public string Bezeichnung { get; set; } = "";
    public string Kategorie { get; set; } = "";
    public Anteilsart Art { get; set; }
    public decimal Prozent { get; set; }
    /// <summary>Private Gesamtkosten je Intervall (bei Prozent).</summary>
    public decimal Gesamtkosten { get; set; }
    public decimal Fixbetrag { get; set; }
    public int IntervallMonate { get; set; } = 1;
    public DateOnly ErsteFaelligkeit { get; set; }
    public DateOnly? Ende { get; set; }
    /// <summary>Wie der Anteil begründet ist (z. B. „Server läuft 24/7, Messung 41 kWh/Monat“). Kommt in die Notiz jeder Buchung.</summary>
    public string? Begruendung { get; set; }
    public Zahlungsweg Zahlungsweg { get; set; } = Zahlungsweg.Privat;
    public bool Aktiv { get; set; } = true;
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";

    public Anteilsregel Regel => new(Art, Prozent, Gesamtkosten, Fixbetrag, IntervallMonate, ErsteFaelligkeit, Ende);
}

/// <summary>Ein Stichtag einer Vorlage, der gebucht (<see cref="AusgabeId"/>) oder bewusst übersprungen wurde. Je Vorlage und Stichtag nur einmal.</summary>
public sealed class Anteilsstichtag
{
    public int Id { get; set; }
    public int VorlageId { get; set; }
    public DateOnly Stichtag { get; set; }
    public int? AusgabeId { get; set; }
    /// <summary>Grund, wenn übersprungen (dann ohne Ausgabe).</summary>
    public string? Grund { get; set; }
    public DateTime AmUtc { get; set; }
    public string Von { get; set; } = "";
}
