using System.Text;
using Buchhaltung.Bankimport;

namespace Buchhaltung.Tests.Import;

public sealed class CsvUmsatzLeserTests
{
    [Fact]
    public void Liest_Semikolon_mit_Komma_und_deutschen_Spalten()
    {
        const string csv = "Buchungsdatum;Valutadatum;Partnername;Partner IBAN;Verwendungszweck;Betrag;Währung\r\n" +
            "03.06.2027;03.06.2027;DC Pfeilwerk Linz;AT61 1904 3002 3457 3201;\"Rechnung 2027-0005; danke\";1.380,00;EUR\r\n" +
            "05.06.2027;05.06.2027;Hetzner Online GmbH;DE89370400440532013000;Server Juni;-12,49;EUR\r\n";
        var a = CsvUmsatzLeser.Lesen(Encoding.UTF8.GetBytes(csv), "AT483200000012345864");
        Assert.Equal("AT483200000012345864", a.Iban);
        Assert.Equal(2, a.Buchungen.Count);
        var b = a.Buchungen[0];
        Assert.Equal((new DateOnly(2027, 6, 3), 1380.00m, "DC Pfeilwerk Linz", "AT611904300234573201", "Rechnung 2027-0005; danke"),
            (b.Buchungsdatum, b.Betrag, b.Gegenpartei, b.GegenIban, b.Verwendungszweck));
        Assert.Equal(-12.49m, a.Buchungen[1].Betrag);
        Assert.Null(a.SaldoStimmt);
    }

    [Fact]
    public void Gleiche_Datei_gibt_gleiche_Schluessel_gleiche_Zeilen_am_selben_Tag_verschiedene()
    {
        const string csv = "Datum,Name,Text,Amount\n2027-06-05,Bäckerei,Jause,-4.20\n2027-06-05,Bäckerei,Jause,-4.20\n";
        var x = CsvUmsatzLeser.Lesen(csv, "AT483200000012345864");
        var y = CsvUmsatzLeser.Lesen(csv, "AT483200000012345864");
        Assert.Equal(x.Buchungen.Select(b => b.Schluessel), y.Buchungen.Select(b => b.Schluessel));
        Assert.NotEqual(x.Buchungen[0].Schluessel, x.Buchungen[1].Schluessel);
        Assert.Equal(-4.20m, x.Buchungen[0].Betrag);
    }

    [Fact]
    public void Soll_und_Haben_in_eigenen_Spalten_und_Windows_Zeichensatz()
    {
        var csv = Encoding.Latin1.GetBytes("Buchungstag;Auftraggeber/Empfänger;Buchungstext;Soll;Haben;Eigene IBAN\n01.07.2027;Müller;Miete;850,00;;AT483200000012345864\n02.07.2027;Kunde;Zahlung;;200,00;AT483200000012345864\n");
        var a = CsvUmsatzLeser.Lesen(csv, null);
        Assert.Equal([-850m, 200m], a.Buchungen.Select(b => b.Betrag));
        Assert.Equal("Müller", a.Buchungen[0].Gegenpartei);
    }

    [Fact]
    public void Ohne_Datum_oder_Konto_verstaendlicher_Fehler()
    {
        var f = Assert.Throws<FormatException>(() => CsvUmsatzLeser.Lesen("Name;Betrag\nX;1,00\n", "AT48"));
        Assert.Contains("Datum und Betrag", f.Message);
        f = Assert.Throws<FormatException>(() => CsvUmsatzLeser.Lesen("Datum;Betrag\n01.07.2027;1,00\n", null));
        Assert.Contains("IBAN in den Einstellungen", f.Message);
    }

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("-1234.56", -1234.56)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("12,5", 12.5)]
    [InlineData("1.234.567", 1234567)]
    [InlineData("€ 3,00-", -3)]
    [InlineData("1 234,00", 1234)]
    public void Zahlen(string text, double erwartet) => Assert.Equal((decimal)erwartet, CsvUmsatzLeser.Zahl(text));
}
