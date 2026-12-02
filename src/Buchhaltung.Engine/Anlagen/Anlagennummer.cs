using System.Globalization;
using System.Text.RegularExpressions;

namespace Buchhaltung.Engine.Anlagen;

/// <summary>Laufende Nummer im Anlagenverzeichnis: „A-001“, „A-002“ … (über alle Jahre).</summary>
public static partial class Anlagennummer
{
    [GeneratedRegex(@"^A-(\d{3,})$")]
    private static partial Regex Muster();

    public static string Naechste(IEnumerable<string> vorhandene)
    {
        var hoechste = vorhandene.Select(n => Muster().Match(n)).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
        return $"A-{hoechste + 1:000}";
    }
}
