using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public class AmpelTests
{
    [Theory]
    [InlineData("4959.00", Ampelfarbe.Gruen)] // knapp unter 75 %
    [InlineData("4959.90", Ampelfarbe.Gelb)]  // genau 75 %
    [InlineData("5951.87", Ampelfarbe.Gelb)]  // knapp unter 90 %
    [InlineData("5951.88", Ampelfarbe.Rot)]   // genau 90 %
    [InlineData("7000.00", Ampelfarbe.Rot)]   // über der Grenze
    public void Farbe_nach_Schwellen(string wert, Ampelfarbe farbe) =>
        Assert.Equal(farbe, Ampel.Bewerte(decimal.Parse(wert, System.Globalization.CultureInfo.InvariantCulture), 6613.20m, 75m, 90m).Farbe);

    [Fact]
    public void Ueber_der_Grenze_ist_immer_rot_auch_bei_hoher_Rot_Schwelle()
    {
        var stand = Ampel.Bewerte(6700m, 6613.20m, 75m, 150m);
        Assert.Equal(Ampelfarbe.Rot, stand.Farbe);
        Assert.True(stand.Ueberschritten);
        Assert.Equal(-86.80m, stand.Abstand);
    }

    [Fact]
    public void SVS_Ampel_wie_im_Mockup()
    {
        var stichtag = new DateOnly(2027, 9, 15);
        var offen = Enumerable.Range(1, 11)
            .Select(i => new Einnahme($"2027-{20 + i:0000}", new DateOnly(2027, 9, 1), new DateOnly(2027, 10, i), null, 380m))
            .ToList();
        var wiederkehrend = new[] { new WiederkehrendeAusgabe("Rest des Jahres", 180m, new DateOnly(2027, 12, 1), 12) };

        var hoch = Hochrechnung.Gewinn(stichtag, 1590.57m, offen, wiederkehrend);
        var stand = Ampel.Bewerte(hoch.Jahresende, 6613.20m, 75m, 90m);

        Assert.Equal(4180.00m, hoch.OffeneEinnahmen);
        Assert.Equal(180m, hoch.WiederkehrendeAusgaben);
        Assert.Equal(5590.57m, hoch.Jahresende);
        Assert.Equal(Ampelfarbe.Gelb, stand.Farbe);
        Assert.Equal(84.5m, stand.Prozent);
        Assert.Equal(1022.63m, stand.Abstand);
    }

    [Fact]
    public void Kleinunternehmer_Ampel_wie_im_Mockup()
    {
        var offen = Enumerable.Range(1, 11)
            .Select(i => new Einnahme($"x{i}", new DateOnly(2027, 9, 1), new DateOnly(2027, 10, 1), null, 380m)).ToList();

        var hoch = Hochrechnung.Umsatz(new DateOnly(2027, 9, 15), 3420m, offen);
        var stand = Ampel.Bewerte(hoch.Jahresende, 55000m, 75m, 90m);

        Assert.Equal(7600m, hoch.Jahresende);
        Assert.Equal(Ampelfarbe.Gruen, stand.Farbe);
        Assert.Equal(13.8m, stand.Prozent);
        Assert.Equal(47400m, stand.Abstand);
    }

    [Fact]
    public void Gelb_ueber_Rot_ist_ein_Einstellungsfehler()
    {
        Assert.Throws<ArgumentException>(() => Ampel.Bewerte(1m, 100m, 95m, 90m));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ampel.Bewerte(1m, 0m, 75m, 90m));
    }
}
