using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public sealed class AnteileTests
{
    private static Anteilsregel Strom(int monate = 1, DateOnly? erste = null, DateOnly? ende = null) =>
        new(Anteilsart.Prozent, 30m, 85m, 0m, monate, erste ?? new DateOnly(2026, 1, 31), ende);

    [Fact]
    public void Prozentanteil_wird_kaufmaennisch_gerundet()
    {
        var r = new Anteilsregel(Anteilsart.Prozent, 33.33m, 47.15m, 0m, 1, new DateOnly(2026, 1, 1));
        Assert.Equal(15.72m, Anteile.Betrag(r)); // 15,715… → 15,72
        Assert.Equal(25.50m, Anteile.Betrag(Strom()));
    }

    [Fact]
    public void Andere_Gesamtkosten_ersetzen_die_Vorlage_nur_fuer_diese_Rechnung()
    {
        Assert.Equal(30.00m, Anteile.Betrag(Strom(), 100m));
        Assert.Equal("30 % von 100,00 € = 30,00 €", Anteile.Berechnung(Strom(), 100m));
    }

    [Fact]
    public void Fixbetrag_bleibt_unabhaengig_von_Gesamtkosten()
    {
        var r = new Anteilsregel(Anteilsart.Fixbetrag, 0m, 0m, 12.5m, 3, new DateOnly(2026, 3, 31));
        Assert.Equal(12.50m, Anteile.Betrag(r, 999m));
        Assert.Equal("fixer Anteil 12,50 €", Anteile.Berechnung(r));
        Assert.Equal(50.00m, Anteile.ProJahr(r));
    }

    [Fact]
    public void Monatsende_rutscht_nicht_ab()
    {
        var tage = Anteile.Stichtage(Strom(), new DateOnly(2026, 4, 30)).ToList();
        Assert.Equal([new(2026, 1, 31), new(2026, 2, 28), new(2026, 3, 31), new(2026, 4, 30)], tage);
    }

    [Theory]
    [InlineData(3, 4)]
    [InlineData(6, 2)]
    [InlineData(12, 1)]
    [InlineData(5, 3)]
    public void Freies_Intervall_ergibt_passende_Stichtage(int monate, int anzahl)
    {
        Assert.Equal(anzahl, Anteile.Stichtage(Strom(monate), new DateOnly(2026, 12, 31)).Count());
    }

    [Fact]
    public void Faellig_sind_nur_offene_Stichtage_bis_heute()
    {
        var erledigt = new[] { new DateOnly(2026, 1, 31), new DateOnly(2026, 3, 31) };
        var f = Anteile.Faellig(Strom(), erledigt, new DateOnly(2026, 4, 15));
        Assert.Equal([new DateOnly(2026, 2, 28)], f);
    }

    [Fact]
    public void Ende_begrenzt_die_Stichtage_und_den_naechsten()
    {
        var r = Strom(ende: new DateOnly(2026, 3, 15));
        Assert.Equal(2, Anteile.Faellig(r, [], new DateOnly(2026, 12, 31)).Count);
        Assert.Null(Anteile.Naechster(r, new DateOnly(2026, 3, 1)));
        Assert.Equal(new DateOnly(2026, 2, 28), Anteile.Naechster(Strom(), new DateOnly(2026, 1, 31)));
    }

    [Fact]
    public void Nach_langer_Pause_werden_hoechstens_24_Stichtage_vorgeschlagen()
    {
        var f = Anteile.Faellig(Strom(), [], new DateOnly(2030, 1, 31));
        Assert.Equal(Anteile.HoechstensOffen, f.Count);
        Assert.Equal(new DateOnly(2030, 1, 31), f[^1]);
    }

    [Fact]
    public void Zeitraum_im_Text()
    {
        Assert.Equal("11/2026", Anteile.Zeitraum(1, new DateOnly(2026, 11, 30)));
        Assert.Equal("2026", Anteile.Zeitraum(12, new DateOnly(2026, 12, 31)));
        Assert.Equal("vierteljährlich", Anteile.IntervallName(3));
        Assert.Equal("alle 5 Monate", Anteile.IntervallName(5));
    }

    [Fact]
    public void Pruefung_meldet_falsche_Eingaben()
    {
        var r = new Anteilsregel(Anteilsart.Prozent, 120m, 0m, 0m, 0, new DateOnly(2026, 1, 1), new DateOnly(2025, 1, 1));
        var f = Anteile.Fehler("", "", r);
        Assert.Equal(6, f.Count);
        Assert.Empty(Anteile.Fehler("Strom", "Strom/Energie", Strom()));
    }
}
