using System.Globalization;

namespace Buchhaltung.Engine.Rechnungen;

/// <summary>
/// Eine Mahnstufe (Einstellung): Name, wann sie fällig wird, welche neue Zahlungsfrist sie setzt und der Text der E-Mail.
/// </summary>
/// <param name="Name">z. B. „Zahlungserinnerung“, „1. Mahnung“.</param>
/// <param name="TageDanach">Tage nach der Fälligkeit (erste Stufe) bzw. nach der vorigen Mahnung, ab denen die Stufe vorgeschlagen wird.</param>
/// <param name="FristTage">Neue Zahlungsfrist ab dem Tag der Mahnung.</param>
public sealed record Mahnstufe(string Name, int TageDanach, int FristTage, string Betreff, string Text);

/// <summary>Eine schon geschickte oder vermerkte Mahnung (für den Vorschlag der nächsten Stufe).</summary>
/// <param name="Stufe">1 = erste Stufe.</param>
public sealed record BisherigeMahnung(int Stufe, DateOnly Datum, DateOnly NeueFrist);

/// <summary>Vorschlag für die nächste Mahnung einer Rechnung.</summary>
/// <param name="Stufe">1 = erste Stufe der Einstellung.</param>
/// <param name="AbDatum">Ab diesem Tag ist die Stufe fällig.</param>
/// <param name="Faellig">Heute schon fällig (sonst nur zur Anzeige „ab …“).</param>
public sealed record Mahnvorschlag(int Stufe, Mahnstufe Vorlage, DateOnly AbDatum, bool Faellig, DateOnly NeueFrist);

/// <summary>Werte einer Rechnung für den Text der Mahnung.</summary>
public sealed record Mahndaten(string Nummer, DateOnly Rechnungsdatum, DateOnly Faellig, decimal Betrag, decimal Offen, string Kunde,
    string Firma, DateOnly NeueFrist, DateOnly? LetzteMahnung);

/// <summary>
/// Mahnwesen für eigene Rechnungen: Welche Stufe ist wann fällig, und wie lautet der Text. Mahnspesen und Verzugszinsen werden nicht
/// gerechnet [prüfen]. Die Rechnung selbst bleibt unverändert; Mahnungen werden nur angehängt.
/// </summary>
public static class Mahnwesen
{
    private static readonly NumberFormatInfo Zahl = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    /// <summary>Vorschlag für neue Einstellungen (drei Stufen). Geri kann Tage, Fristen und Texte ändern.</summary>
    public static readonly IReadOnlyList<Mahnstufe> Vorschlag =
    [
        new("Zahlungserinnerung", 7, 14, "Zahlungserinnerung zu Rechnung {Nummer} – {Firma}",
            """
            Sehr geehrte Damen und Herren,

            zu unserer Rechnung {Nummer} vom {Datum} über {Betrag} € konnten wir bis heute keinen Zahlungseingang feststellen. Offen sind {Offen} €.
            Vielleicht ist die Zahlung einfach untergegangen. Bitte überweisen Sie den Betrag bis {NeueFrist}.
            Sollte sich Ihre Zahlung mit dieser Erinnerung überschnitten haben, betrachten Sie sie bitte als gegenstandslos.

            Mit freundlichen Grüßen
            {Firma}
            """),
        new("1. Mahnung", 14, 14, "1. Mahnung zu Rechnung {Nummer} – {Firma}",
            """
            Sehr geehrte Damen und Herren,

            zu unserer Rechnung {Nummer} vom {Datum} über {Betrag} € konnten wir trotz Zahlungserinnerung vom {LetzteMahnung} noch keinen Zahlungseingang feststellen. Offen sind {Offen} €.
            Bitte überweisen Sie den Betrag bis {NeueFrist}. Sollte sich Ihre Zahlung mit diesem Schreiben überschnitten haben, betrachten Sie es bitte als gegenstandslos.

            Mit freundlichen Grüßen
            {Firma}
            """),
        new("2. Mahnung", 14, 7, "2. Mahnung zu Rechnung {Nummer} – {Firma}",
            """
            Sehr geehrte Damen und Herren,

            unsere Rechnung {Nummer} vom {Datum} ist seit {Faellig} fällig; offen sind weiterhin {Offen} €. Auf unsere Mahnung vom {LetzteMahnung} haben wir keine Zahlung erhalten.
            Bitte überweisen Sie den Betrag bis spätestens {NeueFrist}. Danach müssen wir weitere Schritte prüfen.

            Mit freundlichen Grüßen
            {Firma}
            """),
    ];

