using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public class HochrechnungTests
{
    private static readonly DateOnly Stichtag = new(2027, 9, 15);

    [Fact]
    public void Nur_offene_Rechnungen_mit_Faelligkeit_bis_31_Dezember_zaehlen()
    {
        var einnahmen = new[]
        {
            new Einnahme("offen-dez", new DateOnly(2027, 12, 1), new DateOnly(2027, 12, 31), null, 100m),
            new Einnahme("offen-jan", new DateOnly(2027, 12, 20), new DateOnly(2028, 1, 3), null, 200m),
            new Einnahme("bezahlt", new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), new DateOnly(2027, 9, 10), 400m),
            new Einnahme("ohne-faelligkeit", new DateOnly(2027, 11, 2), null, null, 50m),
        };

        Assert.Equal(150m, Hochrechnung.OffeneBisJahresende(Stichtag, einnahmen));
    }

    [Fact]
    public void Monatliche_Ausgabe_zaehlt_jeden_Termin_nach_dem_Stichtag_bis_Jahresende()
    {
        // 12.10., 12.11., 12.12. = 3 Termine
        var server = new WiederkehrendeAusgabe("Hetzner", 18.90m, new DateOnly(2027, 10, 12), 1);
        Assert.Equal(56.70m, Hochrechnung.WiederkehrendBisJahresende(Stichtag, [server]));
    }

    [Fact]
    public void Termin_am_Stichtag_ist_schon_im_Ist_und_zaehlt_nicht_nochmal()
    {
        var vierteljaehrlich = new WiederkehrendeAusgabe("SVS", 38.85m, new DateOnly(2027, 9, 15), 3);
        // 15.9. (Stichtag, schon gebucht) nein, 15.12. ja
        Assert.Equal(38.85m, Hochrechnung.WiederkehrendBisJahresende(Stichtag, [vierteljaehrlich]));
    }

    [Fact]
    public void Jaehrliche_Ausgabe_im_naechsten_Jahr_zaehlt_nicht()
    {
        var versicherung = new WiederkehrendeAusgabe("Haftpflicht", 142m, new DateOnly(2028, 7, 2), 12);
        Assert.Equal(0m, Hochrechnung.WiederkehrendBisJahresende(Stichtag, [versicherung]));
    }

    [Fact]
    public void Intervall_unter_einem_Monat_wird_abgelehnt() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Hochrechnung.WiederkehrendBisJahresende(Stichtag, [new WiederkehrendeAusgabe("x", 1m, new DateOnly(2027, 10, 1), 0)]));
}
