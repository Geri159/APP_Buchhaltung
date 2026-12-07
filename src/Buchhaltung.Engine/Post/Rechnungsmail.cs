using System.Globalization;
using System.Net.Mail;
using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Engine.Post;

/// <summary>Vorlage für die E-Mail zu einer Rechnung. Platzhalter in geschwungenen Klammern, siehe <see cref="Rechnungsmail.Platzhalter"/>.</summary>
public sealed record Mailvorlage(string Betreff, string Text);

/// <summary>Fertiger Betreff und Text einer Rechnungsmail.</summary>
public sealed record Mailtext(string Betreff, string Text);

/// <summary>
/// Text der E-Mail, mit der eine ausgestellte Rechnung (PDF im Anhang) an den Kunden geht. Die Vorlage steht in den Einstellungen und wird
/// vor dem Senden mit den Werten der Rechnung gefüllt; im Fenster kann der Text dann noch geändert werden.
/// </summary>
public static class Rechnungsmail
{
    /// <summary>Wie auf der Rechnung: 1.250,00 (de-AT setzt je nach System ein geschütztes Leerzeichen als Tausendertrennzeichen).</summary>
    private static readonly NumberFormatInfo Zahl = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static readonly Mailvorlage Vorschlag = new(
        "{Art} {Nummer} – {Firma}",
        """
        Sehr geehrte Damen und Herren,

        im Anhang finden Sie unsere {Art} {Nummer} vom {Datum} über {Betrag} €.
        Bitte überweisen Sie den Betrag bis {Faellig} auf das in der Rechnung angeführte Konto.

        Mit freundlichen Grüßen
        {Firma}
        """);

    /// <summary>Platzhalter mit Erklärung, für die Einstellungsseite.</summary>
    public static readonly IReadOnlyList<(string Name, string Bedeutung)> Platzhalter =
    [
        ("{Art}", "Rechnung, Stornorechnung oder Gutschrift"), ("{Nummer}", "Rechnungsnummer"), ("{Datum}", "Rechnungsdatum"),
        ("{Betrag}", "Summe, z. B. 1.250,00"), ("{Faellig}", "Zahlbar bis"), ("{Kunde}", "Name des Kunden"), ("{Firma}", "eigener Firmenname"),
    ];

    /// <summary>Füllt die Vorlage. Bei Storno und Gutschrift fällt der Satz mit dem Zahlungsziel weg (es gibt nichts zu überweisen).</summary>
    public static Mailtext Fuellen(Mailvorlage vorlage, Rechnungsinhalt r, string firma)
    {
        var text = vorlage.Text.Replace("\r\n", "\n");
        if (r.Art != Rechnungsart.Rechnung)
            text = string.Join("\n", text.Split('\n').Where(z => !z.Contains("{Faellig}", StringComparison.Ordinal)));
        return new(Ersetzen(vorlage.Betreff, r, firma).Replace("\n", " ").Trim(), Ersetzen(text, r, firma).Trim());
    }

    private static string Ersetzen(string s, Rechnungsinhalt r, string firma) => s
        .Replace("{Art}", Rechnungstexte.Titel(r.Art))
        .Replace("{Nummer}", r.Nummer ?? "")
        .Replace("{Datum}", r.Rechnungsdatum.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture))
        .Replace("{Betrag}", r.Summe.ToString("#,##0.00", Zahl))
        .Replace("{Faellig}", r.Faellig.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture))
        .Replace("{Kunde}", r.Empfaenger.Name)
        .Replace("{Firma}", firma.Trim());

    /// <summary>Eine einzelne, gültig aussehende Adresse („name@firma.at“), ohne Anzeigename und ohne mehrere Empfänger.</summary>
    public static bool AdresseGueltig(string? adresse)
    {
        if (string.IsNullOrWhiteSpace(adresse)) return false;
        var a = adresse.Trim();
        if (a.IndexOfAny([',', ';', ' ', '<', '>', '"']) >= 0) return false;
        try
        {
            var m = new MailAddress(a);
            return m.Address == a && m.Host.Contains('.') && !m.Host.EndsWith('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
