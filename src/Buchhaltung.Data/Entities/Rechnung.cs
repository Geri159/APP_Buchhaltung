using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Data.Entities;

public enum Rechnungsstand { Entwurf, Ausgestellt }

/// <summary>
/// Eine eigene Rechnung, Stornorechnung oder Gutschrift. Der Inhalt steht als JSON in <see cref="Inhalt"/>; die übrigen Spalten sind
/// Auszüge daraus für Listen und Abfragen. Ein Entwurf darf geändert und verworfen werden. Ab dem Ausstellen ist alles eingefroren:
/// <see cref="Pruefsumme"/> (SHA-256 über den Inhalt) und das PDF in der Belegablage ändern sich nie mehr.
/// </summary>
public sealed class Rechnung
{
    public int Id { get; set; }
    public Rechnungsart Art { get; set; }
    public Rechnungsstand Stand { get; set; }
    /// <summary>Erst beim Ausstellen vergeben (RE-Jahr-Nummer).</summary>
    public string? Nummer { get; set; }
    public int KundeId { get; set; }
    public DateOnly Rechnungsdatum { get; set; }
    public DateOnly Faellig { get; set; }
    public decimal Betrag { get; set; }
    /// <summary>Ursprungsrechnung bei Storno und Gutschrift.</summary>
    public int? BezugId { get; set; }
    public string Inhalt { get; set; } = "";
    public string? Pruefsumme { get; set; }
    /// <summary>Pfad des PDF relativ zur Belegablage.</summary>
    public string? PdfDatei { get; set; }
    public string? PdfPruefsumme { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public DateTime? AusgestelltAmUtc { get; set; }
    public string? AusgestelltVon { get; set; }
    /// <summary>Verworfener Entwurf: bleibt in der Datenbank, erscheint aber nicht mehr in Listen.</summary>
    public bool Verworfen { get; set; }
    public List<Rechnungszahlung> Zahlungen { get; set; } = [];
}

/// <summary>Zahlungseingang zu einer eigenen Rechnung (von Hand oder aus dem Bankabgleich). Korrektur nur über eine Gegenbuchung.</summary>
public sealed class Rechnungszahlung
{
    public int Id { get; set; }
    public int RechnungId { get; set; }
    public DateOnly Datum { get; set; }
    public decimal Betrag { get; set; }
    public string Quelle { get; set; } = "";
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}

/// <summary>
/// Eine Mahnung (oder Zahlungserinnerung) zu einer eigenen Rechnung: per E-Mail geschickt oder nur vermerkt (Brief, Telefon). Wird nur angehängt,
/// nie geändert; auch ein fehlgeschlagener Versand bleibt stehen (zählt aber nicht als Mahnstufe).
/// </summary>
public sealed class Mahnung
{
    public int Id { get; set; }
    public int RechnungId { get; set; }
    /// <summary>1 = erste Stufe der Einstellung.</summary>
    public int Stufe { get; set; }
    /// <summary>Name der Stufe zum Zeitpunkt der Mahnung (die Einstellung kann sich später ändern).</summary>
    public string StufeName { get; set; } = "";
    public DateOnly Datum { get; set; }
    public DateOnly NeueFrist { get; set; }
    public decimal Offen { get; set; }
    /// <summary>„E-Mail“ oder „vermerkt“.</summary>
    public string Weg { get; set; } = "";
    public string? An { get; set; }
    public string? UmgeleitetAn { get; set; }
    public string Betreff { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Ok { get; set; }
    public string? Fehler { get; set; }
    public DateTime ZeitUtc { get; set; }
    public string Von { get; set; } = "";
}
