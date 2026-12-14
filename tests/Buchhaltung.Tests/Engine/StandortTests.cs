using Buchhaltung.Engine.Fahrten;

namespace Buchhaltung.Tests.Engine;

public sealed class StandortTests
{
    private static readonly Punkt Klagenfurt = new(46.6247, 14.3053);
    private static readonly Punkt Wolfsberg = new(46.8406, 14.8442);

    [Fact]
    public void Luftlinie_Klagenfurt_Wolfsberg_ist_rund_47_km()
    {
        var km = Standort.LuftlinieKm(Klagenfurt, Wolfsberg);
        Assert.InRange(km, 46m, 48m);
        Assert.Equal(km, Standort.LuftlinieKm(Wolfsberg, Klagenfurt));
        Assert.Equal(0m, Standort.LuftlinieKm(Klagenfurt, Klagenfurt));
    }

    [Theory]
    [InlineData(46.6, 14.3, true)]
    [InlineData(0, 0, false)]
    [InlineData(91, 14, false)]
    [InlineData(46, 181, false)]
    [InlineData(double.NaN, 14, false)]
    public void Ungueltige_Koordinaten_werden_erkannt(double breite, double laenge, bool gueltig) =>
        Assert.Equal(gueltig, Standort.Gueltig(new Punkt(breite, laenge)));

    [Fact]
    public void Strecke_wird_kaufmaennisch_auf_eine_Stelle_gerundet()
    {
        Assert.Equal(56.3m, Standort.Km(56.25));
        Assert.Equal(56.2m, Standort.Km(56.249));
    }

    [Fact]
    public void Anschrift_mit_Strasse_Hausnummer_und_Ort()
    {
        Assert.Equal("Bahnhofstraße 5, 9020 Klagenfurt",
            Standort.Anschrift(new("Bahnhofstraße 5", "Bahnhofstraße", "5", "9020", "Klagenfurt", "Bahnhofstraße 5, Klagenfurt, Österreich")));
        Assert.Equal("Bahnhofstraße, 9020 Klagenfurt", Standort.Anschrift(new(null, "Bahnhofstraße", null, "9020", "Klagenfurt", null)));
    }

    [Fact]
    public void Anschrift_ohne_Strasse_nimmt_Namen_oder_Bezeichnung_ohne_Land()
    {
        Assert.Equal("Gasthof Post, 9400 Wolfsberg", Standort.Anschrift(new("Gasthof Post", null, null, "9400", "Wolfsberg", null)));
        Assert.Equal("9400 Wolfsberg", Standort.Anschrift(new("Wolfsberg", null, null, "9400", "Wolfsberg", null)));
        Assert.Equal("Koralpe, Kärnten", Standort.Anschrift(new(null, null, null, null, null, "Koralpe, Kärnten, Österreich")));
        Assert.Null(Standort.Anschrift(new(null, null, null, null, null, " ")));
    }

    [Fact]
    public void Hinweise_bei_ungenauem_Standort_und_unmoeglicher_Route()
    {
        Assert.Empty(Standort.Hinweise(Klagenfurt, Wolfsberg, 56.3m));
        Assert.Contains(Standort.Hinweise(Klagenfurt with { Genauigkeit = 900 }, Wolfsberg, 56.3m), h => h.Contains("ungenau"));
        Assert.Contains(Standort.Hinweise(Klagenfurt, Wolfsberg, 20m), h => h.Contains("kürzer als die Luftlinie"));
        Assert.Contains(Standort.Hinweise(Klagenfurt, Klagenfurt with { Breite = 46.6248 }, 0.1m), h => h.Contains("selben Ort"));
    }

    [Fact]
    public void Koordinaten_mit_Punkt_und_fuenf_Stellen() =>
        Assert.Equal("46.62470, 14.30530", Standort.Koordinaten(Klagenfurt));
}
