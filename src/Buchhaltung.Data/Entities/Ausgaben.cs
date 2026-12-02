namespace Buchhaltung.Data.Entities;

/// <summary>Eine Belegdatei in der Belegablage (7 Jahre aufbewahren). Der Inhalt wird nie verändert, die Prüfsumme steht hier.</summary>
public sealed class Beleg
{
    public int Id { get; set; }
    /// <summary>Pfad relativ zur Belegablage, z. B. „ausgaben/2027/0f3a….pdf“.</summary>
    public string Datei { get; set; } = "";
    /// <summary>Name der hochgeladenen Datei (nur zur Anzeige).</summary>
    public string Dateiname { get; set; } = "";
    public string Typ { get; set; } = "";
    public long Groesse { get; set; }
    public string Pruefsumme { get; set; } = "";
    public DateTime HochgeladenAmUtc { get; set; }
    public string HochgeladenVon { get; set; } = "";
}

public enum Zahlungsweg { Bank, Bar, Privat }

/// <summary>
/// Eine gebuchte Ausgabe (Abflussprinzip: zählt im Jahr von <see cref="Bezahlt"/>). Wird nie geändert oder gelöscht: Eine Korrektur ist eine
/// Gegenbuchung mit negativem Betrag (<see cref="GegenbuchungZuId"/>). Nachträglich dazu kommen nur Beleg und Bankzuordnung.
/// Über der GWG-Grenze ist sie keine Ausgabe, sondern ein Anlagegut (<see cref="AnlageId"/>), das über die AfA abgeschrieben wird.
/// </summary>
public sealed class Ausgabebuchung
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Kategorie { get; set; } = "";
    public DateOnly? Rechnungsdatum { get; set; }
    public DateOnly Bezahlt { get; set; }
    /// <summary>Brutto (Kleinunternehmer: kein Vorsteuerabzug). Negativ nur bei Gegenbuchungen.</summary>
    public decimal Betrag { get; set; }
    public Zahlungsweg Zahlungsweg { get; set; }
    public bool RegelmaessigWiederkehrend { get; set; }
    public int? WirtschaftlichesJahr { get; set; }
    public int? BelegId { get; set; }
    public int? AnlageId { get; set; }
    /// <summary>Diese Buchung hebt die genannte auf (Gegenbuchung).</summary>
    public int? GegenbuchungZuId { get; set; }
    /// <summary>Bankbuchung, mit der die Zahlung abgeglichen ist (kommt mit der Bank-Seite).</summary>
    public string? Bankschluessel { get; set; }
    public string? Notiz { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}

/// <summary>Ein Wirtschaftsgut im Anlagenverzeichnis (über der GWG-Grenze). AfA nach <c>Engine/Anlagen/Afa</c>.</summary>
public sealed class Anlagegut
{
    public int Id { get; set; }
    /// <summary>Laufende Nummer „A-001“.</summary>
    public string Nummer { get; set; } = "";
    public string Bezeichnung { get; set; } = "";
    public DateOnly InBetriebAb { get; set; }
    public decimal Anschaffungskosten { get; set; }
    public int NutzungsdauerJahre { get; set; }
    public DateOnly? AusgeschiedenAm { get; set; }
    public string? AusscheidenGrund { get; set; }
    public int? BelegId { get; set; }
    public DateTime AngelegtAmUtc { get; set; }
    public string AngelegtVon { get; set; } = "";
}
