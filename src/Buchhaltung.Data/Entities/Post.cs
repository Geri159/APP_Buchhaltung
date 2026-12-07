namespace Buchhaltung.Data.Entities;

/// <summary>Ein Versand einer ausgestellten Rechnung per E-Mail (auch ein fehlgeschlagener). Wird nur angehängt, nie geändert.</summary>
public sealed class Rechnungsversand
{
    public int Id { get; set; }
    public int RechnungId { get; set; }
    public DateTime ZeitUtc { get; set; }
    /// <summary>Adresse, an die die Rechnung gehen sollte.</summary>
    public string An { get; set; } = "";
    /// <summary>Tatsächlicher Empfänger, wenn im Testbetrieb umgeleitet wurde; sonst null.</summary>
    public string? UmgeleitetAn { get; set; }
    public string Betreff { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Prüfsumme des angehängten PDF (gleich der in der Belegablage).</summary>
    public string? PdfPruefsumme { get; set; }
    public bool Ok { get; set; }
    public string? Fehler { get; set; }
    public string Von { get; set; } = "";
}

public enum Postfachstand { Neu, Erledigt, Ignoriert }

/// <summary>
/// Eine Mail aus dem Postfach der Buchhaltung (IMAP, nur gelesen). Anhänge, die als Beleg taugen (PDF, Bilder), liegen in der Belegablage
/// unter <c>postfach/</c>; gebucht wird erst auf Knopfdruck. Mails werden nie gelöscht, nur erledigt oder ignoriert.
/// </summary>
public sealed class Postfachmail
{
    public int Id { get; set; }
    /// <summary>Message-ID der Mail (oder Ersatz), damit jede Mail nur einmal eingelesen wird.</summary>
    public string MessageId { get; set; } = "";
    public DateTime EingangUtc { get; set; }
    public string Von { get; set; } = "";
    public string? VonName { get; set; }
    public string Betreff { get; set; } = "";
    public string? Auszug { get; set; }
    /// <summary>Namen der Anhänge, die kein Beleg sein können (z. B. .docx), nur zur Anzeige.</summary>
    public string? AndereAnhaenge { get; set; }
    public Postfachstand Stand { get; set; }
    public string? Notiz { get; set; }
    public DateTime EingelesenAmUtc { get; set; }
    public DateTime? ErledigtAmUtc { get; set; }
    public string? ErledigtVon { get; set; }
    public List<Postfachanhang> Anhaenge { get; set; } = [];
}

/// <summary>Ein Anhang einer <see cref="Postfachmail"/>, der als Beleg taugt. <see cref="AusgabeId"/> = damit gebucht bzw. nachgereicht.</summary>
public sealed class Postfachanhang
{
    public int Id { get; set; }
    public int PostfachmailId { get; set; }
    public string Dateiname { get; set; } = "";
    public string Typ { get; set; } = "";
    public long Groesse { get; set; }
    /// <summary>Pfad relativ zur Belegablage.</summary>
    public string Datei { get; set; } = "";
    public string Pruefsumme { get; set; } = "";
    public int? AusgabeId { get; set; }
}
