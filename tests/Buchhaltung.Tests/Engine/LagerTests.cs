using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Lager;

namespace Buchhaltung.Tests.Engine;

public sealed class LagerTests
{
    private static readonly DateOnly Tag = new(2027, 9, 1);

    [Fact]
    public void Gleitender_Durchschnitt_mischt_Zugaenge_und_Abgang_geht_zum_Durchschnitt()
    {
        var s = Lagerstand.Leer.Mit(50, 92.50m);            // 1,85 je Stück
        Assert.Equal(1.85m, s.Schnitt);
        var einsatz = s.Einsatz(12);
        Assert.Equal(22.20m, einsatz);
        s = s.Mit(-12, -einsatz);
        Assert.Equal(38, s.Bestand);
        Assert.Equal(70.30m, s.Wert);
        s = s.Mit(100, 200m);                               // 2,00 je Stück
        Assert.Equal(138, s.Bestand);
        Assert.Equal(270.30m, s.Wert);
        Assert.Equal(1.9587m, s.Schnitt);
    }

    [Fact]
    public void Letzter_Abgang_leert_den_Wert_genau()
    {
        var s = Lagerstand.Leer.Mit(3, 10m);                // 3,3333
        var e1 = s.Einsatz(1);
        s = s.Mit(-1, -e1);
        var e2 = s.Einsatz(2);
        Assert.Equal(10m, e1 + e2);
        s = s.Mit(-2, -e2);
        Assert.Equal(0, s.Bestand);
        Assert.Equal(0, s.Wert);
    }

    [Fact]
    public void Negativer_Bestand_behaelt_den_letzten_Durchschnitt()
    {
        var s = Lagerstand.Leer.Mit(10, 18.50m);
        s = s.Mit(-10, -s.Einsatz(10)).Mit(-5, -Lagerstand.Leer.Mit(10, 18.50m).Einsatz(5));
        Assert.Equal(-5, s.Bestand);
        Assert.Equal(1.85m, s.Schnitt);
        Assert.Equal(9.25m, s.Einsatz(5));
        s = s.Mit(100, 200m);
        Assert.Equal(95, s.Bestand);
        Assert.Equal(190.75m, s.Wert);
    }

    [Fact]
    public void Aus_rechnet_Bewegungen_auf()
    {
        var s = Lagerstand.Aus([new(Lagerart.Zugang, Tag, 8, 176m), new(Lagerart.Verkauf, Tag, -4, -88m, 156m)]);
        Assert.Equal(4, s.Bestand);
        Assert.Equal(88m, s.Wert);
        Assert.Equal(22m, s.Schnitt);
    }

    [Theory]
    [InlineData(38, 50, Bestandsstufe.Nachbestellen)]
    [InlineData(60, 50, Bestandsstufe.Knapp)]
    [InlineData(75, 50, Bestandsstufe.Genug)]
    [InlineData(0, 0, Bestandsstufe.Nachbestellen)]
    [InlineData(3, 0, Bestandsstufe.Genug)]
    public void Bestandsstufe_nach_Mindestbestand(decimal bestand, decimal min, Bestandsstufe erwartet) =>
        Assert.Equal(erwartet, Bestandsstand.Stufe(bestand, min));

    [Fact]
    public void Balken_ist_beim_doppelten_Mindestbestand_voll() =>
        Assert.Equal([0m, 0.25m, 1m, 1m], new[] { -2m, 10m, 40m, 90m }.Select(b => Bestandsstand.Balken(b, 20)).ToArray());

    [Fact]
    public void Versand_wird_nach_Betrag_aufgeteilt_und_Rest_geht_an_die_groesste_Zeile()
    {
        var a = Versandaufteilung.Aufteilen([185m, 70m, 0.01m], 12m);
        Assert.Equal(12m, a.Sum());
        Assert.Equal([8.71m, 3.29m, 0m], a);
        Assert.Equal([6.67m, 3.33m], Versandaufteilung.Aufteilen([20m, 10m], 10m));
        Assert.Equal([5m, 5m], Versandaufteilung.Aufteilen([0m, 0m], 10m));
        Assert.Equal([0m, 0m], Versandaufteilung.Aufteilen([10m, 20m], 0m));
    }

    [Fact]
    public void Marge_zieht_Stornos_ab()
    {
        var m = Marge.Aus([
            new(Lagerart.Zugang, Tag, 100, 185m),
            new(Lagerart.Verkauf, Tag, -40, -74m, 180m),
            new(Lagerart.Verkauf, Tag, -12, -22.20m, 54m),
            new(Lagerart.Storno, Tag, 12, 22.20m, -54m),
        ]);
        Assert.Equal(40, m.Verkauft);
        Assert.Equal(180m, m.Umsatz);
        Assert.Equal(74m, m.Wareneinsatz);
        Assert.Equal(106m, m.Rohertrag);
        Assert.Equal(59m, m.Prozent);
        Assert.Null(new Marge(0, 0, 0).Prozent);
    }

    [Fact]
    public void Artikelnummer_und_Pruefung()
    {
        Assert.Equal("ZB-001", Artikelnummer.Naechste([]));
        Assert.Equal("ZB-013", Artikelnummer.Naechste(["ZB-002", "ZB-012", "X-99"]));
        Assert.Empty(Artikelpruefung.Fehler("NFC-Karte", "NFC-Karte gelasert", "Stück", 4.50m, 50));
        Assert.Equal(5, Artikelpruefung.Fehler("", " ", "", -1.005m, 0).Count);
    }

    [Fact]
    public void Menuekachel_Lager_zeigt_gelben_Kreis()
    {
        var k = Menuestand.Lager(2, 5);
        Assert.Equal(2, k.Punkt!.Zahl);
        Assert.Equal(Ampelfarbe.Gelb, k.Punkt.Farbe);
        Assert.Equal(0.6m, k.Balken!.Anteil);
        Assert.Null(Menuestand.Lager(0, 5).Punkt);
        Assert.Null(Menuestand.Lager(0, 0).Balken);
    }
}
