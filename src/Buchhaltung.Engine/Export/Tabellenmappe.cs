using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Buchhaltung.Engine.Export;

/// <summary>Ein Tabellenblatt: erste Zeile ist die Überschrift (fett). Zellen: string, decimal, int, DateOnly oder null.</summary>
public sealed record Tabellenblatt(string Name, IReadOnlyList<IReadOnlyList<object?>> Zeilen);

/// <summary>
/// Schreibt eine schlichte Excel-Mappe (.xlsx, Office Open XML) ohne fremde Bibliothek: Texte inline, Beträge mit 2 Nachkommastellen,
/// Datum als echtes Datum. Genug für Auswertungen und das Paket für die Steuerberatung.
/// </summary>
public static class Tabellenmappe
{
    // Stile: 0 Standard, 1 fett, 2 Betrag, 3 Datum, 4 Betrag fett
    private const string Stile = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
        <numFmts count="1"><numFmt numFmtId="164" formatCode="dd.mm.yyyy"/></numFmts>
        <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>
        <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
        <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
        <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
        <cellXfs count="5">
        <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
        <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
        <xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
        <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
        <xf numFmtId="4" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>
        </cellXfs>
        <cellStyles count="1"><cellStyle name="Standard" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    /// <summary>Erzeugt die Mappe. Zeilen, deren erste Zelle mit „Summe“ oder „Gewinn“ beginnt, werden fett.</summary>
    public static byte[] Erzeugen(IReadOnlyList<Tabellenblatt> blaetter)
    {
        if (blaetter.Count == 0) throw new ArgumentException("Mindestens ein Blatt.", nameof(blaetter));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Schreiben(zip, "[Content_Types].xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
                {string.Concat(blaetter.Select((_, i) => $"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"))}
                </Types>
                """);
            Schreiben(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            var namen = EindeutigeNamen(blaetter.Select(b => b.Name));
            Schreiben(zip, "xl/workbook.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                <sheets>{string.Concat(namen.Select((n, i) => $"<sheet name=\"{SecurityElement.Escape(n)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>"))}</sheets>
                </workbook>
                """);
            Schreiben(zip, "xl/_rels/workbook.xml.rels", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                {string.Concat(blaetter.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>"))}
                <Relationship Id="rId{blaetter.Count + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
                </Relationships>
                """);
            Schreiben(zip, "xl/styles.xml", Stile);
            for (var i = 0; i < blaetter.Count; i++)
                Schreiben(zip, $"xl/worksheets/sheet{i + 1}.xml", Blatt(blaetter[i]));
        }
        return ms.ToArray();
    }

    private static string Blatt(Tabellenblatt blatt)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        var spalten = blatt.Zeilen.Count == 0 ? 0 : blatt.Zeilen.Max(z => z.Count);
        if (spalten > 0)
        {
            sb.Append("<cols>");
            for (var s = 0; s < spalten; s++)
            {
                var breite = Math.Clamp(blatt.Zeilen.Max(z => s < z.Count ? Anzeigelaenge(z[s]) : 0) + 2, 8, 60);
                sb.Append(CultureInfo.InvariantCulture, $"<col min=\"{s + 1}\" max=\"{s + 1}\" width=\"{breite}\" customWidth=\"1\"/>");
            }
            sb.Append("</cols>");
        }
        sb.Append("<sheetData>");
        for (var r = 0; r < blatt.Zeilen.Count; r++)
        {
            var zeile = blatt.Zeilen[r];
            var fett = r == 0 || zeile.Count > 0 && zeile[0] is string t && (t.StartsWith("Summe", StringComparison.Ordinal) || t.StartsWith("Gewinn", StringComparison.Ordinal));
            sb.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var s = 0; s < zeile.Count; s++)
            {
                var bezug = Spalte(s) + (r + 1).ToString(CultureInfo.InvariantCulture);
                switch (zeile[s])
                {
                    case null: break;
                    case decimal d:
                        sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{bezug}\" s=\"{(fett ? 4 : 2)}\"><v>{d.ToString(CultureInfo.InvariantCulture)}</v></c>");
                        break;
                    case int n:
                        sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{bezug}\"{(fett ? " s=\"1\"" : "")}><v>{n}</v></c>");
                        break;
                    case DateOnly datum:
                        var serie = datum.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
                        sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{bezug}\" s=\"3\"><v>{serie}</v></c>");
                        break;
                    default:
                        var text = Bereinigen(Convert.ToString(zeile[s], CultureInfo.GetCultureInfo("de-AT")) ?? "");
                        sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{bezug}\" t=\"inlineStr\"{(fett ? " s=\"1\"" : "")}><is><t xml:space=\"preserve\">{SecurityElement.Escape(text)}</t></is></c>");
                        break;
                }
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static int Anzeigelaenge(object? wert) => wert switch
    {
        null => 0,
        decimal d => d.ToString("#,##0.00", CultureInfo.InvariantCulture).Length,
        DateOnly => 10,
        _ => Convert.ToString(wert, CultureInfo.InvariantCulture)?.Length ?? 0,
    };

    /// <summary>Spaltenbuchstabe: 0 → A, 25 → Z, 26 → AA.</summary>
    public static string Spalte(int index)
    {
        var s = "";
        for (var i = index + 1; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s;
        return s;
    }

    /// <summary>Steuerzeichen sind in XML 1.0 nicht erlaubt (außer Tab, Zeilenumbruch).</summary>
    private static string Bereinigen(string s) =>
        string.Concat(s.Where(c => c is '\t' or '\n' or '\r' || c >= 0x20 && c is not ('\uFFFE' or '\uFFFF')));

    /// <summary>Blattnamen: max. 31 Zeichen, ohne : \ / ? * [ ], eindeutig.</summary>
    private static List<string> EindeutigeNamen(IEnumerable<string> namen)
    {
        var ergebnis = new List<string>();
        foreach (var roh in namen)
        {
            var n = string.Concat(roh.Where(c => !":\\/?*[]".Contains(c))).Trim();
            if (n.Length == 0) n = "Blatt";
            if (n.Length > 31) n = n[..31];
            var kandidat = n;
            for (var i = 2; ergebnis.Contains(kandidat, StringComparer.OrdinalIgnoreCase); i++)
                kandidat = n[..Math.Min(n.Length, 28)] + $" {i}";
            ergebnis.Add(kandidat);
        }
        return ergebnis;
    }

    private static void Schreiben(ZipArchive zip, string name, string inhalt)
    {
        var eintrag = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = eintrag.Open();
        var bytes = new UTF8Encoding(false).GetBytes(inhalt.Trim());
        s.Write(bytes);
    }
}
