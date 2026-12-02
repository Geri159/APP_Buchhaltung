using System.Globalization;
using System.Text;

namespace Buchhaltung.Engine.Export;

/// <summary>CSV mit Semikolon und de-AT-Zahlen (öffnet in Excel direkt richtig), UTF-8 mit BOM.</summary>
public static class CsvDatei
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    public static byte[] Erzeugen(IEnumerable<IReadOnlyList<object?>> zeilen)
    {
        var sb = new StringBuilder();
        foreach (var z in zeilen)
            sb.Append(string.Join(';', z.Select(Feld))).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Feld(object? wert)
    {
        var s = wert switch
        {
            null => "",
            decimal d => d.ToString("0.00", De),
            DateOnly datum => datum.ToString("dd.MM.yyyy", De),
            _ => Convert.ToString(wert, De) ?? "",
        };
        return s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }
}
