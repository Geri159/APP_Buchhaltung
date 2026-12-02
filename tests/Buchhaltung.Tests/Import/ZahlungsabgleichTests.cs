using Buchhaltung.Engine.Import;

namespace Buchhaltung.Tests.Import;

public sealed class ZahlungsabgleichTests
{
    private static readonly DateOnly Tag = new(2027, 6, 10);

    [Fact]
    public void Neue_Zahlungen_werden_einzeln_gebucht_bekannte_nicht()
    {
        var plan = Zahlungsabgleich.Planen("2027-0012",
            [new SsZahlung("a", Tag, 200m, null), new SsZahlung("b", Tag.AddDays(30), 180m, null)],
            [new LokaleZahlung(1, Tag, 200m, "DoubleOut-Schnittstelle", "a")]);
        Assert.Equal(["b"], plan.Neu.Select(z => z.Id));
        Assert.Empty(plan.Verknuepfen);
    }

    [Fact]
    public void Rueckgemeldete_Bankzahlung_wird_ueber_die_Referenz_verknuepft()
    {
        var plan = Zahlungsabgleich.Planen("2027-0012",
            [new SsZahlung("x", Tag.AddDays(40), 380m, "Buchhaltung Bank:abc · aus dem Bankabgleich der Buchhaltung")],
            [new LokaleZahlung(7, Tag, 380m, "Bank:abc", null)]);
        Assert.Equal([(7, "x")], plan.Verknuepfen);
        Assert.Empty(plan.Neu);
        Assert.Empty(plan.Meldungen);
    }

    [Fact]
    public void Referenz_mit_gleichem_Anfang_zaehlt_nicht()
    {
        Assert.False(DoubleOutSchnittstelle.VonReferenz(new SsZahlung("x", Tag, -380m, "Buchhaltung Bank:abc (rückgängig)"), "Bank:abc"));
        Assert.True(DoubleOutSchnittstelle.VonReferenz(new SsZahlung("x", Tag, -380m, "Buchhaltung Bank:abc (rückgängig)"), "Bank:abc (rückgängig)"));
    }

    [Fact]
    public void Von_Hand_in_DoubleOut_erfasste_Bankzahlung_wird_am_Betrag_erkannt()
    {
        var plan = Zahlungsabgleich.Planen("2027-0012",
            [new SsZahlung("x", Tag.AddDays(3), 380m, "Überweisung")],
            [new LokaleZahlung(7, Tag, 380m, "Bank:abc", null)]);
        Assert.Equal([(7, "x")], plan.Verknuepfen);
    }

    [Fact]
    public void Bankzahlung_ohne_Gegenstueck_wird_gemeldet_und_weit_entfernte_nicht_verknuepft()
    {
        var plan = Zahlungsabgleich.Planen("2027-0012",
            [new SsZahlung("x", Tag.AddDays(20), 380m, null)],
            [new LokaleZahlung(7, Tag, 380m, "Bank:abc", null)]);
        Assert.Empty(plan.Verknuepfen);
        Assert.Single(plan.Neu);
        Assert.Contains("380,00 €", plan.Meldungen.Single().Replace("380.00", "380,00"));
    }

    [Fact]
    public void CSV_Zahlungen_werden_ersetzt()
    {
        var plan = Zahlungsabgleich.Planen("2027-0012",
            [new SsZahlung("a", Tag, 200m, null), new SsZahlung("b", Tag.AddDays(30), 180m, null)],
            [new LokaleZahlung(1, Tag.AddDays(30), 380m, "Import vertraege-2027.csv", null)]);
        Assert.Equal([1], plan.CsvErsetzen.Select(z => z.Id));
        Assert.Equal(2, plan.Neu.Count);
    }
}
