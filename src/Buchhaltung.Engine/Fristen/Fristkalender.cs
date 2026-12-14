using System.Globalization;
using System.Text;

namespace Buchhaltung.Engine.Fristen;

/// <summary>
/// Eine Frist der Vorlage: Tag und Monat im Jahr. <see cref="JahrVersatz"/> −1 heißt „betrifft das Vorjahr“ (z. B. die Erklärung für das Vorjahr).
/// <see cref="Verschieben"/>: fällt der Tag auf Wochenende oder Feiertag, gilt der nächste Werktag.
/// </summary>
public sealed record Fristvorlage(string Art, string Bezeichnung, int Monat, int Tag, int JahrVersatz = 0, bool Verschieben = true, string? Quelle = null);

/// <summary>Vorschlag einer Frist für ein Jahr: gesetzlicher Tag und, wenn verschoben, der nächste Werktag mit Begründung.</summary>
public sealed record Fristvorschlag(string Art, string Bezeichnung, DateOnly Stichtag, DateOnly Faellig, string? Verschiebung, string? Quelle);

/// <summary>Stand einer Frist gegenüber heute. <see cref="Vergangen"/>: lag schon vor dem Anlegen in der Vergangenheit, wird nicht angemahnt.</summary>
public enum Fristlage { Erledigt, Ueberfaellig, Bald, Spaeter, Vergangen }

/// <summary>Eine Frist für den Kalender-Export (.ics).</summary>
public sealed record Kalenderfrist(string Uid, string Titel, DateOnly Faellig, string? Text);

