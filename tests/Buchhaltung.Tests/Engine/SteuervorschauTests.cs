using Buchhaltung.Engine.Steuer;

namespace Buchhaltung.Tests.Engine;

public sealed class SteuervorschauTests
{
    /// <summary>Tarif 2026 wie in der Vorlage (in der App aus „Grenzwerte je Jahr“).</summary>
    private static readonly Steuersaetze Saetze = new(
        [new(13539m, 0m), new(21992m, 20m), new(36458m, 30m), new(70365m, 40m), new(104859m, 48m), new(1000000m, 50m), new(null, 55m)],
        33000m, 15m, 730m, 6613.20m, 6.8m, 18.5m, 1.53m, 12.95m, 97020m, 9.3m);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(13539, 0)]
    [InlineData(20000, 1292.20)]
    [InlineData(34000, 5293.00)]
    [InlineData(42372.50, 8396.20)]
    public void Tarif_rechnet_stufenweise(decimal einkommen, decimal steuer) =>
        Assert.Equal(steuer, Steuervorschau.Tarif(einkommen, Saetze.Tarif));

    [Fact]
    public void Grenzsteuersatz_ist_der_Satz_der_Stufe_des_letzten_Euros()
    {
        Assert.Equal(30m, Steuervorschau.Grenzsteuersatz(34000m, Saetze.Tarif));
        Assert.Equal(55m, Steuervorschau.Grenzsteuersatz(2000000m, Saetze.Tarif));
    }

    [Fact]
    public void Tarif_mit_falscher_Reihenfolge_wird_abgelehnt() =>
        Assert.Throws<InvalidOperationException>(() => Steuervorschau.Tarif(1000m, [new(20000m, 0m), new(10000m, 20m), new(null, 50m)]));

    [Theory]
    [InlineData(500, true, 500)]
    [InlineData(1000, true, 460)]
    [InlineData(1500, true, 0)]
    [InlineData(500, false, 0)]
    public void Veranlagungsfreibetrag_wird_eingeschliffen(decimal andere, bool angestellt, decimal abzug) =>
        Assert.Equal(abzug, Steuervorschau.VeranlagungsfreibetragAbzug(andere, 730m, angestellt));

    [Theory]
    [InlineData(9850, 1477.50)]
    [InlineData(40000, 4950)]
    [InlineData(-100, 0)]
    public void Gewinnfreibetrag_hoechstens_bis_zur_Grenze(decimal gewinn, decimal gfb) =>
        Assert.Equal(gfb, Steuervorschau.Gewinnfreibetrag(gewinn, 33000m, 15m));

    [Fact]
    public void Svs_Pflicht_auch_bei_kleinem_Gewinn_wenn_der_Umsatz_ueber_der_Ausnahmegrenze_liegt()
    {
        var mitGrenze = Saetze with { SvsAusnahmeUmsatzgrenze = 55000m };
        var s = Steuervorschau.Svs(3000m, 0m, 12, mitGrenze, true, umsatz: 56000m);
        Assert.True(s.Pflicht);
        Assert.True(s.UeberUmsatzgrenze);
        Assert.False(Steuervorschau.Svs(3000m, 0m, 12, mitGrenze, true, umsatz: 55000m).Pflicht);
        // Ohne gesetzte Umsatzgrenze zählt nur der Gewinn.
        Assert.False(Steuervorschau.Svs(3000m, 0m, 12, Saetze, true, umsatz: 56000m).Pflicht);
    }

    [Fact]
    public void Svs_ueber_der_Grenze_mit_Hinzurechnung_und_Zuschlag()
    {
        var s = Steuervorschau.Svs(9850m, 155.40m, 12, Saetze, ueberschreitungserklaerung: false);
        Assert.True(s.Pflicht);
        Assert.Equal(10005.40m, s.Beitragsgrundlage);
        Assert.Equal(680.37m, s.Kv);
        Assert.Equal(1851.00m, s.Pv);
        Assert.Equal(153.08m, s.Vorsorge);
        Assert.Equal(155.40m, s.Unfall);
        Assert.Equal(2684.45m, s.Nachzahlung);
        Assert.Equal(249.65m, s.Zuschlag);
        Assert.Equal(0m, Steuervorschau.Svs(9850m, 155.40m, 12, Saetze, true).Zuschlag);
    }

    [Fact]
    public void Svs_unter_der_Grenze_nur_Unfallversicherung()
    {
        var s = Steuervorschau.Svs(5000m, 0m, 9, Saetze, false);
        Assert.False(s.Pflicht);
        Assert.Equal(116.55m, s.Summe);
        Assert.Equal(0m, s.Zuschlag);
    }

    [Fact]
    public void Svs_hoechstens_bis_zur_Hoechstbeitragsgrundlage() =>
        Assert.Equal(97020m, Steuervorschau.Svs(200000m, 0m, 12, Saetze, true).Beitragsgrundlage);

    [Fact]
    public void Est_neben_Anstellung_ist_der_Unterschied_zum_Lohn_allein()
    {
        var e = Steuervorschau.Est(9850m, 0m, new Steuereingaben(34000m, 1000m), Saetze);
        Assert.Equal(8372.50m, e.SteuerpflichtigerGewinn);
        Assert.Equal(8396.20m, e.EstGesamt);
        Assert.Equal(5293.00m, e.EstLohn);
        Assert.Equal(3103.20m, e.Zusatz);
        Assert.Equal(2103.20m, e.Nachzahlung);
        Assert.Equal(40m, e.Grenzsteuersatz);
    }

    [Fact]
    public void Kleiner_Gewinn_neben_Anstellung_bleibt_steuerfrei()
    {
        var e = Steuervorschau.Est(800m, 0m, new Steuereingaben(34000m), Saetze);
        Assert.Equal(680m, e.SteuerpflichtigerGewinn);
        Assert.Equal(680m, e.Veranlagungsfreibetrag);
        Assert.Equal(0m, e.Zusatz);
    }

    [Fact]
    public void Ruecklage_wird_auf_die_restlichen_Monate_verteilt()
    {
        var v = Steuervorschau.Rechnen(9850m, 155.40m, 12, new Steuereingaben(34000m, Ueberschreitungserklaerung: true), Saetze, 4);
        Assert.Equal(2684.45m + v.Est.Nachzahlung, v.Ruecklage);
        Assert.Equal(Math.Round(v.Ruecklage / 4, 2, MidpointRounding.AwayFromZero), v.RuecklageJeMonat);
        var mitAbzug = Steuervorschau.Rechnen(9850m, 155.40m, 12, new Steuereingaben(34000m, SvsNachzahlungAbziehen: true), Saetze, 4);
        Assert.Equal(2684.45m, mitAbzug.Est.SvsAbzug);
        Assert.True(mitAbzug.Est.Zusatz < v.Est.Zusatz);
    }

    [Fact]
    public void Schon_Zurueckgelegtes_senkt_den_Betrag_je_Monat()
    {
        var ohne = Steuervorschau.Rechnen(9850m, 155.40m, 12, new Steuereingaben(34000m), Saetze, 4);
        var mit = Steuervorschau.Rechnen(9850m, 155.40m, 12, new Steuereingaben(34000m, Zurueckgelegt: 1000m), Saetze, 4);
        Assert.Equal(ohne.Ruecklage, mit.Ruecklage);
        Assert.Equal(ohne.Ruecklage - 1000m, mit.RuecklageOffen);
        Assert.Equal(Math.Round((ohne.Ruecklage - 1000m) / 4, 2, MidpointRounding.AwayFromZero), mit.RuecklageJeMonat);
        Assert.Equal(mit.Ruecklage, mit.RuecklageSvs + mit.RuecklageEst);
        Assert.Equal(Math.Round(1000m / ohne.Ruecklage, 4), Math.Round(mit.RuecklageAnteil, 4));
    }

    [Fact]
    public void Mehr_zurueckgelegt_als_noetig_ergibt_null_je_Monat()
    {
        var v = Steuervorschau.Rechnen(9850m, 155.40m, 12, new Steuereingaben(34000m, Zurueckgelegt: 50000m), Saetze, 4);
        Assert.Equal(0m, v.RuecklageOffen);
        Assert.Equal(0m, v.RuecklageJeMonat);
        Assert.Equal(1m, v.RuecklageAnteil);
    }

    [Fact]
    public void Gutschrift_der_Einkommensteuer_zaehlt_nicht_zur_Ruecklage()
    {
        var v = Steuervorschau.Rechnen(800m, 0m, 12, new Steuereingaben(34000m, 2000m), Saetze, 0);
        Assert.True(v.Est.Nachzahlung < 0);
        Assert.Equal(0m, v.RuecklageEst);
        Assert.Equal(v.RuecklageSvs, v.Ruecklage);
        Assert.Null(v.RuecklageJeMonat);
    }

    [Theory]
    [InlineData(2027, null, 12)]
    [InlineData(2027, "2027-04-01", 9)]
    [InlineData(2027, "2026-10-01", 12)]
    [InlineData(2027, "2028-01-01", 0)]
    public void Monate_der_Unfallversicherung_ab_Beginn(int jahr, string? beginn, int monate) =>
        Assert.Equal(monate, Steuervorschau.Monate(jahr, beginn is null ? null : DateOnly.Parse(beginn)));
}
