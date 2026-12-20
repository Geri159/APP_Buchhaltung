using Buchhaltung.Engine.Ampel;

namespace Buchhaltung.Tests.Engine;

public sealed class KleinunternehmerTests
{
    private static readonly KuBasis Basis = new(2026, 40000m, 55000m, 60500m, 75m, 90m);

    [Theory]
    [InlineData(30000, KuStufe.Gruen)]
    [InlineData(41250, KuStufe.Gelb)]     // genau 75 %
    [InlineData(49500, KuStufe.Rot)]      // genau 90 %
    [InlineData(55000, KuStufe.Rot)]      // an der Grenze noch befreit
    [InlineData(55000.01, KuStufe.UeberGrenze)]
    [InlineData(60500, KuStufe.UeberGrenze)]
    [InlineData(60500.01, KuStufe.UeberToleranz)]
    public void Stufe_beruecksichtigt_Grenze_und_Toleranz(decimal umsatz, KuStufe erwartet) =>
        Assert.Equal(erwartet, Kleinunternehmer.Stufe(umsatz, 55000m, 60500m, 75m, 90m));

    [Fact]
    public void Ohne_Toleranz_ueber_der_Grenze_gleich_ueber_der_Toleranz() =>
        Assert.Equal(KuStufe.UeberToleranz, Kleinunternehmer.Stufe(55001m, 55000m, 0m, 75m, 90m));

    [Fact]
    public void Rechnung_die_ueber_die_Grenze_fuehrt_wird_gemeldet()
    {
        var p = Kleinunternehmer.Pruefen(Basis, 16000m);
        Assert.Equal((40000m, 56000m), (p.Vorher, p.Nachher));
        Assert.Equal((KuStufe.Gruen, KuStufe.UeberGrenze), (p.StufeVorher, p.StufeNachher));
        Assert.True(p.Verschlechtert);
        Assert.True(p.Hinweis);
        Assert.Contains("ab 2027 mit Umsatzsteuer", Kleinunternehmer.Bedeutung(p.StufeNachher, 2026, p.Grenze, p.Toleranz));
    }

    [Fact]
    public void Kleine_Rechnung_im_gruenen_Bereich_braucht_keinen_Hinweis()
    {
        var p = Kleinunternehmer.Pruefen(Basis, 500m);
        Assert.False(p.Hinweis);
        Assert.False(p.Verschlechtert);
    }

    [Fact]
    public void Ueber_der_Toleranz_endet_die_Befreiung_sofort()
    {
        var p = Kleinunternehmer.Pruefen(Basis with { Hochrechnung = 58000m }, 3000m);
        Assert.Equal((KuStufe.UeberGrenze, KuStufe.UeberToleranz), (p.StufeVorher, p.StufeNachher));
        Assert.Contains("sofort", Kleinunternehmer.Bedeutung(p.StufeNachher, 2026, p.Grenze, p.Toleranz));
    }
}