    /// <summary>Platzhalter mit Erklärung, für die Einstellungsseite.</summary>
    public static readonly IReadOnlyList<(string Name, string Bedeutung)> Platzhalter =
    [
        ("{Nummer}", "Rechnungsnummer"), ("{Datum}", "Rechnungsdatum"), ("{Betrag}", "Rechnungsbetrag"), ("{Offen}", "noch offen"),
        ("{Faellig}", "ursprünglich fällig"), ("{NeueFrist}", "neue Zahlungsfrist"), ("{LetzteMahnung}", "Datum der vorigen Mahnung"),
        ("{Kunde}", "Name des Kunden"), ("{Firma}", "eigener Firmenname"),
    ];

    /// <summary>Prüft die Stufen der Einstellung. Leer = in Ordnung.</summary>
    public static IReadOnlyList<string> Fehler(IReadOnlyList<Mahnstufe> stufen)
    {
        var f = new List<string>();
        if (stufen.Count == 0) f.Add("Es braucht mindestens eine Mahnstufe.");
        if (stufen.Count > 5) f.Add("Höchstens 5 Mahnstufen.");
        for (var i = 0; i < stufen.Count; i++)
        {
            var s = stufen[i];
            var n = $"Stufe {i + 1}";
            if (string.IsNullOrWhiteSpace(s.Name)) f.Add($"{n}: Name fehlt.");
            if (s.TageDanach is < 0 or > 365) f.Add($"{n}: Tage danach müssen zwischen 0 und 365 liegen.");
            if (s.FristTage is < 0 or > 90) f.Add($"{n}: Die Frist muss zwischen 0 und 90 Tagen liegen.");
            if (string.IsNullOrWhiteSpace(s.Betreff) || string.IsNullOrWhiteSpace(s.Text)) f.Add($"{n}: Betreff und Text dürfen nicht leer sein.");
        }
        return f;
    }

    /// <summary>
    /// Nächste Stufe einer offenen Rechnung. Erste Stufe ab Fälligkeit + Tage, jede weitere ab der vorigen Mahnung + Tage, frühestens aber
    /// nach Ablauf der dort gesetzten Frist. Null, wenn nichts offen, noch nicht fällig oder alle Stufen geschickt sind.
    /// </summary>
    public static Mahnvorschlag? Naechste(DateOnly faellig, decimal offen, IReadOnlyList<BisherigeMahnung> bisher, IReadOnlyList<Mahnstufe> stufen, DateOnly heute)
    {
        if (offen <= 0 || stufen.Count == 0) return null;
        var letzte = bisher.OrderBy(m => m.Datum).ThenBy(m => m.Stufe).LastOrDefault();
        var stufe = letzte is null ? 1 : letzte.Stufe + 1;
        if (stufe > stufen.Count) return null;
        var vorlage = stufen[stufe - 1];
        var ab = letzte is null
            ? faellig.AddDays(Math.Max(1, vorlage.TageDanach))
            : Max(letzte.Datum.AddDays(vorlage.TageDanach), letzte.NeueFrist.AddDays(1));
        return new Mahnvorschlag(stufe, vorlage, ab, heute >= ab, heute.AddDays(vorlage.FristTage));
    }

    /// <summary>Füllt Betreff und Text einer Stufe mit den Werten der Rechnung.</summary>
    public static (string Betreff, string Text) Fuellen(Mahnstufe s, Mahndaten d)
    {
        var text = s.Text.Replace("\r\n", "\n");
        // Ohne vorige Mahnung fällt eine Zeile mit {LetzteMahnung} nicht weg, sondern der Platzhalter wird leer gelassen.
        return (Ersetzen(s.Betreff, d).Replace("\n", " ").Trim(), Ersetzen(text, d).Trim());
    }

    private static string Ersetzen(string s, Mahndaten d) => s
        .Replace("{Nummer}", d.Nummer)
        .Replace("{Datum}", Datum(d.Rechnungsdatum))
        .Replace("{Betrag}", d.Betrag.ToString("#,##0.00", Zahl))
        .Replace("{Offen}", d.Offen.ToString("#,##0.00", Zahl))
        .Replace("{Faellig}", Datum(d.Faellig))
        .Replace("{NeueFrist}", Datum(d.NeueFrist))
        .Replace("{LetzteMahnung}", d.LetzteMahnung is { } l ? Datum(l) : "")
        .Replace("{Kunde}", d.Kunde)
        .Replace("{Firma}", d.Firma.Trim());

    private static string Datum(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}
