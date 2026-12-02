using System.Numerics;
using System.Text;

namespace Buchhaltung.Engine.Bank;

/// <summary>IBAN prüfen (Länge je Land für AT/DE/CH/LI, Prüfziffer nach ISO 13616, Modulo 97) und in Vierergruppen schreiben.</summary>
public static class Iban
{
    private static readonly Dictionary<string, int> Laengen = new() { ["AT"] = 20, ["DE"] = 22, ["CH"] = 21, ["LI"] = 21, ["IT"] = 27 };

    public static string Bereinigen(string? iban) =>
        new string((iban ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    public static bool Gueltig(string? iban)
    {
        var s = Bereinigen(iban);
        if (s.Length is < 15 or > 34 || !char.IsLetter(s[0]) || !char.IsLetter(s[1]) || !char.IsDigit(s[2]) || !char.IsDigit(s[3])) return false;
        if (Laengen.TryGetValue(s[..2], out var l) && s.Length != l) return false;
        var umgestellt = s[4..] + s[..4];
        var ziffern = new StringBuilder();
        foreach (var c in umgestellt)
        {
            if (char.IsDigit(c)) ziffern.Append(c);
            else if (c is >= 'A' and <= 'Z') ziffern.Append(c - 'A' + 10);
            else return false;
        }
        return BigInteger.Parse(ziffern.ToString()) % 97 == 1;
    }

    public static string Formatieren(string? iban) => string.Join(' ', Bereinigen(iban).Chunk(4).Select(c => new string(c)));
}
