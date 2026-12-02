using Buchhaltung.Bankimport;

namespace Buchhaltung.Tests.Import;

public class Camt053LeserTests
{
    private static Kontoauszug Lies(string datei)
    {
        using var f = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Testdaten", datei));
        return Assert.Single(Camt053Leser.Lesen(f));
    }

    [Fact]
    public void Liest_Konto_Zeitraum_und_Salden()
    {
        var a = Lies("camt053_v02.xml");

        Assert.Equal("AT611904300234573201", a.Iban);
        Assert.Equal("EUR", a.Waehrung);
        Assert.Equal(new DateOnly(2027, 9, 1), a.Von);
        Assert.Equal(new DateOnly(2027, 9, 15), a.Bis);
        Assert.Equal(1000.00m, a.Anfangssaldo);
        Assert.Equal(2121.10m, a.Endsaldo);
    }

    [Fact]
    public void Saldo_stimmt_mit_den_gebuchten_Umsaetzen_ueberein_vorgemerkte_zaehlen_nicht()
    {
        var a = Lies("camt053_v02.xml");
        // 1000 + 380 − 18,90 + 760 = 2121,10; die vorgemerkten −49,00 zählen nicht.
        Assert.True(a.SaldoStimmt);
        Assert.False(a.Buchungen.Single(b => b.Betrag == -49.00m).Gebucht);
    }

    [Fact]
    public void Eingang_mit_Zahler_IBAN_und_mehrzeiligem_Verwendungszweck()
    {
        var b = Lies("camt053_v02.xml").Buchungen[0];

        Assert.Equal(380.00m, b.Betrag);
        Assert.True(b.IstEingang);
        Assert.Equal(new DateOnly(2027, 9, 15), b.Buchungsdatum);
        Assert.Equal("DC Oche Innsbruck", b.Gegenpartei);
        Assert.Equal("AT483200000012345864", b.GegenIban);
        Assert.Equal("RE 2027-0011 Jahresabo DoubleOut", b.Verwendungszweck);
        Assert.Null(b.Referenz); // NOTPROVIDED zählt nicht
        Assert.Equal("AT61 1904 3002 3457 3201:REF-0001", b.Schluessel);
    }

    [Fact]
    public void Ausgang_mit_Empfaenger_und_strukturierter_Referenz()
    {
        var b = Lies("camt053_v02.xml").Buchungen[1];

        Assert.Equal(-18.90m, b.Betrag);
        Assert.Equal("HETZNER ONLINE GMBH", b.Gegenpartei);
        Assert.Equal("083000123456", b.Referenz);
    }

    [Fact]
    public void Sammelbuchung_wird_in_einzelne_Buchungen_mit_eigenem_Schluessel_geteilt()
    {
        var sammel = Lies("camt053_v02.xml").Buchungen.Where(b => b.Buchungsdatum == new DateOnly(2027, 9, 9)).ToList();

        Assert.Equal(2, sammel.Count);
        Assert.All(sammel, b => Assert.Equal(380.00m, b.Betrag));
        Assert.Equal(["2027-0007", "2027-0012"], sammel.Select(b => b.Verwendungszweck));
        Assert.Equal(2, sammel.Select(b => b.Schluessel).Distinct().Count());
    }

    [Fact]
    public void Ohne_Verwendungszweck_wird_die_Zusatzinfo_genommen()
    {
        var b = Lies("camt053_v02.xml").Buchungen.Single(x => x.Betrag == -49.00m);
        Assert.Equal("WKO Grundumlage", b.Verwendungszweck);
    }

    [Fact]
    public void Neuere_Version_mit_Pty_und_Status_Cd_sowie_Rueckbuchung()
    {
        var a = Lies("camt053_v08.xml");

        Assert.Null(a.SaldoStimmt); // keine Salden in der Datei
        Assert.Equal("Geri privat", a.Buchungen[0].Gegenpartei);
        Assert.Equal("E2E-PRIVAT-1", a.Buchungen[0].Referenz);
        Assert.True(a.Buchungen[0].Gebucht);
        Assert.True(a.Buchungen[1].Storno);
        Assert.Equal(-380.00m, a.Buchungen[1].Betrag);
        Assert.Equal("DC Oche Innsbruck", a.Buchungen[1].Gegenpartei);
    }

    [Fact]
    public void Ohne_Bankreferenz_ist_der_Schluessel_eine_stabile_Pruefsumme()
    {
        var eins = Lies("camt053_v08.xml").Buchungen;
        var zwei = Lies("camt053_v08.xml").Buchungen;

        Assert.StartsWith("sha256:", eins[0].Schluessel);
        Assert.Equal(eins.Select(b => b.Schluessel), zwei.Select(b => b.Schluessel));
        Assert.NotEqual(eins[0].Schluessel, eins[1].Schluessel);
    }

    [Fact]
    public void Kein_Kontoauszug_oder_kaputtes_XML_ergibt_verstaendlichen_Fehler()
    {
        Assert.Throws<FormatException>(() => Camt053Leser.Lesen("<Document><Anderes/></Document>"));
        Assert.Throws<FormatException>(() => Camt053Leser.Lesen("<Document><BkToCstmrStmt>"));
    }

    [Fact]
    public void DTD_wird_abgelehnt()
    {
        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><Document>&x;</Document>";
        Assert.Throws<FormatException>(() => Camt053Leser.Lesen(xxe));
    }
}
