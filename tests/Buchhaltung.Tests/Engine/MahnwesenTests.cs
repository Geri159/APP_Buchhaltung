using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Tests.Engine;

public sealed class MahnwesenTests
{
    private static readonly IReadOnlyList<Mahnstufe> Stufen = Mahnwesen.Vorschlag;
    private static readonly DateOnly Faellig = new(2027, 6, 14);

    [Fact]
    public void Vor_Ablauf_der_Tage_ist_die_Erinnerung_noch_nicht_faellig()
    {
        var v = Mahnwesen.Naechste(Faellig, 480m, [], Stufen, new DateOnly(2027, 6, 20))!;
        Assert.Equal(1, v.Stufe);
        Assert.False(v.Faellig);
        Assert.Equal(new DateOnly(2027, 6, 21), v.AbDatum);
    }

    [Fact]
    public void Sieben_Tage_nach_Faelligkeit_wird_die_Erinnerung_mit_neuer_Frist_vorgeschlagen()
    {
        var v = Mahnwesen.Naechste(Faellig, 480m, [], Stufen, new DateOnly(2027, 6, 21))!;
        Assert.True(v.Faellig);
        Assert.Equal("Zahlungserinnerung", v.Vorlage.Name);
        Assert.Equal(new DateOnly(2027, 7, 5), v.NeueFrist);
    }

    [Fact]
    public void Naechste_Stufe_kommt_erst_nach_Ablauf_der_gesetzten_Frist()
    {
        // Erinnerung am 24.06. mit Frist 08.07.: 14 Tage danach wäre der 08.07., die Frist läuft aber erst am 08.07. ab.
        var bisher = new[] { new BisherigeMahnung(1, new DateOnly(2027, 6, 24), new DateOnly(2027, 7, 8)) };
        var v = Mahnwesen.Naechste(Faellig, 480m, bisher, Stufen, new DateOnly(2027, 7, 8))!;
        Assert.Equal(2, v.Stufe);
        Assert.False(v.Faellig);
        Assert.Equal(new DateOnly(2027, 7, 9), v.AbDatum);
        Assert.True(Mahnwesen.Naechste(Faellig, 480m, bisher, Stufen, new DateOnly(2027, 7, 9))!.Faellig);
    }

    [Fact]
    public void Nach_der_letzten_Stufe_und_ohne_offenen_Betrag_gibt_es_keinen_Vorschlag()
    {
        var bisher = new[]
        {
            new BisherigeMahnung(1, new DateOnly(2027, 6, 24), new DateOnly(2027, 7, 8)),
            new BisherigeMahnung(2, new DateOnly(2027, 7, 9), new DateOnly(2027, 7, 23)),
            new BisherigeMahnung(3, new DateOnly(2027, 7, 24), new DateOnly(2027, 7, 31)),
        };
        Assert.Null(Mahnwesen.Naechste(Faellig, 480m, bisher, Stufen, new DateOnly(2027, 9, 1)));
        Assert.Null(Mahnwesen.Naechste(Faellig, 0m, [], Stufen, new DateOnly(2027, 9, 1)));
    }

    [Fact]
    public void Text_wird_mit_den_Werten_der_Rechnung_gefuellt()
    {
        var (betreff, text) = Mahnwesen.Fuellen(Stufen[1], new Mahndaten("RE-2027-0004", new DateOnly(2027, 5, 31), Faellig, 1480m, 1230.5m,
            "DC Wolfsberg", "Muster IT", new DateOnly(2027, 7, 21), new DateOnly(2027, 6, 24)));
        Assert.Equal("1. Mahnung zu Rechnung RE-2027-0004 – Muster IT", betreff);
        Assert.Contains("vom 31.05.2027 über 1.480,00 €", text);
        Assert.Contains("Zahlungserinnerung vom 24.06.2027", text);
        Assert.Contains("Offen sind 1.230,50 €", text);
        Assert.Contains("bis 21.07.2027", text);
        Assert.DoesNotContain("{", text);
    }

    [Fact]
    public void Ungueltige_Stufen_werden_gemeldet()
    {
        Assert.NotEmpty(Mahnwesen.Fehler([]));
        Assert.NotEmpty(Mahnwesen.Fehler([new Mahnstufe("", -1, 200, "", "")]));
        Assert.Empty(Mahnwesen.Fehler(Stufen));
    }
}
