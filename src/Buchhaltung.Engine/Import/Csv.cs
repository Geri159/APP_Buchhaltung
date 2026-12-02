using System.Text;

namespace Buchhaltung.Engine.Import;

/// <summary>Einfacher CSV-Leser für Semikolon-Dateien wie aus Excel/DoubleOut: Anführungszeichen, "" als Anführungszeichen, Zeilenumbrüche im Feld.</summary>
internal static class Csv
{
    public static IEnumerable<string[]> Zeilen(string text, char trenner = ';')
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var felder = new List<string>();
        var feld = new StringBuilder();
        var inAnfuehrung = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inAnfuehrung)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { feld.Append('"'); i++; }
                else if (c == '"') inAnfuehrung = false;
                else feld.Append(c);
            }
            else if (c == '"') inAnfuehrung = true;
            else if (c == trenner) { felder.Add(feld.ToString()); feld.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n')
            {
                felder.Add(feld.ToString()); feld.Clear();
                if (felder.Count > 1 || felder[0].Length > 0) yield return felder.ToArray();
                felder.Clear();
            }
            else feld.Append(c);
        }
        if (feld.Length > 0 || felder.Count > 0)
        {
            felder.Add(feld.ToString());
            yield return felder.ToArray();
        }
    }
}
