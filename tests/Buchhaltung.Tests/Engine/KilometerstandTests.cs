using Buchhaltung.Engine.Fahrten;

namespace Buchhaltung.Tests.Engine;

public sealed class KilometerstandTests
{
    [Fact]
    public void Kilometer_aus_der_Differenz_der_Staende()
    {
        Assert.Equal(56m, Kilometerstand.Km(45120, 45176));
        Assert.Null(Kilometerstand.Km(45120, null));
        Assert.Null(Kilometerstand.Km(null, null));
    }

    [Fact]
    public void Ende_muss_groesser_als_Beginn_sein()
    {
        Assert.Empty(Kilometerstand.Fehler(45120, 45176));
        Assert.Empty(Kilometerstand.Fehler(45120, null));
        Assert.Empty(Kilometerstand.Fehler(null, null));
        Assert.Contains(Kilometerstand.Fehler(45176, 45120), f => f.Contains("größer"));
        Assert.Contains(Kilometerstand.Fehler(45120, 45120), f => f.Contains("größer"));
        Assert.Contains(Kilometerstand.Fehler(null, 45120), f => f.Contains("Beginn"));
        Assert.Contains(Kilometerstand.Fehler(-1, 10), f => f.Contains("negativ"));
    }

    [Fact]
    public void Luecke_zur_vorigen_Fahrt_ist_Info_Rueckschritt_ist_Warnung()
    {
        Assert.Null(Kilometerstand.ZurVorigen(45176, 45176));
        Assert.Null(Kilometerstand.ZurVorigen(null, 45176));
        var luecke = Kilometerstand.ZurVorigen(45176, 45230);
        Assert.Equal(Hinweisart.Info, luecke!.Art);
        Assert.Contains("54 km", luecke.Text);
        var zurueck = Kilometerstand.ZurVorigen(45176, 45100);
        Assert.Equal(Hinweisart.Warnung, zurueck!.Art);
        Assert.Contains("45.176", zurueck.Text);
    }

    [Theory]
    [InlineData(56, 56.3, false)]
    [InlineData(58, 56.3, false)]
    [InlineData(70, 56.3, true)]
    [InlineData(12, 10.0, false)]
    [InlineData(14, 10.0, true)]
    public void Abweichung_zum_Routendienst_ab_15_Prozent_und_3_km(int tacho, double route, bool hinweis) =>
        Assert.Equal(hinweis, Kilometerstand.ZurRoute(tacho, (decimal)route) is not null);
}
