using System.Globalization;

namespace Buchhaltung.Web.Dienste;

/// <summary>Zahlen und Daten in österreichischer Schreibweise lesen und anzeigen (1.234,56 · 15.09.2027).</summary>
public static class Eingabe
{
    private static readonly NumberFormatInfo Format = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static decimal? Zahl(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Replace("€", "").Replace(" ", "").Trim();
        // Ein einzelner Punkt ohne Komma ist ein Dezimalpunkt (z. B. „0.5“), sonst Tausenderpunkt.
        if (!s.Contains(',') && s.Count(c => c == '.') == 1 && s.Length - s.IndexOf('.') - 1 != 3) s = s.Replace('.', ',');
        return decimal.TryParse(s, NumberStyles.Number, Format, out var d) ? d : null;
    }

    public static string Betrag(decimal d) => d.ToString("#,##0.00", Format);
    public static string Menge(decimal d) => d.ToString("#,##0.##", Format);
    public static string Stunden(int minuten) => Engine.Arbeitszeit.Zeiterfassung.Stunden(minuten).ToString("0.00", Format) + " h";

    public static DateOnly? Datum(string? s) =>
        DateOnly.TryParseExact(s?.Trim(), ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public static TimeOnly? Uhrzeit(string? s) =>
        TimeOnly.TryParseExact(s?.Trim(), ["HH:mm", "H:mm", "HH.mm", "H.mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
}
