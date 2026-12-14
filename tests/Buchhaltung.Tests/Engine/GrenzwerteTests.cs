using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Tests.Engine;

public class GrenzwerteTests
{
    private static readonly GrenzwertVorlage[] Vorlage =
    [
        new(GrenzwertArt.Kleinunternehmergrenze, 55000m),
        new(GrenzwertArt.GwgGrenze, 1000m),
        new(GrenzwertArt.SvsVersicherungsgrenze, 6613.20m),
    ];

    [Fact]
    public void Erstes_Jahr_bekommt_die_Werte_der_Vorlage_als_unbestaetigte_Vorschlaege()
    {
        var werte = GrenzwertVorschlag.Fuer(2027, null, Vorlage);

        Assert.Equal(3, werte.Count);
        Assert.All(werte, w => Assert.Equal(2027, w.Jahr));
        Assert.All(werte, w => Assert.False(w.Bestaetigt));
        Assert.Equal(6613.20m, werte.Single(w => w.Art == GrenzwertArt.SvsVersicherungsgrenze).Wert);
    }

    [Fact]
    public void Folgejahr_uebernimmt_Vorjahreswerte_auch_wenn_die_Vorlage_anders_ist_und_muss_neu_bestaetigt_werden()
    {
        var vorjahr = new Jahresgrenzwerte(2027,
        [
            new Grenzwert(2027, GrenzwertArt.SvsVersicherungsgrenze, 6800m, Bestaetigt: true),
            new Grenzwert(2027, GrenzwertArt.GwgGrenze, 1000m, Bestaetigt: true),
        ]);

        var werte = GrenzwertVorschlag.Fuer(2028, vorjahr, Vorlage);

        Assert.Equal(6800m, werte.Single(w => w.Art == GrenzwertArt.SvsVersicherungsgrenze).Wert);
        Assert.Equal(55000m, werte.Single(w => w.Art == GrenzwertArt.Kleinunternehmergrenze).Wert); // aus der Vorlage
        Assert.All(werte, w => Assert.False(w.Bestaetigt));
    }

    [Fact]
    public void Bekannter_Wert_fuer_genau_ein_Jahr_geht_vor_Vorjahr_und_allgemeiner_Vorlage()
    {
        GrenzwertVorlage[] vorlage = [.. Vorlage, new(GrenzwertArt.EstStufe1Bis, 13539m), new(GrenzwertArt.EstStufe1Bis, 13846m, Jahr: 2027)];
        var vorjahr = new Jahresgrenzwerte(2026, [new Grenzwert(2026, GrenzwertArt.EstStufe1Bis, 13539m, Bestaetigt: true)]);

        Assert.Equal(13846m, GrenzwertVorschlag.Fuer(2027, vorjahr, vorlage).Single(w => w.Art == GrenzwertArt.EstStufe1Bis).Wert);
        Assert.Equal(13539m, GrenzwertVorschlag.Fuer(2026, null, vorlage).Single(w => w.Art == GrenzwertArt.EstStufe1Bis).Wert);
        Assert.False(GrenzwertVorschlag.Fuer(2027, vorjahr, vorlage).Single(w => w.Art == GrenzwertArt.EstStufe1Bis).Bestaetigt);
    }

    [Fact]
    public void Fehlende_Arten_werden_gemeldet()
    {
        var werte = GrenzwertVorschlag.Fuer(2027, null, Vorlage);
        var fehlend = GrenzwertVorschlag.Fehlend(werte);

        Assert.Contains(GrenzwertArt.AmpelGelbProzent, fehlend);
        Assert.DoesNotContain(GrenzwertArt.GwgGrenze, fehlend);
    }

    [Fact]
    public void Falsches_Vorjahr_wird_abgelehnt()
    {
        var falsch = new Jahresgrenzwerte(2025, []);
        Assert.Throws<ArgumentException>(() => GrenzwertVorschlag.Fuer(2027, falsch, Vorlage));
    }

    [Fact]
    public void Fehlender_Wert_im_Jahr_wirft_mit_verstaendlicher_Meldung()
    {
        var jahr = new Jahresgrenzwerte(2027, [new Grenzwert(2027, GrenzwertArt.GwgGrenze, 1000m, true)]);

        Assert.Equal(1000m, jahr[GrenzwertArt.GwgGrenze]);
        var fehler = Assert.Throws<KeyNotFoundException>(() => jahr[GrenzwertArt.SvsVersicherungsgrenze]);
        Assert.Contains("2027", fehler.Message);
    }

    [Fact]
    public void Doppelter_oder_jahresfremder_Wert_wird_abgelehnt()
    {
        Assert.Throws<ArgumentException>(() => new Jahresgrenzwerte(2027,
        [
            new Grenzwert(2027, GrenzwertArt.GwgGrenze, 1000m, true),
            new Grenzwert(2027, GrenzwertArt.GwgGrenze, 1200m, true),
        ]));
        Assert.Throws<ArgumentException>(() => new Jahresgrenzwerte(2027, [new Grenzwert(2026, GrenzwertArt.GwgGrenze, 1000m, true)]));
    }

    [Fact]
    public void Unbestaetigte_Werte_werden_aufgelistet()
    {
        var jahr = new Jahresgrenzwerte(2027,
        [
            new Grenzwert(2027, GrenzwertArt.GwgGrenze, 1000m, true),
            new Grenzwert(2027, GrenzwertArt.SvsVersicherungsgrenze, 6613.20m, false),
        ]);

        Assert.Equal([GrenzwertArt.SvsVersicherungsgrenze], jahr.Unbestaetigt);
        Assert.False(jahr.IstBestaetigt(GrenzwertArt.SvsVersicherungsgrenze));
    }
}
