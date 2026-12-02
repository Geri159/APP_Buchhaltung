using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public class JahresrechnungTests
{
    private static Einnahme Bezahlt(string nr, int monat, int tag, decimal betrag) =>
        new(nr, new DateOnly(2027, monat, 1), null, new DateOnly(2027, monat, tag), betrag);

    [Fact]
    public void Gewinn_ist_Einnahmen_minus_Ausgaben_minus_AfA_wie_im_Mockup()
    {
        var einnahmen = Enumerable.Range(1, 9).Select(i => Bezahlt($"2027-{i:0000}", 6, i, 380m)).ToList();
        var ausgaben = new List<Ausgabe>
        {
            new("Hetzner", "Server/Hosting", new DateOnly(2027, 9, 12), 132.30m),
            new("Diverses", "Büro", new DateOnly(2027, 8, 1), 1152.30m),
        };

        var ergebnis = Jahresrechnung.Berechne(2027, einnahmen, ausgaben, afa: 544.83m);

        Assert.Equal(3420.00m, ergebnis.Einnahmen);
        Assert.Equal(1284.60m, ergebnis.Ausgaben);
        Assert.Equal(1590.57m, ergebnis.Gewinn);
    }

    [Fact]
    public void Offene_Rechnungen_und_Zahlungen_anderer_Jahre_zaehlen_nicht()
    {
        var einnahmen = new List<Einnahme>
        {
            Bezahlt("2027-0001", 6, 3, 380m),
            new("2027-0002", new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), null, 380m),
            new("2027-0012", new DateOnly(2027, 12, 20), null, new DateOnly(2028, 1, 20), 380m),
        };

        var ergebnis = Jahresrechnung.Berechne(2027, einnahmen, [], 0m);

        Assert.Equal(380m, ergebnis.Einnahmen);
    }

    [Fact]
    public void Storno_mit_Rueckzahlung_mindert_die_Einnahmen_im_Jahr_der_Rueckzahlung()
    {
        var einnahmen = new List<Einnahme>
        {
            Bezahlt("2027-0003", 6, 3, 380m),
            new("2027-0004", new DateOnly(2027, 6, 10), null, new DateOnly(2027, 6, 12), -380m),
        };

        Assert.Equal(0m, Jahresrechnung.Berechne(2027, einnahmen, [], 0m).Einnahmen);
    }

    [Fact]
    public void Stichtag_beschraenkt_auf_Zahlungen_bis_einschliesslich_diesem_Tag()
    {
        var einnahmen = new List<Einnahme> { Bezahlt("a", 9, 15, 380m), Bezahlt("b", 9, 16, 380m) };

        var ergebnis = Jahresrechnung.Berechne(2027, einnahmen, [], 0m, new DateOnly(2027, 9, 15));

        Assert.Equal(380m, ergebnis.Einnahmen);
    }

    [Fact]
    public void Ausgaben_werden_je_Kategorie_summiert()
    {
        var ausgaben = new List<Ausgabe>
        {
            new("Hetzner Aug", "Server/Hosting", new DateOnly(2027, 8, 12), 18.90m),
            new("Hetzner Sep", "Server/Hosting", new DateOnly(2027, 9, 12), 18.90m),
            new("Grundumlage", "WKO/Grundumlage", new DateOnly(2027, 9, 5), 49.00m),
        };

        var ergebnis = Jahresrechnung.Berechne(2027, [], ausgaben, 0m);

        Assert.Equal(37.80m, ergebnis.AusgabenJeKategorie["Server/Hosting"]);
        Assert.Equal(49.00m, ergebnis.AusgabenJeKategorie["WKO/Grundumlage"]);
        Assert.Equal(86.80m, ergebnis.Ausgaben);
    }
}
