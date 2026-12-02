using System.IO.Compression;
using System.Text;
using Buchhaltung.Engine.Auswertung;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Export;

namespace Buchhaltung.Tests.Engine;

public class AuswertungTests
{
    private static Jahresergebnis Beispiel() => new(2027, 3420.00m, 1284.60m, 544.83m, new Dictionary<string, decimal>
    {
        ["Server/Hosting"] = 132.30m, ["Software"] = 254.90m, ["Hardware"] = 214.35m, ["Versicherung"] = 142.00m,
        ["WKO/Grundumlage"] = 49.00m, ["SVS"] = 77.70m, ["Fahrt"] = 186.40m, ["Büro"] = 227.95m,
    });

    [Fact]
    public void E1a_ordnet_Fahrt_SVS_und_uebrige_Kennzahlen_zu_wie_im_Mockup()
    {
        var werte = E1a.Werte(Beispiel(), 544.83m, 0m);

        Assert.Equal(["9040", "9130", "9160", "9225", "9230"], werte.Select(w => w.Kennzahl));
        Assert.Equal([3420.00m, 544.83m, 186.40m, 77.70m, 1020.50m], werte.Select(w => w.Betrag));
    }

    [Fact]
    public void E1a_rechnet_Restbuchwert_zu_den_uebrigen_Ausgaben_und_laesst_leere_Kennzahlen_weg()
    {
        var ergebnis = new Jahresergebnis(2027, 0m, 0m, 0m, new Dictionary<string, decimal>());

        var werte = E1a.Werte(ergebnis, 0m, 300m);

        Assert.Equal(["9040", "9230"], werte.Select(w => w.Kennzahl));
        Assert.Equal(300m, werte[1].Betrag);
    }

    [Fact]
    public void Pauschalierung_ergibt_die_Werte_des_Mockups_und_markiert_die_guenstigste()
    {
        var v = Pauschalierung.Vergleich(3420.00m, 1829.43m, 77.70m, 15m, 20m, 55000m);

        Assert.Equal([1829.43m, 590.70m, 761.70m], v.Select(x => x.Ausgaben));
        Assert.Equal([1590.57m, 2829.30m, 2658.30m], v.Select(x => x.Gewinn));
        Assert.Equal([true, false, false], v.Select(x => x.Guenstigste));
    }

    [Fact]
    public void Kleinunternehmerpauschalierung_ueber_der_Grenze_ist_nie_die_guenstigste()
    {
        var v = Pauschalierung.Vergleich(60000m, 1000m, 0m, 15m, 20m, 55000m);

        Assert.False(v[2].Guenstigste);
        Assert.NotNull(v[2].Hinweis);
        Assert.True(v[1].Guenstigste);
    }

    [Fact]
    public void Tabellenmappe_ist_ein_gueltiges_Zip_mit_Blaettern_und_Werten()
    {
        var mappe = Tabellenmappe.Erzeugen([
            new Tabellenblatt("E-A-Rechnung 2027", [["Posten", "Betrag €"], ["Betriebseinnahmen", 3420.00m], ["Gewinn", 1590.57m]]),
            new Tabellenblatt("Ausgaben", [["Bezahlt", "Text"], [new DateOnly(2027, 9, 12), "Hetzner <Server> & Co"]]),
        ]);

        using var zip = new ZipArchive(new MemoryStream(mappe));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        var workbook = Lesen(zip, "xl/workbook.xml");
        Assert.Contains("name=\"E-A-Rechnung 2027\"", workbook);
        var blatt1 = Lesen(zip, "xl/worksheets/sheet1.xml");
        Assert.Contains("<v>3420.00</v>", blatt1);
        var blatt2 = Lesen(zip, "xl/worksheets/sheet2.xml");
        Assert.Contains("<v>46642</v>", blatt2); // 12.09.2027 als Excel-Datum
        Assert.Contains("Hetzner &lt;Server&gt; &amp; Co", blatt2);
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(701, "ZZ")]
    public void Spaltenbuchstaben_wie_in_Excel(int index, string erwartet) => Assert.Equal(erwartet, Tabellenmappe.Spalte(index));

    [Fact]
    public void Csv_mit_Semikolon_deutschen_Zahlen_und_Anfuehrungszeichen()
    {
        var csv = Encoding.UTF8.GetString(CsvDatei.Erzeugen([["Text", "Betrag"], ["A; B", 1234.5m], [new DateOnly(2027, 1, 5), null]]));

        Assert.Equal("﻿Text;Betrag\r\n\"A; B\";1234,50\r\n05.01.2027;\r\n", csv);
    }

    private static string Lesen(ZipArchive zip, string name)
    {
        using var r = new StreamReader(zip.GetEntry(name)!.Open());
        return r.ReadToEnd();
    }
}