/// <summary>
/// Fristenkalender: Vorschläge je Jahr (SVS-Beiträge, ESt-Vorauszahlungen, Erklärung), Verschieben auf den nächsten Werktag mit den
/// österreichischen Feiertagen [prüfen: ob die Verschiebung für die jeweilige Frist gilt] und Kalender-Export. Die Termine selbst kommen
/// aus der Vorlage und sind je Jahr änderbar.
/// </summary>
public static class Fristkalender
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    /// <summary>Ostersonntag (gregorianisch, Algorithmus nach Meeus/Jones/Butcher).</summary>
    public static DateOnly Ostersonntag(int jahr)
    {
        int a = jahr % 19, b = jahr / 100, c = jahr % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int monat = (h + l - 7 * m + 114) / 31, tag = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(jahr, monat, tag);
    }

    /// <summary>Gesetzliche Feiertage in Österreich (bundesweit) mit Namen.</summary>
    public static IReadOnlyDictionary<DateOnly, string> Feiertage(int jahr)
    {
        var ostern = Ostersonntag(jahr);
        return new Dictionary<DateOnly, string>
        {
            [new(jahr, 1, 1)] = "Neujahr",
            [new(jahr, 1, 6)] = "Heilige Drei Könige",
            [ostern.AddDays(1)] = "Ostermontag",
            [new(jahr, 5, 1)] = "Staatsfeiertag",
            [ostern.AddDays(39)] = "Christi Himmelfahrt",
            [ostern.AddDays(50)] = "Pfingstmontag",
            [ostern.AddDays(60)] = "Fronleichnam",
            [new(jahr, 8, 15)] = "Mariä Himmelfahrt",
            [new(jahr, 10, 26)] = "Nationalfeiertag",
            [new(jahr, 11, 1)] = "Allerheiligen",
            [new(jahr, 12, 8)] = "Mariä Empfängnis",
            [new(jahr, 12, 25)] = "Christtag",
            [new(jahr, 12, 26)] = "Stefanitag",
        };
    }

    public static bool IstWerktag(DateOnly tag) =>
        tag.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Feiertage(tag.Year).ContainsKey(tag);

    public static DateOnly NaechsterWerktag(DateOnly tag)
    {
        while (!IstWerktag(tag)) tag = tag.AddDays(1);
        return tag;
    }

    /// <summary>Warum ein Tag kein Werktag ist („Samstag“, „Feiertag (Mariä Himmelfahrt)“), sonst null.</summary>
    public static string? Grund(DateOnly tag) =>
        Feiertage(tag.Year).TryGetValue(tag, out var name) ? $"Feiertag ({name})"
        : tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? tag.ToString("dddd", De) : null;

    /// <summary>Vorschläge für ein Jahr aus der Vorlage; {Jahr} und {Vorjahr} in der Bezeichnung werden ersetzt.</summary>
    public static IReadOnlyList<Fristvorschlag> Vorschlaege(int jahr, IEnumerable<Fristvorlage> vorlage) =>
        vorlage.Select(v =>
        {
            var tag = new DateOnly(jahr, v.Monat, Math.Min(v.Tag, DateTime.DaysInMonth(jahr, v.Monat)));
            var faellig = v.Verschieben ? NaechsterWerktag(tag) : tag;
            var verschiebung = faellig == tag ? null : $"{tag:dd.MM.} ist {Grund(tag)} → nächster Werktag";
            var bezeichnung = v.Bezeichnung.Replace("{Jahr}", (jahr + v.JahrVersatz).ToString(CultureInfo.InvariantCulture))
                .Replace("{Vorjahr}", (jahr - 1).ToString(CultureInfo.InvariantCulture));
            return new Fristvorschlag(v.Art, bezeichnung, tag, faellig, verschiebung, v.Quelle);
        }).OrderBy(v => v.Faellig).ThenBy(v => v.Art, StringComparer.Ordinal).ToList();

    public static Fristlage Lage(DateOnly faellig, DateOnly? erledigt, DateOnly heute, int vorlaufTage, bool vorAnlage = false) =>
        erledigt is not null ? Fristlage.Erledigt
        : faellig < heute ? (vorAnlage ? Fristlage.Vergangen : Fristlage.Ueberfaellig)
        : faellig.DayNumber - heute.DayNumber <= vorlaufTage ? Fristlage.Bald
        : Fristlage.Spaeter;

    /// <summary>Tage bis zur Frist als Text: „heute“, „morgen“, „in 5 Tagen“, „seit 3 Tagen“.</summary>
    public static string Abstand(DateOnly faellig, DateOnly heute)
    {
        var t = faellig.DayNumber - heute.DayNumber;
        return t switch { 0 => "heute", 1 => "morgen", -1 => "seit gestern", > 1 => $"in {t} Tagen", _ => $"seit {-t} Tagen" };
    }

    /// <summary>Kalenderdatei (iCalendar, ganztägige Termine) mit einer Erinnerung <paramref name="vorlaufTage"/> vorher.</summary>
    public static string Ics(IEnumerable<Kalenderfrist> fristen, DateTime jetztUtc, int vorlaufTage)
    {
        var s = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Buchhaltung//Fristen//DE\r\nCALSCALE:GREGORIAN\r\nX-WR-CALNAME:Fristen Buchhaltung\r\n");
        foreach (var f in fristen)
        {
            s.Append("BEGIN:VEVENT\r\n");
            s.Append($"UID:{f.Uid}\r\n");
            s.Append($"DTSTAMP:{jetztUtc:yyyyMMdd'T'HHmmss'Z'}\r\n");
            s.Append($"DTSTART;VALUE=DATE:{f.Faellig:yyyyMMdd}\r\n");
            s.Append($"DTEND;VALUE=DATE:{f.Faellig.AddDays(1):yyyyMMdd}\r\n");
            s.Append($"SUMMARY:{Ics(f.Titel)}\r\n");
            if (!string.IsNullOrWhiteSpace(f.Text)) s.Append($"DESCRIPTION:{Ics(f.Text)}\r\n");
            if (vorlaufTage > 0)
                s.Append($"BEGIN:VALARM\r\nACTION:DISPLAY\r\nDESCRIPTION:{Ics(f.Titel)}\r\nTRIGGER:-P{vorlaufTage}D\r\nEND:VALARM\r\n");
            s.Append("END:VEVENT\r\n");
        }
        return s.Append("END:VCALENDAR\r\n").ToString();
    }

    private static string Ics(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");
}
