using Buchhaltung.Engine.Auswertung;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public sealed class E1aZuordnungTests
{
    private static Jahresergebnis Ergebnis() => new(2027, 5000m, 1200m, 0m,
        new Dictionary<string, decimal> { ["Server/Hosting"] = 300m, ["Fahrt"] = 100m, ["SVS"] = 600m, ["Büro"] = 200m });

    [Fact]
    public void Eigene_Zuordnung_wird_verwendet()
    {
        var z = new E1aZuordnung(
            new Dictionary<string, string> { ["9160"] = "Reise- und Fahrtspesen", ["9225"] = "SVS", ["9230"] = "Übrige", ["9999"] = "Test-KZ" },
            new Dictionary<string, string> { ["Fahrt"] = "9160", ["SVS"] = "9225", ["Server/Hosting"] = "9999" }, Abgang: "9999");
        Assert.Empty(z.Fehler());
        Assert.False(z.IstVorschlag);
        var w = E1a.Werte(Ergebnis(), 50m, 20m, z).ToDictionary(x => x.Kennzahl);
        Assert.Equal(320m, w["9999"].Betrag);
        Assert.Equal("Test-KZ", w["9999"].Bezeichnung);
        Assert.Equal(200m, w["9230"].Betrag);
        Assert.Equal(5000m, w["9040"].Betrag);
    }

    [Fact]
    public void Vorschlag_bleibt_wie_bisher()
    {
        Assert.True(E1aZuordnung.Vorschlag.IstVorschlag);
        Assert.Equal(E1a.Werte(Ergebnis(), 50m, 20m), E1a.Werte(Ergebnis(), 50m, 20m, E1aZuordnung.Vorschlag));
    }

    [Fact]
    public void Fehler_bei_ungueltiger_Zuordnung()
    {
        var z = new E1aZuordnung(new Dictionary<string, string> { ["91"] = "x", ["9040"] = "y", ["9160"] = "" },
            new Dictionary<string, string> { ["Fahrt"] = "9170" }, Abgang: "9230");
        var f = z.Fehler();
        Assert.Contains(f, x => x.Contains("vierstellig"));
        Assert.Contains(f, x => x.Contains("9040 ist fest"));
        Assert.Contains(f, x => x.Contains("braucht eine Bezeichnung"));
        Assert.Contains(f, x => x.Contains("9230 (übrige"));
        Assert.Contains(f, x => x.Contains("„Fahrt“ zeigt auf Kennzahl 9170"));
    }
}
