using Buchhaltung.Engine.Anlagen;

namespace Buchhaltung.Tests.Engine;

public class AfaTests
{
    [Fact]
    public void Inbetriebnahme_im_zweiten_Halbjahr_ergibt_halbe_AfA_im_ersten_und_letzten_Jahr()
    {
        var notebook = new Anlage("A-002", "Notebook", new DateOnly(2027, 8, 12), 1499.00m, 3);

        var plan = Afa.Plan(notebook);

        Assert.Equal([2027, 2028, 2029, 2030], plan.Select(z => z.Jahr));
        Assert.Equal([249.83m, 499.67m, 499.67m, 249.83m], plan.Select(z => z.Afa));
        Assert.True(plan[0].Halbjahr);
        Assert.True(plan[3].Halbjahr);
        Assert.Equal(1249.17m, plan[0].BuchwertEnde);
        Assert.Equal(0m, plan[^1].BuchwertEnde);
        Assert.Equal(1499.00m, plan.Sum(z => z.Afa));
    }

    [Fact]
    public void Inbetriebnahme_im_ersten_Halbjahr_ergibt_ganze_Jahres_AfA()
    {
        var nas = new Anlage("A-001", "NAS", new DateOnly(2027, 3, 4), 1180.00m, 4);

        var plan = Afa.Plan(nas);

        Assert.Equal([2027, 2028, 2029, 2030], plan.Select(z => z.Jahr));
        Assert.All(plan, z => Assert.Equal(295.00m, z.Afa));
        Assert.All(plan, z => Assert.False(z.Halbjahr));
    }

    [Fact]
    public void Am_30_Juni_gilt_noch_das_erste_Halbjahr()
    {
        var plan = Afa.Plan(new Anlage("A", "x", new DateOnly(2027, 6, 30), 1200m, 3));
        Assert.Equal(400m, plan[0].Afa);
        Assert.False(plan[0].Halbjahr);
    }

    [Fact]
    public void Rundungsdifferenz_kommt_ins_letzte_Jahr()
    {
        var plan = Afa.Plan(new Anlage("A", "x", new DateOnly(2027, 1, 10), 1000.01m, 3));

        Assert.Equal([333.34m, 333.34m, 333.33m], plan.Select(z => z.Afa));
        Assert.Equal(1000.01m, plan.Sum(z => z.Afa));
    }

    [Fact]
    public void Ausscheiden_im_ersten_Halbjahr_halbe_AfA_und_Restbuchwert_als_Abgang()
    {
        var anlage = new Anlage("A", "x", new DateOnly(2027, 3, 1), 1200m, 4, AusgeschiedenAm: new DateOnly(2029, 4, 10));

        var plan = Afa.Plan(anlage);

        Assert.Equal([2027, 2028, 2029], plan.Select(z => z.Jahr));
        Assert.Equal(150m, plan[2].Afa);
        Assert.Equal(450m, plan[2].Restbuchwert);
        Assert.Equal(1200m, plan.Sum(z => z.Afa) + plan.Sum(z => z.Restbuchwert));
    }

    [Fact]
    public void Afa_und_Abgang_aller_Anlagen_im_Jahr_wie_im_Mockup()
    {
        var anlagen = new[]
        {
            new Anlage("A-001", "NAS", new DateOnly(2027, 3, 4), 1180.00m, 4),
            new Anlage("A-002", "Notebook", new DateOnly(2027, 8, 12), 1499.00m, 3),
        };

        Assert.Equal(544.83m, Afa.ImJahr(anlagen, 2027));
        Assert.Equal(0m, Afa.AbgangImJahr(anlagen, 2027));
    }

    [Theory]
    [InlineData("999.99", true)]
    [InlineData("1000.00", true)]
    [InlineData("1000.01", false)]
    public void GWG_bis_einschliesslich_der_Grenze_ist_sofort_Ausgabe(string betrag, bool sofort) =>
        Assert.Equal(sofort, Gwg.IstSofortAusgabe(decimal.Parse(betrag, System.Globalization.CultureInfo.InvariantCulture), 1000m));

    [Fact]
    public void Ungueltige_Anlagen_werden_abgelehnt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Afa.Plan(new Anlage("A", "x", new DateOnly(2027, 1, 1), 1000m, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Afa.Plan(new Anlage("A", "x", new DateOnly(2027, 1, 1), 0m, 3)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Afa.Plan(new Anlage("A", "x", new DateOnly(2027, 5, 1), 1000m, 3, AusgeschiedenAm: new DateOnly(2027, 4, 1))));
    }
}
