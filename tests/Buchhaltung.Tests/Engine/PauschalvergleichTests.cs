using Buchhaltung.Engine.Steuer;

namespace Buchhaltung.Tests.Engine;

public sealed class PauschalvergleichTests
{
    /// <summary>Tarif und SVS 2026 wie in der Vorlage (in der App aus „Grenzwerte je Jahr“).</summary>
    private static readonly Steuersaetze Saetze = new(
        [new(13539m, 0m), new(21992m, 20m), new(36458m, 30m), new(70365m, 40m), new(104859m, 48m), new(1000000m, 50m), new(null, 55m)],
        33000m, 15m, 730m, 6613.20m, 6.8m, 18.5m, 1.53m, 12.95m, 97020m, 9.3m);

    private static readonly Pauschalsaetze Pauschal = new(20m, 11000m, 45m, 24750m, 55000m, 60500m, 15m, 63000m, 420000m);

    private static readonly Steuereingaben Angestellt = new(Lohn: 34000m, Ueberschreitungserklaerung: true);

    private static Pauschalergebnis Rechnen(Vergleichsbasis b, bool dienstleistung = true) =>
        Pauschalvergleich.Rechnen(b, dienstleistung, Pauschal, Angestellt, Saetze, 12, 0);

    [Theory]
    [InlineData(20000, 20, 11000, 4000)]
    [InlineData(60000, 20, 11000, 11000)]
    [InlineData(20000, 45, 24750, 9000)]
    [InlineData(-50, 20, 11000, 0)]
    public void Pauschale_ist_Satz_vom_Umsatz_bis_zum_Hoechstbetrag(decimal umsatz, decimal satz, decimal hoechst, decimal pauschale) =>
        Assert.Equal(pauschale, Pauschalvergleich.Pauschale(umsatz, satz, hoechst));

    [Fact]
    public void Wenig_Ausgaben_Kleinunternehmerpauschalierung_ist_guenstiger()
    {
        var b = new Vergleichsbasis(Umsatz: 20000m, Gewinn: 17000m, SvsBezahlt: 1000m, Wareneinkauf: 0m, Kilometergeld: 400m);
        var r = Rechnen(b);

        Assert.Equal(2000m, b.AusgabenOhneSvs);
        var ku = r[Gewinnermittlung.Kleinunternehmerpauschalierung];
        Assert.True(ku.Moeglich);
        Assert.Equal(4000m, ku.Pauschale);
        Assert.Equal(15000m, ku.Gewinn);
        Assert.Equal(4000m, ku.AusgabenGrenze);
        Assert.Equal(16000m, r[Gewinnermittlung.Basispauschalierung].Gewinn);
        Assert.Equal(Gewinnermittlung.Kleinunternehmerpauschalierung, r.Guenstigste);
        Assert.True(r.Ersparnis > 0);
        Assert.Equal(r[Gewinnermittlung.EchteAusgaben].Belastung - ku.Belastung, r.Ersparnis);
        Assert.True(ku.Netto(b) > r[Gewinnermittlung.EchteAusgaben].Netto(b));
    }

    [Fact]
    public void Viele_Ausgaben_echte_Ausgaben_sind_guenstiger()
    {
        var r = Rechnen(new Vergleichsbasis(20000m, 10000m, 1000m, 0m, 3000m));
        Assert.Equal(Gewinnermittlung.EchteAusgaben, r.Guenstigste);
        Assert.Equal(0m, r.Ersparnis);
    }

    [Fact]
    public void Bei_Gleichstand_bleibt_es_bei_den_echten_Ausgaben()
    {
        // Echte Ausgaben ohne SVS genau so hoch wie die Pauschale: gleicher Gewinn, gleiche Belastung.
        var r = Rechnen(new Vergleichsbasis(20000m, 15000m, 1000m, 0m, 0m));
        Assert.Equal(r[Gewinnermittlung.EchteAusgaben].Belastung, r[Gewinnermittlung.Kleinunternehmerpauschalierung].Belastung);
        Assert.Equal(Gewinnermittlung.EchteAusgaben, r.Guenstigste);
    }

    [Fact]
    public void Andere_Betriebe_bekommen_den_hoeheren_Satz()
    {
        var ku = Rechnen(new Vergleichsbasis(20000m, 17000m, 1000m, 0m, 0m), dienstleistung: false)[Gewinnermittlung.Kleinunternehmerpauschalierung];
        Assert.Equal(45m, ku.Satz);
        Assert.Equal(9000m, ku.Pauschale);
        Assert.Equal(10000m, ku.Gewinn);
    }

    [Fact]
    public void Hoechstbetrag_deckelt_und_Toleranz_erlaubt_noch_das_laufende_Jahr()
    {
        var ku = Rechnen(new Vergleichsbasis(60000m, 50000m, 3000m, 0m, 0m))[Gewinnermittlung.Kleinunternehmerpauschalierung];
        Assert.True(ku.Moeglich);
        Assert.True(ku.Gedeckelt);
        Assert.Equal(11000m, ku.Pauschale);
        Assert.NotNull(ku.Hinweis);
    }

    [Fact]
    public void Ueber_der_Toleranz_ist_die_Kleinunternehmerpauschalierung_nicht_moeglich()
    {
        var r = Rechnen(new Vergleichsbasis(61000m, 60000m, 0m, 0m, 0m));
        Assert.False(r[Gewinnermittlung.Kleinunternehmerpauschalierung].Moeglich);
        Assert.NotEqual(Gewinnermittlung.Kleinunternehmerpauschalierung, r.Guenstigste);
    }

    [Fact]
    public void Basispauschalierung_zieht_Wareneinkauf_zusaetzlich_ab_und_prueft_den_Vorjahresumsatz()
    {
        var b = new Vergleichsbasis(20000m, 12000m, 1000m, 5000m, 0m, Vorjahresumsatz: 18000m);
        var basis = Rechnen(b)[Gewinnermittlung.Basispauschalierung];
        Assert.Equal(3000m, basis.Pauschale);
        Assert.Equal(6000m, basis.Zusaetzlich);
        Assert.Equal(11000m, basis.Gewinn);
        Assert.Equal(8000m, basis.AusgabenGrenze);
        Assert.True(basis.Moeglich);

        Assert.False(Rechnen(b with { Vorjahresumsatz = 500000m })[Gewinnermittlung.Basispauschalierung].Moeglich);
    }

    [Fact]
    public void Svs_Grundlage_folgt_dem_pauschalen_Gewinn()
    {
        var r = Rechnen(new Vergleichsbasis(20000m, 17000m, 1000m, 0m, 0m));
        // Beitragsgrundlage = Gewinn + bezahlte SVS (Hinzurechnung), auch bei der Pauschalierung.
        Assert.Equal(16000m, r[Gewinnermittlung.Kleinunternehmerpauschalierung].Vorschau.Svs.Beitragsgrundlage);
        Assert.Equal(18000m, r[Gewinnermittlung.EchteAusgaben].Vorschau.Svs.Beitragsgrundlage);
    }
}
