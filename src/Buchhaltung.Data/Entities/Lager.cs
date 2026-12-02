using Buchhaltung.Engine.Lager;

namespace Buchhaltung.Data.Entities;

/// <summary>Ein Artikel zum Verkaufen (Zubehör). Preise ohne USt (Kleinunternehmer). Artikel werden nie gelöscht, nur inaktiv gesetzt.</summary>
public sealed class Artikel
{
    public int Id { get; set; }
    /// <summary>Laufende Nummer „ZB-001“.</summary>
    public string Nummer { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Text, der auf die Rechnung kommt.</summary>
    public string Text { get; set; } = "";
    public string Einheit { get; set; } = "Stück";
    public decimal Verkaufspreis { get; set; }
    public decimal Mindestbestand { get; set; }
    public bool Aktiv { get; set; } = true;
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}

/// <summary>
/// Eine Lagerbewegung. Der Einkaufswert wird beim Buchen zum gleitenden Durchschnitt festgehalten (gleiches Vorzeichen wie die Menge),
/// damit Bestand, Lagerwert und Marge später gleich bleiben. Bewegungen werden nie geändert oder gelöscht.
/// </summary>
public sealed class Lagerbewegung
{
    public int Id { get; set; }
    public int ArtikelId { get; set; }
    public DateOnly Datum { get; set; }
    public Lagerart Art { get; set; }
    /// <summary>Zugang positiv, Abgang negativ.</summary>
    public decimal Menge { get; set; }
    public decimal Einkaufswert { get; set; }
    /// <summary>Nur bei Verkauf und Storno: Summe der Rechnungsposition.</summary>
    public decimal? Verkaufswert { get; set; }
    public int? RechnungId { get; set; }
    public int? AusgabeId { get; set; }
    /// <summary>Was in der Liste steht, z. B. „Rechnung RE-2027-0009, DC Oche Innsbruck“ oder der Grund einer Korrektur.</summary>
    public string Text { get; set; } = "";
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}
