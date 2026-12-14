using Buchhaltung.Engine.Fahrten;

namespace Buchhaltung.Tests.Engine;

public sealed class KilometergeldTests
{
    private static readonly DateOnly Heute = new(2026, 12, 14);
    private static (decimal, decimal)? Werte(int jahr) => jahr == 2026 ? (0.50m, 30000m) : null;

    [Fact]
    public void Fahrt_ohne_Zweck_oder_mit_null_Kilometern_ist_ein_Fehler()
    {
        var f = Kilometergeld.Fehler(Heute, "Klagenfurt", "Graz", " ", 0m, Heute);
        Assert.Contains(f, x => x.Contains("Zweck"));
        Assert.Contains(f, x => x.Contains("größer als 0"));
        Assert.Empty(Kilometergeld.Fehler(Heute, "Klagenfurt", "Graz", "Turnier", 139.5m, Heute));
    }

    [Fact]
    public void Fahrt_in_der_Zukunft_und_zu_viele_Nachkommastellen_sind_Fehler()
    {
        var f = Kilometergeld.Fehler(Heute.AddDays(1), "A", "B", "C", 10.25m, Heute);
        Assert.Equal(2, f.Count);
    }

    [Fact]
    public void Hin_und_zurueck_zaehlt_doppelt_und_Betrag_wird_kaufmaennisch_gerundet()
    {
        Assert.Equal(116m, Kilometergeld.Gesamt(58m, true));
        Assert.Equal(58m, Kilometergeld.Gesamt(58m, false));
        Assert.Equal(6.28m, Kilometergeld.Betrag(12.55m, 0.50m)); // 6,275 → 6,28
    }

    [Fact]
    public void Vorschlag_je_Monat_nur_offene_Fahrten_und_erst_nach_Monatsende_buchbar()
    {
        var fahrten = new[]
        {
            new Fahrtposten(new(2026, 11, 3), 116m, false),
            new Fahrtposten(new(2026, 11, 20), 74m, false),
            new Fahrtposten(new(2026, 10, 5), 278m, true),
            new Fahrtposten(new(2026, 12, 2), 30m, false),
        };
        var v = Kilometergeld.Vorschlaege(fahrten, Werte, Heute);
        Assert.Equal(2, v.Count);
        Assert.Equal((11, 2, 190m, 95.00m, true), (v[0].Monat, v[0].Fahrten, v[0].Km, v[0].Betrag, v[0].Buchbar));
        Assert.Equal(new DateOnly(2026, 11, 30), v[0].Stichtag);
        Assert.Equal(12, v[1].Monat);
        Assert.False(v[1].Buchbar);
    }

    [Fact]
    public void Hoechstgrenze_im_Jahr_kappt_das_Kilometergeld()
    {
        var fahrten = new[]
        {
            new Fahrtposten(new(2026, 10, 1), 29900m, true),
            new Fahrtposten(new(2026, 11, 1), 250m, false),
        };
        var v = Assert.Single(Kilometergeld.Vorschlaege(fahrten, Werte, Heute));
        Assert.True(v.Gekappt);
        Assert.Equal(100m, v.KmMitGeld);
        Assert.Equal(50.00m, v.Betrag);
        Assert.Contains("Höchstgrenze", Kilometergeld.Berechnung(v));
    }

    [Fact]
    public void Jahr_ohne_Grenzwerte_bekommt_keinen_Vorschlag()
    {
        var v = Kilometergeld.Vorschlaege([new Fahrtposten(new(2025, 3, 1), 10m, false)], Werte, Heute);
        Assert.Empty(v);
    }

    [Fact]
    public void Text_nennt_Monat_auf_Oesterreichisch()
    {
        Assert.Equal("Kilometergeld Jänner 2026", Kilometergeld.Text(2026, 1));
    }
}
