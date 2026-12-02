using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public class WiederkehrendTests
{
    private static readonly DateOnly Stichtag = new(2027, 9, 15);

    [Fact]
    public void Monatliche_Zahlung_wird_erkannt_und_bis_Jahresende_hochgerechnet()
    {
        var hetzner = Enumerable.Range(0, 6).Select(i => new Ausgabe("Hetzner Online", "Server/Hosting", new DateOnly(2027, 4, 12).AddMonths(i), 18.90m));

        var w = Assert.Single(Wiederkehrend.Erkennen(hetzner, Stichtag));

        Assert.Equal(1, w.IntervallMonate);
        Assert.Equal(new DateOnly(2027, 10, 12), w.NaechsteZahlung);
        Assert.Equal(3 * 18.90m, Hochrechnung.WiederkehrendBisJahresende(Stichtag, [w]));
    }

    [Fact]
    public void Vierteljaehrliche_SVS_und_jaehrliche_Versicherung_werden_erkannt()
    {
        var a = new List<Ausgabe>
        {
            new("SVS", "SVS", new DateOnly(2027, 2, 28), 77.70m), new("SVS", "SVS", new DateOnly(2027, 5, 28), 77.70m),
            new("SVS", "SVS", new DateOnly(2027, 8, 28), 77.70m),
            new("Uniqa Haftpflicht", "Versicherung", new DateOnly(2026, 9, 1), 142m), new("Uniqa Haftpflicht", "Versicherung", new DateOnly(2027, 9, 1), 142m),
        };

        var w = Wiederkehrend.Erkennen(a, Stichtag);

        Assert.Contains(w, x => x.Text == "SVS" && x.IntervallMonate == 3 && x.NaechsteZahlung == new DateOnly(2027, 11, 28));
        Assert.Contains(w, x => x.Text == "Uniqa Haftpflicht" && x.IntervallMonate == 12);
    }

    [Fact]
    public void Einzelne_unregelmaessige_und_eingeschlafene_Zahlungen_zaehlen_nicht()
    {
        var a = new List<Ausgabe>
        {
            new("Notebooktasche", "Büro", new DateOnly(2027, 3, 1), 49m),
            new("Amazon", "Büro", new DateOnly(2027, 1, 3), 20m), new("Amazon", "Büro", new DateOnly(2027, 2, 20), 35m),
            new("Altes Abo", "Software", new DateOnly(2027, 1, 5), 9m), new("Altes Abo", "Software", new DateOnly(2027, 2, 5), 9m),
        };

        Assert.Empty(Wiederkehrend.Erkennen(a, Stichtag));
    }

    [Fact]
    public void Ueberfaellige_Zahlung_wird_fuer_morgen_erwartet()
    {
        var a = new List<Ausgabe> { new("Domain", "Software", new DateOnly(2027, 7, 10), 2m), new("Domain", "Software", new DateOnly(2027, 8, 10), 2m) };

        var w = Assert.Single(Wiederkehrend.Erkennen(a, Stichtag));

        Assert.Equal(new DateOnly(2027, 9, 16), w.NaechsteZahlung);
    }
}
